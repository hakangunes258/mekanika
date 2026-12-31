using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

public class BucklingTests
{
    private static Material Steel(double yield, double e = 206) => new() { Name = "Test", YieldStrength = yield, ElasticModulus = e, PoissonRatio = 0.3 };

    private static BucklingEngine Run(ShapeType shape, double length, double force, Material material, Action<BucklingEngine>? change, params double[] sizes)
    {
        var e = new BucklingEngine { Section = new MomentOfInertiaEngine { SelectedShape = shape }, Length = length, Force = force, Material = material };
        foreach (var (d, v) in SectionDimension.Of(e.Section).Zip(sizes)) d.Set(v);
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static readonly double[][] Sizes =
    {
        new[] { 40.0, 60 }, new[] { 60.0, 80, 50, 70 }, new[] { 40.0 }, new[] { 60.0, 50 },
        new[] { 100.0, 120, 8, 6 }, new[] { 50.0, 100, 8, 6 }, new[] { 80.0, 90, 8, 7 }, new[] { 60.0, 90, 8 }
    };

    private static BucklingEngine Any(ShapeType shape, double length = 1500, double force = 20, Action<BucklingEngine>? change = null)
        => Run(shape, length, force, Steel(355), change, Sizes[(int)shape]);

    public static TheoryData<ShapeType> Shapes => new(Enum.GetValues<ShapeType>());

    // ---- published numbers ----

    [Fact]
    public void ShigleyProblem_4_128()
    {
        // A link 11 x 25 mm, 1.030 m between its pins, S_y 165 MPa, E 207 GPa. In its plane C = 1, across it C = 1.2.
        var e = Run(ShapeType.Rectangle, Math.Sqrt(0.9 * 0.9 + 0.5 * 0.5) * 1000, 1.373, Steel(165, 207), b =>
        {
            b.SameEnds = false;
            b.Axes[1].Ends = ColumnEnds.FixedPinned;
        }, 11, 25);
        Assert.Equal(157.4, e.TransitionSlenderness, 1);
        Assert.Equal(142.7, e.Axes[0].Slenderness, 0);
        Assert.False(e.Axes[0].IsEuler);
        Assert.InRange(e.Axes[0].CriticalLoad, 26720 * 0.999, 26720 * 1.001);
        Assert.True(e.Axes[1].IsEuler);
        Assert.InRange(e.Axes[1].CriticalLoad, 6407 * 0.999, 6407 * 1.001);
        Assert.InRange(e.Governing.Safety, 4.66, 4.68);
    }

    [Theory]
    [InlineData(ShapeType.Circle, 27.64, 0, 814.4)]
    [InlineData(ShapeType.Rectangle, 24.5, 24.5, 852.7)]
    public void CantileversOfTheLectureNotes(ShapeType shape, double a, double b, double load)
    {
        // Aluminium, 600 mm², 2.5 m, fixed at one end and free at the other.
        var e = Run(shape, 2500, 0.1, Steel(97, 72), x => x.Axes[0].Ends = ColumnEnds.FixedFree, a, b);
        Assert.InRange(e.Weak.CriticalLoad, load * 0.997, load * 1.003);
        Assert.Equal(60.52 * 2, e.TransitionSlenderness, 1);
    }

    // ---- the curve ----

    [Fact]
    public void JohnsonMeetsEulerAtHalfTheYieldStrengthWithTheSameSlope()
    {
        double at = Math.Sqrt(2 * Math.PI * Math.PI * 206000 / 355);
        double S(double l) => BucklingEngine.CriticalStress(l, 355, 206000);
        Assert.Equal(177.5, S(at), 6);
        Assert.Equal(355, S(0), 9);
        Assert.Equal((S(at) - S(at - 0.001)) / 0.001, (S(at + 0.001) - S(at)) / 0.001, 3);
        for (double l = 1; l < 400; l++) Assert.True(S(l + 1) < S(l));
    }

    [Fact]
    public void TheCriticalLoadIsThatOfAnIntegratedBar()
    {
        // Shooting: EI y'' = -P y from one pin; the load at which the other pin is met first.
        const double length = 2000;
        var e = Run(ShapeType.Circle, length, 1, Steel(900), null, 30);
        double ei = 206000 * e.Section.Ix, low = 1000, high = 3 * e.Weak.CriticalLoad;
        for (var i = 0; i < 40; i++) { var p = (low + high) / 2; if (End(p) > 0) low = p; else high = p; }
        Assert.InRange(low / e.Weak.CriticalLoad, 0.9995, 1.0005);

        double End(double p)
        {
            double y = 0, slope = 1, h = length / 4000;
            for (var i = 0; i < 4000; i++) { slope -= p / ei * (y + slope * h / 2) * h; y += slope * h; if (y < 0) return -1; }
            return y;
        }
    }

    // ---- load beside the centroid ----

    [Fact]
    public void TheSecantFormulaIsThatOfAnIntegratedBar()
    {
        var e = Run(ShapeType.Rectangle, 2000, 20, Steel(355), b => b.EccentricityY = 7, 40, 60);
        double p = 20000, ei = 206000 * e.Section.Ix, h = 0.25, y = 0, low = 0, high = 1;
        for (var k = 0; k < 60; k++) { y = (low + high) / 2; if (Middle(y).Slope > 0) high = y; else low = y; }
        var middle = Middle(y).Y;
        Assert.InRange(e.Axes[0].Deflection / middle, 0.999, 1.001);
        double stress = p / 2400 + p * (7 + middle) * 30 / e.Section.Ix;
        Assert.InRange(e.LargestStress / stress, 0.999, 1.001);

        (double Y, double Slope) Middle(double slope)
        {
            double at = 0;
            for (var x = 0.0; x < 1000 - 1e-9; x += h) { slope -= p / ei * (7 + at + slope * h / 2) * h; at += slope * h; }
            return (at, slope);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void AtTheYieldLoadTheEdgeJustYields(ShapeType shape)
    {
        var e = Any(shape, change: b => (b.EccentricityX, b.EccentricityY) = (6, -9));
        var limit = e.Limits.Single(l => l.Symbol == "n_e");
        Assert.InRange(e.StressAt(limit.Load), 354.99, 355.01);
        Assert.True(limit.Load < e.Axes.Min(a => a.EulerLoad));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheSmallestOffsetEndsAtTheCentredBar(ShapeType shape)
    {
        var e = Any(shape, change: b => b.EccentricityX = 1e-7);
        var ideal = Math.Min(355 * e.Area, e.Axes.Min(a => a.EulerLoad));
        Assert.InRange(e.Limits.Single(l => l.Symbol == "n_e").Load / ideal, 0.995, 1.0);
    }

    [Fact]
    public void AShortBarHasTheStressOfPlainBending()
    {
        var e = Run(ShapeType.LSection, 1, 10, Steel(355), b => (b.EccentricityX, b.EccentricityY) = (12, 5), 60, 90, 8);
        // Unsymmetric bending in x and y directly, at the corners of the angle.
        var s = e.Section;
        double p = 10000, mx = p * 5, my = p * 12, det = s.Ix * s.Iy - s.Ixy * s.Ixy;
        double cx = s.DistanceToLeftFiber, cy = s.DistanceToBottomFiber;
        var worst = new[] { (0.0, 0.0), (60, 0), (60, 8), (8, 90), (0, 90) }.Max(c =>
        {
            double x = c.Item1 - cx, y = c.Item2 - cy;
            return Math.Abs(p / s.Area + ((my * s.Ix - mx * s.Ixy) * x + (mx * s.Iy - my * s.Ixy) * y) / det);
        });
        Assert.InRange(e.LargestStress / worst, 0.9999, 1.0001);
    }

    // ---- directions ----

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryChangeForTheWorseLowersTheSafety(ShapeType shape)
    {
        BucklingEngine With(Action<BucklingEngine>? c) => Any(shape, change: c);
        var plain = With(null).Governing.Load;
        Assert.True(With(b => b.Length *= 1.3).Governing.Load < plain);
        Assert.True(With(b => b.Axes[0].Ends = ColumnEnds.FixedFree).Governing.Load < plain);
        Assert.True(With(b => b.Axes[0].Ends = ColumnEnds.FixedFixed).Governing.Load > plain);
        Assert.True(With(b => b.EccentricityX = 30).Governing.Load < plain);
        Assert.True(With(b => b.EccentricityX = 60).Governing.Load < With(b => b.EccentricityX = 30).Governing.Load);
        Assert.True(With(b => b.Material = Steel(355, 70)).Governing.Load < plain);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheRecommendedSizesJustReachTheSafety(ShapeType shape)
    {
        var e = Any(shape, change: b => b.EccentricityY = 4);
        var longer = Any(shape, e.LargestLength, change: b => b.EccentricityY = 4);
        Assert.InRange(longer.Governing.Safety, 2.999, 3.01);
        var sized = Run(shape, 1500, 20, Steel(355), b => b.EccentricityY = 4, Sizes[(int)shape].Select(v => v * e.SizeFactor).ToArray());
        Assert.InRange(sized.Governing.Safety, 2.999, 3.01);
        Assert.InRange(Any(shape, force: e.LargestForce, change: b => b.EccentricityY = 4).Governing.Safety, 2.999, 3.001);
    }

    [Fact]
    public void AnAngleBucklesAboutItsWeakPrincipalAxis()
    {
        var e = Run(ShapeType.LSection, 2000, 10, Steel(355), null, 100, 100, 12);
        Assert.Equal("v", e.Weak.Name);
        Assert.InRange(e.Weak.Radius, 19.4, 19.7);
        // The corners turned to u and v give the same second moment as the engine's own.
        var (max, _) = (e.Corners().Max(c => Math.Abs(c.V)), 0);
        Assert.InRange(max, 70.0, 71.0);          // the tip of a leg lies at 100·sin 45° from the line of symmetry
    }

    [Fact]
    public void ASupportHalfWayHelpsOnlyAgainstItsOwnDirection()
    {
        var free = Any(ShapeType.IBeam, 4000);
        var held = Any(ShapeType.IBeam, 4000, change: b => b.LengthY = 2000);
        Assert.Equal(free.Axes[0].CriticalLoad, held.Axes[0].CriticalLoad, 6);
        Assert.Equal(4 * free.Axes[1].EulerLoad, held.Axes[1].EulerLoad, 3);
    }

    // ---- walls ----

    [Fact]
    public void AFreeLegTwistsAtTheStressOfAPlateWithOneFreeEdge()
    {
        // G·(t/b)² is the plate formula with k = 6(1−ν)/π² = 0.425.
        var e = Run(ShapeType.LSection, 1000, 1, Steel(355), null, 100, 100, 5);
        Assert.InRange(e.WallStress / (0.4255 * Math.PI * Math.PI * 206000 / (12 * 0.91) / 400), 0.999, 1.001);
        Assert.Equal("n_w", Run(ShapeType.LSection, 500, 1, Steel(355), null, 100, 100, 2).Governing.Symbol);
    }

    [Fact]
    public void AThinTubeFailsByItsWall()
    {
        Assert.Equal(1, BucklingEngine.TubeFactor(0), 9);
        Assert.True(BucklingEngine.TubeFactor(500) < 0.35);
        var thin = Run(ShapeType.HollowCircle, 1000, 1, Steel(355), null, 1000, 998);
        Assert.Equal("n_w", thin.Governing.Symbol);
        Assert.True(Any(ShapeType.HollowCircle).WallLimit > 340);
    }

    // ---- verdict ----

    [Fact]
    public void AboveTheEulerLoadThereIsNoStressAndTheBarFails()
    {
        var e = Any(ShapeType.Circle, 3000, 100, b => b.EccentricityX = 3);
        Assert.True(double.IsNaN(e.LargestStress));
        Assert.Equal(BucklingLevel.Fail, e.Governing.Level);
        Assert.Contains(e.Limits, l => l.Text.Contains("and you load it with"));
    }

    [Fact]
    public void NothingIsAcceptedThatGivesNoNumber()
    {
        foreach (var shape in Enum.GetValues<ShapeType>())
            foreach (var length in new[] { 0.01, 1e6 })
            {
                var e = Any(shape, length, 1e-3);
                Assert.All(e.Limits, l => Assert.True(double.IsFinite(l.Safety)));
                Assert.True(double.IsFinite(e.SizeFactor) && double.IsFinite(e.LargestLength));
            }
        Assert.NotEmpty(new BucklingEngine().Validate());
    }
}
