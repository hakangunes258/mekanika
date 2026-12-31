using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The calculated examples of ISO/TR 13989-2:2000, Annex A (gears that ran in service), and the parts of
/// ISO/TR 13989-1 that were corrected against the standard in Dec 2026.
/// </summary>
public class ScuffingTests
{
    private static Iso13989IntegralTemperature.Input Gear(int z1, int z2, double a, double mn, double beta, double b,
        double da1, double da2, double kw, double n1, double ra, double oil, double nu40, double kA, double kV,
        double kBb, double kBa, LubricationMethod method = LubricationMethod.Spray, bool pinionDrives = true, double ca = 0)
    {
        double bt = beta * Math.PI / 180, an = 20 * Math.PI / 180;
        double at = Math.Atan(Math.Tan(an) / Math.Cos(bt)), mt = mn / Math.Cos(bt);
        double d1 = z1 * mt, d2 = z2 * mt, db1 = d1 * Math.Cos(at), db2 = d2 * Math.Cos(at);
        double awt = Math.Acos((db1 + db2) / (2 * a));
        double g = 0.5 * Math.Sqrt(da1 * da1 - db1 * db1) + 0.5 * Math.Sqrt(da2 * da2 - db2 * db2) - a * Math.Sin(awt);
        double v = Math.PI * d1 * n1 / 60000;
        double nu = Iso13989FlashTemperature.ViscosityAt(nu40, Iso13989FlashTemperature.TypicalNu100(nu40), oil);
        return new()
        {
            alphaT = at * 180 / Math.PI, alphaWt = awt * 180 / Math.PI, beta = beta,
            betaB = Math.Asin(Math.Sin(bt) * Math.Cos(an)) * 180 / Math.PI,
            a = a, u = (double)z2 / z1, z1 = z1, z2 = z2, da1 = da1, da2 = da2, db1 = db1, db2 = db2, b = b,
            epsilonGamma = g / (Math.PI * mt * Math.Cos(at)) + b * Math.Sin(bt) / (Math.PI * mn),
            Ft = kw * 1000 / v, v = v, KA = kA, KV = kV, KBbeta = kBb, KBalpha = kBa, PinionDrives = pinionDrives,
            Ra1 = ra, Ra2 = ra, Ca1 = ca, Ca2 = ca,
            OilTemperature = oil, Nu40 = nu40, EtaOil = nu * 0.9, Method = method
        };
    }

    /// <summary>
    /// The temperatures of Annex A, from its own coefficient of friction. That coefficient does not follow
    /// the printed Eq. (7): it comes out within 2 % for all six gears when the roughness is referred to d_1
    /// instead of rho_redC, as an older version of the method did. Ours keeps to the printed equation and
    /// lies up to 13 % away on either side. A.6 is run without its tip relief, which the annex did not credit.
    /// </summary>
    [Theory]
    [InlineData("A.1", 0.023, 45.6, 55.5)]
    [InlineData("A.2", 0.048, 59.6, 109.0)]
    [InlineData("A.3", 0.144, 84.8, 159.4)]
    [InlineData("A.4", 0.058, 105.1, 185.7)]
    [InlineData("A.5", 0.051, 48.9, 64.9)]
    [InlineData("A.6", 0.036, 77.7, 91.5)]                 // printed 0,360
    public void Annex_A_temperatures_are_reproduced(string name, double mu, double bulk, double integral)
    {
        var i = name switch
        {
            "A.1" => Gear(73, 325, 1419, 7, 11, 280, 534.4, 2331, 10295, 4450, 2, 40, 32, 1.2, 1.15, 1.2, 1.1, pinionDrives: false),
            "A.2" => Gear(28, 28, 580, 20, 10, 330, 619.2, 619.2, 2200, 150, 1.5, 32, 220, 1.2, 1, 1.2, 1),
            "A.3" => Gear(5, 28, 22.07, 1.25, 20, 10, 9.98, 38.45, 3.3, 15000, 1, 50, 220, 1, 1, 1, 1, LubricationMethod.Dip),
            "A.4" => Gear(21, 87, 900, 16, 10, 370, 394.5, 1465.5, 4412, 520, 2, 60, 150, 1.3, 1.05, 1.4, 1),
            "A.5" => Gear(24, 79, 700, 12, 27, 175, 360, 1087.5, 200, 240, 2, 40, 150, 1.5, 1.05, 1.4, 1),
            _ => Gear(43, 44, 161.4, 3.628, 12, 51, 166.75, 170.5, 195, 3900, 0.75, 70, 68, 1.2, 1, 1.2, 1)
        };
        var r = Iso13989IntegralTemperature.Calculate(i);
        Assert.InRange(r.MuMc / mu, 0.87, 1.15);

        double scale = mu / r.MuMc, off = name == "A.6" ? 0.05 : 0.025;   // mu is printed with two figures
        Assert.InRange((r.BulkTemperature - i.OilTemperature) * scale / (bulk - i.OilTemperature), 1 - off, 1 + off);
        Assert.InRange((r.IntegralTemperature - i.OilTemperature) * scale / (integral - i.OilTemperature), 1 - off, 1 + off);
    }

    [Fact]
    public void A_flank_without_tip_relief_gets_no_credit()
    {
        var i = Gear(28, 28, 580, 20, 10, 330, 619.2, 619.2, 2200, 150, 1.5, 32, 220, 1.2, 1, 1.2, 1);
        Assert.Equal(1.0, Iso13989IntegralTemperature.Calculate(i).XCa);
        i.Ca1 = i.Ca2 = 1000;                                                          // capped at C_eff
        var r = Iso13989IntegralTemperature.Calculate(i);
        double e = Math.Max(r.Eps1, r.Eps2);
        Assert.Equal(1 + 0.24 * e + 0.71 * e * e, r.XCa, 6);
    }

    /// <summary>
    /// ISO/TR 13989-1 Eq. (28): the mean Ra to the power 0,25, with 60 % of the new roughness left after
    /// running in. Two reference reports print 0,7746 for Ra 0,60.
    /// </summary>
    [Fact]
    public void Roughness_factor_of_the_flash_temperature()
    {
        double XR(double ra)
        {
            var e = Pair(); e.FlankRoughnessRa1 = e.FlankRoughnessRa2 = ra; e.Calculate();
            return e.Scuffing!.XR;
        }
        Assert.Equal(0.7746, XR(0.6), 0.0001);
        Assert.Equal(Math.Pow(2, 0.25), XR(0.8) / XR(0.4), 6);
    }

    /// <summary>
    /// ISO/TR 13989-1 Eqs. (57) to (60), quality 7: a third of the load at A, two thirds just before B, all of it
    /// between B and D. The ramp used to end at 1.
    /// </summary>
    [Fact]
    public void Load_sharing_of_a_spur_pair_jumps_at_B()
    {
        double X(double g) => Iso13989FlashTemperature.TrapeziumLoadShare(g, -0.4, -0.1, 0.1, 0.4, 7);
        Assert.Equal(1.0 / 3, X(-0.4), 6);
        Assert.Equal(0.5, X(-0.25), 6);
        Assert.Equal(2.0 / 3, X(-0.1 - 1e-9), 6);
        Assert.Equal(1.0, X(0), 6);
        Assert.Equal(2.0 / 3, X(0.1 + 1e-9), 6);
        Assert.Equal(1.0 / 3, X(0.4), 6);
    }

    /// <summary>The estimate for a mineral oil without a figure at 100 °C, against the data sheets in the library.</summary>
    [Fact]
    public void Estimated_viscosity_at_100_degrees_matches_the_data_sheets()
    {
        foreach (var oil in LubricantPreset.All.Where(l => l.Type == LubricantType.Mineral && !l.IsGrease))
            Assert.InRange(Iso13989FlashTemperature.TypicalNu100(oil.Nu40) / oil.Nu100, 0.95, 1.05);
    }

    private static GearPairEngine Pair() => new()
    {
        Power = 3.5, Speed1 = 2500, RequiredServiceLife = 20000, NormalModule = 1.5, CenterDistance = 45,
        NumberOfTeeth1 = 20, NumberOfTeeth2 = 40, FaceWidth1 = 15, FaceWidth2 = 15
    };
}
