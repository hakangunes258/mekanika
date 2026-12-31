using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// Worked examples printed in two gear makers' handbooks: Kohara (KHK), "Practical Information on Gears", and
/// SDP/SI, "Elements of Metric Gear Technology". Tooth measurement and the geometry of an internal pair.
/// </summary>
public class GearHandbookTests
{
    private static GearToothMeasurement.Result Measure(int z, double mn, double x, double beta = 0, double ball = 0, int span = 0,
        bool annulus = false)
    {
        double bt = beta * Math.PI / 180, an = 20 * Math.PI / 180;
        double d = z * mn / Math.Cos(bt), at = Math.Atan(Math.Tan(an) / Math.Cos(bt)), s = annulus ? -1 : 1;
        return GearToothMeasurement.Calculate(new()
        {
            z = z, mn = mn, alphaN = 20, beta = beta, x = x, d = d, db = d * Math.Cos(at),
            da = d + s * 2 * mn * (1 + x), df = d - s * 2 * mn * (1.25 - x), b = 100, BallDiameter = ball, SpanTeeth = span, Internal = annulus
        });
    }

    [Fact]
    public void Span_measurement()
    {
        Assert.Equal(32.8266, Measure(24, 3, 0.4, span: 4).Wk, 0.0001);                    // KHK table 3.10
        Assert.Equal(4, Measure(24, 3, 0.4).kPreferred);
        Assert.Equal(42.0085, Measure(24, 3, 0.4, beta: 25, span: 5).Wk, 0.0001);          // KHK table 3.11
    }

    [Fact]
    public void Over_pins_and_between_pins()
    {
        Assert.Equal(22.2941, Measure(20, 1, 0, ball: 1.7).Md, 0.0002);                    // KHK table 3.14
        Assert.Equal(24.5696, Measure(20, 1, 0.4, beta: 15, ball: 2).Md, 0.0002);          // KHK table 3.21
        Assert.Equal(37.5951, Measure(40, 1, 0, ball: 1.7, annulus: true).Md, 0.0002);     // KHK table 3.18, annulus
    }

    /// <summary>
    /// SDP/SI table 5-1. The handbook counts the profile shift of an annulus outwards, ISO 21771 towards the
    /// tooth tip, so its +0,5 is our -0,5.
    /// </summary>
    [Fact]
    public void Internal_pair_with_profile_shift()
    {
        var e = Annulus(16, 24, 3, 0, 13.1683);
        Assert.Equal(-0.5, e.ProfileShiftCoeff2, 0.0002);
        Assert.Equal(31.0937, e.WorkingPressureAngle, 0.001);
        Assert.Equal(45.105, e.BaseDiameter1, 0.001);
        Assert.Equal(67.658, e.BaseDiameter2, 0.001);
        Assert.Equal(52.673, e.WorkingPitchDiameter1, 0.001);
        Assert.Equal(79.010, e.WorkingPitchDiameter2, 0.001);
        Assert.Equal(54, e.TipDiameter1, 0.001);
        Assert.Equal(69, e.TipDiameter2, 0.002);
        Assert.Equal(40.5, e.RootDiameter1, 0.001);
        Assert.Equal(82.5, e.RootDiameter2, 0.002);
    }

    /// <summary>SDP/SI table 5-4: working pressure angle and centre distance of pairs with 1 to 8 teeth difference.</summary>
    [Theory]
    [InlineData(49, 1.00, 61.0605, 0.971)]
    [InlineData(47, 0.40, 37.4155, 1.775)]
    [InlineData(45, 0.20, 28.2019, 2.666)]
    [InlineData(42, 0.01, 20.3854, 4.010)]
    public void Internal_pair_with_a_small_difference_in_teeth(int z1, double x2, double alphaW, double a)
    {
        double exact = (50 - z1) / 2.0 * Math.Cos(Math.PI / 9) / Math.Cos(alphaW * Math.PI / 180);
        Assert.Equal(a, exact, 0.001);
        var e = Annulus(z1, 50, 1, 0, exact);
        Assert.Equal(-x2, e.ProfileShiftCoeff2, 0.0005);
        Assert.DoesNotContain(e.InternalGearWarnings, w => w.Contains("Tip interference"));
    }

    private static GearPairEngine Annulus(int z1, int z2, double mn, double x1, double a)
    {
        var e = new GearPairEngine
        {
            InternalGear = true, Power = 0.1, Speed1 = 1000, RequiredServiceLife = 1000, NormalModule = mn, HelixAngle = 0,
            NumberOfTeeth1 = z1, NumberOfTeeth2 = z2, CenterDistance = a, ProfileShiftCoeff1 = x1, FaceWidth1 = 20, FaceWidth2 = 20
        };
        e.Calculate();
        return e;
    }

    /// <summary>ISO/TR 10064-2 table A.1, printed with two decimals.</summary>
    [Theory]
    [InlineData(50, 1.5, 0.09)]
    [InlineData(100, 5, 0.18)]
    [InlineData(400, 8, 0.34)]
    [InlineData(1600, 18, 0.94)]
    public void Recommended_minimum_backlash(double a, double mn, double printed)
        => Assert.Equal(printed, GearToothMeasurement.RecommendedMinimumBacklash(a, mn), 0.008);
}
