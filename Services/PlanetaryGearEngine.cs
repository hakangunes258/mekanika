namespace MechanicalCalculatorWeb.Services;

/// <summary>The three members that can drive, be driven or stand still. The names travel in shared links.</summary>
public enum PlanetaryMember { Sun, Carrier, Ring }

/// <summary>
/// A simple planetary gear: sun, planets on a carrier, ring gear.
///
/// Seen from the carrier it is an ordinary train in which the planet is an idler between the sun and the ring, so each
/// mesh is a <see cref="GearPairEngine"/> that runs with the speeds relative to the carrier and carries one planet's
/// share of the load. What a planetary gear adds is here:
///   speeds, torques and efficiency by Willis, for every choice of the driving and the standing member;
///   K_γ for planets that do not share the load evenly;
///   the resonance of sun and planets, ISO 6336-1 6.4.7.4;
///   sun and ring loaded once per planet, and the planet's root bent to both sides;
///   whether the planets can be assembled and pass each other, and the force on their bearings.
/// </summary>
public class PlanetaryGearEngine : GearStageEngine
{
    // ============ INPUT PARAMETERS ============

    // Gear 1 is the sun, 2 a planet, 3 the ring. The rest of the inputs is in GearStageEngine.
    public int Planets { get; set; } = 3;
    public double CentreDistance { get; set; }               // mm
    public double SunProfileShift { get; set; }              // x_s; the planet and the ring follow from the centre distance
    public double RingOutsideDiameter { get; set; }          // mm; 0 = thick rim
    public PlanetaryMember Fixed { get; set; } = PlanetaryMember.Ring;
    public PlanetaryMember Driving { get; set; } = PlanetaryMember.Sun;
    public double InputSpeed { get; set; }                   // rpm, of the driving member
    public double OwnLoadSharing { get; set; }               // K_γ; 0 = by the number of planets
    /// <summary>Efficiency of both meshes together with the carrier standing still.</summary>
    public double BasicEfficiency { get; set; } = 0.98;

    // ============ CALCULATED VALUES ============

    public PlanetaryMember Driven => Enum.GetValues<PlanetaryMember>().First(m => m != Fixed && m != Driving);

    /// <summary>rpm, positive the way the driving member turns. In the order of <see cref="PlanetaryMember"/>.</summary>
    public double[] Speeds { get; private set; } = new double[3];
    /// <summary>Nm from outside on each member, positive the way the driving member turns, with the losses.</summary>
    public double[] Torques { get; private set; } = new double[3];
    public double Speed(PlanetaryMember m) => Speeds[(int)m];
    public double Torque(PlanetaryMember m) => Torques[(int)m];
    /// <summary>Speed in / speed out; below zero the two turn against each other.</summary>
    public double Ratio => Speed(Driving) / Speed(Driven);
    public double Efficiency { get; private set; }
    /// <summary>Speed of a planet on its pin, rpm, without a sign.</summary>
    public double PlanetPinSpeed { get; private set; }
    /// <summary>Power that rolls through the teeth, without what the carrier passes on as a coupling, kW.</summary>
    public double RollingPower { get; private set; }

    public double LoadSharing => OwnLoadSharing > 0 ? OwnLoadSharing : DefaultLoadSharing(Planets);
    /// <summary>Between the tips of two planets, mm.</summary>
    public double PlanetGap { get; private set; }
    public bool CanBeSpacedEvenly => (Gears[0].Teeth + Gears[2].Teeth) % Planets == 0;
    /// <summary>On the pin of the planet that carries most, N: from the teeth, and from a solid planet going round.</summary>
    public double PinForce { get; private set; }
    public double CentrifugalForce { get; private set; }
    /// <summary>Of a helical planet, from the axial forces at its two meshes, Nm.</summary>
    public double PinTiltingMoment { get; private set; }
    /// <summary>On sun and ring, in opposite directions, N.</summary>
    public double AxialForce { get; private set; }

    /// <summary>
    /// The upper end of the range that Arnaudov and Karaivanov (Planetary Gear Trains) give for a sun that can settle
    /// between the planets: 1.2 with three planets, 1.3 with four, and so on to 1.7 with eight.
    /// </summary>
    public static double DefaultLoadSharing(int planets) => planets <= 1 ? 1 : 0.9 + 0.1 * planets;

    // ============ SPEEDS AND TORQUES ============

    /// <summary>Teeth of the ring / teeth of the sun.</summary>
    public double ToothRatio => (double)Gears[2].Teeth / Gears[0].Teeth;

    /// <summary>
    /// Willis: n_s − (1 + k) n_c + k n_r = 0 with k = z_r/z_s. Without losses the torques stand in the same proportion,
    /// 1 : −(1 + k) : k.
    /// </summary>
    private double[] Coefficients(double loss = 1) => new[] { 1, -(1 + ToothRatio * loss), ToothRatio * loss };

    /// <summary>Speed of a member / speed of the driving one. Known from the teeth alone.</summary>
    public double RelativeSpeed(PlanetaryMember m)
        => m == Fixed ? 0 : m == Driving ? 1 : -Coefficients()[(int)Driving] / Coefficients()[(int)m];

    /// <summary>Torque of the sun without losses, Nm, positive the way the driving member turns.</summary>
    private double SunTorque(double power)
    {
        var c = Coefficients();
        return 30000 / Math.PI * power / InputSpeed / c[(int)Driving];
    }

    private double SunRelativeSpeed => Speeds[0] - Speeds[1];
    /// <summary>Seen from the carrier, the sun drives the planets. Otherwise the ring does.</summary>
    private bool SunDrives => SunTorque(1) * SunRelativeSpeed > 0;

    public void CalculateMotion()
    {
        Speeds = Enum.GetValues<PlanetaryMember>().Select(m => InputSpeed * RelativeSpeed(m)).ToArray();

        // The teeth lose their share of the rolling power only, always in the direction in which it flows.
        var lossy = Coefficients(SunDrives ? BasicEfficiency : 1 / BasicEfficiency);
        var input = 30000 / Math.PI * Power / InputSpeed;
        Torques = lossy.Select(v => input * v / lossy[(int)Driving]).ToArray();
        Efficiency = -Torque(Driven) * Speed(Driven) / (Torque(Driving) * Speed(Driving));
        PlanetPinSpeed = Math.Abs(SunRelativeSpeed) * Gears[0].Teeth / Gears[1].Teeth;
        RollingPower = Math.Abs(SunTorque(Power) * SunRelativeSpeed) * Math.PI / 30000;
    }

    // ============ THE MESHES ============

    /// <summary>The planet always turns inside the ring, so only the sun can be the larger one of its mesh.</summary>
    protected override bool Turned(int mesh) => mesh == 0 && Gears[1].Teeth < Gears[0].Teeth;

    /// <summary>Centre distance without profile shift, mm: of sun and planet (0), of planet and ring (1).</summary>
    public double ReferenceCentreDistance(int mesh)
        => NormalModule / Math.Cos(Rad(HelixAngle)) * (mesh == 0 ? Gears[0].Teeth + Gears[1].Teeth : Gears[2].Teeth - Gears[1].Teeth) / 2;

    /// <summary>x_s + x_p, or x_p + x_r with the sign of the ring as on the internal gear page. Null when the centre distance is too small.</summary>
    public double? ShiftSum(int mesh)
    {
        double at = TransversePressureAngle, cos = ReferenceCentreDistance(mesh) * Math.Cos(at) / CentreDistance;
        if (!(CentreDistance > 0) || !(cos > 0) || cos >= 1) return null;
        var aw = Math.Acos(cos);
        var teeth = mesh == 0 ? Gears[0].Teeth + Gears[1].Teeth : Gears[1].Teeth - Gears[2].Teeth;
        return teeth * (Math.Tan(aw) - aw - Math.Tan(at) + at) / (2 * Math.Tan(Rad(PressureAngle)));
    }

    /// <summary>The profile shift of sun, planet and ring, or null while the inputs do not give it.</summary>
    public (double Sun, double Planet, double Ring)? ProfileShifts
        => NormalModule > 0 && Gears.All(g => g.Teeth > 0) && ShiftSum(0) is { } a && ShiftSum(1) is { } b
            ? (SunProfileShift, a - SunProfileShift, b - a + SunProfileShift) : null;

    protected override void SetProfileShifts()
        => (Gears[0].ProfileShift, Gears[1].ProfileShift, Gears[2].ProfileShift) = ProfileShifts ?? default;

    protected override GearPairEngine Mesh(int mesh, double power)
    {
        var turned = Turned(mesh);
        TrainGear small = Gears[turned ? mesh + 1 : mesh], large = Gears[turned ? mesh : mesh + 1];
        double sun = Math.Abs(SunRelativeSpeed), share = Math.Abs(SunTorque(power)) * sun * Math.PI / 30000 / Planets;
        var e = Pair(small, large, CentreDistance, share, sun * Gears[0].Teeth / small.Teeth);
        // ISO 6336-1 puts K_γ beside K_A, in every formula in which that stands.
        e.ApplicationFactor = ApplicationFactor * LoadSharing;
        e.HelixHand1 = small == Gears[0] ? HelixHand1 : Other(HelixHand1);
        e.PinionDrives = SunDrives != turned;
        (e.ContactsPerTurn1, e.ContactsPerTurn2) = (small == Gears[0] ? Planets : 1, large == Gears[1] ? 1 : Planets);
        if (mesh == 1) (e.InternalGear, e.RingOuterDiameter) = (true, RingOutsideDiameter);
        return e;
    }

    /// <summary>
    /// ISO 6336-1 6.4.7.4 a), Eq. (23) to (25): sun and planets swing inside a ring that stands still, with the
    /// stiffness of a single pair of teeth. The standard calls it a first estimate.
    /// </summary>
    protected override double[] FindResonanceSpeeds()
    {
        if (Meshes[0].DynamicResult is not { cPrime: > 0 } dynamic) return Array.Empty<double>();
        double sun = EquivalentMass(0, 0), planet = EquivalentMass(0, 1);
        return new[] { planet * sun / (Planets * planet + sun), planet }
            .Select(m => 30000 / (Math.PI * Gears[0].Teeth) * Math.Sqrt(dynamic.cPrime / m)).ToArray();
    }

    // ============ VALIDATION ============

    private static readonly string[] Names = { "the sun", "the planets", "the ring" };

    public List<string> Validate()
    {
        var m = new List<string>();
        for (var i = 0; i < 3; i++)
            if (Gears[i].Teeth is < 5 or > 1000) m.Add($"Number of teeth of {Names[i]} must be from 5 to 1000.");
        if (Planets is < 1 or > 12) m.Add("Number of planets must be from 1 to 12.");
        ValidateTeeth(m);
        if (!(Math.Abs(SunProfileShift) <= 2)) m.Add("Profile shift of the sun must be from −2 to 2.");
        Positive(m, CentreDistance, "Centre distance", "mm", 20000);
        for (var i = 0; i < 3; i++) Positive(m, Gears[i].FaceWidth, $"Face width of {Names[i]}", "mm", 2000);
        if (RingOutsideDiameter != 0) Positive(m, RingOutsideDiameter, "Outside diameter of the ring", "mm", 50000);
        if (Fixed == Driving) m.Add("One member cannot stand still and drive at the same time.");
        Positive(m, Power, "Power", "kW", 1e6);
        Positive(m, InputSpeed, "Speed", "rpm", 1e6);
        if (OwnLoadSharing != 0 && !(OwnLoadSharing is >= 1 and <= 5)) m.Add("The factor for uneven planets must be from 1 to 5, or 0 for the usual value.");
        if (!(BasicEfficiency is >= 0.5 and <= 1)) m.Add("The efficiency of the teeth must be from 0.5 to 1.");
        ValidateLoad(m, "planet");
        if (m.Count > 0) return m;

        if (Gears[2].Teeth <= Gears[1].Teeth + 4)
        {
            m.Add("The ring needs more teeth than the planets. Sun + 2 × planet is the usual number.");
            return m;
        }
        for (var k = 0; k < 2; k++)
        {
            var pair = k == 0 ? "Sun and planets" : "Planets and ring";
            if (ShiftSum(k) is not { } sum)
                m.Add($"{pair} cannot mesh at a centre distance of {CentreDistance:0.###} mm. Without profile shift it is {ReferenceCentreDistance(k):0.###} mm, and at least {ReferenceCentreDistance(k) * Math.Cos(TransversePressureAngle):0.###} mm is needed.");
            else if (Math.Abs(sum) > 4)
                m.Add($"The centre distance does not suit the teeth of {char.ToLowerInvariant(pair[0]) + pair[1..]}: without profile shift it is {ReferenceCentreDistance(k):0.###} mm.");
        }
        if (m.Count == 0 && RingOutsideDiameter > 0 && ProfileShifts is { } x)
        {
            var root = NormalModule * (Gears[2].Teeth / Math.Cos(Rad(HelixAngle)) + 2 * (DedendumCoeff - x.Ring));
            if (RingOutsideDiameter <= root) m.Add($"The outside diameter of the ring must be above its root diameter of {root:0.0} mm, or 0 for a thick rim.");
        }
        return m;
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        CalculateMotion();
        Begin();
        CalculateGears();
        CalculatePins();
        CheckArrangement();
        BuildChecks();
        FindRemarks();
        FindLargestPower();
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
        PlanetGap = Planets > 1 ? 2 * CentreDistance * Math.Sin(Math.PI / Planets) - Gears[1].TipDiameter : double.PositiveInfinity;
    }

    private void CalculatePins()
    {
        // Both meshes push the planet the same way round the carrier; what pushes it in and out nearly cancels.
        PinForce = Math.Abs(SunTorque(Power)) * (1 + ToothRatio) * 1000 / (Planets * CentreDistance) * LoadSharing;
        var planet = Gears[1];
        double mass = 7.85e-6 * Math.PI / 4 * planet.ReferenceDiameter * planet.ReferenceDiameter * planet.FaceWidth, w = Speeds[1] * Math.PI / 30;
        CentrifugalForce = mass * w * w * CentreDistance / 1000;
        AxialForce = Meshes[0].AxialForce * Planets;
        PinTiltingMoment = Meshes[0].AxialForce * (Side(0, 1).Working + Side(1, 0).Working) / 2 / 1000 * LoadSharing;
    }

    // ============ VERDICT ============

    private void CheckArrangement()
    {
        var (outer, inner) = (Meshes[0], Meshes[1]);
        string small = Turned(0) ? "planets" : "sun", large = Turned(0) ? "sun" : "planets";
        if (outer.PinionRootContactRadius <= 0 || outer.PinionActiveRootDiameter < outer.PinionFormDiameter - 1e-6)
            Fail($"The tips of the {large} run into the root of the {small}, below the diameter {outer.PinionFormDiameter:0.###} mm where its flank ends. More teeth or more profile shift on the {small} helps.");
        if (outer.InternalGearWarnings.Any(w => w.Contains("at the wheel")))
            Fail($"The tips of the {small} run into the root of the {large}. More profile shift on the {large} helps.");

        if (inner.TipDiameter2 <= inner.BaseDiameter2)
            Fail("The teeth of the ring reach further in than its base circle, where a flank ends. More teeth on the ring help.");
        else if (inner.PinionRootContactRadius <= 0 || inner.PinionActiveRootDiameter < inner.PinionFormDiameter - 1e-6)
            Fail($"The tips of the ring run into the root of the planets, below the diameter {inner.PinionFormDiameter:0.###} mm where the flank ends. A slightly larger centre distance or less profile shift on the sun helps.");
        if (inner.RingActiveRootDiameter > inner.RingFormDiameter + 1e-6)
            Fail("The tips of the planets run into the root of the ring. Less profile shift on the planets helps.");
        if (!(inner.TipInterferenceMargin >= 0))
            Fail("The tips of planets and ring catch each other as the teeth part. The ring needs more teeth, or the planets fewer.");

        for (var k = 0; k < 2; k++)
        {
            var pair = k == 0 ? "sun and planets" : "planets and ring";
            if (Meshes[k].TipClearance <= 0) Fail($"Tips and roots of {pair} touch. The centre distance does not suit these teeth.");
            if (Meshes[k].TransverseContactRatio < 1)
                Fail($"The contact ratio of {pair} is only {Meshes[k].TransverseContactRatio:0.00}. Below 1 a tooth lets go before the next one takes over.");
        }
        foreach (var (g, name) in new[] { (Gears[0], "the sun"), (Gears[1], "the planets") })
            if (g.TipThickness <= 0) Fail($"The teeth of {name} come to a point below the tip diameter. The profile shift is too large.");

        if (!CanBeSpacedEvenly)
            Failures.Add($"{Planets} planets cannot stand at equal distances: the teeth of sun and ring together, {Gears[0].Teeth + Gears[2].Teeth}, must be divisible by {Planets}.");
        if (PlanetGap <= 0)
            Failures.Add($"The planets run into each other: their tips overlap by {-PlanetGap:0.0} mm. Fewer planets, or more teeth on the sun, help.");
    }

    private void BuildChecks()
    {
        var titles = new[] { "Sun", "Planet", "Ring" };
        for (var i = 0; i < 3; i++)
        {
            var sides = i switch { 0 => new[] { (0, 0) }, 1 => new[] { (0, 1), (1, 0) }, _ => new[] { (1, 1) } };
            var index = "spr"[i];
            var (k, s) = sides.MinBy(p => RootSafety[p.Item1, p.Item2]);
            if (Side(k, s).FormValid)
                AddCheck($"{titles[i]}, tooth root", $"S_F{index}", RootSafety[k, s], NeededRoot, $"The roots of the teeth of {Names[i]}",
                    i == 1 ? "They bend to both sides in every turn. A larger module or face width helps." : "A larger module or face width helps.");
            else
                Checks.Add(new($"{titles[i]}, tooth root", $"S_F{index}", 0, NeededRoot, GearTrainLevel.Fail, $"The root of {Names[i]} could not be calculated: {Side(k, s).Warning}"));
            (k, s) = sides.MinBy(p => FlankSafety[p.Item1, p.Item2]);
            AddCheck($"{titles[i]}, flank", $"S_H{index}", FlankSafety[k, s], NeededFlank, $"The flanks of {Names[i]}", "A harder material, a larger face width or larger gears help against pitting.");
        }
    }

    private void FindRemarks()
    {
        for (var i = 0; i < 2; i++)
        {
            var g = Gears[i];
            if (g.ProfileShift < g.MinProfileShift - 1e-9)
                Remarks.Add($"{(i == 0 ? "The sun is" : "The planets are")} undercut: the profile shift {Signed(g.ProfileShift)} is below {Signed(g.MinProfileShift)}. The calculation of the root does not cover that.");
            RemarkOnTip(g, Names[i]);
        }
        for (var k = 0; k < 2; k++)
        {
            var e = Meshes[k];
            string first = k == 1 || Turned(0) ? "on the planets" : "on the sun", second = k == 1 ? "on the ring" : Turned(0) ? "on the sun" : "on the planets";
            var pair = k == 0 ? "Sun and planets" : "Planets and ring";
            if (MeshWorks && e.TipClearance > 0 && e.TipClearance < 0.1 * NormalModule)
                Remarks.Add($"{pair} have only {e.TipClearance:0.00} mm between tip and root. At least 0.1 of the module is usual.");
            if (MeshWorks && e.OutsideValidatedRange.Count > 0)
                Remarks.Add($"{pair} run outside the range that ISO 6336 is validated for: {string.Join("; ", e.OutsideValidatedRange.Select(t => t.Replace("on the pinion", first).Replace("on the wheel", second).Replace("on the internal gear", second)))}.");
        }
        if (RingOutsideDiameter > 0 && Meshes[1].RingRimThickness < 1.75 * NormalModule)
            Remarks.Add($"The rim of the ring is only {Meshes[1].RingRimThickness:0.0} mm thick. Below {1.75 * NormalModule:0.0} mm, 1.75 times the module, it can crack through, and the safety of the root does not cover that.");
        if (Fixed != PlanetaryMember.Ring && MeshWorks)
            Remarks.Add("The ring turns. ISO 6336 then asks for a vibration analysis of the whole gear. The factor for vibration used here is the estimate for a ring that stands still.");
        if (PlanetGap > 0 && PlanetGap < NormalModule)
            Remarks.Add($"Only {PlanetGap:0.0} mm are left between the tips of two planets.");
    }

    /// <summary>The example on the page and in the reference section.</summary>
    public static PlanetaryGearEngine Example()
    {
        var e = new PlanetaryGearEngine
        {
            NormalModule = 2, CentreDistance = 48.9, SunProfileShift = 0.3, Planets = 3, RingOutsideDiameter = 175,
            Power = 10, InputSpeed = 1500, ApplicationFactor = 1.25, ServiceLife = 20000
        };
        (e.Gears[0].Teeth, e.Gears[1].Teeth, e.Gears[2].Teeth) = (21, 27, 75);
        (e.Gears[0].FaceWidth, e.Gears[1].FaceWidth, e.Gears[2].FaceWidth) = (32, 30, 32);
        e.Gears[2].Material = GearMaterial.ByLabel("42CrMo4 - Quenched & Tempered")!;
        return e;
    }
}
