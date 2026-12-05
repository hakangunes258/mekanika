using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The Nov 2026 gear report (D-03, D-11): ISO 6336's validity limits were warnings inside
/// their own cards - Eq. (82)'s Σx, Eq. (36)'s q_s - or nothing at all (a 40° helix), while
/// the verdict at the bottom of the page went green. <see cref="GearPairEngine.OutsideValidatedRange"/>
/// collects them so the verdict can say so. These pin both directions: each limit fires when
/// crossed, and the page defaults sit inside all of them.
/// </summary>
public class GearValidityTests
{
    private static GearPairEngine External(double beta = 0, double? a = null) => Run(new GearPairEngine
    {
        Power = 3.5, Speed1 = 2500, RequiredServiceLife = 10000,
        NormalModule = 1.5, PressureAngle = 20, HelixAngle = beta,
        NumberOfTeeth1 = 20, NumberOfTeeth2 = 40, FaceWidth1 = 15, FaceWidth2 = 15,
        ProfileShiftCoeff1 = 0, QualityGrade1 = 6, QualityGrade2 = 6,
        // a_d = m_n (z1 + z2) / (2 cos β): an unshifted pair at any helix angle.
        CenterDistance = a ?? 1.5 * 60 / (2 * Math.Cos(beta * Math.PI / 180)),
    });

    private static GearPairEngine Internal(double a, double x1, double rho = 0.38) => Run(new GearPairEngine
    {
        InternalGear = true,
        Power = 3.5, Speed1 = 2500, ApplicationFactor = 1.0, RequiredServiceLife = 10000,
        NormalModule = 1.5, PressureAngle = 20, HelixAngle = 0,
        CenterDistance = a, NumberOfTeeth1 = 24, NumberOfTeeth2 = 60,
        FaceWidth1 = 15, FaceWidth2 = 15, ProfileShiftCoeff1 = x1, RingOuterDiameter = 110,
        AddendumCoeff = 1.0, DedendumCoeff = 1.25, RootRadiusCoeff = rho,
        QualityGrade1 = 6, QualityGrade2 = 6,
    });

    private static GearPairEngine Run(GearPairEngine e)
    {
        e.CalculateProfileShift2();
        e.Calculate();
        return e;
    }

    [Fact]
    public void The_external_default_is_inside_every_limit()
    {
        var e = External();
        Assert.Empty(e.OutsideValidatedRange);
    }

    [Fact]
    public void The_internal_default_is_inside_every_limit_and_clear_of_interference()
    {
        // GearPair.razor ResetInternalEngine: a 27.6, x1 0.2.
        var e = Internal(27.6, 0.2);
        Assert.Empty(e.OutsideValidatedRange);
        Assert.Empty(e.InternalGearWarnings);
        Assert.InRange(e.SumProfileShift, -0.5, 0.0);
        Assert.True(e.PinionActiveRootDiameter > e.PinionFormDiameter);
    }

    [Fact]
    public void The_old_internal_default_is_outside_Eq_82()
    {
        // a 27.8, x1 0.1: Σx = −0.588. It opened on "OK: Tooth root and flank meet ISO 6336".
        var e = Internal(27.8, 0.1);
        Assert.Equal(-0.588, e.SumProfileShift, 3);
        Assert.Contains(e.OutsideValidatedRange, s => s.Contains("Eq. (82)"));
    }

    [Fact]
    public void Profile_B_on_the_old_internal_pair_is_outside_Eq_36()
    {
        // The report's INT-PROFILE-B: q_s2 = 12.81, verdict fully OK.
        var e = Internal(27.8, 0.1, rho: 0.30);
        Assert.True(e.NotchParameter2 >= 8.0);
        Assert.Contains(e.OutsideValidatedRange, s => s.Contains("Eq. (36)") && s.Contains("internal gear"));
    }

    [Theory]
    [InlineData(30.0, false)]
    [InlineData(-30.0, false)]
    [InlineData(31.0, true)]
    [InlineData(40.0, true)]
    [InlineData(-40.0, true)]
    public void A_helix_angle_above_30_degrees_is_outside_the_range(double beta, bool outside)
    {
        var e = External(beta);
        Assert.Equal(outside, e.OutsideValidatedRange.Any(s => s.StartsWith("helix angle")));
    }

    [Fact]
    public void The_working_normal_pressure_angle_is_the_working_one_on_a_spur_pair()
    {
        var e = External(a: 45.75);    // profile-shifted spur pair, α_wt ≈ 22,4°
        Assert.Equal(e.WorkingPressureAngle, e.WorkingNormalPressureAngle, 9);
    }

    [Fact]
    public void A_working_pressure_angle_above_25_degrees_is_outside_the_range()
    {
        // A centre distance well above a_d pushes α_wt past 25°.
        var e = External(a: 47.0);
        Assert.True(e.WorkingNormalPressureAngle > 25.0);
        Assert.Contains(e.OutsideValidatedRange, s => s.StartsWith("working normal pressure angle"));
    }
}
