using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The three helical spring engines against EN 13906-1, -2 and -3 (Dec 2026). Before this
/// the static checks used stresses and limits the standards do not pair, and the fatigue
/// checks were a general Goodman estimate.
/// </summary>
public class SpringStandardTests
{
    // ------------------------------------------------------------------ wire

    /// <summary>The published minimums for SH and DH wire. The curve may be low, never high.</summary>
    [Theory]
    [InlineData(1, 2230)]
    [InlineData(10, 1410)]
    [InlineData(20, 1160)]
    public void WireStrengthFallsWithTheDiameterAndStaysOnTheSafeSide(double d, double published)
    {
        double rm = SpringWire.TensileStrength("SH", d, 1700);
        Assert.InRange(rm, published - 20, published);
        Assert.Equal(rm, SpringWire.TensileStrength("DH", d, 1900));
    }

    /// <summary>No curve could be checked for the other grades, so they keep their value.</summary>
    [Theory]
    [InlineData("SL")]
    [InlineData("SM")]
    [InlineData("VDSiCr")]
    [InlineData("1.4310")]
    public void OtherGradesKeepTheirSingleValue(string grade)
    {
        Assert.False(SpringWire.HasSizeDependentStrength(grade));
        Assert.Equal(1234, SpringWire.TensileStrength(grade, 8, 1234));
    }

    [Fact]
    public void WithoutADiameterTheConstantIsShown() =>
        Assert.Equal(1700, SpringWire.TensileStrength("SH", 0, 1700));

    /// <summary>
    /// A link from before Dec 2026 carries the old default without saying so. It must not
    /// pin a thick wire to 1700 MPa, and a strength somebody typed in must survive.
    /// </summary>
    [Fact]
    public void OldLinksGetTheNewStrengthAndTypedValuesSurvive()
    {
        var old = new CalculationState("compression-spring").Set("Rm", 1700.0);
        Assert.True(SpringWire.IsAutomaticInLink(old, "SH", 1700));

        var typed = new CalculationState("compression-spring").Set("Rm", 1650.0);
        Assert.False(SpringWire.IsAutomaticInLink(typed, "SH", 1700));

        var typedSameValue = new CalculationState("compression-spring").Set("Rm", 1700.0).Set("rma", false);
        Assert.False(SpringWire.IsAutomaticInLink(typedSameValue, "SH", 1700));
    }

    // ------------------------------------------------------------------ fatigue lines

    /// <summary>
    /// Points read off the diagrams, to about 5 MPa. The fit may sit below a printed line
    /// but not above it by more than that reading error.
    /// </summary>
    [Theory]
    [InlineData("SH", 1, false, 500, 1120)]
    [InlineData("SH", 5, false, 395, 835)]
    [InlineData("DH", 10, false, 325, 710)]
    [InlineData("SH", 3, true, 510, 920)]
    [InlineData("VDSiCr", 5, false, 405, 672)]
    [InlineData("VDC", 2, true, 585, 758)]
    [InlineData("1.4310", 4, false, 325, 750)]
    [InlineData("1.4568", 6, false, 350, 700)]
    public void CompressionLinesStayAtOrBelowTheDiagrams(string grade, double d, bool peened, double start, double plateau)
    {
        var line = SpringWire.CompressionLine(grade, d, peened, out _);
        Assert.NotNull(line);
        Assert.InRange(line!.UpperStress(0), start * 0.92, start + 5);
        Assert.InRange(line.UpperStress(5000), plateau * 0.92, plateau + 5);
    }

    [Theory]
    [InlineData("SL", 3)]
    [InlineData("CuSn8", 3)]
    [InlineData("SH", 11)]
    [InlineData("VDC", 8)]
    [InlineData("1.4310", 7)]
    public void WithoutADiagramThereIsNoFatigueFigureButAReason(string grade, double d)
    {
        Assert.Null(SpringWire.CompressionLine(grade, d, false, out string note));
        Assert.Contains("no fatigue safety", note);
    }

    [Fact]
    public void ThinnerWireNeverGetsLessAndPeeningNeverHurts()
    {
        foreach (var grade in new[] { "SH", "VDC", "1.4310", "1.4568" })
        {
            double previous = double.MaxValue;
            for (double d = 0.5; d <= 6; d += 0.5)
            {
                double limit = SpringWire.CompressionLine(grade, d, false, out _)!.UpperStress(200);
                Assert.True(limit <= previous, $"{grade} at {d}");
                previous = limit;
                Assert.True(SpringWire.CompressionLine(grade, d, true, out _)!.UpperStress(200) >= limit);
            }
        }
    }

    // ------------------------------------------------------------------ compression

    private static SpringEngine Compression() => new()
    {
        WireDiameter = 3, MeanCoilDiameter = 24, FreeLength = 80, ActiveCoils = 8,
        EndType = "ClosedGround", MaterialGrade = "SH", TensileStrength = 1700
    };

    /// <summary>EN 13906-1: tau = 8 F D / (pi d^3) with no correction, against 0,56 Rm.</summary>
    [Fact]
    public void CompressionStaticCheckUsesTheUncorrectedStress()
    {
        var s = Compression();
        s.Length1 = 55;
        s.Calculate();

        double force = s.SpringRateCalculated * 25;
        double tau = 8 * force * 24 / (Math.PI * 27);
        Assert.Equal(force, s.WorkingForce1, 9);
        Assert.Equal(tau, s.ShearStress1, 9);
        Assert.Equal(0.56 * 1700 / tau, s.SafetyFactorStatic, 9);
        // Twice the travel to solid, so half the safety.
        Assert.Equal(s.SafetyFactorStatic / 2, s.SafetyFactorSolid, 9);
        Assert.Equal(1.13, s.SafetyFactorSolid, 0.01);
    }

    /// <summary>The limit was set once and then stuck, whatever Rm became.</summary>
    [Fact]
    public void ChangingTheStrengthChangesTheLimitOnTheSameEngine()
    {
        var s = Compression();
        s.Calculate();
        s.TensileStrength = 1000;
        s.Calculate();
        Assert.Equal(560, s.AllowableShearStress, 9);

        var t = Torsion("SH", "Closing");
        t.Calculate();
        t.TensileStrength = 1000;
        t.Calculate();
        Assert.Equal(700, t.AllowableBendingStress, 9);

        var e = Extension();
        e.Calculate();
        e.TensileStrength = 1000;
        e.Calculate();
        Assert.Equal(450, e.AllowableShearStress, 9);
    }

    [Fact]
    public void ADynamicLoadNeedsHalfAsMuchClearanceAgain()
    {
        var s = Compression();
        s.Calculate();
        double fixedLoad = s.MinimumCoilClearance;
        s.DynamicLoad = true;
        s.Calculate();
        Assert.Equal(1.5 * fixedLoad, s.MinimumCoilClearance, 9);
    }

    /// <summary>
    /// Worked by hand: d 5, D 40, n 8, forces 250 and 500 N. k = 8,5/7,25 = 1,1724, corrected
    /// stresses 238,8 and 477,7 MPa, permissible upper stress 377,7 + 0,735 * 238,8 = 553,2 MPa,
    /// so the safety is (553,2 - 238,8)/238,8 = 1,316.
    /// </summary>
    [Fact]
    public void FatigueMatchesAHandCalculation()
    {
        var s = new SpringEngine
        {
            WireDiameter = 5, MeanCoilDiameter = 40, FreeLength = 120, ActiveCoils = 8,
            MaterialGrade = "DH", TensileStrength = 1650, DynamicLoad = true
        };
        s.Calculate();
        s.Length1 = 120 - 250 / s.SpringRateCalculated;
        s.Length2 = 120 - 500 / s.SpringRateCalculated;
        s.Calculate();

        Assert.Equal(250, s.WorkingForce1, 6);
        Assert.Equal(500, s.WorkingForce2, 6);
        Assert.Equal(238.84, s.CorrectedStress1, 0.01);
        Assert.Equal(238.84, s.StressRange, 0.01);
        Assert.NotNull(s.SafetyFactorFatigue);
        Assert.Equal(1.316, s.SafetyFactorFatigue!.Value, 0.001);
    }

    [Fact]
    public void AStaticLoadHasNoFatigueFigure()
    {
        var s = Compression();
        s.Length1 = 65;
        s.Length2 = 55;
        s.Calculate();
        Assert.Null(s.SafetyFactorFatigue);
        s.DynamicLoad = true;
        s.Calculate();
        Assert.NotNull(s.SafetyFactorFatigue);
        // And nothing is left over from that run when the load is static again.
        s.DynamicLoad = false;
        s.Calculate();
        Assert.Null(s.SafetyFactorFatigue);
        Assert.Null(s.FatigueLine);
    }

    [Fact]
    public void PeeningCountsOnlyWhereTheStandardLetsIt()
    {
        var s = Compression();
        s.DynamicLoad = true;
        s.Length1 = 65;
        s.Length2 = 55;
        s.Calculate();
        double plain = s.SafetyFactorFatigue!.Value;

        s.ShotPeened = true;
        s.Calculate();
        Assert.True(s.PeeningEffective);
        Assert.True(s.SafetyFactorFatigue > plain);

        // Coils closer together than the wire is thick: the shot does not reach inside.
        var tight = Compression();
        tight.FreeLength = 50;
        tight.ShotPeened = tight.DynamicLoad = true;
        tight.Length1 = 48;
        tight.Length2 = 45;
        tight.Calculate();
        Assert.False(tight.PeeningEffective);
        Assert.Contains("Shot peening is left out", tight.FatigueNote);
        Assert.Contains("not shot peened", tight.FatigueLine!.Source);
    }

    // ------------------------------------------------------------------ extension

    private static ExtensionSpringEngine Extension() => new()
    {
        WireDiameter = 2, MeanCoilDiameter = 16, ActiveCoils = 40, HookType = "German",
        TensileStrength = 1700, InitialTensionInput = 20, Deflection1Input = 10, Deflection2Input = 30
    };

    [Fact]
    public void ExtensionBodyCheckUsesTheUncorrectedStress()
    {
        var s = Extension();
        s.Calculate();
        double tau = 8 * s.Force2 * 16 / (Math.PI * 8);
        Assert.Equal(tau, s.ShearStress2, 9);
        Assert.Equal(0.45 * 1700 / tau, s.SafetyFactorBody, 9);
        Assert.Equal(3.01, s.SafetyFactorBody, 0.01);
        Assert.Equal("Hook", s.CriticalLocation);
        Assert.True(s.SafetyFactorHook < s.SafetyFactorBody);
    }

    /// <summary>EN 13906-2 Eq. (13) and (14), by hand for w = 8 and Rm = 1700.</summary>
    [Theory]
    [InlineData(ExtensionSpringEngine.CoilingBench, 0.085)]
    [InlineData(ExtensionSpringEngine.CoilingAutomatic, 0.045)]
    public void InitialTensionFollowsTheWindingMethod(string method, double share)
    {
        var s = Extension();
        s.InitialTensionInput = 0;
        s.CoilingMethod = method;
        s.Calculate();
        Assert.Equal(share * 1700, s.InitialStress, 6);
        Assert.Equal(s.InitialTensionMax, s.InitialTension, 9);
        Assert.False(s.InitialTensionTooHigh);
    }

    /// <summary>
    /// The automatic value was written into the input, so the first one stayed for good.
    /// </summary>
    [Fact]
    public void AnAutomaticInitialTensionFollowsTheWire()
    {
        var s = Extension();
        s.InitialTensionInput = 0;
        s.Calculate();
        double thin = s.InitialTension;
        s.WireDiameter = 3;
        s.Calculate();
        Assert.True(s.InitialTension > 2 * thin);
        Assert.Equal(0, s.InitialTensionInput);
    }

    [Fact]
    public void TooMuchInitialTensionIsNamedAndASlackCoilHasNone()
    {
        var s = Extension();
        s.Calculate();
        Assert.True(s.InitialTensionTooHigh);        // 20 N against 15 N on a coiler
        Assert.Contains(s.Validate(), e => e.Contains("automatic coiler"));
        s.CoilingMethod = ExtensionSpringEngine.CoilingBench;
        s.Calculate();
        Assert.False(s.InitialTensionTooHigh);       // 28 N on a bench

        s.CoilingMethod = ExtensionSpringEngine.CoilingAutomatic;
        s.InitialTensionInput = 0;
        s.MeanCoilDiameter = 44;                     // w = 22: the equation goes negative
        s.Calculate();
        Assert.Equal(0, s.InitialTension);
    }

    /// <summary>The larger force counts, in whichever box it was typed.</summary>
    [Fact]
    public void TheOrderOfThePositionsDoesNotMatter()
    {
        var a = Extension();
        a.Calculate();
        var b = Extension();
        (b.Deflection1Input, b.Deflection2Input) = (30, 10);
        b.Calculate();
        var one = Extension();
        (one.Deflection1Input, one.Deflection2Input) = (30, 0);
        one.Calculate();

        Assert.Equal(a.SafetyFactorBody, b.SafetyFactorBody, 9);
        Assert.Equal(a.SafetyFactorHook, b.SafetyFactorHook, 9);
        Assert.Equal(a.SafetyFactorHook, one.SafetyFactorHook, 9);
        Assert.Equal(a.MaxForce, b.MaxForce, 6);
    }

    [Fact]
    public void WithoutAWorkingPositionThereIsNoVerdict()
    {
        var s = Extension();
        s.Deflection1Input = s.Deflection2Input = 0;
        s.Calculate();
        Assert.False(s.HasWorkingPosition);
        Assert.DoesNotContain(s.Validate(), e => e.Contains("UNSAFE"));
        // The largest force is still found, and it does not depend on a position.
        var loaded = Extension();
        loaded.Calculate();
        Assert.Equal(loaded.MaxForce, s.MaxForce, 6);
        // And the hook, which sets it here, is shown exactly at its limit, not past it.
        Assert.Equal("hook", s.MaxForceLimitedBy);
        Assert.Equal(0.70 * 1700, s.HookBendingStress, 6);
    }

    // ------------------------------------------------------------------ torsion

    private static TorsionSpringEngine Torsion(string grade, string direction) => new()
    {
        WireDiameter = 2.5, MeanCoilDiameter = 20, ActiveCoils = 8, Leg1Length = 40, Leg2Length = 40,
        MaterialGrade = grade, TensileStrength = 1700, LoadDirection = direction,
        Angle1Input = 30, Angle2Input = 90
    };

    /// <summary>
    /// EN 13906-3: the same 0,70 Rm both ways; the curvature factor counts for opening only.
    /// </summary>
    [Fact]
    public void TorsionUsesTheCurvatureFactorForOpeningOnly()
    {
        var closing = Torsion("SH", "Closing");
        var opening = Torsion("SH", "Opening");
        closing.Calculate();
        opening.Calculate();

        Assert.Equal(1190, closing.AllowableBendingStress, 9);
        Assert.Equal(1190, opening.AllowableBendingStress, 9);
        Assert.Equal(32 * closing.Torque2 / (Math.PI * Math.Pow(2.5, 3)), closing.BendingStress2, 9);
        Assert.Equal(closing.BendingStress2 * closing.StressCorrectionFactor, opening.BendingStress2, 9);
        Assert.Equal(1.56, closing.SafetyFactorStatic, 0.01);
        Assert.Equal(closing.MaxTorque, opening.MaxTorque * opening.StressCorrectionFactor, 6);
        // At the largest torque the safety is exactly 1, in both directions.
        foreach (var s in new[] { closing, opening })
            Assert.Equal(s.AllowableBendingStress, s.StaticStressFactor * 32 * s.MaxTorque / (Math.PI * Math.Pow(2.5, 3)), 6);
    }

    [Fact]
    public void TorsionFatigueExistsForDhWireThatClosesOnly()
    {
        var dh = Torsion("DH", "Closing");
        dh.Calculate();
        Assert.Equal(dh.StressCorrectionFactor * dh.BendingStress2, dh.CorrectedStress2, 9);
        Assert.Equal(1.11, dh.SafetyFactorFatigue!.Value, 0.03);

        foreach (var s in new[] { Torsion("SH", "Closing"), Torsion("DH", "Opening") })
        {
            s.Calculate();
            Assert.Null(s.SafetyFactorFatigue);
            Assert.Contains("test", s.FatigueNote);
        }

        dh.WireDiameter = 4.5;
        dh.MeanCoilDiameter = 36;
        dh.Calculate();
        Assert.Null(dh.SafetyFactorFatigue);
    }

    /// <summary>The page reuses one engine: a cleared angle must not keep its old stress.</summary>
    [Fact]
    public void AClearedAngleLeavesNoStressBehind()
    {
        var s = Torsion("SH", "Closing");
        s.Calculate();
        s.Angle1Input = s.Angle2Input = 0;
        s.Calculate();
        Assert.Equal(0, s.BendingStress1);
        Assert.Equal(0, s.BendingStress2);
        Assert.Equal(0, s.Torque2);
        Assert.False(s.HasWorkingPosition);
        Assert.DoesNotContain(s.Validate(), e => e.Contains("UNSAFE"));
    }
}
