namespace MechanicalCalculatorWeb.Services;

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
public class GearTrainEngine : GearStageEngine
{
    // ============ INPUT PARAMETERS ============

    // Gear 1 drives, 2 is the idler, 3 is driven. The rest of the inputs is in GearStageEngine.
    public double ProfileShift1 { get; set; }                // x1; x2 and x3 follow from the centre distances
    public double CentreDistance12 { get; set; }             // mm
    public double CentreDistance23 { get; set; }             // mm
    /// <summary>How far the line from gear 2 to gear 3 turns away from the line 1 to 2, degrees, upwards positive.</summary>
    public double Bend { get; set; }
    public double Speed1 { get; set; }                       // rpm
    public bool Clockwise { get; set; } = true;              // gear 1, seen from the front

    // ============ CALCULATED VALUES ============

    public double TotalRatio => (double)Gears[2].Teeth / Gears[0].Teeth;
    /// <summary>Between the centres of gears 1 and 3.</summary>
    public double OuterCentreDistance => Math.Sqrt(Math.Max(0, CentreDistance12 * CentreDistance12 + CentreDistance23 * CentreDistance23
        + 2 * CentreDistance12 * CentreDistance23 * Math.Cos(Rad(Bend))));
    /// <summary>Between the tips of gears 1 and 3.</summary>
    public double Gap { get; private set; }

    // ============ THE MESHES ============

    private double CentreDistance(int mesh) => mesh == 0 ? CentreDistance12 : CentreDistance23;
    protected override bool Turned(int mesh) => Gears[mesh + 1].Teeth < Gears[mesh].Teeth;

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

    protected override GearPairEngine Mesh(int mesh, double power)
    {
        var turned = Turned(mesh);
        TrainGear small = Gears[turned ? mesh + 1 : mesh], large = Gears[turned ? mesh : mesh + 1];
        var e = Pair(small, large, CentreDistance(mesh), power, Speed1 * Gears[0].Teeth / small.Teeth);
        // The hand changes at every mesh, so gears 1 and 3 have the same one.
        e.HelixHand1 = small == Gears[1] ? Other(HelixHand1) : HelixHand1;
        e.PinionDrives = !turned;
        return e;
    }

    // ============ VALIDATION ============

    public List<string> Validate()
    {
        var m = new List<string>();
        for (var i = 0; i < 3; i++)
            if (Gears[i].Teeth is < 5 or > 1000) m.Add($"Number of teeth of gear {i + 1} must be from 5 to 1000.");
        ValidateTeeth(m);
        if (!(Math.Abs(ProfileShift1) <= 2)) m.Add("Profile shift of gear 1 must be from −2 to 2.");
        Positive(m, CentreDistance12, "Centre distance of gears 1 and 2", "mm", 20000);
        Positive(m, CentreDistance23, "Centre distance of gears 2 and 3", "mm", 20000);
        if (!(Math.Abs(Bend) <= 180)) m.Add("The angle of gear 3 must be from −180° to 180°.");
        for (var i = 0; i < 3; i++) Positive(m, Gears[i].FaceWidth, $"Face width of gear {i + 1}", "mm", 2000);
        Positive(m, Power, "Power", "kW", 1e6);
        Positive(m, Speed1, "Speed of gear 1", "rpm", 1e6);
        ValidateLoad(m, "idler");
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
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        Begin();
        CalculateGears();
        CalculateShaftForces();
        CheckArrangement();
        BuildChecks();
        FindRemarks();
        FindLargestPower();
    }

    protected override void SetProfileShifts()
        => (Gears[0].ProfileShift, Gears[1].ProfileShift, Gears[2].ProfileShift) = ProfileShifts ?? default;

    /// <summary>
    /// ISO 6336-1 6.4.7.5, Eq. (27) to (29): three masses, held together by the teeth of two meshes, have two
    /// resonance speeds.
    /// </summary>
    protected override double[] FindResonanceSpeeds()
    {
        if (Meshes.Any(m => m.DynamicResult is not { cGammaAlpha: > 0 })) return Array.Empty<double>();
        double c1 = Meshes[0].DynamicResult!.cGammaAlpha, c2 = Meshes[1].DynamicResult!.cGammaAlpha;
        double m1 = EquivalentMass(0, 0), m2 = EquivalentMass(0, 1), m3 = EquivalentMass(1, 1);
        return Resonance(Gears[0].Teeth, c1, c2, m1, m2, m3);
    }

    public static double[] Resonance(int z1, double c12, double c23, double m1, double m2, double m3)
    {
        double b = c12 * (1 / m1 + 1 / m2) + c23 * (1 / m2 + 1 / m3);
        double c = c12 * c23 * (m1 + m2 + m3) / (m1 * m2 * m3);
        var root = Math.Sqrt(Math.Max(0, b * b - 4 * c));
        return new[] { b - root, b + root }.Select(v => 30000 / (Math.PI * z1) * Math.Sqrt(v / 2)).ToArray();
    }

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
    }

    private void BuildChecks()
    {
        for (var i = 0; i < 3; i++)
        {
            var sides = i switch { 0 => new[] { (0, 0) }, 1 => new[] { (0, 1), (1, 0) }, _ => new[] { (1, 1) } };
            var gear = i switch { 0 => "Gear 1", 1 => "Idler", _ => "Gear 3" };
            var (k, s) = sides.MinBy(p => RootSafety[p.Item1, p.Item2]);
            if (Side(k, s).FormValid)
                AddCheck($"{gear}, tooth root", $"S_F{i + 1}", RootSafety[k, s], NeededRoot, RootText(i), BendLimit(i));
            else
                Checks.Add(new($"{gear}, tooth root", $"S_F{i + 1}", 0, NeededRoot, GearTrainLevel.Fail,
                    $"The root of gear {i + 1} could not be calculated: {Side(k, s).Warning}"));
            (k, s) = sides.MinBy(p => FlankSafety[p.Item1, p.Item2]);
            AddCheck($"{gear}, flank", $"S_H{i + 1}", FlankSafety[k, s], NeededFlank, $"The flanks of {Name(i)}", "A harder material, a larger face width or larger gears help against pitting.");
        }

        string RootText(int i) => $"The roots of the teeth of {Name(i)}";
        string BendLimit(int i) => i == 1 ? "The idler's teeth bend to both sides in every turn. A larger module or face width helps." : "A larger module or face width helps.";
        static string Name(int i) => i == 1 ? "the idler" : $"gear {i + 1}";
    }

    private void FindRemarks()
    {
        for (var i = 0; i < 3; i++)
        {
            var g = Gears[i];
            if (g.ProfileShift < g.MinProfileShift - 1e-9)
                Remarks.Add($"Gear {i + 1} is undercut: its profile shift {Signed(g.ProfileShift)} is below {Signed(g.MinProfileShift)}. The calculation of its root does not cover that.");
            RemarkOnTip(g, $"gear {i + 1}");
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
