using System.Globalization;
using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

/// <summary>How the torque runs over time. Append only: the name rides in shared links.</summary>
public enum ShaftTorqueCycle
{
    /// <summary>Constant: midrange only.</summary>
    Steady,
    /// <summary>Between zero and the entered value.</summary>
    Pulsating,
    /// <summary>Between plus and minus the entered value.</summary>
    Reversing
}

/// <summary>Append only, as above.</summary>
public enum ShaftNotchType { Keyway, RetainingRing, Custom, TransverseHole }

/// <summary>Append only, as above.</summary>
public enum ShaftBearingType { DeepGrooveBall, CylindricalRoller, TaperedRoller, SelfAligning }

/// <summary>One cylindrical length of the shaft, left to right.</summary>
public class ShaftSegment
{
    public double Length { get; set; }                   // mm
    public double Diameter { get; set; }                 // mm
    public double Bore { get; set; }                     // mm, along the axis over the whole segment; 0 = solid
    /// <summary>Fillet at the step to the NEXT segment; not read on the last one.</summary>
    public double FilletRadius { get; set; } = 1;        // mm
}

/// <summary>What a load row stands for. Append only, as above.</summary>
public enum ShaftLoadKind
{
    /// <summary>Forces, couples and torque entered one by one.</summary>
    Force,
    /// <summary>External spur or helical gear.</summary>
    Gear,
    Pulley,
    Coupling,
    /// <summary>Straight or spiral bevel gear.</summary>
    BevelGear
}

/// <summary>Where a pulley's pull on the shaft comes from. Append only, as above.</summary>
public enum ShaftPullType { VBelt, FlatBelt, Chain, Known }

/// <summary>
/// Everything that acts on the shaft at one position. A <see cref="ShaftLoadKind.Force"/> row
/// carries the forces themselves; the other kinds carry what a drawing states, and
/// <see cref="ShaftEngine.Resolve"/> turns them into a Force row.
/// </summary>
public class ShaftLoad
{
    public ShaftLoadKind Kind { get; set; }
    public string Name { get; set; } = "";
    public double Position { get; set; }                 // mm from the left end
    /// <summary>The segment it sits on. Null: the position was given from the left end.</summary>
    public ShaftAnchor? Anchor { get; set; }

    // ---- Force rows: signed ----
    public double ForceY { get; set; }                   // N, up
    public double ForceZ { get; set; }                   // N, horizontal
    public double ForceX { get; set; }                   // N, along the shaft, to the right
    public double CoupleY { get; set; }                  // Nm, in the x-y plane, x towards y
    public double CoupleZ { get; set; }                  // Nm, in the x-z plane, x towards z
    public double Torque { get; set; }                   // Nm, about +x: turns y towards z

    // ---- gears, pulleys, couplings: sizes, never signed ----
    /// <summary>Power leaves the shaft here. Otherwise it enters.</summary>
    public bool Delivers { get; set; }
    public double Transmitted { get; set; }              // Nm, read when the loads are given by torque
    public double Power { get; set; }                    // kW, read when they are given by power
    /// <summary>
    /// Where the mating gear or the other pulley lies, or where a coupling's side force points,
    /// as seen from the shaft: clockwise from the top, looking from the left end.
    /// </summary>
    public double Direction { get; set; }                // degrees
    public double Diameter { get; set; }                 // mm, pitch diameter of a gear or pulley; of a bevel gear at mid face
    public double PressureAngle { get; set; } = 20;      // degrees, normal
    public double HelixAngle { get; set; }               // degrees; the spiral angle at mid face of a bevel gear
    public bool LeftHand { get; set; }
    public double ConeAngle { get; set; }                // degrees, bevel gears: pitch cone, from the axis to its surface
    /// <summary>Bevel gears: the small end, and with it the cone tip, is on the right.</summary>
    public bool TipRight { get; set; }
    public ShaftPullType PullType { get; set; }
    /// <summary>A pulley's known shaft load, or the side force of a coupling.</summary>
    public double SideForce { get; set; }                // N

    public double Mass { get; set; }                     // kg

    public bool HasTeeth => Kind is ShaftLoadKind.Gear or ShaftLoadKind.BevelGear;
}

/// <summary>
/// The force components of a gear, pulley or coupling in N. They are sizes, except on a bevel gear:
/// there Radial counts away from the mating gear and Axial away from the cone tip, and with a
/// spiral either can turn round.
/// </summary>
public readonly record struct ShaftElementForces(double Tangential, double Radial, double Axial, double Pull);

public class ShaftNotch
{
    public ShaftNotchType Type { get; set; } = ShaftNotchType.Keyway;
    public double Position { get; set; }                 // mm from the left end
    public ShaftAnchor? Anchor { get; set; }
    /// <summary>Diameter left in the groove. Read for a ring groove, and for a custom notch when entered.</summary>
    public double RootDiameter { get; set; }             // mm
    public double Radius { get; set; } = 0.2;            // mm, at the bottom; 0 takes K_f = K_t
    public double Kt { get; set; } = 2;                  // custom only
    public double Kts { get; set; } = 1.5;               // custom only
    /// <summary>A round hole right across the shaft, for a pin or for oil.</summary>
    public double HoleDiameter { get; set; }             // mm
}

/// <summary>One bearing: what was entered for it and, after a run, what it does.</summary>
public readonly record struct ShaftSupport(string Name, double Position, ShaftBearingType Type, double? Stiffness, double OffsetY = 0, double OffsetZ = 0)
{
    public ShaftReaction Reaction { get; init; }
    public ShaftNode Node { get; init; }
    /// <summary>Change of its force, N, when one bearing stands <see cref="ShaftEngine.MisalignmentStep"/> out of line. 0 with two bearings.</summary>
    public double MisalignmentForce { get; init; }
    /// <summary>How far the bearing itself gives way, mm: its offset is where it stands, not give.</summary>
    public double Give => Math.Sqrt(Math.Pow(Node.DeflectionY - OffsetY, 2) + Math.Pow(Node.DeflectionZ - OffsetZ, 2));
}

/// <summary>One plane of the reactions, or one bearing in full.</summary>
public readonly record struct ShaftReaction(double Y, double Z, double Axial)
{
    public double Radial => Math.Sqrt(Y * Y + Z * Z);
}

/// <summary>One cross-section put through the static and the fatigue check.</summary>
public class ShaftSection
{
    public string Name { get; init; } = "";
    public double Position { get; init; }                // mm
    public double Diameter { get; init; }                // mm
    public double LargeDiameter { get; init; }           // mm, shoulders only
    public double Bore { get; init; }                    // mm
    public double HoleDiameter { get; init; }            // mm, transverse holes only

    // What a transverse hole leaves of the section modulus in bending and in torsion, and of the area
    public double BendingShare { get; init; } = 1;
    public double TorsionShare { get; init; } = 1;
    public double AreaShare { get; init; } = 1;
    public double Radius { get; init; }                  // mm

    public double Moment { get; init; }                  // Nm, resultant of both planes
    public double Torque { get; init; }                  // Nm
    public double AxialForce { get; init; }              // N, tension positive

    // K_t on bending, torsion and axial, then the K_f made of them
    public double Kt { get; init; } = 1;
    public double Kts { get; init; } = 1;
    public double KtAxial { get; init; } = 1;
    public double Q { get; set; }
    public double Qs { get; set; }
    public double Kf { get; set; } = 1;
    public double Kfs { get; set; } = 1;
    public double KfAxial { get; set; } = 1;

    public double SizeFactor { get; set; }
    public double EnduranceLimit { get; set; }           // MPa

    // Nominal stresses, MPa, before any notch factor
    public double BendingStress { get; set; }
    public double TorsionStress { get; set; }
    public double AxialStress { get; set; }

    // Von Mises with the notch factors in, MPa
    public double Alternating { get; set; }
    public double Midrange { get; set; }
    public double Maximum { get; set; }

    public double FatigueSafety { get; set; }
    public double YieldSafety { get; set; }

    public double GerberSafety { get; set; }
    public double AsmeEllipticSafety { get; set; }
    public double SoderbergSafety { get; set; }

    public bool IsShoulder => LargeDiameter > Diameter;
}

/// <summary>A node of the beam model, for the diagrams.</summary>
public readonly record struct ShaftNode(double X, double DeflectionY, double DeflectionZ, double SlopeY, double SlopeZ, double Twist)
{
    public double Deflection => Math.Sqrt(DeflectionY * DeflectionY + DeflectionZ * DeflectionZ);
    public double Slope => Math.Sqrt(SlopeY * SlopeY + SlopeZ * SlopeZ);
}

/// <summary>One reason why the result is not a plain OK.</summary>
public readonly record struct ShaftFinding(bool Fails, string Text);

/// <summary>
/// A stepped shaft on two bearings: reactions, bending in two planes, torque, deflection, the
/// first bending critical speed, and the static and fatigue safety of every step and notch.
///
/// The statics are closed form. The deflection comes from a Timoshenko beam model, bending and
/// shear together, with a node at every step, load and bearing, which is exact at the nodes for
/// these loads; the critical speed is the lowest eigenvalue of the same model with its
/// consistent mass matrix.
/// Strength follows Shigley (see <see cref="ShaftFatigue"/>).
///
/// Units: mm, N, Nm, kg and MPa outside; N mm and tonnes inside, so that MPa comes out directly.
/// </summary>
public class ShaftEngine
{
    public const int MaxSegments = 12, MaxLoads = 10, MaxNotches = 10;
    public const double MaxDimension = 10_000, MaxForce = 1e7;
    private const double Gravity = 9.80665;

    // ============ INPUT ============

    public List<ShaftSegment> Segments { get; set; } = new();
    public double BearingA { get; set; }                 // mm from the left end
    public double BearingB { get; set; }                 // mm
    /// <summary>The segments the bearings sit on, as on a load.</summary>
    public ShaftAnchor? AnchorA { get; set; }
    public ShaftAnchor? AnchorB { get; set; }
    public ShaftAnchor? AnchorC { get; set; }
    public ShaftBearingType BearingTypeA { get; set; }
    public ShaftBearingType BearingTypeB { get; set; }
    /// <summary>
    /// Radial stiffness of a bearing with its housing, N/um (the same number as kN/mm), the same in
    /// every direction. Empty is a rigid bearing.
    /// </summary>
    public double? BearingStiffnessA { get; set; }
    public double? BearingStiffnessB { get; set; }
    public const double MinBearingStiffness = 1, MaxBearingStiffness = 100_000;
    /// <summary>"A", "B" or "C": the one bearing that takes the axial force.</summary>
    public string AxialBearing { get; set; } = "A";

    /// <summary>
    /// The optional third bearing, anywhere on the shaft; null is a shaft on two. With three the
    /// forces no longer follow from statics alone: they depend on how stiff the shaft and the
    /// bearings are and on how well the three are in line.
    /// </summary>
    public double? BearingC { get; set; }                // mm
    public ShaftBearingType BearingTypeC { get; set; }
    public double? BearingStiffnessC { get; set; }       // N/µm
    /// <summary>How far bearing C stands off the line through A and B, up and towards the viewer.</summary>
    public double BearingOffsetCY { get; set; }          // mm
    public double BearingOffsetCZ { get; set; }          // mm
    public const double MaxBearingOffset = 10;
    /// <summary>The misalignment whose effect is reported for three bearings, mm.</summary>
    public const double MisalignmentStep = 0.01;

    /// <summary>The bearings as entered, A and B first.</summary>
    public IEnumerable<ShaftSupport> Supports
    {
        get
        {
            yield return new("A", BearingA, BearingTypeA, BearingStiffnessA);
            yield return new("B", BearingB, BearingTypeB, BearingStiffnessB);
            if (BearingC is { } c) yield return new("C", c, BearingTypeC, BearingStiffnessC, BearingOffsetCY, BearingOffsetCZ);
        }
    }

    // ---- places, see ShaftSpot ----

    public ShaftSpot Spot(string bearing) => bearing switch
    {
        "A" => new(Segments, () => BearingA, x => BearingA = x, () => AnchorA, a => AnchorA = a),
        "B" => new(Segments, () => BearingB, x => BearingB = x, () => AnchorB, a => AnchorB = a),
        _ => new(Segments, () => BearingC ?? double.NaN, x => BearingC = x, () => AnchorC, a => AnchorC = a)
    };
    public ShaftSpot Spot(ShaftLoad l) => new(Segments, () => l.Position, x => l.Position = x, () => l.Anchor, a => l.Anchor = a);
    public ShaftSpot Spot(ShaftNotch n) => new(Segments, () => n.Position, x => n.Position = x, () => n.Anchor, a => n.Anchor = a);

    private IEnumerable<ShaftSpot> Spots
        => Supports.Select(s => s.Name).ToList().Select(Spot).Concat(Loads.Select(Spot)).Concat(Notches.Select(Spot));

    /// <summary>Everything placed on a segment goes along with it, and is open again when the segment is gone.</summary>
    public void Follow()
    {
        foreach (var spot in Spots) spot.Follow();
    }

    public void PutAllOnTheirSegments()
    {
        foreach (var spot in Spots) spot.PutOnItsSegment();
    }

    /// <summary>
    /// Puts the next bearing in the middle of a segment: A, then B, then the optional C. Returns the name
    /// it has afterwards, or null when there are three already.
    /// </summary>
    public string? AddBearing(ShaftSegment segment)
    {
        string? name = Spot("A").IsOpen ? "A" : Spot("B").IsOpen ? "B" : Spot("C").IsOpen ? "C" : null;
        if (name == null) return null;
        Spot(name).PutOn(segment);
        return OrderBearings() && name != "C" ? (name == "A" ? "B" : "A") : name;
    }

    /// <summary>Takes a bearing off the shaft. While there is a third one, it takes over the name.</summary>
    public void RemoveBearing(string name)
    {
        if (name != "C" && BearingC != null)
        {
            if (name == "A") (BearingA, AnchorA, BearingTypeA, BearingStiffnessA) = (BearingC.Value, AnchorC, BearingTypeC, BearingStiffnessC);
            else (BearingB, AnchorB, BearingTypeB, BearingStiffnessB) = (BearingC.Value, AnchorC, BearingTypeC, BearingStiffnessC);
            if (AxialBearing == "C") AxialBearing = name;
        }
        else if (name == "A") (BearingA, AnchorA, BearingTypeA, BearingStiffnessA) = (double.NaN, null, default, null);
        else if (name == "B") (BearingB, AnchorB, BearingTypeB, BearingStiffnessB) = (double.NaN, null, default, null);
        (BearingC, AnchorC, BearingTypeC, BearingStiffnessC, BearingOffsetCY, BearingOffsetCZ) = (null, null, default, null, 0, 0);
        if (AxialBearing == "C") AxialBearing = "A";
        OrderBearings();
    }

    /// <summary>Its bearings go with it. Its loads and notches took longer to enter: they stay, without a place.</summary>
    public void RemoveSegment(int index)
    {
        Segments.RemoveAt(index);
        Follow();
        if (BearingC is double.NaN) RemoveBearing("C");
        foreach (string name in new[] { "A", "B" })
            if (Spot(name).IsOpen) RemoveBearing(name);
    }

    /// <summary>
    /// A is the left one of the two. Whoever places them the other way round means the same shaft, so the
    /// names change places, with all that belongs to them. True when they did.
    /// </summary>
    public bool OrderBearings()
    {
        var (a, b) = (Spot("A"), Spot("B"));
        if (a.IsOpen || b.IsOpen) return false;
        // By the segments first: without lengths every position is still 0.
        bool wrong = a.Index >= 0 && b.Index >= 0 && a.Index != b.Index ? b.Index < a.Index : BearingB < BearingA;
        if (!wrong) return false;
        (BearingA, BearingB) = (BearingB, BearingA);
        (AnchorA, AnchorB) = (AnchorB, AnchorA);
        (BearingTypeA, BearingTypeB) = (BearingTypeB, BearingTypeA);
        (BearingStiffnessA, BearingStiffnessB) = (BearingStiffnessB, BearingStiffnessA);
        AxialBearing = AxialBearing switch { "A" => "B", "B" => "A", var other => other };
        return true;
    }

    /// <summary>What is wrong with a place, or null.</summary>
    private string? PlaceProblem(ShaftSpot spot)
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        if (double.IsNaN(spot.Position)) return "choose the segment it sits on, or enter the distance from the left end.";
        if (spot.Segment is { } s)
            return spot.Distance is { } d && !(d >= 0 && d <= s.Length)
                ? $"the distance from the left edge of segment {spot.Index + 1} must be between 0 and {N(s.Length)} mm, the length of the segment." : null;
        return spot.Position >= 0 && spot.Position <= TotalLength ? null : $"the position must be between 0 and {N(TotalLength)} mm.";
    }

    public List<ShaftLoad> Loads { get; set; } = new();
    /// <summary>
    /// The way the shaft turns, seen from its left end. Clockwise takes the top towards the
    /// viewer of the drawing (y towards z), which is a positive torque about x. Only the gears,
    /// pulleys and couplings read it.
    /// </summary>
    public bool CounterClockwise { get; set; }
    /// <summary>Gears, pulleys and couplings are given by power and speed instead of by torque.</summary>
    public bool LoadsByPower { get; set; }
    public List<ShaftNotch> Notches { get; set; } = new();
    public ShaftTorqueCycle TorqueCycle { get; set; }
    /// <summary>The shaft lies horizontally and carries its own weight and the masses on it.</summary>
    public bool IncludeWeight { get; set; } = true;
    public double Speed { get; set; }                    // rpm
    /// <summary>Peak over the entered load, for the yield check only.</summary>
    public double OverloadFactor { get; set; } = 1;

    public Material Material { get; set; } = new();
    public ShaftSurface Surface { get; set; } = ShaftSurface.Machined;
    public double Reliability { get; set; } = 99;        // %
    public double TargetSafety { get; set; } = 1.5;
    public double? AllowableDeflection { get; set; }     // mm

    // ============ RESULTS ============

    /// <summary>The bearings with their forces and movements, in the order of <see cref="Supports"/>.</summary>
    public List<ShaftSupport> Bearings { get; private set; } = new();
    public ShaftReaction ReactionA => Bearings.ElementAtOrDefault(0).Reaction;
    public ShaftReaction ReactionB => Bearings.ElementAtOrDefault(1).Reaction;
    /// <summary>Total axial force that the axial bearing pushes back with, N.</summary>
    public double AxialReaction => Bearings.Sum(b => b.Reaction.Axial);
    public List<ShaftNode> Nodes { get; private set; } = new();
    public List<ShaftSection> Sections { get; private set; } = new();

    public double ShearModulus { get; private set; }     // MPa
    public double ShaftMass { get; private set; }        // kg
    public double SurfaceFactor { get; private set; }
    public double ReliabilityFactor { get; private set; }
    public double SpecimenLimit { get; private set; }    // MPa

    public double MaxMoment { get; private set; }        // Nm
    public double MaxMomentPosition { get; private set; }
    public double MaxTorque { get; private set; }        // Nm
    public ShaftNode MaxDeflection { get; private set; }
    public ShaftNode NodeA => Bearings.ElementAtOrDefault(0).Node;
    public ShaftNode NodeB => Bearings.ElementAtOrDefault(1).Node;
    public double TotalTwist { get; private set; }       // rad
    public double CriticalSpeed { get; private set; }    // rpm

    /// <summary>Diameter at the governing section that would reach the target, everything there scaled with it.</summary>
    public double? RequiredDiameter { get; private set; }

    public double TotalLength => Segments.Sum(s => s.Length);
    public ShaftSection GoverningFatigue => Sections.MinBy(s => s.FatigueSafety)!;
    public ShaftSection GoverningYield => Sections.MinBy(s => s.YieldSafety)!;
    public ShaftSection Governing => GoverningYield.YieldSafety < GoverningFatigue.FatigueSafety ? GoverningYield : GoverningFatigue;
    public double MinimumSafety => Math.Min(GoverningFatigue.FatigueSafety, GoverningYield.YieldSafety);
    public double? SpeedRatio => Speed > 0 ? CriticalSpeed / Speed : null;

    // ============ BEARING SLOPES ============

    /// <summary>
    /// Typical maximum slope at a bearing, rad, as the range Shigley's Table 7-2 gives. Below
    /// the lower end is unproblematic, above the upper end is not acceptable, in between the
    /// bearing maker decides.
    /// </summary>
    public static (double Low, double High) SlopeRange(ShaftBearingType type) => type switch
    {
        ShaftBearingType.TaperedRoller => (0.0005, 0.0012),
        ShaftBearingType.CylindricalRoller => (0.0008, 0.0012),
        ShaftBearingType.SelfAligning => (0.026, 0.052),
        _ => (0.001, 0.003)
    };

    // ============ INPUT CHECKS ============

    /// <summary>Marin's factors and the 0.5 Sut rule are for steel; the modulus tells it from the rest of the library.</summary>
    public static bool IsSteel(Material m) => m.ElasticModulus is >= 185 and <= 220 && m.TensileStrength > 0 && m.YieldStrength > 0;

    public List<string> Validate()
    {
        Follow();
        var m = new List<string>();
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        bool Finite(params double[] values) => values.All(v => double.IsFinite(v) && Math.Abs(v) <= MaxForce);

        if (Segments.Count == 0) { m.Add("The shaft needs at least one segment."); return m; }

        bool geometryOk = true;
        for (int i = 0; i < Segments.Count; i++)
        {
            var s = Segments[i];
            if (!(s.Length > 0) || s.Length > MaxDimension) { m.Add($"Segment {i + 1}: the length must be greater than 0 and at most {N(MaxDimension)} mm."); geometryOk = false; }
            if (!(s.Diameter > 0) || s.Diameter > MaxDimension) { m.Add($"Segment {i + 1}: the diameter must be greater than 0 and at most {N(MaxDimension)} mm."); geometryOk = false; }
            else if (!(s.Bore >= 0)) { m.Add($"Segment {i + 1}: the bore cannot be negative."); geometryOk = false; }
            else if (s.Diameter <= s.Bore) { m.Add($"Segment {i + 1}: the diameter must be larger than the bore."); geometryOk = false; }
            else if (i > 0 && Segments[i - 1] is var left && (left.Bore >= s.Diameter || s.Bore >= left.Diameter) && left.Diameter > left.Bore)
            {
                m.Add($"Step {i} to {i + 1}: the bore of the one segment is as wide as the other segment, so nothing joins them.");
                geometryOk = false;
            }
        }
        if (!geometryOk) return m;
        for (int i = 0; i < Segments.Count; i++)
            if (BoreProblem(i) is { } problem) m.Add($"Segment {i + 1}: {problem}");

        for (int i = 0; i + 1 < Segments.Count; i++)
        {
            var (a, b) = (Segments[i], Segments[i + 1]);
            if (a.Diameter == b.Diameter) continue;
            var small = a.Diameter < b.Diameter ? a : b;
            if (!(a.FilletRadius > 0))
                m.Add($"Step {i + 1} to {i + 2}: enter the fillet radius. A perfectly sharp corner has no finite stress concentration; use the radius the tool leaves.");
            else if (a.FilletRadius >= small.Length)
                m.Add($"Step {i + 1} to {i + 2}: the fillet radius does not fit on the smaller segment.");
        }

        double length = TotalLength;
        foreach (string name in Supports.Select(s => s.Name).ToList())
            if (Spot(name).IsOpen) m.Add($"Bearing {name} is missing: add it to the segment it sits on.");
            else if (PlaceProblem(Spot(name)) is { } problem) m.Add($"Bearing {name}: {problem}");
        if (BearingB - BearingA < length * 1e-3) m.Add("Bearing B must be to the right of bearing A.");
        if (BearingC is { } third)
        {
            if (Math.Abs(third - BearingA) < length * 1e-3 || Math.Abs(third - BearingB) < length * 1e-3) m.Add("Bearing C must sit at another place than bearings A and B.");
            if (!(Math.Abs(BearingOffsetCY) <= MaxBearingOffset && Math.Abs(BearingOffsetCZ) <= MaxBearingOffset)) m.Add($"The offset of bearing C must be at most {N(MaxBearingOffset)} mm.");
        }
        if (Supports.All(s => s.Name != AxialBearing)) m.Add("Choose the bearing that takes the axial force.");
        foreach (var (name, stiffness) in Supports.Select(s => (s.Name, s.Stiffness)))
            if (stiffness is { } c && !(c >= MinBearingStiffness && c <= MaxBearingStiffness))
                m.Add($"The stiffness of bearing {name} must be between {N(MinBearingStiffness)} and {N(MaxBearingStiffness)} N/µm. Leave it empty for a rigid bearing.");

        for (int i = 0; i < Loads.Count; i++)
        {
            var l = Loads[i];
            if (PlaceProblem(Spot(l)) is { } problem) m.Add($"{LoadLabel(i)}: {problem}");
            if (l.Kind != ShaftLoadKind.Force) m.AddRange(ElementProblems(l).Select(p => $"{LoadLabel(i)}: {p}"));
            var f = Resolve(l);
            if (!Finite(f.ForceY, f.ForceZ, f.ForceX, f.CoupleY, f.CoupleZ, f.Torque)) m.Add($"{LoadLabel(i)}: a force, couple or torque is not a usable number.");
            if (!(l.Mass >= 0) || l.Mass > MaxForce) m.Add($"{LoadLabel(i)}: the mass cannot be negative.");
        }

        bool elements = Loads.Any(l => l.Kind != ShaftLoadKind.Force);
        bool powerWithoutSpeed = LoadsByPower && elements && !(Speed > 0);
        if (powerWithoutSpeed) m.Add("Enter the speed. A power says nothing about the torque without it.");

        var torques = Loads.Select(SignedTorque).ToList();
        double torqueSum = torques.Sum(), torqueMax = torques.Select(Math.Abs).DefaultIfEmpty(0).Max();
        if (!powerWithoutSpeed && Math.Abs(torqueSum) > 0.005 * torqueMax)
            m.Add($"The torques add up to {N(torqueSum)} Nm. At constant speed they must cancel: " + (elements
                ? "as much power has to leave the shaft as enters it. Check on each gear, pulley and coupling whether power enters or leaves."
                : "enter the torque that leaves the shaft with the opposite sign."));

        bool loaded = Loads.Select(Resolve).Any(l => l.ForceY != 0 || l.ForceZ != 0 || l.ForceX != 0 || l.CoupleY != 0 || l.CoupleZ != 0 || l.Torque != 0);
        if (!loaded && !powerWithoutSpeed) m.Add("The shaft carries no load yet: add a gear, pulley, coupling or force to a segment, with its torque or force.");

        for (int i = 0; i < Notches.Count; i++)
        {
            var n = Notches[i];
            string label = $"Notch {i + 1}";
            if (PlaceProblem(Spot(n)) is { } problem) { m.Add($"{label}: {problem}"); continue; }
            double d = SmallerDiameterAt(n.Position), bore = LargerBoreAt(n.Position);
            if (n.Type == ShaftNotchType.RetainingRing && !(n.RootDiameter > 0)) m.Add($"{label}: enter the diameter at the bottom of the groove.");
            if (n.Type == ShaftNotchType.TransverseHole)
            {
                if (!(n.HoleDiameter > 0)) m.Add($"{label}: enter the diameter of the hole.");
                else if (n.HoleDiameter > ShaftFatigue.HoleMaxRatio * d + Tiny)
                    m.Add($"{label}: the hole can be at most {N(ShaftFatigue.HoleMaxRatio)} times the shaft diameter there, {N(ShaftFatigue.HoleMaxRatio * d)} mm. There are no stress concentration values for a larger one.");
                if (bore > ShaftFatigue.HoleMaxBoreRatio * d + Tiny)
                    m.Add($"{label}: for a hole across the shaft the bore can be at most {N(ShaftFatigue.HoleMaxBoreRatio)} times the diameter there, {N(ShaftFatigue.HoleMaxBoreRatio * d)} mm.");
            }
            if (n.Type is ShaftNotchType.RetainingRing or ShaftNotchType.Custom)
            {
                if (n.RootDiameter < 0 || n.RootDiameter > d) m.Add($"{label}: the groove diameter cannot be larger than the shaft there ({N(d)} mm).");
                if (n.RootDiameter > 0 && n.RootDiameter <= bore) m.Add($"{label}: the groove reaches the bore.");
                if (!(n.Radius >= 0)) m.Add($"{label}: the notch radius cannot be negative.");
            }
            if (n.Type == ShaftNotchType.Custom && !(n.Kt >= 1 && n.Kts >= 1 && n.Kt <= 20 && n.Kts <= 20))
                m.Add($"{label}: K_t and K_ts must be between 1 and 20.");
        }

        if (!IsSteel(Material)) m.Add("Select a steel. The endurance limit used here holds for steel only.");
        if (!(Speed >= 0) || Speed > 1e6) m.Add("The speed cannot be negative.");
        if (!(OverloadFactor >= 1) || OverloadFactor > 100) m.Add("The overload factor must be at least 1.");
        if (!(TargetSafety >= 1) || TargetSafety > 100) m.Add("The target safety factor must be at least 1.");
        if (AllowableDeflection is { } y && !(y > 0)) m.Add("The allowable deflection must be greater than 0, or left empty.");
        return m;
    }

    public static string KindName(ShaftLoadKind kind) => kind switch
    {
        ShaftLoadKind.Gear => "Gear",
        ShaftLoadKind.Pulley => "Pulley",
        ShaftLoadKind.Coupling => "Coupling",
        ShaftLoadKind.BevelGear => "Bevel gear",
        _ => "Load"
    };

    public string LoadLabel(int i) => string.IsNullOrWhiteSpace(Loads[i].Name) ? $"{KindName(Loads[i].Kind)} {i + 1}" : Loads[i].Name.Trim();

    // ============ GEARS, PULLEYS, COUPLINGS ============

    /// <summary>
    /// Pull on the shaft over the tangential force, (F1 + F2) / (F1 - F2). The usual design
    /// ratios of tight to slack side are 5 for a V-belt and 3 for a flat belt; the slack side
    /// of a chain carries nothing.
    /// </summary>
    public static double PullRatio(ShaftPullType type) => type switch
    {
        ShaftPullType.FlatBelt => 2,
        ShaftPullType.Chain => 1,
        _ => 1.5
    };

    private static IEnumerable<string> ElementProblems(ShaftLoad l)
    {
        if (!(l.Transmitted >= 0 && l.Power >= 0)) yield return "enter the torque or power as a size. Whether it enters or leaves the shaft is a choice of its own.";
        if (!(Math.Abs(l.Direction) <= 360)) yield return "the direction must be an angle between 0 and 360 degrees.";
        bool needsDiameter = l.HasTeeth || l.Kind == ShaftLoadKind.Pulley && l.PullType != ShaftPullType.Known;
        if (needsDiameter && !(l.Diameter > 0 && l.Diameter <= MaxDimension)) yield return "enter the pitch diameter.";
        if (l.HasTeeth && !(l.PressureAngle is >= 5 and <= 45)) yield return "the pressure angle must be between 5 and 45 degrees.";
        if (l.Kind == ShaftLoadKind.Gear && !(l.HelixAngle is >= 0 and <= 60)) yield return "the helix angle must be between 0 and 60 degrees. Its hand is a choice of its own.";
        if (l.Kind == ShaftLoadKind.BevelGear && !(l.HelixAngle is >= 0 and <= 60)) yield return "the spiral angle must be between 0 and 60 degrees. Its hand is a choice of its own.";
        if (l.Kind == ShaftLoadKind.BevelGear && !(l.ConeAngle is >= 1 and <= 90)) yield return "enter the pitch cone angle, between 1 and 90 degrees.";
        if (!l.HasTeeth && !(l.SideForce >= 0)) yield return "the force on the shaft must be entered as a size. Its direction is the angle.";
        if (l.Kind == ShaftLoadKind.Pulley && l.PullType == ShaftPullType.Known && !(l.SideForce > 0)) yield return "enter the force on the shaft, or choose the kind of belt.";
    }

    /// <summary>Size of the torque a gear, pulley or coupling passes on, Nm.</summary>
    public double TransmittedTorque(ShaftLoad l)
        => !LoadsByPower ? l.Transmitted : Speed > 0 ? l.Power * 1000 / (Speed * 2 * Math.PI / 60) : 0;

    /// <summary>Torque on the shaft about +x, Nm. Where power enters, the torque pushes the way the shaft turns.</summary>
    public double SignedTorque(ShaftLoad l)
        => l.Kind == ShaftLoadKind.Force ? l.Torque : TransmittedTorque(l) * (l.Delivers == CounterClockwise ? 1 : -1);

    /// <summary>+1 for a left-hand tooth, -1 for a right-hand one, times the sense of the torque: the sign along x of the part of the tooth force that the helix makes.</summary>
    private int HelixSign(ShaftLoad l) => Sign(SignedTorque(l)) * (l.LeftHand ? 1 : -1);

    /// <summary>Math.Sign throws on NaN, and a damaged link can carry one: Validate has to be able to say so.</summary>
    private static int Sign(double v) => v > 0 ? 1 : v < 0 ? -1 : 0;

    /// <summary>The force components as a gear calculation prints them. Zeros while the row is incomplete.</summary>
    public ShaftElementForces ElementForces(ShaftLoad l)
    {
        double tangential = l.Diameter > 0 ? 2000 * TransmittedTorque(l) / l.Diameter : 0;
        double beta = l.HelixAngle * Math.PI / 180;
        double square = tangential * Math.Tan(l.PressureAngle * Math.PI / 180) / Math.Cos(beta), lengthwise = tangential * Math.Tan(beta);
        switch (l.Kind)
        {
            case ShaftLoadKind.Gear:
                return new(tangential, square, lengthwise, 0);
            case ShaftLoadKind.BevelGear:
                // A gear whose pitch surface is tilted by the cone angle. "square" pushes square to
                // the cone, "lengthwise" along the line of the cone that the tooth lies next to.
                double delta = l.ConeAngle * Math.PI / 180;
                double toTip = lengthwise * HelixSign(l) * (l.TipRight ? 1 : -1);
                return new(tangential, square * Math.Cos(delta) + toTip * Math.Sin(delta), square * Math.Sin(delta) - toTip * Math.Cos(delta), 0);
            case ShaftLoadKind.Pulley:
                return l.PullType == ShaftPullType.Known ? new(0, 0, 0, l.SideForce) : new(tangential, 0, 0, PullRatio(l.PullType) * tangential);
            case ShaftLoadKind.Coupling:
                return new(0, 0, 0, l.SideForce);
            default:
                return default;
        }
    }

    /// <summary>
    /// The row as plain forces. With e the direction from the shaft to the contact and t = x × e
    /// the way a positive torque pushes there:
    /// <list type="bullet">
    /// <item>tangential: along t with the sign of the torque;</item>
    /// <item>radial: along -e, because external teeth push each other apart;</item>
    /// <item>axial: the tooth force is square to the tooth. A right-hand tooth runs along
    /// x cos β + t sin β, so its force along x is -tan β times the one along t;</item>
    /// <item>the axial force acts at the pitch radius, which is a couple about the axis.</item>
    /// </list>
    /// A bevel gear is the same with the pitch surface tilted by the cone angle. The hand means the
    /// same screw on it: the tooth forms a right-hand screw whichever way the cone points.
    /// A belt pulls along +e, towards the other pulley, with its strands taken as parallel.
    /// </summary>
    public ShaftLoad Resolve(ShaftLoad l)
    {
        if (l.Kind == ShaftLoadKind.Force) return l;
        // Rounded so that a right angle gives a clean zero and not 1e-16 of the force.
        double angle = l.Direction * Math.PI / 180, ey = Math.Round(Math.Cos(angle), 12), ez = Math.Round(Math.Sin(angle), 12);
        double torque = SignedTorque(l);
        var f = ElementForces(l);
        double along = Sign(torque) * (l.HasTeeth ? f.Tangential : 0), outward = f.Pull - f.Radial;
        double axial = f.Axial * (l.Kind != ShaftLoadKind.BevelGear ? HelixSign(l) : l.TipRight ? -1 : 1), radius = l.Diameter / 2000;
        return new()
        {
            Name = l.Name, Position = l.Position, Mass = l.Mass, Torque = torque,
            ForceY = outward * ey - along * ez,
            ForceZ = outward * ez + along * ey,
            ForceX = axial,
            CoupleY = -axial * radius * ey,
            CoupleZ = -axial * radius * ez
        };
    }

    /// <summary>The loads the last run used, every row as plain forces.</summary>
    private List<ShaftLoad> acting = new();

    // ============ GEOMETRY ============

    /// <summary>Left end of segment i.</summary>
    public double Start(int i) => Segments.Take(i).Sum(s => s.Length);

    /// <summary>At a step this is the smaller of the two: that is where the stress is.</summary>
    public double SmallerDiameterAt(double x)
    {
        double smallest = double.MaxValue, start = 0;
        foreach (var s in Segments)
        {
            if (x >= start - Tiny && x <= start + s.Length + Tiny) smallest = Math.Min(smallest, s.Diameter);
            start += s.Length;
        }
        return smallest == double.MaxValue ? Segments[^1].Diameter : smallest;
    }

    private const double Tiny = 1e-6;

    /// <summary>Where the bore changes, the larger of the two: with the smaller diameter that is the thinnest wall there.</summary>
    public double LargerBoreAt(double x)
    {
        double largest = 0, start = 0;
        foreach (var s in Segments)
        {
            if (x >= start - Tiny && x <= start + s.Length + Tiny) largest = Math.Max(largest, s.Bore);
            start += s.Length;
        }
        return largest;
    }

    /// <summary>
    /// The widest way in for a tool that bores this segment from one of the ends: the narrowest bore between it
    /// and that end. 0 when the shaft is solid somewhere on both sides, infinite for a segment at an end.
    /// </summary>
    private double WayIn(int index)
    {
        static double Narrowest(IEnumerable<ShaftSegment> between) => between.Select(s => s.Bore).DefaultIfEmpty(double.PositiveInfinity).Min();
        return Math.Max(Narrowest(Segments.Take(index)), Narrowest(Segments.Skip(index + 1)));
    }

    /// <summary>Why the bore of a segment cannot be made, or null. The form says so while the shaft is being entered.</summary>
    public string? BoreProblem(int index)
        => Segments[index].Bore > 0 && !(WayIn(index) > 0)
            ? "the bore cannot be made, because the shaft is solid on both sides of it and no tool gets in. Carry it through to one end of the shaft, or enter 0."
            : null;

    /// <summary>The same bore through the whole shaft.</summary>
    public void BoreThrough(double bore)
    {
        foreach (var s in Segments) s.Bore = bore;
    }

    private static double Area(double d, double bore) => Math.PI / 4 * (d * d - bore * bore);
    private static double Inertia(double d, double bore) => Math.PI / 64 * (Math.Pow(d, 4) - Math.Pow(bore, 4));

    /// <summary>What a hole across the shaft leaves of its cross-section.</summary>
    private static double AreaLeft(double d, double bore, double hole)
    {
        // The strip of a circle as wide as the hole.
        double Strip(double circle)
        {
            double r = circle / 2, h = Math.Min(hole / 2, r);
            return r > 0 ? 2 * (h * Math.Sqrt(r * r - h * h) + r * r * Math.Asin(h / r)) : 0;
        }
        return 1 - (Strip(d) - Strip(bore)) / Area(d, bore);
    }

    /// <summary>
    /// Shear coefficient of a round section, Cowper (1966): 0.886 for a solid steel shaft, 0.53
    /// for a thin tube. It follows from the flexure function of the annulus, which was worked
    /// through again for this; the thin tube's 2 (1 + nu) / (4 + 3 nu) is its limit.
    /// </summary>
    public static double ShearCoefficient(double poisson, double boreRatio)
    {
        double m2 = boreRatio * boreRatio, s = (1 + m2) * (1 + m2);
        return 6 * (1 + poisson) * s / ((7 + 6 * poisson) * s + (20 + 12 * poisson) * m2);
    }

    /// <summary>Weight per length, N/mm. Density is kg/m3, so 1e-9 kg/mm3.</summary>
    private double LineWeight(ShaftSegment s) => IncludeWeight ? Area(s.Diameter, s.Bore) * Material.Density * 1e-9 * Gravity : 0;

    // ============ CALCULATE ============

    public void Calculate()
    {
        Follow();
        acting = Loads.Select(Resolve).ToList();
        ShearModulus = Material.ElasticModulus * 1000 / (2 * (1 + Material.PoissonRatio));
        SurfaceFactor = ShaftFatigue.SurfaceFactor(Surface, Material.TensileStrength);
        ReliabilityFactor = ShaftFatigue.ReliabilityFactor(Reliability);
        SpecimenLimit = ShaftFatigue.SpecimenEnduranceLimit(Material.TensileStrength);
        ShaftMass = Segments.Sum(s => Area(s.Diameter, s.Bore) * s.Length) * Material.Density * 1e-9;

        CalculateBeam();
        CalculateSections();
        CalculateRequiredDiameter();
    }

    // ---------- statics ----------

    private double LoadY(ShaftLoad l) => l.ForceY - (IncludeWeight ? l.Mass * Gravity : 0);

    /// <summary>
    /// Bearing forces from the equilibrium of the whole shaft. The force of bearing C, if there
    /// is one, comes from the beam and acts here like one more load.
    /// </summary>
    private List<ShaftReaction> Reactions((double Y, double Z) c)
    {
        // Moments about A, counter-clockwise positive in either plane.
        double span = BearingB - BearingA, armC = (BearingC ?? BearingA) - BearingA;
        double sumY = c.Y, sumZ = c.Z, aboutY = c.Y * armC, aboutZ = c.Z * armC, start = 0;
        foreach (var l in acting)
        {
            sumY += LoadY(l); sumZ += l.ForceZ;
            aboutY += LoadY(l) * (l.Position - BearingA) + l.CoupleY * 1000;
            aboutZ += l.ForceZ * (l.Position - BearingA) + l.CoupleZ * 1000;
        }
        foreach (var s in Segments)
        {
            double w = LineWeight(s) * s.Length;
            sumY -= w;
            aboutY -= w * (start + s.Length / 2 - BearingA);
            start += s.Length;
        }
        double by = -aboutY / span, bz = -aboutZ / span, axial = -acting.Sum(l => l.ForceX);
        double Axial(string name) => name == AxialBearing ? axial : 0;
        return new() { new(-sumY - by, -sumZ - bz, Axial("A")), new(by, bz, Axial("B")), new(c.Y, c.Z, Axial("C")) };
    }

    /// <summary>
    /// Bending moments in Nm in both planes just left or just right of x; sagging in the
    /// direction of the positive axis is positive, so that v'' = M / EI.
    /// </summary>
    public (double Y, double Z) MomentAt(double x, bool right = false)
    {
        double y = 0, z = 0;
        bool Passed(double at) => right ? at <= x + Tiny : at < x - Tiny;
        void Force(double at, double fy, double fz)
        {
            if (Passed(at)) { y += fy * (x - at); z += fz * (x - at); }
        }

        foreach (var b in Bearings) Force(b.Position, b.Reaction.Y, b.Reaction.Z);
        foreach (var l in acting)
        {
            Force(l.Position, LoadY(l), l.ForceZ);
            if (Passed(l.Position)) { y -= l.CoupleY * 1000; z -= l.CoupleZ * 1000; }
        }
        double start = 0;
        foreach (var s in Segments)
        {
            double covered = Math.Clamp(x - start, 0, s.Length);
            y -= LineWeight(s) * covered * (x - start - covered / 2);
            start += s.Length;
        }
        return (y / 1000, z / 1000);
    }

    public double ResultantMomentAt(double x, bool right = false)
    {
        var (y, z) = MomentAt(x, right);
        return Math.Sqrt(y * y + z * z);
    }

    /// <summary>Internal torque in Nm.</summary>
    public double TorqueAt(double x, bool right = false)
        => -acting.Where(l => right ? l.Position <= x + Tiny : l.Position < x - Tiny).Sum(l => l.Torque);

    /// <summary>Internal axial force in N, tension positive.</summary>
    public double AxialAt(double x, bool right = false)
    {
        bool Passed(double at) => right ? at <= x + Tiny : at < x - Tiny;
        double n = -acting.Where(l => Passed(l.Position)).Sum(l => l.ForceX);
        return n - Bearings.Where(b => Passed(b.Position)).Sum(b => b.Reaction.Axial);
    }

    // ---------- deflection, twist, critical speed ----------

    /// <summary>Every position something happens at, with enough nodes between them for a smooth line.</summary>
    private List<double> Mesh()
    {
        double length = TotalLength;
        var fixedPoints = new List<double> { 0, length };
        fixedPoints.AddRange(Supports.Select(s => s.Position));
        double start = 0;
        foreach (var s in Segments) { start += s.Length; fixedPoints.Add(start); }
        fixedPoints.AddRange(acting.Select(l => l.Position));
        fixedPoints.AddRange(Notches.Select(n => n.Position));
        fixedPoints.Sort();

        var x = new List<double>();
        foreach (var p in fixedPoints.Select(p => Math.Clamp(p, 0, length)))
        {
            if (x.Count == 0) { x.Add(p); continue; }
            double from = x[^1], gap = p - from;
            // The two ends of a gap this small are one position; an element that short would
            // only cost accuracy.
            if (gap < length * 1e-7) continue;
            int parts = (int)Math.Ceiling(gap / (length / 80));
            for (int i = 1; i <= parts; i++) x.Add(from + gap * i / parts);
        }
        return x;
    }

    private ShaftSegment SegmentOfElement(double middle)
    {
        double start = 0;
        foreach (var s in Segments)
        {
            start += s.Length;
            if (middle < start) return s;
        }
        return Segments[^1];
    }

    private void CalculateBeam()
    {
        var x = Mesh();
        int n = x.Count, dof = 2 * n;
        int Node(double at) => Enumerable.Range(0, n).MinBy(i => Math.Abs(x[i] - at));
        var supports = Supports.ToList();
        var at = supports.Select(s => 2 * Node(s.Position)).ToList();

        // Symmetric band storage, [row, column - row], half bandwidth 3.
        var k = new double[dof, 4];
        var mass = new double[dof, 4];
        var fy = new double[dof];
        var fz = new double[dof];
        var twist = new double[n];
        double e = Material.ElasticModulus * 1000;

        for (int i = 0; i + 1 < n; i++)
        {
            var segment = SegmentOfElement((x[i] + x[i + 1]) / 2);
            double l = x[i + 1] - x[i], d = segment.Diameter, area = Area(d, segment.Bore), inertia = Inertia(d, segment.Bore);
            // Timoshenko element. p is the shear flexibility over the bending flexibility; with
            // p = 0 both matrices are the Euler-Bernoulli ones. The second unknown at a node is
            // the rotation of the section, which is what a bearing or a gear on it follows.
            double shear = ShearCoefficient(Material.PoissonRatio, segment.Bore / d) * ShearModulus * area;
            double p = 12 * e * inertia / (shear * l * l);
            double ei = e * inertia / (l * l * l * (1 + p));
            double near = (4 + p) * l * l, far = (2 - p) * l * l;
            double[,] ke = { { 12, 6 * l, -12, 6 * l }, { 6 * l, near, -6 * l, far }, { -12, -6 * l, 12, -6 * l }, { 6 * l, far, -6 * l, near } };
            // t/mm x mm: with N, mm and tonnes the eigenvalue is in 1/s2. Translation only: in a
            // turning shaft the gyroscopic effect outweighs the rotary inertia and raises the
            // critical speed, so leaving out both is the safe side.
            double m = area * Material.Density * 1e-12 * l / ((1 + p) * (1 + p));
            double m1 = 13.0 / 35 + p * (7.0 / 10 + p / 3), m2 = (11.0 / 210 + p * (11.0 / 120 + p / 24)) * l;
            double m3 = 9.0 / 70 + p * (3.0 / 10 + p / 6), m4 = (13.0 / 420 + p * (3.0 / 40 + p / 24)) * l;
            double m5 = (1.0 / 105 + p * (1.0 / 60 + p / 120)) * l * l, m6 = (1.0 / 140 + p * (1.0 / 60 + p / 120)) * l * l;
            double[,] me = { { m1, m2, m3, -m4 }, { m2, m5, m4, -m6 }, { m3, m4, m1, -m2 }, { -m4, -m6, -m2, m5 } };
            for (int r = 0; r < 4; r++)
                for (int c = r; c < 4; c++)
                {
                    k[2 * i + r, c - r] += ei * ke[r, c];
                    mass[2 * i + r, c - r] += m * me[r, c];
                }

            double w = LineWeight(segment);
            fy[2 * i] -= w * l / 2; fy[2 * i + 1] -= w * l * l / 12;
            fy[2 * i + 2] -= w * l / 2; fy[2 * i + 3] += w * l * l / 12;

            double polar = 2 * inertia;
            twist[i + 1] = twist[i] + TorqueAt(x[i], right: true) * 1000 * l / (ShearModulus * polar);
        }

        foreach (var load in acting)
        {
            int i = 2 * Node(load.Position);
            fy[i] += LoadY(load); fz[i] += load.ForceZ;
            fy[i + 1] += load.CoupleY * 1000; fz[i + 1] += load.CoupleZ * 1000;
            mass[i, 0] += load.Mass / 1000;
        }

        // Two bearings first. The third is then the force that brings the shaft to where that
        // bearing stands: its force is proportional to the distance the shaft is away from it.
        var (kAll, massAll) = ((double[,])k.Clone(), (double[,])mass.Clone());
        for (int i = 0; i < 2; i++) Hold(k, mass, at[i], supports[i].Stiffness);
        for (int i = 0; i < 2; i++) if (supports[i].Stiffness == null) fy[at[i]] = fz[at[i]] = 0;
        Factorise(k);
        Solve(k, fy);
        Solve(k, fz);

        (double Y, double Z) third = (0, 0);
        double perStep = 0;
        if (supports.Count == 3)
        {
            var unit = new double[dof];
            unit[at[2]] = 1;
            Solve(k, unit);
            double give = unit[at[2]] + (supports[2].Stiffness is { } spring ? 1 / (spring * 1000) : 0);
            double Push(double[] v, double offset)
            {
                double force = (offset - v[at[2]]) / give;
                for (int i = 0; i < dof; i++) v[i] += force * unit[i];
                return force;
            }
            third = (Push(fy, supports[2].OffsetY), Push(fz, supports[2].OffsetZ));
            perStep = MisalignmentStep / give;

            for (int i = 0; i < 3; i++) Hold(kAll, massAll, at[i], supports[i].Stiffness);
            Factorise(kAll);
            (k, mass) = (kAll, massAll);
        }

        Nodes = Enumerable.Range(0, n).Select(i => new ShaftNode(x[i], fy[2 * i], fz[2 * i], fy[2 * i + 1], fz[2 * i + 1], twist[i])).ToList();
        var reactions = Reactions(third);
        double armC = ((BearingC ?? BearingA) - BearingA) / (BearingB - BearingA);
        // How far each bearing's own shift moves C off the line, and equally how much of the force
        // at C it answers with. The bearing that matters most is the one taken to be out of line.
        double[] share = { Math.Abs(1 - armC), Math.Abs(armC), 1 };
        Bearings = supports.Select((s, i) => s with { Reaction = reactions[i], Node = Nodes[at[i] / 2], MisalignmentForce = perStep * share.Max() * share[i] }).ToList();
        MaxDeflection = Nodes.MaxBy(p => p.Deflection);
        TotalTwist = twist.Max() - twist.Min();
        CriticalSpeed = LowestFrequency(k, mass) * 60 / (2 * Math.PI);

        (MaxMoment, MaxMomentPosition) = Nodes
            .SelectMany(p => new[] { (ResultantMomentAt(p.X), p.X), (ResultantMomentAt(p.X, true), p.X) })
            .MaxBy(p => p.Item1);
        MaxTorque = Nodes.Max(p => Math.Abs(TorqueAt(p.X, true)));
    }

    /// <summary>A bearing holds the shaft radially, rigidly or as a spring, and lets it tilt.</summary>
    private static void Hold(double[,] k, double[,] mass, int s, double? stiffness)
    {
        if (stiffness is { } spring) { k[s, 0] += spring * 1000; return; }
        for (int j = 0; j < 4; j++)
        {
            k[s, j] = mass[s, j] = 0;
            if (s - j >= 0) k[s - j, j] = mass[s - j, j] = 0;
        }
        k[s, 0] = 1;
    }

    /// <summary>
    /// A larger diameter shrinks the deflection predictably only while the bearing forces stay as
    /// they are. With three bearings that give way or stand out of line it shifts them as well.
    /// </summary>
    public bool ForcesFollowTheDiameter => BearingC != null && Supports.Any(s => s.Stiffness != null || s.OffsetY != 0 || s.OffsetZ != 0);

    /// <summary>
    /// What the give of the bearings alone does: the straight line through the two bearing
    /// centres. The rest of the deflection is the shaft's own, which a larger diameter reduces.
    /// </summary>
    private (double Y, double Z) BearingLineAt(double x)
    {
        double t = (x - BearingA) / (BearingB - BearingA);
        return (NodeA.DeflectionY + t * (NodeB.DeflectionY - NodeA.DeflectionY), NodeA.DeflectionZ + t * (NodeB.DeflectionZ - NodeA.DeflectionZ));
    }

    /// <summary>
    /// How much larger all diameters have to be, roughly, for the shaft's own part of a value to
    /// shrink until the whole fits its limit. Null when the bearings alone use the limit up.
    /// </summary>
    private static double? Growth(double y, double z, double lineY, double lineZ, double limit)
    {
        double left = limit - Math.Sqrt(lineY * lineY + lineZ * lineZ);
        return left > 0 ? Math.Max(1, Math.Pow(Math.Sqrt((y - lineY) * (y - lineY) + (z - lineZ) * (z - lineZ)) / left, 0.25)) : null;
    }

    public double? GrowthForDeflection(double limit)
    {
        var (y, z) = BearingLineAt(MaxDeflection.X);
        return Growth(MaxDeflection.DeflectionY, MaxDeflection.DeflectionZ, y, z, limit);
    }

    public double? GrowthForSlope(ShaftNode bearing, double limit)
    {
        double span = BearingB - BearingA;
        return Growth(bearing.SlopeY, bearing.SlopeZ, (NodeB.DeflectionY - NodeA.DeflectionY) / span, (NodeB.DeflectionZ - NodeA.DeflectionZ) / span, limit);
    }

    /// <summary>L D L^T in place, band width 3.</summary>
    private static void Factorise(double[,] k)
    {
        int n = k.GetLength(0);
        for (int i = 0; i < n; i++)
            for (int r = 1; r < 4 && i + r < n; r++)
            {
                double factor = k[i, r] / k[i, 0];
                if (factor == 0) continue;
                for (int c = r; c < 4 && i + c < n; c++) k[i + r, c - r] -= factor * k[i, c];
            }
        for (int i = 0; i < n; i++)
            for (int r = 1; r < 4; r++) k[i, r] /= k[i, 0];
    }

    private static void Solve(double[,] ldl, double[] f)
    {
        int n = f.Length;
        for (int i = 0; i < n; i++)
            for (int r = 1; r < 4 && i + r < n; r++) f[i + r] -= ldl[i, r] * f[i];
        for (int i = 0; i < n; i++) f[i] /= ldl[i, 0];
        for (int i = n - 1; i >= 0; i--)
            for (int r = 1; r < 4 && i + r < n; r++) f[i] -= ldl[i, r] * f[i + r];
    }

    /// <summary>Lowest natural frequency of bending, rad/s, by inverse iteration.</summary>
    private static double LowestFrequency(double[,] ldl, double[,] mass)
    {
        int n = ldl.GetLength(0);
        double[] Times(double[] v)
        {
            var r = new double[n];
            for (int i = 0; i < n; i++)
            {
                r[i] += mass[i, 0] * v[i];
                for (int c = 1; c < 4 && i + c < n; c++) { r[i] += mass[i, c] * v[i + c]; r[i + c] += mass[i, c] * v[i]; }
            }
            return r;
        }

        // Deliberately lopsided, so that it is not orthogonal to a symmetric or an antisymmetric mode.
        var u = new double[n];
        for (int i = 0; i < n; i += 2) u[i] = 1 + i / (double)n;
        double previous = 0;
        for (int iteration = 0; iteration < 5000; iteration++)
        {
            var next = Times(u);
            double uMu = u.Zip(next, (p, q) => p * q).Sum();
            Solve(ldl, next);
            double uMv = Times(u).Zip(next, (p, q) => p * q).Sum();
            if (!(uMv > 0) || !(uMu > 0)) return 0;
            double eigenvalue = uMu / uMv;
            double scale = next.Max(Math.Abs);
            u = next.Select(v => v / scale).ToArray();
            if (Math.Abs(eigenvalue - previous) < 1e-11 * eigenvalue) return Math.Sqrt(eigenvalue);
            previous = eigenvalue;
        }
        return Math.Sqrt(previous);
    }

    // ---------- strength ----------

    private void CalculateSections()
    {
        Sections = new();
        double start = 0;
        for (int i = 0; i + 1 < Segments.Count; i++)
        {
            start += Segments[i].Length;
            double left = Segments[i].Diameter, right = Segments[i + 1].Diameter;
            if (left == right) continue;
            double d = Math.Min(left, right), large = Math.Max(left, right), r = Segments[i].FilletRadius;
            var (kt, kts, ktAxial) = ShaftFatigue.ShoulderFillet(large, d, r);
            Sections.Add(At($"Shoulder {i + 1}/{i + 2}", start, d, large, r, kt, kts, ktAxial));
        }

        for (int i = 0; i < Notches.Count; i++)
        {
            var notch = Notches[i];
            double d = SmallerDiameterAt(notch.Position);
            Sections.Add(notch.Type switch
            {
                // Shigley's figures for an end-milled keyseat at r/d = 0.02, on the full round section.
                ShaftNotchType.Keyway => At($"Keyway, notch {i + 1}", notch.Position, d, 0, 0.02 * d, 2.14, 3.0, 2.14),
                ShaftNotchType.RetainingRing => At($"Ring groove, notch {i + 1}", notch.Position, notch.RootDiameter, 0, notch.Radius, 5.0, 3.0, 5.0),
                ShaftNotchType.TransverseHole => HoleAt($"Transverse hole, notch {i + 1}", notch.Position, d, notch.HoleDiameter),
                _ => At($"Notch {i + 1}", notch.Position, notch.RootDiameter > 0 ? notch.RootDiameter : d, 0, notch.Radius, notch.Kt, notch.Kts, notch.Kt)
            });
        }

        // The smooth shaft at its worst point, so that a shaft without a notch is still checked.
        Sections.Add(Nodes
            .Select(p => At("Smooth shaft, highest stress", p.X, SmallerDiameterAt(p.X), 0, 0, 1, 1, 1))
            .MinBy(s => Math.Min(s.FatigueSafety, s.YieldSafety))!);
        Sections = Sections.OrderBy(s => s.Position).ToList();
    }

    /// <summary>A section with the larger of the loads on its two sides, checked.</summary>
    private ShaftSection At(string name, double x, double d, double large, double r, double kt, double kts, double ktAxial,
        double hole = 0, double bendingShare = 1, double torsionShare = 1, double areaShare = 1)
    {
        double Larger(Func<bool, double> f) => Math.Abs(f(false)) >= Math.Abs(f(true)) ? f(false) : f(true);
        var section = new ShaftSection
        {
            Name = name, Position = x, Diameter = d, LargeDiameter = large, Radius = r, Kt = kt, Kts = kts, KtAxial = ktAxial,
            Bore = LargerBoreAt(x), HoleDiameter = hole, BendingShare = bendingShare, TorsionShare = torsionShare, AreaShare = areaShare,
            Moment = Larger(side => ResultantMomentAt(x, side)),
            Torque = Larger(side => TorqueAt(x, side)),
            AxialForce = Larger(side => AxialAt(x, side))
        };
        Check(section, d, r, section.Bore);
        return section;
    }

    /// <summary>
    /// The axial force has no table of its own: 3, a small hole in a wide plate, on the area that is left.
    /// </summary>
    private ShaftSection HoleAt(string name, double x, double d, double hole)
    {
        double bore = LargerBoreAt(x);
        var (kt, kts, bending, torsion) = ShaftFatigue.TransverseHole(hole / d, bore / d);
        return At(name, x, d, 0, hole / 2, kt, kts * ShaftFatigue.HoleEdgeInTorsion, 3, hole, bending, torsion, AreaLeft(d, bore, hole));
    }

    private void Check(ShaftSection s, double d, double r, double bore)
    {
        double sut = Material.TensileStrength, sy = Material.YieldStrength;
        double w = Inertia(d, bore) / (d / 2);

        s.BendingStress = s.Moment * 1000 / (w * s.BendingShare);
        s.TorsionStress = Math.Abs(s.Torque) * 1000 / (2 * w * s.TorsionShare);
        s.AxialStress = s.AxialForce / (Area(d, bore) * s.AreaShare);

        s.Q = ShaftFatigue.NotchSensitivity(sut, r, torsion: false);
        s.Qs = ShaftFatigue.NotchSensitivity(sut, r, torsion: true);
        s.Kf = ShaftFatigue.FatigueNotchFactor(s.Kt, s.Q);
        s.Kfs = ShaftFatigue.FatigueNotchFactor(s.Kts, s.Qs);
        s.KfAxial = ShaftFatigue.FatigueNotchFactor(s.KtAxial, s.Q);

        s.SizeFactor = ShaftFatigue.SizeFactor(d);
        s.EnduranceLimit = SurfaceFactor * s.SizeFactor * ReliabilityFactor * SpecimenLimit;

        // Bending turns with the shaft, so it is fully reversed. The axial force stands still.
        // Compression is not credited: its size is taken, as if it were tension.
        var (amplitude, mean) = TorqueCycle switch
        {
            ShaftTorqueCycle.Pulsating => (0.5, 0.5),
            ShaftTorqueCycle.Reversing => (1.0, 0.0),
            _ => (0.0, 1.0)
        };
        double bending = s.Kf * s.BendingStress, torsion = s.Kfs * s.TorsionStress, axial = s.KfAxial * Math.Abs(s.AxialStress);
        static double VonMises(double sigma, double tau) => Math.Sqrt(sigma * sigma + 3 * tau * tau);

        s.Alternating = VonMises(bending, amplitude * torsion);
        s.Midrange = VonMises(axial, mean * torsion);
        s.Maximum = OverloadFactor * VonMises(bending + axial, torsion);

        s.FatigueSafety = ShaftFatigue.Goodman(s.Alternating, s.Midrange, s.EnduranceLimit, sut);
        s.GerberSafety = ShaftFatigue.Gerber(s.Alternating, s.Midrange, s.EnduranceLimit, sut);
        s.AsmeEllipticSafety = ShaftFatigue.AsmeElliptic(s.Alternating, s.Midrange, s.EnduranceLimit, sy);
        s.SoderbergSafety = ShaftFatigue.Soderberg(s.Alternating, s.Midrange, s.EnduranceLimit, sy);
        s.YieldSafety = s.Maximum > 0 ? sy / s.Maximum : ShaftFatigue.Unlimited;
    }

    /// <summary>
    /// Scales the governing section, fillet, bore and hole included, until it just reaches the target.
    /// The loads stay, so K_t does too; the size factor and the notch sensitivity follow.
    /// </summary>
    private void CalculateRequiredDiameter()
    {
        var g = Governing;
        if (!double.IsFinite(MinimumSafety)) { RequiredDiameter = null; return; }

        double Safety(double scale)
        {
            var trial = new ShaftSection { Moment = g.Moment, Torque = g.Torque, AxialForce = g.AxialForce, Kt = g.Kt, Kts = g.Kts, KtAxial = g.KtAxial, BendingShare = g.BendingShare, TorsionShare = g.TorsionShare, AreaShare = g.AreaShare };
            Check(trial, g.Diameter * scale, g.Radius * scale, g.Bore * scale);
            return Math.Min(trial.FatigueSafety, trial.YieldSafety);
        }

        double low = 0.02, high = 50;
        if (Safety(high) < TargetSafety) { RequiredDiameter = null; return; }
        for (int i = 0; i < 80; i++)
        {
            double middle = Math.Sqrt(low * high);
            if (Safety(middle) < TargetSafety) low = middle; else high = middle;
        }
        RequiredDiameter = g.Diameter * high;
    }

    // ============ FINDINGS AND LIMITS OF THE RESULT ============

    /// <summary>The critical speed should be at least twice the running speed.</summary>
    public const double WantedSpeedRatio = 2;
    /// <summary>Within this distance of the critical speed the shaft is taken to be in resonance.</summary>
    public const double ResonanceBand = 1.25;

    public bool InResonance => SpeedRatio is { } r && r < ResonanceBand && r > 1 / ResonanceBand;

    private static string Text(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>
    /// Everything that keeps the verdict from being a plain OK. A check that is only coloured in
    /// a table row is one the reader can miss, so each of them has to appear here.
    /// </summary>
    public IEnumerable<ShaftFinding> Findings()
    {
        foreach (var (s, n, what) in new[] { (GoverningFatigue, GoverningFatigue.FatigueSafety, "fatigue"), (GoverningYield, GoverningYield.YieldSafety, "yield") })
        {
            if (n < 1) yield return new(true, $"The safety factor against {what} is {Text(n, "0.00")} at {s.Name} (x = {Text(s.Position, "0.#")} mm).");
            else if (n < TargetSafety) yield return new(false, $"The safety factor against {what} is {Text(n, "0.00")} at {s.Name} (x = {Text(s.Position, "0.#")} mm), below the target of {Text(TargetSafety, "0.##")}.");
        }
        foreach (var (name, node, type) in Bearings.Select(b => (b.Name, b.Node, b.Type)))
        {
            var (low, high) = SlopeRange(type);
            if (node.Slope > high) yield return new(true, $"Bearing {name} is tilted by {Text(node.Slope * 1000, "0.00")} mrad, more than the {Text(high * 1000, "0.0")} mrad this type usually takes.");
            else if (node.Slope > low) yield return new(false, $"Bearing {name} is tilted by {Text(node.Slope * 1000, "0.00")} mrad, inside the {Text(low * 1000, "0.0")} to {Text(high * 1000, "0.0")} mrad where the bearing maker decides.");
        }
        if (AllowableDeflection is { } y && MaxDeflection.Deflection > y)
            yield return new(true, $"The largest deflection is {Text(MaxDeflection.Deflection, "0.0000")} mm and {Text(y, "0.0000")} mm is allowed.");
        if (SpeedRatio is { } ratio && ratio < WantedSpeedRatio)
            yield return InResonance
                ? new(true, $"The shaft runs at {Text(Speed, "0")} rpm, too close to its critical speed of {Text(CriticalSpeed, "0")} rpm.")
                : ratio > 1
                    ? new(false, $"The critical speed is {Text(ratio, "0.00")} times the running speed. At least {Text(WantedSpeedRatio, "0")} times is usual.")
                    : new(false, $"The shaft runs above its first critical speed of {Text(CriticalSpeed, "0")} rpm and passes through it on every start and stop.");
        if (AlignmentShare is > AlignmentLimit and var share)
            yield return new(false, $"The bearing forces depend strongly on the alignment. If one bearing stands {Text(MisalignmentStep, "0.00")} mm out of line, a bearing force changes by {Text(Bearings.Max(b => b.MisalignmentForce), "0")} N, which is {Text(share * 100, "0")} % of the largest one.");
        if (OutsideRange().Any())
            yield return new(false, "Part of the calculation lies outside the range its equations were made for; the notes at the end name it.");
    }

    /// <summary>Above this share the bearing forces of a shaft on three bearings are not to be relied on without the real alignment.</summary>
    public const double AlignmentLimit = 0.25;

    /// <summary>Force from <see cref="MisalignmentStep"/> of misalignment over the largest bearing force; 0 with two bearings.</summary>
    public double AlignmentShare
        => Bearings.Select(b => b.Reaction.Radial).DefaultIfEmpty(0).Max() is > 0 and var largest ? Bearings.Max(b => b.MisalignmentForce) / largest : 0;

    /// <summary>What was calculated with an equation used beyond its range.</summary>
    public IEnumerable<string> OutsideRange()
    {
        double sut = Material.TensileStrength;
        if (sut < ShaftFatigue.NeuberMinSut || sut > ShaftFatigue.NeuberMaxSut)
            yield return $"The notch sensitivity equation covers tensile strengths from {Text(ShaftFatigue.NeuberMinSut, "0")} to {Text(ShaftFatigue.NeuberMaxSut, "0")} MPa. The material has {Text(sut, "0")} MPa, so the nearer end was used.";
        foreach (var s in Sections)
        {
            if (s.Diameter > ShaftFatigue.SizeFactorMaxDiameter)
                yield return $"{s.Name}: the size factor equation ends at {Text(ShaftFatigue.SizeFactorMaxDiameter, "0")} mm and was carried on to {Text(s.Diameter, "0.#")} mm.";
            if (StepRatio(s) > ShaftFatigue.FilletMaxRatio)
                yield return $"{s.Name}: the step is {Text(StepRatio(s), "0.#")} times as high as its fillet radius. The equations end at {Text(ShaftFatigue.FilletMaxRatio, "0")}, so the stress concentration is an estimate. A larger radius would help.";
        }
    }

    /// <summary>Bearing distance over largest diameter below which the give of the bearings is worth a warning.</summary>
    private const double StiffShaftRatio = 10;

    private static double StepRatio(ShaftSection s) => s.IsShoulder ? (s.LargeDiameter - s.Diameter) / 2 / s.Radius : 0;

    /// <summary>Simplifications that this shaft in particular runs into.</summary>
    public IEnumerable<string> Remarks()
    {
        foreach (var s in Sections.Where(s => StepRatio(s) is > ShaftFatigue.FilletTorsionMaxRatio and <= ShaftFatigue.FilletMaxRatio))
            yield return $"{s.Name}: the step is {Text(StepRatio(s), "0.#")} times as high as its fillet radius. The torsion equation is stated up to {Text(ShaftFatigue.FilletTorsionMaxRatio, "0")} and was carried on. Against the values of Shigley's Table 7-1 that came out on the safe side.";
        if (TorqueCycle == ShaftTorqueCycle.Reversing && Loads.Any(l => l.HasTeeth || l.Kind == ShaftLoadKind.Pulley))
            yield return "The torque reverses, and the tooth forces turn round with it. The bending here is the one for the rotation entered. Run the calculation for the other rotation as well and take the lower safety factor.";
        if (Bearings.Any(b => b.Name == AxialBearing && b.Type == ShaftBearingType.CylindricalRoller) && Math.Abs(AxialReaction) >= 0.5)
            yield return $"Bearing {AxialBearing} is a cylindrical roller bearing and has to take an axial force of {Text(Math.Abs(AxialReaction), "0")} N. The common types N and NU carry none.";
        // A transverse hole is the one notch whose factors know the bore.
        if (Sections.Any(s => s.Bore > 0 && s.HoleDiameter == 0 && s.Kt > 1))
            yield return "The stress concentration factors of steps, keyways and grooves are those of a solid shaft. A bore changes them little while it stays small against the diameter.";
        var boreSteps = Enumerable.Range(1, Segments.Count - 1).Where(i => Segments[i].Bore != Segments[i - 1].Bore).ToList();
        if (boreSteps.Count > 0)
            yield return $"The bore changes at x = {string.Join(", ", boreSteps.Select(i => Text(Start(i), "0.#")))} mm. The section there is taken with the larger bore, but the corner inside the bore gets no stress concentration of its own. Keep it well rounded, or add it as another notch with your own K_t.";
        var recesses = Enumerable.Range(0, Segments.Count).Where(i => Segments[i].Bore > WayIn(i)).Select(i => $"{i + 1}").ToList();
        if (recesses.Count > 0)
            yield return $"The bore of segment {string.Join(", ", recesses)} is wider than the way in from either end. It takes a boring tool that reaches through the narrower bore, so check that it can be made.";
        if (Notches.Any(n => n.Type == ShaftNotchType.TransverseHole))
            yield return "The transverse hole is taken as drilled right through, at the angle where it hurts most. A hole that ends in the bore or inside the shaft is normally no worse than that. Its edges have to be deburred and rounded; cross holes that meet inside the shaft, or a tight pin in the hole, are not covered.";
        foreach (var hole in Sections.Where(s => s.HoleDiameter > 0))
            if (Sections.Where(s => s != hole && s.Kt > 1 && Math.Abs(s.Position - hole.Position) < hole.Diameter / 2).MinBy(s => Math.Abs(s.Position - hole.Position)) is { } near)
                yield return $"{hole.Name} is only {Text(Math.Abs(near.Position - hole.Position), "0.#")} mm from {near.Name}. Each is checked on its own, but two notches that meet are worse than either of them. Move the hole away if you can.";

        if (BearingC != null)
            yield return "With three bearings the bearing forces depend on the stiffness of the shaft. After changing a diameter, run the calculation again; the diameter suggested for strength assumes that the forces stay.";

        var places = Supports.Select(s => s.Position).Order().ToList();
        double slender = places.Zip(places.Skip(1), (left, right) => right - left).Min() / Segments.Max(s => s.Diameter);
        var rigid = Supports.Where(s => s.Stiffness == null).Select(s => s.Name).ToList();
        if (slender < StiffShaftRatio && rigid.Count > 0)
        {
            string taken = rigid.Count == Supports.Count() ? "They are" : rigid.Count == 1 ? $"Bearing {rigid[0]} is" : $"Bearings {string.Join(" and ", rigid)} are";
            yield return $"The shaft is short and stiff: the bearing distance is {Text(slender, "0.#")} times the largest diameter. In such a shaft the bearings and the housing can give way as much as the shaft bends. {taken} taken as rigid here, so expect more deflection and a lower critical speed than shown{(BearingC != null ? ", and other bearing forces" : "")}, or enter the bearing stiffness.";
        }
    }

    // ============ EXAMPLE ============

    /// <summary>An intermediate shaft with two spur gears, the page's own example and the one its text quotes.</summary>
    public static ShaftEngine Example() => new()
    {
        Segments =
        {
            new() { Length = 25, Diameter = 25, FilletRadius = 1 },
            new() { Length = 50, Diameter = 32, FilletRadius = 1.6 },
            new() { Length = 80, Diameter = 40, FilletRadius = 1.6 },
            new() { Length = 45, Diameter = 32, FilletRadius = 1 },
            new() { Length = 20, Diameter = 25, FilletRadius = 1 }
        },
        BearingA = 10, BearingB = 210,
        Loads =
        {
            new() { Kind = ShaftLoadKind.Gear, Name = "Gear 2", Position = 50, Transmitted = 150, Diameter = 150, Mass = 3.2 },
            new() { Kind = ShaftLoadKind.Gear, Name = "Pinion 3", Position = 178, Transmitted = 150, Diameter = 70, Delivers = true, Mass = 0.7 }
        },
        Notches =
        {
            new() { Type = ShaftNotchType.Keyway, Position = 50 },
            new() { Type = ShaftNotchType.Keyway, Position = 178 }
        },
        Speed = 750
    };
}
