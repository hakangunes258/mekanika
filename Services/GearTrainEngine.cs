namespace MechanicalCalculatorWeb.Services;

public enum GearTrainLevel { Ok, Warn, Fail }

/// <summary>One gear of the train: 1 drives, 2 is the idler, 3 is driven.</summary>
public class TrainGear
{
    // Inputs
    public int Teeth { get; set; }
    public double FaceWidth { get; set; }                    // mm
    public GearMaterial Material { get; set; } = new();

    // Results
    public double ProfileShift { get; set; }
    public double ReferenceDiameter { get; set; }            // mm
    public double TipDiameter { get; set; }                  // mm
    public double RootDiameter { get; set; }                 // mm
    public double Speed { get; set; }                        // rpm, without a sign
    public double Torque { get; set; }                       // Nm; for the idler what goes through it
    public double LoadCycles { get; set; }                   // per flank
    public double MinProfileShift { get; set; }              // limit of undercut
    public double TipThickness { get; set; }                 // s_an, mm
    public double ForceX { get; set; }                       // N on the shaft, seen from the front
    public double ForceY { get; set; }                       // N, up
    public double AxialForce { get; set; }                   // N, towards the viewer
    public double TiltingMoment { get; set; }                // Nm, from the axial forces at the teeth
    public double ShaftForce => Math.Sqrt(ForceX * ForceX + ForceY * ForceY);
}

/// <summary>One row of the safety table. A row that <see cref="NeedsMesh"/> says nothing when the teeth do not mesh.</summary>
public sealed record GearTrainCheck(string Name, string Symbol, double Value, double Required, GearTrainLevel Level, string Text, bool NeedsMesh = true);

/// <summary>
/// Three external gears in a row: gear 1 drives gear 3 through an idler.
///
/// Each mesh is a <see cref="GearPairEngine"/>, with the smaller gear as its gear 1, so geometry and strength are
/// those of the gear pair page. What a train adds is here:
///   the idler's profile shift, which both meshes share;
///   the resonance of three masses instead of two, ISO 6336-1 6.4.7.5;
///   the root of the idler, bent to both sides in every turn: ISO 6336-5 5.3.3 and ISO 6336-3 Annex B;
///   the forces on the three shafts, which depend on the angle between the centre lines;
///   the room between gears 1 and 3.
/// </summary>
public class GearTrainEngine
{
    // ============ INPUT PARAMETERS ============

    public TrainGear[] Gears { get; } = { new(), new(), new() };

    public double NormalModule { get; set; }                 // mm
    public double PressureAngle { get; set; } = 20;          // degrees
    public double HelixAngle { get; set; }                   // degrees
    public HelixHand HelixHand1 { get; set; } = HelixHand.Right;
    public double ProfileShift1 { get; set; }                // x1; x2 and x3 follow from the centre distances
    public double CentreDistance12 { get; set; }             // mm
    public double CentreDistance23 { get; set; }             // mm
    /// <summary>How far the line from gear 2 to gear 3 turns away from the line 1 to 2, degrees, upwards positive.</summary>
    public double Bend { get; set; }
    public double DedendumCoeff { get; set; } = 1.25;        // h*_fP
    public double RootRadiusCoeff { get; set; } = 0.38;      // rho*_fP

    public double Power { get; set; }                        // kW
    public double Speed1 { get; set; }                       // rpm
    public bool Clockwise { get; set; } = true;              // gear 1, seen from the front
    public double ApplicationFactor { get; set; } = 1;       // K_A
    public double ServiceLife { get; set; }                  // hours

    public int QualityGrade { get; set; } = 7;               // ISO 1328-1:2013
    public double FlankRoughness { get; set; } = 3;          // Rz, µm
    public double Viscosity { get; set; } = 220;             // mm²/s at 40 °C
    public double OwnFaceLoadFactor { get; set; }            // K_Hβ of both meshes; 0 = calculate
    public double OwnReversalFactor { get; set; }            // Y_M of the idler; 0 = calculate

    // ============ CALCULATED VALUES ============

    /// <summary>The meshes 1-2 and 2-3.</summary>
    public GearPairEngine[] Meshes { get; private set; } = Array.Empty<GearPairEngine>();

    public double TotalRatio => (double)Gears[2].Teeth / Gears[0].Teeth;
    /// <summary>Between the centres of gears 1 and 3.</summary>
    public double OuterCentreDistance => Math.Sqrt(Math.Max(0, CentreDistance12 * CentreDistance12 + CentreDistance23 * CentreDistance23
        + 2 * CentreDistance12 * CentreDistance23 * Math.Cos(Rad(Bend))));
    /// <summary>Between the tips of gears 1 and 3.</summary>
    public double Gap { get; private set; }

    public double ReversalFactor { get; private set; }       // Y_M
    /// <summary>The two resonance speeds of the train as speeds of gear 1, rpm.</summary>
    public double[] ResonanceSpeeds { get; private set; } = Array.Empty<double>();

    /// <summary>Safety of the root, by mesh and by side (0 the driving gear, 1 the driven one). The idler's is reduced.</summary>
    public double[,] RootSafety { get; } = new double[2, 2];
    public double[,] FlankSafety { get; } = new double[2, 2];

    public List<GearTrainCheck> Checks { get; } = new();
    public IEnumerable<GearTrainCheck> Findings => Checks.Where(c => c.Level != GearTrainLevel.Ok && (MeshWorks || !c.NeedsMesh));
    /// <summary>Whatever makes the arrangement impossible, in sentences.</summary>
    public List<string> Failures { get; } = new();
    /// <summary>False when the teeth of a mesh foul each other: then its forces and stresses mean nothing.</summary>
    public bool MeshWorks { get; private set; } = true;
    public List<string> Remarks { get; } = new();
    /// <summary>Largest power with every safety as needed, kW.</summary>
    public double LargestPower { get; private set; }

    public const double NeededRoot = GearPairEngine.MinSafetyFactorRoot;
    public const double NeededFlank = GearPairEngine.MinSafetyFactorFlank;

    // ============ THE MESHES ============

    private static double Rad(double degrees) => degrees * Math.PI / 180;
    private double CentreDistance(int mesh) => mesh == 0 ? CentreDistance12 : CentreDistance23;
    /// <summary>In a mesh the smaller gear is the engine's gear 1. True when that is the driven one.</summary>
    private bool Turned(int mesh) => Gears[mesh + 1].Teeth < Gears[mesh].Teeth;

    /// <summary>Centre distance without profile shift, mm.</summary>
    public double ReferenceCentreDistance(int mesh)
        => NormalModule / Math.Cos(Rad(HelixAngle)) * (Gears[mesh].Teeth + Gears[mesh + 1].Teeth) / 2;

    /// <summary>
    /// x1 + x2 or x2 + x3 that the centre distance asks for: x1 + x2 = (z1 + z2)(inv a_wt - inv a_t) / (2 tan a_n).
    /// Null when the gears cannot stand that close.
    /// </summary>
    public double? ShiftSum(int mesh)
    {
        double a = CentreDistance(mesh), at = Math.Atan(Math.Tan(Rad(PressureAngle)) / Math.Cos(Rad(HelixAngle)));
        var cos = ReferenceCentreDistance(mesh) * Math.Cos(at) / a;
        if (!(a > 0) || !(cos > 0) || cos >= 1) return null;
        var aw = Math.Acos(cos);
        return (Gears[mesh].Teeth + Gears[mesh + 1].Teeth) * (Math.Tan(aw) - aw - Math.Tan(at) + at) / (2 * Math.Tan(Rad(PressureAngle)));
    }

    /// <summary>The profile shift of all three gears, or null while the inputs do not give it.</summary>
    public (double X1, double X2, double X3)? ProfileShifts
        => NormalModule > 0 && Gears.All(g => g.Teeth > 0) && ShiftSum(0) is { } a && ShiftSum(1) is { } b
            ? (ProfileShift1, a - ProfileShift1, b - a + ProfileShift1) : null;

    private GearPairEngine Mesh(int mesh, double power)
    {
        var turned = Turned(mesh);
        TrainGear small = Gears[turned ? mesh + 1 : mesh], large = Gears[turned ? mesh : mesh + 1];
        return new GearPairEngine
        {
            Power = power,
            Speed1 = Speed1 * Gears[0].Teeth / small.Teeth,
            ApplicationFactor = ApplicationFactor,
            RequiredServiceLife = ServiceLife,
            NormalModule = NormalModule,
            PressureAngle = PressureAngle,
            HelixAngle = HelixAngle,
            // The hand changes at every mesh, so gears 1 and 3 have the same one.
            HelixHand1 = small == Gears[1] ? Other(HelixHand1) : HelixHand1,
            CenterDistance = CentreDistance(mesh),
            NumberOfTeeth1 = small.Teeth,
            NumberOfTeeth2 = large.Teeth,
            FaceWidth1 = small.FaceWidth,
            FaceWidth2 = large.FaceWidth,
            ProfileShiftCoeff1 = small.ProfileShift,
            DedendumCoeff = DedendumCoeff,
            RootRadiusCoeff = RootRadiusCoeff,
            QualityGrade1 = QualityGrade,
            QualityGrade2 = QualityGrade,
            // A tooth is thinned by its own diameter here. The other way takes the thinning from the backlash
            // of the pair, and the idler would then have two different teeth.
            AllowanceMode = ToothThicknessAllowanceMode.Din3967,
            FlankRoughnessRz1 = FlankRoughness,
            FlankRoughnessRz2 = FlankRoughness,
            LubricantViscosity40 = Viscosity,
            UseDirectFaceLoadFactor = OwnFaceLoadFactor > 0,
            DirectKHbeta = OwnFaceLoadFactor > 0 ? OwnFaceLoadFactor : 1.15,
            PinionDrives = !turned,
            Material1 = small.Material,
            Material2 = large.Material
        };
    }

    private static HelixHand Other(HelixHand hand) => hand == HelixHand.Right ? HelixHand.Left : HelixHand.Right;

    // ============ VALIDATION ============

    public List<string> Validate()
    {
        var m = new List<string>();
        for (var i = 0; i < 3; i++)
            if (Gears[i].Teeth is < 5 or > 1000) m.Add($"Number of teeth of gear {i + 1} must be from 5 to 1000.");
        Positive(NormalModule, "Module", "mm", 100);
        if (!(PressureAngle is >= 10 and <= 30)) m.Add("Pressure angle must be from 10° to 30°.");
        if (!(HelixAngle is >= 0 and <= 45)) m.Add("Helix angle must be from 0° to 45°. The hand is chosen beside it.");
        if (!(Math.Abs(ProfileShift1) <= 2)) m.Add("Profile shift of gear 1 must be from −2 to 2.");
        Positive(CentreDistance12, "Centre distance of gears 1 and 2", "mm", 20000);
        Positive(CentreDistance23, "Centre distance of gears 2 and 3", "mm", 20000);
        if (!(Math.Abs(Bend) <= 180)) m.Add("The angle of gear 3 must be from −180° to 180°.");
        for (var i = 0; i < 3; i++) Positive(Gears[i].FaceWidth, $"Face width of gear {i + 1}", "mm", 2000);
        Positive(Power, "Power", "kW", 1e6);
        Positive(Speed1, "Speed of gear 1", "rpm", 1e6);
        if (!(ApplicationFactor is >= 1 and <= 10)) m.Add("Application factor must be from 1 to 10.");
        Positive(ServiceLife, "Service life", "hours", 1e7);
        Positive(FlankRoughness, "Roughness of the flanks", "µm", 100);
        Positive(Viscosity, "Viscosity of the oil", "mm²/s", 1e5);
        if (OwnFaceLoadFactor != 0 && !(OwnFaceLoadFactor is >= 1 and <= 10)) m.Add("Face load factor must be from 1 to 10, or 0 to have it calculated.");
        if (OwnReversalFactor != 0 && !(OwnReversalFactor is > 0 and <= 1)) m.Add("The factor for the idler's root must be above 0 and at most 1, or 0 to have it calculated.");
        if (m.Count > 0) return m;

        for (var k = 0; k < 2; k++)
        {
            var at = Math.Atan(Math.Tan(Rad(PressureAngle)) / Math.Cos(Rad(HelixAngle)));
            if (ShiftSum(k) is not { } sum)
                m.Add($"Gears {k + 1} and {k + 2} cannot mesh at {CentreDistance(k):0.###} mm. Without profile shift it takes {ReferenceCentreDistance(k):0.###} mm, and at least {ReferenceCentreDistance(k) * Math.Cos(at):0.###} mm is needed.");
            else if (Math.Abs(sum) > 4)
                m.Add($"The centre distance of gears {k + 1} and {k + 2} does not suit their teeth: without profile shift it is {ReferenceCentreDistance(k):0.###} mm.");
        }
        return m;

        void Positive(double v, string name, string unit, double max)
        {
            if (!(v > 0) || v > max) m.Add($"{name} must be above 0 and at most {max:0} {unit}.");
        }
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        Run(Power);
        CalculateGears();
        CalculateShaftForces();
        CheckArrangement();
        BuildChecks();
        FindRemarks();
        FindLargestPower();
    }

    private void Run(double power)
    {
        var (x1, x2, x3) = ProfileShifts ?? default;
        (Gears[0].ProfileShift, Gears[1].ProfileShift, Gears[2].ProfileShift) = (x1, x2, x3);
        Meshes = new[] { Mesh(0, power), Mesh(1, power) };
        foreach (var mesh in Meshes) mesh.Calculate();

        // The stiffness of the teeth comes out of the first run, the resonance of the train from both of them.
        CalculateResonance();
        for (var k = 0; k < 2 && ResonanceSpeeds.Length > 0; k++)
        {
            var z = Meshes[k].NumberOfTeeth1;
            Meshes[k].TrainResonanceSpeeds = ResonanceSpeeds.Select(n => n * Gears[0].Teeth / z).ToList();
            Meshes[k].Calculate();
        }
        CalculateSafety();
    }

    /// <summary>
    /// ISO 6336-1 6.4.7.5, Eq. (27) to (29): three masses, held together by the teeth of two meshes, have two
    /// resonance speeds.
    /// </summary>
    private void CalculateResonance()
    {
        ResonanceSpeeds = Array.Empty<double>();
        if (Meshes.Any(m => m.DynamicResult is not { cGammaAlpha: > 0 })) return;
        double c1 = Meshes[0].DynamicResult!.cGammaAlpha, c2 = Meshes[1].DynamicResult!.cGammaAlpha;
        double m1 = EquivalentMass(0, 0), m2 = EquivalentMass(0, 1), m3 = EquivalentMass(1, 1);
        ResonanceSpeeds = Resonance(Gears[0].Teeth, c1, c2, m1, m2, m3);
    }

    public static double[] Resonance(int z1, double c12, double c23, double m1, double m2, double m3)
    {
        double b = c12 * (1 / m1 + 1 / m2) + c23 * (1 / m2 + 1 / m3);
        double c = c12 * c23 * (m1 + m2 + m3) / (m1 * m2 * m3);
        var root = Math.Sqrt(Math.Max(0, b * b - 4 * c));
        return new[] { b - root, b + root }.Select(v => 30000 / (Math.PI * z1) * Math.Sqrt(v / 2)).ToArray();
    }

    /// <summary>
    /// Moment of inertia of a solid gear per width, taken to its base circle, kg/mm: (π/32) ρ d_m⁴ / (d_b/2)².
    /// It is the m* of 6.4.8 for each gear on its own.
    /// </summary>
    private double EquivalentMass(int mesh, int side)
    {
        var g = Side(mesh, side);
        var dm = (g.Tip + g.Root) / 2;
        return Math.PI / 8 * 7.85e-6 * Math.Pow(dm, 4) / (g.Base * g.Base);
    }

    /// <summary>What a mesh says about its driving (0) or driven (1) gear.</summary>
    private (double Tip, double Root, double Base, double Reference, double Working, double RootStress, double RootLimit, double Flank, double FlankSafety,
        double Stress, double Cycles, double MinShift, double TipThickness, double Speed, double Torque, bool FormValid, double YS, double Notch, string? Warning) Side(int mesh, int side)
    {
        var e = Meshes[mesh];
        return (side == 0) != Turned(mesh)
            ? (e.TipDiameter1, e.RootDiameter1, e.BaseDiameter1, e.ReferenceDiameter1, e.WorkingPitchDiameter1, e.RootStress1, e.PermissibleRootStress1, e.PermissibleContactStress1, e.FlankSafetyFactor1,
               e.ContactStress1, e.LoadCycles1, e.MinProfileShift1, e.Measurement1?.san ?? 0, e.Speed1, e.Torque1, e.ToothFormValid1, e.StressCorrectionFactor1, e.NotchParameter1, e.ToothFormWarning1)
            : (e.TipDiameter2, e.RootDiameter2, e.BaseDiameter2, e.ReferenceDiameter2, e.WorkingPitchDiameter2, e.RootStress2, e.PermissibleRootStress2, e.PermissibleContactStress2, e.FlankSafetyFactor2,
               e.ContactStress2, e.LoadCycles2, e.MinProfileShift2, e.Measurement2?.san ?? 0, e.Speed2, e.Torque2, e.ToothFormValid2, e.StressCorrectionFactor2, e.NotchParameter2, e.ToothFormWarning2);
    }

    public double RootStress(int mesh, int side) => Side(mesh, side).RootStress;
    /// <summary>With the reversal factor on the idler.</summary>
    public double RootLimit(int mesh, int side) => Side(mesh, side).RootLimit * (IsIdler(mesh, side) ? ReversalFactor : 1);
    public double FlankStress(int mesh, int side) => Side(mesh, side).Stress;
    public double FlankLimit(int mesh, int side) => Side(mesh, side).Flank;
    private static bool IsIdler(int mesh, int side) => mesh != side;

    /// <summary>
    /// The root of the idler is pulled by one mesh and pressed by the other in every turn. ISO 6336-5 5.3.3 takes 0,7
    /// of the strength. ISO 6336-3 Annex B calculates a factor from the stress ratio R and the mean stress ratio M
    /// of the material, endurance limit. The lower of the two counts.
    /// </summary>
    private void CalculateSafety()
    {
        double Load(int k) => Meshes[k].TangentialForce / Math.Min(Meshes[k].FaceWidth1, Meshes[k].FaceWidth2);
        var ratio = -1.2 * Math.Min(Load(0), Load(1)) / Math.Max(Load(0), Load(1));
        ReversalFactor = OwnReversalFactor > 0 ? OwnReversalFactor
            : Math.Min(0.7, MeanStressFactor(MeanStressRatio(Gears[1].Material.Iso6336Type, Side(0, 1).YS), ratio));

        for (var k = 0; k < 2; k++)
            for (var s = 0; s < 2; s++)
            {
                var g = Side(k, s);
                RootSafety[k, s] = g.FormValid && g.RootStress > 0 ? RootLimit(k, s) / g.RootStress : 0;
                FlankSafety[k, s] = g.FlankSafety;
            }
    }

    /// <summary>ISO 6336-3 Eq. (B.1).</summary>
    public static double MeanStressFactor(double m, double r) => 1 / (1 - r * (1 - m) / (1 + m));

    /// <summary>ISO 6336-3 Table B.1, endurance limit. Cast iron is not in it and gets the lowest value.</summary>
    public static double MeanStressRatio(GearMaterialType type, double ys) => type switch
    {
        GearMaterialType.CaseHardened => 0.8 - 0.15 * ys,
        GearMaterialType.NitridedNitridingSteel or GearMaterialType.NitridedThroughHardeningSteel => 0.3,
        GearMaterialType.FlameOrInductionHardened => 0.4,
        GearMaterialType.NormalizedCastSteel or GearMaterialType.ThroughHardenedCastCarbonSteel or GearMaterialType.ThroughHardenedCastAlloySteel => 0.4,
        _ => 0.3
    };

    private void CalculateGears()
    {
        for (var i = 0; i < 3; i++)
        {
            var g = Gears[i];
            var s = i < 2 ? Side(i, 0) : Side(1, 1);
            (g.ReferenceDiameter, g.TipDiameter, g.RootDiameter) = (s.Reference, s.Tip, s.Root);
            (g.Speed, g.Torque, g.LoadCycles, g.MinProfileShift, g.TipThickness) = (s.Speed, s.Torque, s.Cycles, s.MinShift, s.TipThickness);
        }
        Gap = OuterCentreDistance - (Gears[0].TipDiameter + Gears[2].TipDiameter) / 2;
    }

    /// <summary>
    /// Seen from the front, x to the right and y up. At each pitch point the driving gear pushes the driven one along
    /// with its own motion and away from itself. A right-hand gear that drives and turns anticlockwise is pushed
    /// towards the viewer. On the idler the two axial forces cancel, but not their moment.
    /// </summary>
    private void CalculateShaftForces()
    {
        foreach (var g in Gears) (g.ForceX, g.ForceY, g.AxialForce, g.TiltingMoment) = (0, 0, 0, 0);
        var arms = new (double X, double Y)[3];
        var axial = Meshes[0].AxialForce * (Clockwise ? -1 : 1) * (HelixHand1 == HelixHand.Right ? 1 : -1);
        for (var k = 0; k < 2; k++)
        {
            var e = Meshes[k];
            var turn = (Clockwise ? -1 : 1) * (k == 0 ? 1 : -1);
            double ex = k == 0 ? 1 : Math.Cos(Rad(Bend)), ey = k == 0 ? 0 : Math.Sin(Rad(Bend));
            double fx = -turn * ey * e.WorkingTangentialForce + ex * e.WorkingRadialForce;
            double fy = turn * ex * e.WorkingTangentialForce + ey * e.WorkingRadialForce;
            TrainGear driver = Gears[k], driven = Gears[k + 1];
            driver.ForceX -= fx; driver.ForceY -= fy;
            driven.ForceX += fx; driven.ForceY += fy;

            // Gear 1 gets +axial, the idler -axial and +axial, gear 3 -axial.
            driver.AxialForce += axial; driven.AxialForce -= axial;
            double r1 = Side(k, 0).Working / 2, r2 = Side(k, 1).Working / 2;
            arms[k].X += ex * r1 * axial; arms[k].Y += ey * r1 * axial;
            arms[k + 1].X += ex * r2 * axial; arms[k + 1].Y += ey * r2 * axial;
        }
        for (var i = 0; i < 3; i++)
            Gears[i].TiltingMoment = Math.Sqrt(arms[i].X * arms[i].X + arms[i].Y * arms[i].Y) / 1000;
    }

    // ============ VERDICT ============

    private void CheckArrangement()
    {
        Failures.Clear();
        MeshWorks = true;
        for (var k = 0; k < 2; k++)
        {
            var e = Meshes[k];
            // The pair speaks of a pinion and a wheel; here every gear has a number.
            int small = Turned(k) ? k + 2 : k + 1, large = Turned(k) ? k + 1 : k + 2;
            string which = $"Gears {k + 1} and {k + 2}: ";
            if (e.PinionRootContactRadius <= 0 || e.PinionActiveRootDiameter < e.PinionFormDiameter - 1e-6)
                Fail(which + $"the tips of gear {large} run into the root of gear {small}, below the diameter {e.PinionFormDiameter:0.###} mm where its flank ends. More teeth or more profile shift on gear {small} helps.");
            if (e.InternalGearWarnings.Any(w => w.Contains("at the wheel")))
                Fail(which + $"the tips of gear {small} run into the root of gear {large}. More profile shift on gear {large} helps.");
            if (e.TipClearance <= 0)
                Fail(which + "the tips of one gear touch the root of the other. The centre distance is too small for these teeth.");
            if (e.TransverseContactRatio < 1)
                Fail(which + $"the contact ratio is only {e.TransverseContactRatio:0.00}. Below 1 a tooth lets go before the next one takes over.");
        }
        for (var i = 0; i < 3; i++)
            if (Gears[i].TipThickness <= 0) Fail($"The teeth of gear {i + 1} come to a point below the tip diameter. Its profile shift is too large.");
        if (Gap <= 0)
            Failures.Add($"Gears 1 and 3 run into each other: their centres are {OuterCentreDistance:0.0} mm apart, and their tips need {(Gears[0].TipDiameter + Gears[2].TipDiameter) / 2:0.0} mm. A smaller angle or a larger idler helps.");

        void Fail(string text) { Failures.Add(text); MeshWorks = false; }
    }

    private void BuildChecks()
    {
        Checks.Clear();
        for (var i = 0; i < 3; i++)
        {
            var sides = i switch { 0 => new[] { (0, 0) }, 1 => new[] { (0, 1), (1, 0) }, _ => new[] { (1, 1) } };
            var gear = i switch { 0 => "Gear 1", 1 => "Idler", _ => "Gear 3" };
            var (k, s) = sides.MinBy(p => RootSafety[p.Item1, p.Item2]);
            if (Side(k, s).FormValid)
                Add($"{gear}, tooth root", $"S_F{i + 1}", RootSafety[k, s], NeededRoot, RootText(i), BendLimit(i));
            else
                Checks.Add(new($"{gear}, tooth root", $"S_F{i + 1}", 0, NeededRoot, GearTrainLevel.Fail,
                    $"The root of gear {i + 1} could not be calculated: {Side(k, s).Warning}"));
            (k, s) = sides.MinBy(p => FlankSafety[p.Item1, p.Item2]);
            Add($"{gear}, flank", $"S_H{i + 1}", FlankSafety[k, s], NeededFlank, $"The flanks of {Name(i)}", "A harder material, a larger face width or larger gears help against pitting.");
        }

        void Add(string name, string symbol, double value, double needed, string subject, string remedy)
        {
            var level = value < 1 ? GearTrainLevel.Fail : value < needed ? GearTrainLevel.Warn : GearTrainLevel.Ok;
            var text = level == GearTrainLevel.Fail
                ? $"{subject} fail before the end of the service life: the safety is {value:0.00}. {remedy}"
                : $"{subject} have a safety of {value:0.00} instead of {needed:0.0#}. {remedy}";
            Checks.Add(new(name, symbol, value, needed, level, text));
        }
        string RootText(int i) => $"The roots of the teeth of {Name(i)}";
        string BendLimit(int i) => i == 1 ? "The idler's teeth bend to both sides in every turn. A larger module or face width helps." : "A larger module or face width helps.";
        static string Name(int i) => i == 1 ? "the idler" : $"gear {i + 1}";
    }

    private void FindRemarks()
    {
        Remarks.Clear();
        for (var i = 0; i < 3; i++)
        {
            var g = Gears[i];
            if (g.ProfileShift < g.MinProfileShift - 1e-9)
                Remarks.Add($"Gear {i + 1} is undercut: its profile shift {Signed(g.ProfileShift)} is below {Signed(g.MinProfileShift)}. The calculation of its root does not cover that.");
            var least = (Iso6336LifeFactors.IsSurfaceHardened(g.Material.Iso6336Type) ? 0.4 : 0.2) * NormalModule;
            if (g.TipThickness > 0 && g.TipThickness < least)
                Remarks.Add($"The teeth of gear {i + 1} are only {g.TipThickness:0.00} mm thick at the tip. At least {least:0.00} mm is usual for this material.");
        }
        for (var k = 0; k < 2; k++)
        {
            var e = Meshes[k];
            if (MeshWorks && e.TipClearance > 0 && e.TipClearance < 0.1 * NormalModule)
                Remarks.Add($"Gears {k + 1} and {k + 2} have only {e.TipClearance:0.00} mm between tip and root. At least 0.1 of the module is usual.");
            if (MeshWorks && e.OutsideValidatedRange.Count > 0)
                Remarks.Add($"Gears {k + 1} and {k + 2} run outside the range that ISO 6336 is validated for: {string.Join("; ", e.OutsideValidatedRange.Select(Neutral))}.");

            string Neutral(string text)
            {
                int small = Turned(k) ? k + 2 : k + 1, large = Turned(k) ? k + 1 : k + 2;
                return text.Replace("on the pinion", $"on gear {small}").Replace("on the wheel", $"on gear {large}");
            }
        }
        if (Gap > 0 && Gap < 2 * NormalModule)
            Remarks.Add($"Only {Gap:0.0} mm are left between the tips of gears 1 and 3.");
    }

    private static string Signed(double v) => v.ToString("0.000").Replace('-', '−');

    /// <summary>The safety factors do not fall in a straight line with the power, so it is found by halving.</summary>
    private void FindLargestPower()
    {
        LargestPower = 0;
        if (!MeshWorks || Checks.Any(c => c.Value <= 0)) return;
        double low = Power / 100, high = Power * 100;
        if (Holds(low))
            for (var i = 0; i < 16; i++)
            {
                var middle = Math.Sqrt(low * high);
                if (Holds(middle)) low = middle; else high = middle;
            }
        else low = 0;
        LargestPower = low;
        Run(Power);

        bool Holds(double power)
        {
            Run(power);
            for (var k = 0; k < 2; k++)
                for (var s = 0; s < 2; s++)
                    if (RootSafety[k, s] < NeededRoot || FlankSafety[k, s] < NeededFlank) return false;
            return true;
        }
    }

    /// <summary>The example on the page and in the reference section.</summary>
    public static GearTrainEngine Example()
    {
        var e = new GearTrainEngine
        {
            NormalModule = 3, CentreDistance12 = 90, CentreDistance23 = 120, ProfileShift1 = 0.2, Bend = 30,
            Power = 15, Speed1 = 1450, ApplicationFactor = 1.25, ServiceLife = 20000
        };
        (e.Gears[0].Teeth, e.Gears[1].Teeth, e.Gears[2].Teeth) = (23, 37, 43);
        (e.Gears[0].FaceWidth, e.Gears[1].FaceWidth, e.Gears[2].FaceWidth) = (32, 30, 32);
        return e;
    }
}
