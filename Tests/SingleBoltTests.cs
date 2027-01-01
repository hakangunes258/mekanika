using System;
using System.Collections.Generic;
using System.Linq;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// Anchors for the Nov 2026 review of the single bolt module. The default joint
/// is the page's own worked example: M12 class 8.8 through-bolt with nut and two
/// washers, 2 x 15 mm S235JR, D_A 36, every friction 0,12, torque wrench, SV1,
/// F_A swinging 2 kN to 10 kN, 5 kN of residual clamp force required.
/// </summary>
public class SingleBoltTests
{
    private static SingleBoltInput Default() => new()
    {
        BoltSize = "M12",
        StrengthClass = "8.8",
        BoltStandard = "ISO4014",
        BoltLength = 65,
        JointType = JointType.ThroughHole,
        BoltingType = BoltingType.SV1,
        TighteningMethod = "Torque wrench",
        SurfaceCondition = "Custom",
        FrictionThread = 0.12,
        FrictionHead = 0.12,
        InterfaceFriction = 0.12,
        NumberOfInterfaces = 1,
        UseWasherUnderHead = true,
        UseWasherUnderNut = true,
        AxialForceMin = 2000,
        AxialForceMax = 10000,
        RequiredResidualClampForce = 5000,
        AutoCalculateLoadIntroductionFactor = true,
        ClampedParts = new List<ClampedPart>
        {
            // The page writes the assembly outside diameter onto the FIRST part
            // only, so the fixture does the same - otherwise the compliance comes
            // out slightly different from what the page shows.
            new() { Thickness = 15, MaterialName = "S235JR", ElasticModulus = 210000, HoleDiameter = 13.5, OuterDiameter = 36, SurfaceFinish = "Rolled" },
            new() { Thickness = 15, MaterialName = "S235JR", ElasticModulus = 210000, HoleDiameter = 13.5, SurfaceFinish = "Rolled" }
        }
    };

    private static SingleBoltResult Run(SingleBoltInput input)
        => new BoltCalculationEngine().Calculate(input);

    /// <summary>
    /// The worked example, so a change to any of the chain below is visible.
    /// Every figure here was read off the running page.
    /// </summary>
    [Fact]
    public void TheWorkedExampleReproduces()
    {
        var r = Run(Default());

        Assert.Equal(84.3, r.As, 1);
        // The page reads 0,1254 for this joint. The fixture lands 0,9 % away
        // because some of the page's own defaults (washer lookup, surface
        // condition) are not replicated here, so the tolerance is deliberate -
        // what this pins is the chain, not the last digit.
        Assert.Equal(0.1254, r.PhiN, 0.002);
        Assert.Equal(33.5, r.FZ_total_um, 0.1);
        Assert.Equal(8478, r.FZ, 40.0);
        Assert.Equal(1254, r.FSA, 15.0);
        Assert.Equal(22222, r.FM_min, 60.0);
        Assert.Equal(37778, r.FM_max, 100.0);     // alpha_A 1,7
        Assert.Equal(43110, r.F09_max, 20.0);
    }

    /// <summary>
    /// The transverse force reached NOTHING. LoadCase defaulted to AxialOnly and
    /// no control on the page ever changed it, so the page zeroed F_Q and M_B on
    /// every run: entering 4000 N left every result byte-identical.
    ///
    /// VDI 2230 R1: F_KQ,req = F_Q/(q_F mu_T) = 4000/(1 x 0,12) = 33 333 N.
    /// </summary>
    [Fact]
    public void TransverseForceSetsTheRequiredClampForce()
    {
        var input = Default();
        input.ShearForce = 4000;
        input.LoadCase = LoadCaseType.AxialAndTransverse;
        var r = Run(input);

        Assert.Equal(4000.0 / (1 * 0.12), r.FKR_slip, 0);
        Assert.Equal(r.FKR_slip, r.FKR_min, 0);

        // And it must change the answer: this M12 cannot hold that joint.
        var baseline = Run(Default());
        Assert.True(r.FM_min > 2 * baseline.FM_min);
        Assert.True(r.SF_clamp < 1.0, "the bolt cannot deliver 33 kN of clamp force");
        Assert.NotEmpty(r.Errors);
    }

    /// <summary>
    /// The slip safety factor was FK_min x mu_T x q / F_Q, and FK_min collapses to
    /// FKR_min, which when slip governs IS F_Q/(q mu_T) - so the ratio was 1,00 BY
    /// CONSTRUCTION, reported in red for every joint with a transverse load. It is
    /// now measured against the clamp force the bolt can be relied on to deliver,
    /// the same quantity the clamp margin uses, so the two agree exactly whenever
    /// slip is what sets the requirement.
    /// </summary>
    [Fact]
    public void TheSlipSafetyFactorIsAMarginAndNotAnIdentity()
    {
        var input = Default();
        input.ShearForce = 4000;
        input.LoadCase = LoadCaseType.AxialAndTransverse;
        var r = Run(input);

        Assert.NotEqual(1.0, Math.Round(r.SF_slip, 2));
        Assert.Equal(
            r.FKR_available * input.InterfaceFriction * input.NumberOfInterfaces / 4000.0,
            r.SF_slip, 6);

        // Slip governs FKR_min here, so the two margins are the same number.
        Assert.Equal(r.FKR_slip, r.FKR_min, 0);
        Assert.Equal(r.SF_clamp, r.SF_slip, 6);
        Assert.True(r.SF_slip < 1.0, "this M12 cannot hold 4 kN of shear by friction");
    }

    /// <summary>
    /// A negative safety factor is not a result. With an impact wrench the available
    /// residual clamp force goes negative and the margin read -0,93, while the
    /// separation case of the same joint reported 0,00 for the same condition.
    /// </summary>
    [Fact]
    public void AnOpenJointHasAZeroClampMarginAndNotANegativeOne()
    {
        var input = Default();
        input.RequiredResidualClampForce = 5000;
        input.TighteningMethod = "Impact wrench";
        var r = Run(input);

        Assert.True(r.FKR_available < 0, "the bolt cannot be preloaded hard enough");
        Assert.Equal(0.0, r.SF_clamp);
        Assert.Equal(999.0, r.SF_slip);     // no transverse load
    }

    /// <summary>
    /// A working moment at the interface tries to lift one edge. The clamp force
    /// has to keep the whole face in compression:
    ///   F_K,req = M_B . A/W, with A and W of the annular interface.
    /// The engine never read the field at all.
    /// </summary>
    [Fact]
    public void BendingMomentSetsAClampForceRequirement()
    {
        var input = Default();
        input.BendingMoment = 200_000;        // 200 Nm in Nmm
        input.LoadCase = LoadCaseType.AxialAndTransverse;
        var r = Run(input);

        double DA = 36, dh = 13.5;
        double area = Math.PI * (DA * DA - dh * dh) / 4.0;
        double W = Math.PI * (Math.Pow(DA, 4) - Math.Pow(dh, 4)) / (32.0 * DA);
        Assert.Equal(200_000 * area / W, r.FKR_moment, 0);

        Assert.True(r.FKR_moment > 0);
        Assert.Equal(Math.Max(5000, r.FKR_moment), r.FKR_min, 0);

        // Zero moment must leave it alone.
        Assert.Equal(0.0, Run(Default()).FKR_moment);
    }

    /// <summary>
    /// SF_clamp used to be FK_min/FKR_min, which is 1,00 BY CONSTRUCTION because
    /// FM_min is sized as FKR_min + FZ + FPA - so every user who entered a
    /// required clamp force saw a red FAIL at exactly 1,00. It is now the clamp
    /// force the bolt can really deliver against what the joint needs, and it
    /// moves.
    /// </summary>
    [Fact]
    public void ClampMarginIsNotOneByConstruction()
    {
        var r = Run(Default());

        Assert.NotEqual(1.0, r.SF_clamp, 2);
        Assert.Equal(r.FKR_available / r.FKR_min, r.SF_clamp, 9);

        // It is F_M,zul/alpha_A less the losses.
        Assert.Equal(r.F09_max / r.AlphaA - r.FZ - r.FPA, r.FKR_available, 6);

        // A lighter requirement must give a larger margin.
        var easier = Default();
        easier.RequiredResidualClampForce = 1000;
        Assert.True(Run(easier).SF_clamp > r.SF_clamp);
    }

    /// <summary>
    /// A joint that comes apart has failed whether or not a clamp force was
    /// requested. The check was guarded on FKR_min > 0, so a joint the page
    /// itself showed with a negative working clamp force reported "n/a, no clamp
    /// force required".
    /// </summary>
    [Fact]
    public void AJointThatOpensIsReportedEvenWithNoClampRequirement()
    {
        var input = Default();
        input.RequiredResidualClampForce = 0;
        input.AxialForceMax = 60000;          // far past this bolt
        input.AxialForceMin = 0;
        var r = Run(input);

        Assert.True(r.FKR_available <= 0, "this load opens the joint");
        Assert.Contains("opens", string.Join(" ", r.Errors));
        Assert.Equal(0.0, r.SF_clamp);
    }

    /// <summary>
    /// The required bolt length was computed, displayed, and never compared with
    /// the bolt selected. A 45 mm bolt sat beside "Required 50 mm" in silence.
    /// </summary>
    [Fact]
    public void ABoltTooShortIsRefused()
    {
        var shortBolt = Default();
        shortBolt.BoltLength = 45;
        var r = Run(shortBolt);

        Assert.False(r.BoltLengthSufficient);
        Assert.Contains("needs", string.Join(" ", r.Errors));

        Assert.True(Run(Default()).BoltLengthSufficient);
    }

    /// <summary>
    /// With a washer fitted the head bears on the WASHER and the washer bears on
    /// the part over its own, much larger, outside diameter. Judging the part by
    /// the head-on-washer pressure was the wrong pressure against the wrong
    /// limit: 419,6 MPa against S235's 490 for a part really at about 111.
    /// </summary>
    [Fact]
    public void SurfacePressureIsJudgedOnWhatThePartBears()
    {
        var r = Run(Default());

        Assert.True(r.WasherCarriesTheHeadPressure);
        Assert.Equal(r.PressureWasherHead, r.PressureOnPartHead, 6);
        Assert.True(r.PressureOnPartHead < r.PressureHead / 2,
            "the washer spreads the load over a far larger area");
        Assert.Equal(r.PressureAllowable / Math.Max(r.PressureOnPartHead, r.PressureOnPartNut),
                     r.SF_pressure, 6);

        // Without washers the head bears directly and the two coincide.
        var bare = Default();
        bare.UseWasherUnderHead = false;
        bare.UseWasherUnderNut = false;
        var b = Run(bare);
        Assert.False(b.WasherCarriesTheHeadPressure);
        Assert.Equal(b.PressureHead, b.PressureOnPartHead, 6);
        Assert.True(b.SF_pressure < r.SF_pressure);
    }

    /// <summary>
    /// Yield and angle controlled tightening take the bolt TO its yield point by
    /// design, so VDI 2230 puts alpha_A at 1 for them. They were listed at 1,06
    /// and 1,20, which produced a comfortable-looking "yield safety factor" of
    /// 1,78 for a method whose whole principle is reaching yield.
    /// </summary>
    [Theory]
    [InlineData("Yield controlled")]
    [InlineData("Angle controlled")]
    public void YieldControlledMethodsAreFlaggedAndHaveNoScatterMargin(string method)
    {
        var tightening = BoltService.TighteningMethods.Single(t => t.Method == method);

        Assert.True(tightening.IsYieldControlled);
        Assert.Equal(1.0, tightening.AlphaA_typical, 9);
    }

    /// <summary>
    /// Torque-controlled methods are not flagged, and an impact wrench is the
    /// worst of them - it was listed at 2,0 where the table runs to about 2,5-4.
    /// </summary>
    [Fact]
    public void TorqueMethodsKeepTheirScatter()
    {
        var wrench = BoltService.TighteningMethods.Single(t => t.Method == "Torque wrench");
        Assert.False(wrench.IsYieldControlled);
        Assert.Equal(1.7, wrench.AlphaA_typical, 9);     // VDI 2230 Example B1

        var impact = BoltService.TighteningMethods.Single(t => t.Method == "Impact wrench");
        Assert.False(impact.IsYieldControlled);
        Assert.True(impact.AlphaA_typical >= 2.5, "an unadjusted impact wrench is worse than 2,0");

        // The scatter must rise monotonically from the measured methods to the
        // crudest one, or the table has been mis-entered.
        var ultrasonic = BoltService.TighteningMethods.Single(t => t.Method == "Ultrasonic");
        var hydraulic = BoltService.TighteningMethods.Single(t => t.Method == "Hydraulic tensioner");
        Assert.True(hydraulic.AlphaA_typical < wrench.AlphaA_typical);
        // VDI 2230 Table A8: the low end for long bolts, the high end for short ones.
        Assert.Equal(1.2, BoltService.TighteningFactor(hydraulic, 6), 9);
        Assert.Equal(1.6, BoltService.TighteningFactor(hydraulic, 1), 9);
        Assert.Equal(1.4, BoltService.TighteningFactor(hydraulic, 3.5), 9);
        Assert.Equal(1.7, BoltService.TighteningFactor(wrench, 1), 9);
        // The bolt circle page finds the method by its factor, so no two may share one.
        var typical = BoltService.TighteningMethods.Where(t => !t.IsYieldControlled).Select(t => t.AlphaA_typical).ToList();
        Assert.Equal(typical.Count, typical.Distinct().Count());
        Assert.True(ultrasonic.AlphaA_typical < wrench.AlphaA_typical);
        Assert.True(ultrasonic.AlphaA_typical > 1.0, "a measurement is not perfect");
    }

    /// <summary>
    /// A tapped hole is the one configuration where the THREAD can strip rather
    /// than the bolt stretch, and nothing checked it. The minimum engagement
    /// depends on the tapped material: a class 8.8 bolt into aluminium needs
    /// roughly twice what it needs into steel.
    /// </summary>
    [Fact]
    public void TappedHoleThreadEngagementIsChecked()
    {
        var steel = Default();
        steel.JointType = JointType.TappedHole;
        steel.BoltingType = BoltingType.SV4;
        steel.BoltLength = 45;
        var rs = Run(steel);

        Assert.Equal(0.8 * rs.d, rs.MinThreadEngagement, 6);
        Assert.Equal("steel", rs.ThreadEngagementMaterial);

        var alu = Default();
        alu.JointType = JointType.TappedHole;
        alu.BoltingType = BoltingType.SV4;
        alu.BoltLength = 45;
        alu.ClampedParts[1].MaterialName = "AlMgSi1 (6082)";
        var ra = Run(alu);

        Assert.Equal("aluminium", ra.ThreadEngagementMaterial);
        Assert.Equal(2.0 * ra.d, ra.MinThreadEngagement, 6);
        Assert.True(ra.MinThreadEngagement > rs.MinThreadEngagement);

        // A through-bolt has no tapped thread to strip.
        Assert.Equal(0.0, Run(Default()).MinThreadEngagement);
    }

    // ===================== Dec 2026 report (SB-01 ... SB-21) =====================

    private static SingleBoltInput Tapped(string bodyMaterial = "S235JR")
    {
        var t = Default();
        t.JointType = JointType.TappedHole;
        t.BoltingType = BoltingType.SV4;
        t.UseWasherUnderNut = false;
        t.ClampedParts[1].MaterialName = bodyMaterial;
        return t;
    }

    /// <summary>SB-01: the utilization field was read by nothing; F_M,zul is linear in nu.</summary>
    [Fact]
    public void YieldUtilizationSetsThePreloadCapacity()
    {
        var at90 = Run(Default());
        var low = Default();
        low.YieldUtilization = 0.80;
        var at80 = Run(low);

        Assert.Equal(0.80 / 0.90, at80.F09_max / at90.F09_max, 3);
        Assert.Equal(0.80, at80.YieldUtilization, 6);

        var bad = Default();
        bad.YieldUtilization = 1.2;
        Assert.Contains(Run(bad).Errors, e => e.Contains("yield utilization"));
    }

    /// <summary>SB-02: the custom washer was shown and the standard one calculated.</summary>
    [Fact]
    public void TheCustomWasherIsTheOneCalculated()
    {
        var custom = Default();
        custom.IsCustomWasher = true;
        custom.CustomWasherD1 = 13;
        custom.CustomWasherD2 = 40;
        custom.CustomWasherH = 3;
        var r = Run(custom);

        // On the part: washer OD down to the larger of washer bore and hole (13,5).
        double area = Math.PI / 4 * (40 * 40 - 13.5 * 13.5);
        Assert.Equal(r.FM_max / area, r.PressureWasherHead, 3);
        Assert.True(r.PressureOnPartHead < Run(Default()).PressureOnPartHead,
            "a 40 mm washer spreads the load over more than the 24 mm standard one");
    }

    /// <summary>SB-03: DIN 912 was calculated with the hex head's k and d_w.</summary>
    [Fact]
    public void SocketHeadBoltsUseTheirOwnHeadGeometry()
    {
        var din = Default();
        din.BoltStandard = "DIN912";
        var r = Run(din);

        var socket = BoltService.GetBolt("DIN912", "M12")!;
        var hex = BoltService.GetBolt("ISO4014", "M12")!;
        Assert.NotEqual(hex.k, socket.k);
        Assert.Equal(socket.k, r.HeadThickness, 6);
    }

    /// <summary>
    /// SB-04: in a tapped joint the last part is the tapped body. It is outside lK,
    /// and the length the auto-size proposes passes the engagement check it is
    /// measured against - it used to fail it.
    /// </summary>
    [Fact]
    public void TheTappedBodyIsNotClampedAndTheAutoLengthPassesItsOwnCheck()
    {
        var through = Run(Default());
        var probe = Run(Tapped());

        // Body (15) out, under-nut washer out; the head washer stays.
        Assert.Equal(15.0, probe.TappedBodyThickness, 6);
        Assert.True(probe.ClampLength < through.ClampLength - 15 + 1e-9);

        double L = BoltCalculationEngine.RequiredTappedLength(probe.ClampLength, probe.d, "S235JR");
        var t = Tapped();
        t.BoltLength = L;
        var r = Run(t);
        Assert.Equal(L, r.BoltLength, 6);
        Assert.True(r.ThreadEngagementSufficient);
        Assert.DoesNotContain(r.Errors, e => e.Contains("Thread engagement"));

        // Into aluminium the 15 mm body cannot hold 2,0 d = 24 mm of thread at any length.
        var alu = Tapped("AlMgSi1 (6082)");
        alu.BoltLength = 80;
        Assert.Contains(Run(alu).Errors, e => e.Contains("No bolt length"));

        var single = Tapped();
        single.ClampedParts.RemoveAt(1);
        Assert.Contains(Run(single).Errors, e => e.Contains("at least two parts"));
    }

    /// <summary>SB-05: a moment with no usable D_A is an error and is flagged, not a warning.</summary>
    [Fact]
    public void AMomentThatCannotBeEvaluatedIsAnError()
    {
        var m = Default();
        m.ClampedParts[0].OuterDiameter = 0;
        m.BendingMoment = 50000;
        var r = Run(m);

        // The engine reads D_A from the first part only; 0 means "auto", which is
        // a cone value and not an interface, so the moment cannot be evaluated.
        Assert.Equal(0.0, r.FKR_moment);
        Assert.True(r.MomentNotEvaluated);
        Assert.Contains(r.Errors, e => e.Contains("NOT evaluated"));
    }

    /// <summary>
    /// SB-11: sigma_ASV is the endurance limit. Below it there is no finite life
    /// and no damage, whatever the cycle count - 10^12 used to report D = 100 and
    /// an error beside an 8,40 "OK".
    /// </summary>
    [Fact]
    public void BelowTheEnduranceLimitThereIsNoDamage()
    {
        var f = Default();
        f.LoadType = LoadType.Pulsating;
        f.DesignLoadCycles = 1e12;
        var r = Run(f);

        Assert.True(r.SigmaA <= r.SigmaASV);
        Assert.True(r.FatigueEndurance);
        Assert.True(double.IsPositiveInfinity(r.FatigueLife));
        Assert.Equal(0.0, r.FatigueDamage);
        Assert.DoesNotContain(r.Errors, e => e.Contains("fatigue life"));
    }

    /// <summary>VDI 2230 Eq. (5.5/19), worked by hand. The class from 8.8 up must not enter it.</summary>
    [Theory]
    [InlineData("M8", 54.1875)]
    [InlineData("M12", 48.875)]
    [InlineData("M16", 46.21875)]
    [InlineData("M30", 42.5)]
    public void TheFatigueLimitIsThatOfVdi2230ForEveryHighStrengthClass(string size, double limit)
    {
        SingleBoltResult Of(string cls, double rz = 16)
        {
            var i = Default();
            (i.BoltSize, i.StrengthClass, i.ThreadRoughness) = (size, cls, rz);
            return Run(i);
        }
        foreach (var cls in new[] { "8.8", "9.8", "10.9", "12.9" }) Assert.Equal(limit, Of(cls).SigmaASV, 9);

        // Our own reductions, for what VDI 2230 has no value for: both only ever lower it.
        Assert.True(Of("4.6").SigmaASV < Of("5.6").SigmaASV && Of("5.6").SigmaASV < limit);
        Assert.Equal(limit / 2, Of("8.8", 25).SigmaASV, 9);
    }

    /// <summary>Above sigma_ASV: N = 2e6 (sigma_ASV/sigma_a)^5 and D = n/N, uncapped.</summary>
    [Fact]
    public void AboveTheEnduranceLimitTheLifeFollowsTheSlope()
    {
        var f = Default();
        f.LoadType = LoadType.Pulsating;
        f.AxialForceMin = 0;
        f.AxialForceMax = 90000;
        f.RequiredResidualClampForce = 0;
        f.DesignLoadCycles = 1e5;
        var r = Run(f);

        Assert.True(r.SigmaA > r.SigmaASV);
        Assert.False(r.FatigueEndurance);
        double n = Math.Max(1000, 2e6 * Math.Pow(r.SigmaASV / r.SigmaA, 5));
        Assert.Equal(n, r.FatigueLife, 3);
        Assert.Equal(1e5 / n, r.FatigueDamage, 6);
    }

    /// <summary>SB-12: a shank longer than the clamp length cannot stretch beyond it.</summary>
    [Fact]
    public void TheShankIsCappedAtTheClampLength()
    {
        var atLk = Default();
        var probe = Run(atLk);
        atLk.ShankLength = probe.ClampLength;
        var longer = Default();
        longer.ShankLength = 100;

        Assert.Equal(Run(atLk).PhiN, Run(longer).PhiN, 9);
    }

    /// <summary>SB-13: the chamfer takes bearing area away (VDI 2230 R9, d_ha).</summary>
    [Fact]
    public void TheChamferReducesTheBearingArea()
    {
        var bare = Default();
        bare.UseWasherUnderHead = false;
        bare.UseWasherUnderNut = false;
        bare.ChamferDiameter = 16;
        var r = Run(bare);

        double area = Math.PI / 4 * (r.HeadDiameter * r.HeadDiameter - 16 * 16);
        Assert.Equal(r.FM_max / area, r.PressureHead, 3);

        var plain = Default();
        plain.UseWasherUnderHead = false;
        plain.UseWasherUnderNut = false;
        Assert.True(r.PressureHead > Run(plain).PressureHead);
    }

    /// <summary>SB-15: two slip faces halve the clamp force needed against slipping.</summary>
    [Fact]
    public void TwoSlipInterfacesHalveTheSlipRequirement()
    {
        var one = Default();
        one.ShearForce = 4000;
        var two = Default();
        two.ShearForce = 4000;
        two.NumberOfInterfaces = 2;

        Assert.Equal(4000 / (1 * 0.12), Run(one).FKR_slip, 3);
        Assert.Equal(4000 / (2 * 0.12), Run(two).FKR_slip, 3);
    }

    /// <summary>
    /// Changing the bolt standard went back to the first size of the list, so an M12 became an M3
    /// without a word. The size stays where the new list has it; otherwise the next larger one.
    /// </summary>
    [Theory]
    [InlineData("M12", "M12")]
    [InlineData("M36", "M36")]
    [InlineData("M33", "M36")]
    [InlineData("M64", "M36")]
    public void ChangingTheStandardKeepsTheSizeWhereItExists(string size, string expected)
        => Assert.Equal(expected, BoltService.NearestSize(BoltService.SocketHeadBolts, size)?.Size);

    // ===================== Jan 2027: what the comparison with VDI 2230 and KISSsoft found =====================

    /// <summary>
    /// VDI 2230 Eq. (5.4/21): the head turns on a ring between its own bearing diameter and the washer's bore.
    /// KISSsoft, M16 - 10.9 with a washer and friction 0,10: M_A / F_M = 2,178 mm.
    /// </summary>
    [Fact]
    public void WithAWasherTheHeadStillTurnsOnItsOwnBearingFace()
    {
        var input = Default();
        (input.BoltSize, input.StrengthClass, input.FrictionThread, input.FrictionHead) = ("M16", "10.9", 0.10, 0.10);
        foreach (var p in input.ClampedParts) (p.HoleDiameter, p.OuterDiameter) = (17.5, 50);
        var r = Run(input);
        Assert.Equal(2.178, r.MA * 1000 / r.FM_max, 0.002);

        // A wider washer changes nothing about it.
        (input.IsCustomWasher, input.CustomWasherD1, input.CustomWasherD2, input.CustomWasherH) = (true, 17, 50, 3);
        var wide = Run(input);
        Assert.Equal(r.MA / r.FM_max, wide.MA / wide.FM_max, 1e-9);
    }

    /// <summary>ISO 4762 Table 1, also printed in VDI 2230 Example B1 for M12: d_W 17,23 inside a head of 18 mm.</summary>
    [Fact]
    public void ASocketHeadBearsOnLessThanItsOutside()
    {
        var m12 = BoltService.GetBolt("DIN912", "M12")!;
        Assert.Equal((17.23, 18.0), (m12.dw, m12.dk));
        Assert.All(BoltService.SocketHeadBolts, b =>
        {
            Assert.InRange(b.dk - b.dw, 0.3, 1.5);
            Assert.True(b.dw > BoltService.GetHoleClearance(b.Size), b.Size);
        });
    }

    /// <summary>VDI 2230 5.2.2.2: a tapped joint uses SV 1, SV 2 and SV 4. Only SV 4 to SV 6 could be chosen.</summary>
    [Fact]
    public void ATappedJointCanHaveItsLoadAtTheOuterEnds()
    {
        SingleBoltResult With(BoltingType type) { var t = Tapped(); t.BoltingType = type; return Run(t); }
        var sv1 = With(BoltingType.SV1);
        var sv4 = With(BoltingType.SV4);
        Assert.True(sv1.LoadIntroductionFactor > sv4.LoadIntroductionFactor);
        Assert.True(sv1.FSA > sv4.FSA);
        // Where the load enters changes the bolt's share and not the stiffness of the parts.
        Assert.Equal(sv1.Phi, sv4.Phi, 12);
    }

    /// <summary>A factor typed by hand started at 0 for SV 1, which gave the bolt no part of the load.</summary>
    [Fact]
    public void TheStartingValueOfNIsTheLargestOfTheType()
    {
        var n = Enum.GetValues<BoltingType>().Select(BoltCalculationEngine.LargestLoadIntroductionFactor).ToList();
        Assert.Equal(new[] { 0.70, 0.57, 0.44, 0.42, 0.30, 0.15 }, n);
    }

    /// <summary>VDI 2230:2015 Table A9 gives 770 MPa for Cq45 with R_m 700; the library had 1250.</summary>
    [Fact]
    public void TheSurfacePressureLimitsDoNotExceedTheGuideline()
    {
        double Of(string name) => new MaterialService().GetMaterials().Single(m => m.Name == name).PermissibleSurfacePressure;
        Assert.True(Of("C45") <= 770.0 * 650 / 700);
        Assert.True(Of("16MnCr5") <= 1300.0 * 780 / 1000);
        Assert.Equal((490.0, 760.0, 1300.0), (Of("S235JR"), Of("S355JR"), Of("42CrMo4")));
    }

    /// <summary>
    /// The permissible preload of VDI 2230 Table A1, nu = 0,9. It was 9 to 17 % lower until Jan 2027: the torsion
    /// was taken as elastic on the core diameter, and 10.9 and 12.9 had 900 and 1080 MPa for 940 and 1100.
    /// </summary>
    [Theory]
    [InlineData("M6", "8.8", 0.12, 10.2), InlineData("M8", "8.8", 0.12, 18.6), InlineData("M12", "8.8", 0.12, 43.0)]
    [InlineData("M12", "8.8", 0.08, 45.2), InlineData("M12", "8.8", 0.24, 35.9), InlineData("M16", "8.8", 0.12, 80.9)]
    [InlineData("M20", "8.8", 0.12, 130), InlineData("M30", "8.8", 0.12, 300)]
    [InlineData("M12", "10.9", 0.10, 64.8), InlineData("M16", "10.9", 0.12, 118.8), InlineData("M24", "10.9", 0.12, 267)]
    [InlineData("M10", "12.9", 0.12, 50.8), InlineData("M16", "12.9", 0.10, 142.4), InlineData("M36", "12.9", 0.12, 729)]
    public void ThePermissiblePreloadIsThatOfTableA1(string size, string strength, double friction, double kN)
    {
        var input = Default();
        (input.BoltSize, input.StrengthClass, input.FrictionThread, input.FrictionHead) = (size, strength, friction, friction);
        input.BoltLength = 200;
        foreach (var p in input.ClampedParts) (p.HoleDiameter, p.OuterDiameter) = (BoltService.GetHoleClearance(size), 150);
        Assert.Equal(1, Run(input).F09_max / (kN * 1000), 0.01);
    }

    /// <summary>Two pages, one bolt: the single bolt gave 37,8 kN where the bolt circle gave 43,1.</summary>
    [Fact]
    public void TheBoltCircleGivesTheSamePermissiblePreload()
    {
        var circle = BoltCircleEngine.Example();                      // M12 - 8.8, friction 0,12, 90 %
        (circle.Material1, circle.Material2) = (TestMaterials.Steel(), TestMaterials.Steel());
        (circle.LimitPressure1, circle.LimitPressure2) = (490, 490);
        circle.Calculate();
        Assert.Equal(1, Run(Default()).F09_max / circle.PermissiblePreload, 1e-9);
    }

    /// <summary>VDI 2230 R8. Tension and half the torsion, by hand, and it falls when the bolt is used further.</summary>
    [Fact]
    public void TheBoltIsCheckedInServiceAtThePermissiblePreload()
    {
        var r = Run(Default());
        double ds = Math.Sqrt(4 * r.As / Math.PI);
        double tension = (r.F09_max + r.FSA) / r.As;
        double torsion = 0.5 * r.F09_max * r.d2 / 2 * (r.P / (Math.PI * r.d2) + 1.155 * 0.12) / (Math.PI / 16 * ds * ds * ds);
        Assert.Equal(640 / Math.Sqrt(tension * tension + 3 * torsion * torsion), r.SF_service, 1e-6);

        var full = Default();
        full.YieldUtilization = 1.0;
        full.AxialForceMax = 150000;
        var over = Run(full);
        Assert.True(over.SF_service < 1);
        Assert.Contains(over.Errors, e => e.Contains("yields in service"));
    }
}
