using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The four worked examples of ISO/TR 15144-2:2014, calculated by Method B. The examples print three
/// decimals, so the film thickness ratios are held to 0,002 and the temperatures to half a per cent.
/// </summary>
public class MicropittingTests
{
    private static Iso15144Micropitting.Input Pair(int z1, int z2, double mn, double beta, double b, double a,
        double da1, double da2, double t1, double n1)
    {
        double bt = beta * Math.PI / 180, an = 20 * Math.PI / 180;
        double at = Math.Atan(Math.Tan(an) / Math.Cos(bt));
        double mt = mn / Math.Cos(bt), d1 = z1 * mt, d2 = z2 * mt;
        double db1 = d1 * Math.Cos(at), db2 = d2 * Math.Cos(at);
        double awt = Math.Acos((db1 + db2) / (2 * a));
        double u = (double)z2 / z1;
        double g = 0.5 * Math.Sqrt(da1 * da1 - db1 * db1) + 0.5 * Math.Sqrt(da2 * da2 - db2 * db2) - a * Math.Sin(awt);
        double epsA = g / (Math.PI * mt * Math.Cos(at)), epsB = b * Math.Sin(bt) / (Math.PI * mn);
        return new()
        {
            alphaT = at * 180 / Math.PI, alphaWt = awt * 180 / Math.PI,
            betaB = Math.Asin(Math.Sin(bt) * Math.Cos(an)) * 180 / Math.PI,
            a = a, u = u, z1 = z1, z2 = z2, dw1 = 2 * a / (u + 1), dw2 = 2 * a - 2 * a / (u + 1),
            da1 = da1, da2 = da2, db1 = db1, db2 = db2, b = b,
            epsilonAlpha = epsA, epsilonBeta = epsB, epsilonGamma = epsA + epsB,
            Ft = 2000 * t1 / d1, T1 = t1, n1 = n1, Method = LubricationMethod.Spray
        };
    }

    private static Iso15144Micropitting.Input Example1()
    {
        var i = Pair(18, 18, 10.93, 0, 21.4, 200, 221.4, 221.4, 1878, 3000);
        i.KV = 1.15; i.KHbeta = 1.10; i.Ra1 = i.Ra2 = 0.90; i.QualityGrade = 5;
        i.OilTemperature = 90; i.Nu40 = 210; i.Nu100 = 18.5; i.Rho15 = 895; i.MicropittingLoadStage = 8;
        return i;
    }

    private static Iso15144Micropitting.Input Example2()
    {
        var i = Pair(20, 20, 10, 0, 15, 200, 220, 220, 2400, 1000);
        i.KV = 1.038; i.KHbeta = 1.05; i.Ra1 = i.Ra2 = 0.80; i.QualityGrade = 6;
        i.OilTemperature = 70; i.Nu40 = 150; i.Nu100 = 14.7; i.Rho15 = 890;
        i.MicropittingLoadStage = 10; i.TestOilTemperature = 70;
        return i;
    }

    private static Iso15144Micropitting.Input Example3()
    {
        var i = Pair(33, 34, 4.5, 19.578, 44, 160, 166.61, 171.39, 4000, 3000);
        i.KV = 1.05; i.KHbeta = 1.10; i.Ra1 = i.Ra2 = 0.45; i.QualityGrade = 4;
        i.OilTemperature = 90; i.Nu40 = 76.5; i.Nu100 = 8.0; i.Rho15 = 895; i.LambdaGfpOverride = 0.112;
        return i;
    }

    private static Iso15144Micropitting.Input Example4()
    {
        var i = Pair(21, 67, 8, 14.5, 185, 369, 195, 576.3, 16817, 530.9);
        i.PinionDrives = false;
        i.KA = 1.22; i.KV = 1.015; i.KHbeta = 1.25; i.Ra1 = i.Ra2 = 0.67; i.QualityGrade = 5;
        i.E1 = i.E2 = 210000; i.LambdaM = 33.7; i.CM = 461;
        i.OilTemperature = 70; i.Nu40 = 320; i.Nu100 = 24.5; i.Rho15 = 899; i.MicropittingLoadStage = 9;
        return i;
    }

    private static double Lambda(Iso15144Micropitting.Result r, string point) => r.Points.Single(p => p.Name == point).Lambda;
    private static void Near(double expected, double actual, double relative)
        => Assert.InRange(actual, expected * (1 - relative), expected * (1 + relative));

    [Fact]
    public void Example_1_spur_gears()
    {
        var r = Iso15144Micropitting.Calculate(Example1());
        Assert.Equal(0.048, r.MuM, 0.0006);
        Assert.Equal(0.204, r.HV, 0.0006);
        Near(153.6, r.BulkTemperature, 0.005);
        Near(175.3, r.Points[0].Flash, 0.005);
        Assert.Equal(0.333, r.Points[0].XY, 0.001);
        Assert.Equal(0.5, r.Points[1].XY, 0.001);
        Assert.Equal(0.136, Lambda(r, "A"), 0.002);
        Assert.Equal(0.153, Lambda(r, "AB"), 0.002);
        Assert.Equal(0.152, Lambda(r, "B"), 0.002);
        Assert.Equal(0.267, Lambda(r, "C"), 0.002);
        Assert.Equal(0.211, r.LambdaGfp, 0.002);
        Assert.Equal(0.644, r.SafetyFactor, 0.01);
    }

    [Fact]
    public void Example_2_spur_gears()
    {
        var r = Iso15144Micropitting.Calculate(Example2());
        Assert.Equal(0.067, r.MuM, 0.0006);
        Near(126.6, r.BulkTemperature, 0.005);
        Near(225.7, r.Points[0].Flash, 0.005);
        Assert.Equal(0.060, Lambda(r, "A"), 0.002);
        Assert.Equal(0.080, Lambda(r, "AB"), 0.002);
        Assert.Equal(0.092, Lambda(r, "B"), 0.002);
        Assert.Equal(0.171, r.LambdaGfp, 0.002);
        Assert.Equal(0.353, r.SafetyFactor, 0.01);
    }

    [Fact]
    public void Example_3_helical_gears()
    {
        var r = Iso15144Micropitting.Calculate(Example3());
        Assert.Equal(0.841, r.Points[0].XY, 0.002);
        Assert.Equal(0.647, r.Points[2].XY, 0.002);
        Assert.Equal(0.841, r.Points[6].XY, 0.002);
        Assert.Equal(1.238, r.KBgamma, 0.001);
        Near(149.3, r.BulkTemperature, 0.005);
        Near(241.7, r.Points[0].Flash, 0.01);
        Assert.Equal(0.099, Lambda(r, "A"), 0.002);
        Assert.Equal(0.150, Lambda(r, "AB"), 0.002);
        Assert.Equal(0.191, Lambda(r, "B"), 0.002);
        Assert.Equal(0.241, Lambda(r, "C"), 0.002);
        Assert.Equal(0.884, r.SafetyFactor, 0.015);
    }

    [Fact]
    public void Example_4_helical_gears_driven_by_the_wheel()
    {
        var r = Iso15144Micropitting.Calculate(Example4());
        Assert.Equal(0.845, r.Points[0].XY, 0.002);
        Assert.Equal(0.650, r.Points[3].XY, 0.002);
        Assert.Equal(1.299, r.KBgamma, 0.001);
        Near(80.28, r.BulkTemperature, 0.005);
        Near(152.4, r.Points[0].Flash, 0.01);
        Assert.Equal(0.192, Lambda(r, "A"), 0.003);
        Assert.Equal(0.339, Lambda(r, "AB"), 0.004);
        Assert.Equal(0.510, Lambda(r, "B"), 0.007);
        Assert.Equal(0.411, Lambda(r, "E"), 0.005);
        Assert.Equal(0.215, r.LambdaGfp, 0.003);
        Assert.Equal(0.894, r.SafetyFactor, 0.015);
    }

    [Fact]
    public void A_narrow_helical_pair_keeps_the_trapezium_and_gets_the_buttressing()
    {
        var i = Example3();
        i.epsilonBeta = 0.5; i.epsilonGamma = i.epsilonAlpha + 0.5;
        var r = Iso15144Micropitting.Calculate(i);
        Assert.Equal(1.15 / 3, r.Points[0].XY, 0.001);     // Q 7: a third of the load at A, times 1 + 0,3·0,5
        Assert.Equal(1.0, r.Points[2].XY, 0.001);          // B, the end of single contact
    }

    [Fact]
    public void Without_a_test_result_the_lowest_load_stage_is_taken()
    {
        Assert.Equal(5, new Iso15144Micropitting.Input().MicropittingLoadStage);
        Assert.Equal(5, new GearPairEngine().MicropittingLoadStage);
        double last = double.MaxValue;
        for (double stage = 5; stage <= 10; stage += 0.5)
        {
            var i = Example1(); i.MicropittingLoadStage = stage;
            double now = Iso15144Micropitting.Calculate(i).LambdaGfp;
            Assert.True(now < last); last = now;
        }
    }

    /// <summary>Figure A.1 is this calculation for four mineral oils. Read off the figure at stage 8 to about 0,015.</summary>
    [Theory]
    [InlineData(460, 0.305)]
    [InlineData(220, 0.22)]
    [InlineData(100, 0.143)]
    [InlineData(32, 0.078)]
    public void Permissible_film_thickness_follows_figure_A1(double nu40, double figure)
    {
        var i = Example1(); i.Nu40 = nu40; i.Nu100 = 0; i.Rho15 = 0;
        Assert.InRange(Iso15144Micropitting.Calculate(i).LambdaGfp, figure - 0.02, figure + 0.02);
    }

    [Fact]
    public void The_material_that_needs_the_thicker_film_decides()
    {
        Assert.Equal(1.5, Iso15144Micropitting.MaterialFactor(GearMaterialType.NitridedNitridingSteel));
        Assert.Equal(1.0, Iso15144Micropitting.MaterialFactor(GearMaterialType.CaseHardened));
        Assert.Equal(0.65, Iso15144Micropitting.MaterialFactor(GearMaterialType.FlameOrInductionHardened));
        Assert.Equal(0.5, Iso15144Micropitting.MaterialFactor(GearMaterialType.ThroughHardenedAlloySteel));
        var i = Example1(); double plain = Iso15144Micropitting.Calculate(i).LambdaGfp;
        i.MaterialFactor = 1.5;
        Assert.Equal(1.5 * plain, Iso15144Micropitting.Calculate(i).LambdaGfp, 6);
    }
}
