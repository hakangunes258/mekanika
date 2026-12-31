namespace MechanicalCalculatorWeb.Services;

public enum GearTrainLevel { Ok, Warn, Fail }

/// <summary>One gear of a train or of a planetary gear.</summary>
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
    public double Torque { get; set; }                       // Nm; for an idler or a planet what goes through it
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

/// <summary>What a mesh says about one of its two gears, the first or the second of the <see cref="GearPairEngine"/>.</summary>
public sealed record MeshSide(double Tip, double Root, double Base, double Reference, double Working, double RootStress, double RootLimit,
    double Flank, double FlankLimit, double FlankSafety, double Cycles, double MinShift, double TipThickness, double Speed, double Torque,
    bool FormValid, double YS, string? Warning)
{
    public static MeshSide Of(GearPairEngine e, bool first) => first
        ? new(e.TipDiameter1, e.RootDiameter1, e.BaseDiameter1, e.ReferenceDiameter1, e.WorkingPitchDiameter1, e.RootStress1, e.PermissibleRootStress1,
              e.ContactStress1, e.PermissibleContactStress1, e.FlankSafetyFactor1, e.LoadCycles1, e.MinProfileShift1, e.Measurement1?.san ?? 0, e.Speed1, e.Torque1,
              e.ToothFormValid1, e.StressCorrectionFactor1, e.ToothFormWarning1)
        : new(e.TipDiameter2, e.RootDiameter2, e.BaseDiameter2, e.ReferenceDiameter2, e.WorkingPitchDiameter2, e.RootStress2, e.PermissibleRootStress2,
              e.ContactStress2, e.PermissibleContactStress2, e.FlankSafetyFactor2, e.LoadCycles2, e.MinProfileShift2, e.Measurement2?.san ?? 0, e.Speed2, e.Torque2,
              e.ToothFormValid2, e.StressCorrectionFactor2, e.ToothFormWarning2);
}

/// <summary>
/// What a train of three gears and a planetary gear have in common: three gears in two meshes, of which the middle one
/// takes part in both and is bent to both sides. Each mesh is a <see cref="GearPairEngine"/>.
/// </summary>
public abstract class GearStageEngine
{
    // ============ INPUT PARAMETERS ============

    public TrainGear[] Gears { get; } = { new(), new(), new() };

    public double NormalModule { get; set; }                 // mm
    public double PressureAngle { get; set; } = 20;          // degrees
    public double HelixAngle { get; set; }                   // degrees
    public HelixHand HelixHand1 { get; set; } = HelixHand.Right;
    public double DedendumCoeff { get; set; } = 1.25;        // h*_fP
    public double RootRadiusCoeff { get; set; } = 0.38;      // rho*_fP

    public double Power { get; set; }                        // kW
    public double ApplicationFactor { get; set; } = 1;       // K_A
    public double ServiceLife { get; set; }                  // hours

    public int QualityGrade { get; set; } = 7;               // ISO 1328-1:2013
    public double FlankRoughness { get; set; } = 3;          // Rz, µm
    public double Viscosity { get; set; } = 220;             // mm²/s at 40 °C
    public double OwnFaceLoadFactor { get; set; }            // K_Hβ of both meshes; 0 = calculate
    public double OwnReversalFactor { get; set; }            // Y_M of the middle gear; 0 = calculate

    // ============ CALCULATED VALUES ============

    /// <summary>The meshes of gears 1-2 and 2-3.</summary>
    public GearPairEngine[] Meshes { get; private set; } = Array.Empty<GearPairEngine>();

    public double ReversalFactor { get; private set; }       // Y_M
    /// <summary>The two resonance speeds as speeds of gear 1, rpm.</summary>
    public double[] ResonanceSpeeds { get; private set; } = Array.Empty<double>();

    /// <summary>Safety of the root, by mesh and by side (0 the gear with the lower number). The middle gear's is reduced.</summary>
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

    protected static double Rad(double degrees) => degrees * Math.PI / 180;
    protected static HelixHand Other(HelixHand hand) => hand == HelixHand.Right ? HelixHand.Left : HelixHand.Right;
    protected double TransversePressureAngle => Math.Atan(Math.Tan(Rad(PressureAngle)) / Math.Cos(Rad(HelixAngle)));

    /// <summary>In a mesh the smaller gear is the engine's gear 1. True when that is the one with the higher number.</summary>
    protected abstract bool Turned(int mesh);
    protected abstract void SetProfileShifts();
    protected abstract GearPairEngine Mesh(int mesh, double power);
    /// <summary>As speeds of gear 1. The meshes have been calculated once by then, which gives the stiffness of the teeth.</summary>
    protected abstract double[] FindResonanceSpeeds();

    /// <summary>A mesh with the inputs that both have in common.</summary>
    protected GearPairEngine Pair(TrainGear small, TrainGear large, double centreDistance, double power, double speed) => new()
    {
        Power = power,
        Speed1 = speed,
        ApplicationFactor = ApplicationFactor,
        RequiredServiceLife = ServiceLife,
        NormalModule = NormalModule,
        PressureAngle = PressureAngle,
        HelixAngle = HelixAngle,
        CenterDistance = centreDistance,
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
        // of the pair, and the middle gear would then have two different teeth.
        AllowanceMode = ToothThicknessAllowanceMode.Din3967,
        FlankRoughnessRz1 = FlankRoughness,
        FlankRoughnessRz2 = FlankRoughness,
        LubricantViscosity40 = Viscosity,
        UseDirectFaceLoadFactor = OwnFaceLoadFactor > 0,
        DirectKHbeta = OwnFaceLoadFactor > 0 ? OwnFaceLoadFactor : 1.15,
        Material1 = small.Material,
        Material2 = large.Material
    };

    /// <summary>What a mesh says about its gear with the lower (0) or the higher (1) number.</summary>
    protected MeshSide Side(int mesh, int side) => MeshSide.Of(Meshes[mesh], (side == 0) != Turned(mesh));

    public double RootStress(int mesh, int side) => Side(mesh, side).RootStress;
    /// <summary>With the reversal factor on the middle gear.</summary>
    public double RootLimit(int mesh, int side) => Side(mesh, side).RootLimit * (IsMiddle(mesh, side) ? ReversalFactor : 1);
    public double FlankStress(int mesh, int side) => Side(mesh, side).Flank;
    public double FlankLimit(int mesh, int side) => Side(mesh, side).FlankLimit;
    private static bool IsMiddle(int mesh, int side) => mesh != side;

    // ============ VALIDATION ============

    protected static void Positive(List<string> m, double v, string name, string unit, double max)
    {
        if (!(v > 0) || v > max) m.Add($"{name} must be above 0 and at most {max:0} {unit}.");
    }

    protected void ValidateTeeth(List<string> m)
    {
        Positive(m, NormalModule, "Module", "mm", 100);
        if (!(PressureAngle is >= 10 and <= 30)) m.Add("Pressure angle must be from 10° to 30°.");
        if (!(HelixAngle is >= 0 and <= 45)) m.Add("Helix angle must be from 0° to 45°. The hand is chosen beside it.");
    }

    protected void ValidateLoad(List<string> m, string middle)
    {
        if (!(ApplicationFactor is >= 1 and <= 10)) m.Add("Application factor must be from 1 to 10.");
        Positive(m, ServiceLife, "Service life", "hours", 1e7);
        Positive(m, FlankRoughness, "Roughness of the flanks", "µm", 100);
        Positive(m, Viscosity, "Viscosity of the oil", "mm²/s", 1e5);
        if (OwnFaceLoadFactor != 0 && !(OwnFaceLoadFactor is >= 1 and <= 10)) m.Add("Face load factor must be from 1 to 10, or 0 to have it calculated.");
        if (OwnReversalFactor != 0 && !(OwnReversalFactor is > 0 and <= 1)) m.Add($"The factor for the {middle}'s root must be above 0 and at most 1, or 0 to have it calculated.");
    }

    // ============ CALCULATION ============

    /// <summary>The first step of Calculate: both meshes at the power entered, and nothing left of an earlier run.</summary>
    protected void Begin()
    {
        Checks.Clear();
        Failures.Clear();
        Remarks.Clear();
        MeshWorks = true;
        Run(Power);
    }

    private void Run(double power)
    {
        SetProfileShifts();
        Meshes = new[] { Mesh(0, power), Mesh(1, power) };
        foreach (var mesh in Meshes) mesh.Calculate();

        // The stiffness of the teeth comes out of the first run, the resonance of the whole from both of them.
        ResonanceSpeeds = FindResonanceSpeeds();
        for (var k = 0; k < 2 && ResonanceSpeeds.Length > 0; k++)
        {
            var z = Meshes[k].NumberOfTeeth1;
            Meshes[k].TrainResonanceSpeeds = ResonanceSpeeds.Select(n => n * Gears[0].Teeth / z).ToList();
            Meshes[k].Calculate();
        }
        CalculateSafety();
    }

    /// <summary>
    /// Moment of inertia of a solid gear per width, taken to its base circle, kg/mm: (π/32) ρ d_m⁴ / (d_b/2)².
    /// It is the m* of 6.4.8 for each gear on its own.
    /// </summary>
    protected double EquivalentMass(int mesh, int side)
    {
        var g = Side(mesh, side);
        var dm = (g.Tip + g.Root) / 2;
        return Math.PI / 8 * 7.85e-6 * Math.Pow(dm, 4) / (g.Base * g.Base);
    }

    /// <summary>
    /// The root of the middle gear is pulled by one mesh and pressed by the other in every turn. ISO 6336-5 5.3.3 takes
    /// 0,7 of the strength. ISO 6336-3 Annex B calculates a factor from the stress ratio R and the mean stress ratio M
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

    // ============ VERDICT ============

    /// <summary>The teeth foul each other.</summary>
    protected void Fail(string text)
    {
        Failures.Add(text);
        MeshWorks = false;
    }

    protected void AddCheck(string name, string symbol, double value, double needed, string subject, string remedy)
    {
        var level = value < 1 ? GearTrainLevel.Fail : value < needed ? GearTrainLevel.Warn : GearTrainLevel.Ok;
        var text = level == GearTrainLevel.Fail
            ? $"{subject} fail before the end of the service life: the safety is {value:0.00}. {remedy}"
            : $"{subject} have a safety of {value:0.00} instead of {needed:0.0#}. {remedy}";
        Checks.Add(new(name, symbol, value, needed, level, text));
    }

    protected void RemarkOnTip(TrainGear g, string name)
    {
        var least = (Iso6336LifeFactors.IsSurfaceHardened(g.Material.Iso6336Type) ? 0.4 : 0.2) * NormalModule;
        if (g.TipThickness > 0 && g.TipThickness < least)
            Remarks.Add($"The teeth of {name} are only {g.TipThickness:0.00} mm thick at the tip. At least {least:0.00} mm is usual for this material.");
    }

    protected static string Signed(double v) => v.ToString("0.000").Replace('-', '−');

    /// <summary>The safety factors do not fall in a straight line with the power, so it is found by halving.</summary>
    protected void FindLargestPower()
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
}
