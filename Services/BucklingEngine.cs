using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

public enum BucklingLevel { Ok, Warn, Fail }

/// <summary>How the two ends are held. The names travel in shared links.</summary>
public enum ColumnEnds { Pinned, FixedFree, FixedPinned, FixedPinnedIdeal, FixedFixed, FixedFixedIdeal, Own }

/// <summary>Buckling about one axis of the section.</summary>
public class ColumnAxis
{
    // Inputs
    public ColumnEnds Ends { get; set; } = ColumnEnds.Pinned;
    public double OwnFactor { get; set; } = 1;               // effective length / length
    public double Length { get; set; }                       // mm

    // Results
    public string Name { get; set; } = "";                   // x or y; u or v on an angle
    public double Inertia { get; set; }                      // mm⁴
    public double Radius { get; set; }                       // mm, radius of gyration
    public double EffectiveLength { get; set; }              // mm
    public double Slenderness { get; set; }
    public bool IsEuler { get; set; }
    public double CriticalStress { get; set; }               // MPa
    public double CriticalLoad { get; set; }                 // N
    public double EulerLoad { get; set; }                    // N, also where Johnson counts
    public double Offset { get; set; }                       // mm, of the load, bending about this axis
    /// <summary>Sideways movement of the middle under the load, mm. NaN at and above the Euler load.</summary>
    public double Deflection { get; set; }

    /// <summary>
    /// Shigley's end-condition constant C; the effective length is L/√C. A fixed end always gives a little,
    /// so the values for practice are below the ideal ones.
    /// </summary>
    public static double EndConstant(ColumnEnds ends) => ends switch
    {
        ColumnEnds.FixedFree => 0.25,
        ColumnEnds.FixedPinned or ColumnEnds.FixedFixed => 1.2,
        ColumnEnds.FixedPinnedIdeal => 2,
        ColumnEnds.FixedFixedIdeal => 4,
        _ => 1
    };

    /// <summary>Effective length / length.</summary>
    public double LengthFactor => Ends == ColumnEnds.Own ? OwnFactor : 1 / Math.Sqrt(EndConstant(Ends));
}

/// <summary>One way to fail: the load at which it happens and the safety against it.</summary>
public sealed record BucklingLimit(string Name, string Symbol, double Load, double Safety, BucklingLevel Level, string Text);

/// <summary>
/// A straight bar under a compressive force: Euler above and Johnson below the slenderness at which the critical
/// stress is half the yield strength, and the secant formula for a load beside the centroid (Shigley, Mechanical
/// Engineering Design, 4-11 to 4-14). Properties of the section come from <see cref="MomentOfInertiaEngine"/>.
/// Added to that: thin walls that buckle on their own.
/// </summary>
public class BucklingEngine
{
    // ============ INPUT PARAMETERS ============

    public MomentOfInertiaEngine Section { get; set; } = new();
    public Material Material { get; set; } = new();
    /// <summary>Bending about the lying axis x (0) and about the standing axis y (1).</summary>
    public ColumnAxis[] Axes { get; } = { new(), new() };
    public double Length { get; set; }                       // mm
    /// <summary>Between supports against bending about y, when there are more of them. 0 = as x.</summary>
    public double LengthY { get; set; }
    public bool SameEnds { get; set; } = true;
    public double Force { get; set; }                        // kN
    public double EccentricityX { get; set; }                // mm, load to the right of the centroid
    public double EccentricityY { get; set; }                // mm, load above it
    public double RequiredSafety { get; set; } = 3;

    // ============ CALCULATED VALUES ============

    public double Area => Section.Area;
    /// <summary>Slenderness at which Johnson's curve meets Euler's.</summary>
    public double TransitionSlenderness { get; private set; }
    /// <summary>The axis it buckles about. A round bar has no weaker one and follows the offset of the load.</summary>
    public ColumnAxis Weak
    {
        get
        {
            var (a, b) = (Axes[0], Axes[1]);
            if (Math.Abs(a.CriticalLoad - b.CriticalLoad) < 1e-6 * a.CriticalLoad) return Math.Abs(b.Offset) > Math.Abs(a.Offset) ? b : a;
            return a.CriticalLoad < b.CriticalLoad ? a : b;
        }
    }
    public bool IsEccentric => EccentricityX != 0 || EccentricityY != 0;
    /// <summary>Largest stress in the middle under the load, MPa. NaN at and above the Euler load.</summary>
    public double LargestStress { get; private set; }
    /// <summary>Critical stress of the thinnest wall, MPa; 0 where the section has no walls.</summary>
    public double WallStress { get; private set; }
    public string WallName { get; private set; } = "";
    /// <summary>That stress brought below the yield strength in the way Johnson does it for the bar, MPa.</summary>
    public double WallLimit => WallStress < Yield / 2 ? WallStress : Yield * (1 - Yield / (4 * WallStress));
    /// <summary>Width / thickness of that wall, or radius / thickness of a tube.</summary>
    public double WallRatio { get; private set; }

    public List<BucklingLimit> Limits { get; } = new();
    public BucklingLimit Governing => Limits.MinBy(l => l.Load)!;
    public List<string> Remarks { get; } = new();
    public double LargestForce => Governing.Load / RequiredSafety / 1000;    // kN
    /// <summary>Largest length with the safety needed, mm; 0 when even a short bar is too weak.</summary>
    public double LargestLength { get; private set; }
    /// <summary>By how much every dimension of the section has to grow, or may shrink, for just the safety needed.</summary>
    public double SizeFactor { get; private set; }

    /// <summary>x and y are no principal axes on an angle, which buckles about u and v.</summary>
    public bool IsAngle => Section.SelectedShape == ShapeType.LSection;

    // ============ VALIDATION ============

    public List<string> Validate()
    {
        Section.Density = 7850;
        Section.Length = 1000;                               // both only for the mass, which is not used here
        var m = Section.Validate();
        Positive(Length, "Length", "mm", 1e6);
        if (LengthY != 0) Positive(LengthY, "Free length against bending about y", "mm", 1e6);
        foreach (var a in SameEnds ? Axes.Take(1) : Axes)
            if (a.Ends == ColumnEnds.Own && !(a.OwnFactor is >= 0.5 and <= 10)) { m.Add("The factor for the effective length must be from 0.5 to 10. Two ideally fixed ends give 0.5."); break; }
        Positive(Force, "Compressive force", "kN", 1e7);
        if (!(Math.Abs(EccentricityX) <= 1e5) || !(Math.Abs(EccentricityY) <= 1e5)) m.Add("The offset of the load must be from −100000 to 100000 mm.");
        if (!(RequiredSafety is >= 1 and <= 100)) m.Add("The safety needed must be from 1 to 100.");
        if (!(Material.YieldStrength > 0 && Material.ElasticModulus > 0)) m.Add("Select a material with a yield strength and an elastic modulus.");
        return m;

        void Positive(double v, string name, string unit, double max)
        {
            if (!(v > 0) || v > max) m.Add($"{name} must be above 0 and at most {max:0} {unit}.");
        }
    }

    // ============ MAIN CALCULATION METHOD ============

    private double E => Material.ElasticModulus * 1000;      // MPa
    private double Yield => Material.YieldStrength;

    public void Calculate()
    {
        Section.Calculate();
        CalculateAxes();
        CalculateWalls();
        BuildLimits();
        FindRemarks();
        FindSizes();
    }

    private void CalculateAxes()
    {
        TransitionSlenderness = Math.Sqrt(2 * Math.PI * Math.PI * E / Yield);
        var (x, y) = (Axes[0], Axes[1]);
        if (SameEnds) (y.Ends, y.OwnFactor) = (x.Ends, x.OwnFactor);
        x.Length = Length;
        y.Length = LengthY > 0 ? LengthY : Length;
        (x.EffectiveLength, y.EffectiveLength) = (x.Length * x.LengthFactor, y.Length * y.LengthFactor);

        if (IsAngle)
        {
            // It leans over about v whatever holds it along x or y, so the longer of the two lengths counts for both.
            x.EffectiveLength = y.EffectiveLength = Math.Max(x.EffectiveLength, y.EffectiveLength);
            (x.Name, y.Name, x.Inertia, y.Inertia) = ("u", "v", Section.IuPrincipal, Section.IvPrincipal);
            var (ex, ey) = Turn(EccentricityX, EccentricityY);
            (x.Offset, y.Offset) = (ey, ex);
        }
        else
        {
            (x.Name, y.Name, x.Inertia, y.Inertia) = ("x", "y", Section.Ix, Section.Iy);
            (x.Offset, y.Offset) = (EccentricityY, EccentricityX);
        }

        foreach (var a in Axes)
        {
            a.Radius = Math.Sqrt(a.Inertia / Area);
            a.Slenderness = a.EffectiveLength / a.Radius;
            a.IsEuler = a.Slenderness > TransitionSlenderness;
            a.EulerLoad = Math.PI * Math.PI * E * Area / (a.Slenderness * a.Slenderness);
            a.CriticalStress = CriticalStress(a.Slenderness, Yield, E);
            a.CriticalLoad = a.CriticalStress * Area;
            a.Deflection = Math.Abs(a.Offset) * (Growth(a, Force * 1000) - 1);
        }
        LargestStress = StressAt(Force * 1000);
    }

    /// <summary>Euler above the transition slenderness, Johnson's parabola below it. The two meet at half the yield strength.</summary>
    public static double CriticalStress(double slenderness, double yield, double e)
        => slenderness * slenderness > 2 * Math.PI * Math.PI * e / yield
            ? Math.PI * Math.PI * e / (slenderness * slenderness)
            : yield - Math.Pow(yield * slenderness / (2 * Math.PI), 2) / e;

    // ============ LOAD BESIDE THE CENTROID ============

    /// <summary>The factor by which the offset has grown in the middle of the bar: sec(π/2 · √(P/P_E)).</summary>
    private static double Growth(ColumnAxis a, double load)
        => load < a.EulerLoad ? 1 / Math.Cos(Math.PI / 2 * Math.Sqrt(load / a.EulerLoad)) : double.NaN;

    /// <summary>
    /// Largest stress in the middle of the bar, compression or tension: P/A and the bending about both axes, each
    /// with its own growth, at the corner of the section where they add up most.
    /// </summary>
    public double StressAt(double load)
    {
        double m1 = Moment(Axes[0]), m2 = Moment(Axes[1]);
        if (double.IsNaN(m1) || double.IsNaN(m2)) return double.NaN;
        if (Section.SelectedShape is ShapeType.Circle or ShapeType.HollowCircle)
            return load / Area + double.Hypot(m1, m2) * Section.Diameter / 2 / Axes[0].Inertia;
        return Corners().Max(c => Math.Abs(load / Area + m1 * c.V / Axes[0].Inertia + m2 * c.U / Axes[1].Inertia));

        double Moment(ColumnAxis a) => a.Offset == 0 ? (load < a.EulerLoad ? 0 : double.NaN) : load * a.Offset * Growth(a, load);
    }

    /// <summary>A point of an angle, from x and y to its principal axes.</summary>
    private (double U, double V) Turn(double x, double y)
    {
        if (!IsAngle) return (x, y);
        double a = Section.PrincipalAngle * Math.PI / 180;
        return (x * Math.Cos(a) + y * Math.Sin(a), -x * Math.Sin(a) + y * Math.Cos(a));
    }

    /// <summary>The outer corners of the section, from its centroid, along its principal axes.</summary>
    public IEnumerable<(double U, double V)> Corners()
    {
        double l = -Section.DistanceToLeftFiber, r = Section.DistanceToRightFiber, b = -Section.DistanceToBottomFiber, t = Section.DistanceToTopFiber;
        double half = Section.TStemThickness / 2, leg = Section.LegThickness;
        var points = Section.SelectedShape switch
        {
            // The flange of the T is on top, the corner of the angle at the lower left.
            ShapeType.TSection => new[] { (l, t), (r, t), (l, t - Section.TFlangeThickness), (r, t - Section.TFlangeThickness), (-half, b), (half, b) },
            ShapeType.LSection => new[] { (l, b), (r, b), (r, b + leg), (l + leg, t), (l, t) },
            _ => new[] { (l, b), (r, b), (r, t), (l, t) }
        };
        return points.Select(p => Turn(p.Item1, p.Item2));
    }

    /// <summary>The load at which the edge of the section begins to yield. The stress grows faster than the load, so it is found by halving.</summary>
    private double YieldLoad()
    {
        double low = 0, high = Math.Min(Yield * Area, Axes.Min(a => a.EulerLoad));
        for (var i = 0; i < 80; i++)
        {
            var middle = (low + high) / 2;
            if (StressAt(middle) <= Yield) low = middle; else high = middle;
        }
        return low;
    }

    // ============ THIN WALLS ============

    /// <summary>
    /// A wall held along both edges buckles at 4·π²E/(12(1−ν²))·(t/b)². One with a free edge turns about its root
    /// and has only its torsional stiffness, G·(t/b)². For an angle that is also the load at which it twists.
    /// A tube: the classical σ = E·t/(r·√(3(1−ν²))), reduced by the factor of NASA SP-8007 for real tubes.
    /// </summary>
    private void CalculateWalls()
    {
        (WallStress, WallName, WallRatio) = (0, "", 0);
        double v = Material.PoissonRatio is > 0 and < 0.5 ? Material.PoissonRatio : 0.3;
        double Held(double ratio) => 4 * Math.PI * Math.PI * E / (12 * (1 - v * v)) / (ratio * ratio);
        double Free(double ratio) => E / (2 * (1 + v)) / (ratio * ratio);
        var s = Section;
        var walls = new List<(string Name, double Ratio, double Stress)>();
        switch (s.SelectedShape)
        {
            case ShapeType.HollowRectangle:
                Add("wall across the width", s.InnerWidth / ((s.Height - s.InnerHeight) / 2), Held);
                Add("wall up the height", s.InnerHeight / ((s.Width - s.InnerWidth) / 2), Held);
                break;
            case ShapeType.HollowCircle:
                double t = (s.Diameter - s.InnerDiameter) / 2, r = (s.Diameter + s.InnerDiameter) / 4;
                Add("tube wall", r / t, q => TubeFactor(q) * E / (q * Math.Sqrt(3 * (1 - v * v))));
                break;
            case ShapeType.IBeam:
                Add("flange", (s.FlangeWidth - s.WebThickness) / 2 / s.FlangeThickness, Free);
                Add("web", (s.TotalHeight - 2 * s.FlangeThickness) / s.WebThickness, Held);
                break;
            case ShapeType.CChannel:
                Add("flange", (s.ChannelWidth - s.ChannelWebThickness) / s.ChannelFlangeThickness, Free);
                Add("web", (s.ChannelHeight - 2 * s.ChannelFlangeThickness) / s.ChannelWebThickness, Held);
                break;
            case ShapeType.TSection:
                Add("flange", (s.TFlangeWidth - s.TStemThickness) / 2 / s.TFlangeThickness, Free);
                Add("stem", (s.THeight - s.TFlangeThickness) / s.TStemThickness, Free);
                break;
            case ShapeType.LSection:
                Add("longer leg", Math.Max(s.LegWidth, s.LegHeight) / s.LegThickness, Free);
                break;
        }
        if (walls.Count > 0) (WallName, WallRatio, WallStress) = walls.MinBy(w => w.Stress);

        void Add(string name, double ratio, Func<double, double> stress)
        {
            if (ratio > 0) walls.Add((name, ratio, stress(ratio)));
        }
    }

    /// <summary>NASA SP-8007, compression: how much of the classical stress real tubes reach. q = radius / thickness.</summary>
    public static double TubeFactor(double q) => 1 - 0.901 * (1 - Math.Exp(-Math.Sqrt(q) / 16));

    // ============ VERDICT ============

    private void BuildLimits()
    {
        Limits.Clear();
        foreach (var a in Axes)
            Add($"Buckling about {a.Name}", $"n_{a.Name}", a.CriticalLoad,
                $"the bar buckles about its {a.Name} axis", "A shorter free length, ends that are held better or a wider section help. A stronger steel " + (a.IsEuler ? "does not, because a slender bar fails by its stiffness." : "helps only a little."));
        if (IsEccentric)
            Add("Yielding with the bending from the offset", "n_e", YieldLoad(), "the edge of the section yields, because the load beside the middle bends the bar",
                "Moving the load closer to the centroid helps most.");
        if (WallStress > 0)
            Add($"Buckling of the {WallName}", "n_w", WallLimit * Area, $"the {WallName} buckles on its own", "A thicker or narrower wall helps.");

        void Add(string name, string symbol, double load, string what, string remedy)
        {
            var n = load / (Force * 1000);
            var level = n < 1 ? BucklingLevel.Fail : Math.Round(n, 2) < RequiredSafety ? BucklingLevel.Warn : BucklingLevel.Ok;
            var text = level == BucklingLevel.Fail
                ? $"At {load / 1000:0.0} kN {what}, and you load it with {Force:0.###} kN. {remedy}"
                : $"At {load / 1000:0.0} kN {what}. That is a safety of {n:0.00} instead of {RequiredSafety:0.0#}. {remedy}";
            Limits.Add(new(name, symbol, load, n, level, text));
        }
    }

    private void FindRemarks()
    {
        Remarks.Clear();
        if (Section.SelectedShape is ShapeType.IBeam or ShapeType.CChannel or ShapeType.TSection)
            Remarks.Add("An open section like this one can also twist while it buckles. That is not calculated here and can come earlier, above all with a channel or a T.");
        if ((SameEnds ? Axes.Take(1) : Axes).Any(a => a.Ends is ColumnEnds.FixedPinnedIdeal or ColumnEnds.FixedFixedIdeal))
            Remarks.Add("You chose ideally fixed ends. A bolted or welded end gives a little, and then the bar carries less than calculated.");
        if (Material.Name.Contains("GJL") && IsEccentric)
            Remarks.Add("Grey cast iron breaks under tension without yielding. Its limit here is only a stand-in, and the pulled side of a bent bar needs a check of its own.");
        if (Section.SelectedShape == ShapeType.HollowCircle && WallRatio > 1500)
            Remarks.Add("The tube is thinner than the tests behind the check of its wall.");
    }

    private void FindSizes()
    {
        LargestLength = Search(f => With(f, 1), 1e-4, 1e4, growing: false) * Length;
        SizeFactor = Search(f => With(1, f), 1e-3, 1e3, growing: true);

        // The same bar, longer or thicker. The offset of the load stays.
        double With(double length, double size)
        {
            var e = new BucklingEngine
            {
                Material = Material, Length = Length * length, LengthY = LengthY * length, SameEnds = SameEnds,
                Force = Force, EccentricityX = EccentricityX, EccentricityY = EccentricityY, RequiredSafety = RequiredSafety,
                Section = new MomentOfInertiaEngine { SelectedShape = Section.SelectedShape }
            };
            for (var i = 0; i < 2; i++) (e.Axes[i].Ends, e.Axes[i].OwnFactor) = (Axes[i].Ends, Axes[i].OwnFactor);
            foreach (var (to, from) in SectionDimension.Of(e.Section).Zip(SectionDimension.Of(Section))) to.Set(from.Get() * size);
            e.Section.Calculate();
            e.CalculateAxes();
            e.CalculateWalls();
            e.BuildLimits();
            return e.Governing.Safety;
        }

        double Search(Func<double, double> safety, double low, double high, bool growing)
        {
            if (safety(growing ? high : low) < RequiredSafety) return 0;
            for (var i = 0; i < 40; i++)
            {
                var middle = Math.Sqrt(low * high);
                if (safety(middle) >= RequiredSafety == growing) high = middle; else low = middle;
            }
            return growing ? high : low;
        }
    }

    /// <summary>The example on the page and in the reference section.</summary>
    public static BucklingEngine Example() => new()
    {
        Section = new MomentOfInertiaEngine { SelectedShape = ShapeType.HollowCircle, Diameter = 60, InnerDiameter = 50 },
        Length = 2500, Force = 20, EccentricityX = 5
    };
}
