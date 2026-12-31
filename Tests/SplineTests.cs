using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

public class SplineTests
{
    private static Material Steel(double yield = 490) => new() { Name = "Steel", YieldStrength = yield, ElasticModulus = 210, TensileStrength = 700 };

    private static SplineEngine Example(Action<SplineEngine>? change = null)
    {
        var e = SplineEngine.Example();
        (e.ShaftMaterial, e.HubMaterial, e.Cycles) = (Steel(), Steel(), 0);
        return Run(e, change);
    }

    private static SplineEngine Cycling(double cycles = 10_000, Action<SplineEngine>? change = null)
        => Example(e => { e.Cycles = cycles; change?.Invoke(e); });

    private static SplineCycleCheck Cycle(SplineEngine e, string symbol) => e.CycleChecks.Single(c => c.Check.Symbol == symbol);

    private static SplineEngine Straight(Action<SplineEngine>? change = null) => Run(new SplineEngine
    {
        Profile = SplineProfile.StraightSided, StraightTeeth = 6, MinorDiameter = 28, MajorDiameter = 34, KeyWidth = 7,
        Length = 40, HubOutside = 55, Torque = 300, ShaftMaterial = Steel(), HubMaterial = Steel()
    }, change);

    private static SplineEngine Run(SplineEngine e, Action<SplineEngine>? change)
    {
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static double Of(SplineEngine e, string symbol) => e.Checks.Single(c => c.Symbol == symbol).Value;

    // ---------- geometry ----------

    /// <summary>
    /// The relations of DIN 5480-1 for shaft and hub. Two everyday sizes, 120 x 3 x 38 and 40 x 1.25 x 30, land exactly
    /// on the end of the range the standard gives for the profile shift, which confirms d_B = m z + 2 x m + 1.1 m.
    /// </summary>
    [Theory]
    [InlineData(120, 3, 38, 0.45)]
    [InlineData(40, 1.25, 30, 0.45)]
    [InlineData(25, 1.25, 18, 0.45)]
    [InlineData(50, 2, 24, -0.05)]
    public void Din5480_sizes(double dB, double m, int z, double shift)
    {
        var e = new SplineEngine { ReferenceDiameter = dB, DinModule = m, DinTeeth = z };
        Assert.Equal(shift, e.ProfileShift / m, 9);
        Assert.Equal(dB - 0.2 * m, e.ShaftTip, 9);
        Assert.Equal(dB - 2 * m, e.HubTip, 9);
        Assert.Equal(dB - 2.3 * m, e.ShaftRoot, 9);           // hobbed: 0.60 m
        Assert.Equal(dB, e.HubRoot, 9);                       // broached: 0.55 m
        Assert.Equal(0.9 * m, e.ContactHeight, 9);
        Assert.Contains(z, Enumerable.Range(e.DinTeethRange!.Value.From, e.DinTeethRange.Value.To - e.DinTeethRange.Value.From + 1));
    }

    [Fact]
    public void Every_number_of_teeth_offered_is_accepted_and_the_next_one_below_the_range_is_remarked()
    {
        foreach (var (dB, m) in new[] { (20.0, 1.0), (35, 2), (60, 2.5), (100, 5), (12, 0.8) })
        {
            var (from, to) = new SplineEngine { ReferenceDiameter = dB, DinModule = m }.DinTeethRange!.Value;
            for (var z = from; z <= to; z++)
                Assert.DoesNotContain(Example(e => { e.ReferenceDiameter = dB; e.DinModule = m; e.DinTeeth = z; e.HubOutside = 2 * dB; e.Torque = 1; }).Remarks, r => r.Contains("profile shift"));
            var above = SplineEngine.Example();
            (above.ReferenceDiameter, above.DinModule, above.DinTeeth) = (dB, m, to + 1);
            Assert.Contains(above.Validate(), t => t.Contains("do not fit the reference diameter"));
        }
    }

    /// <summary>Tooth and space fill the pitch at every height, and the half angle on the pitch circle is the tooth's own.</summary>
    [Fact]
    public void The_outline_belongs_to_the_tooth_thickness()
    {
        var e = Example();
        Assert.Equal(e.ShaftTooth / e.PitchDiameter, e.HalfAngle(e.PitchDiameter), 12);
        Assert.True(e.HalfAngle(e.ShaftTip) < e.HalfAngle(e.PitchDiameter));

        // The involute by its construction: a string unwound from the base circle.
        double rb = e.BaseDiameter / 2, roll = 0.62, r = rb * Math.Sqrt(1 + roll * roll);
        double turned = roll - Math.Atan(roll);                                  // from the foot of the flank to this point
        double pitchRoll = Math.Sqrt(Math.Pow(e.PitchDiameter / 2 / rb, 2) - 1), foot = pitchRoll - Math.Atan(pitchRoll);
        Assert.Equal(e.ShaftTooth / e.PitchDiameter + foot - turned, e.HalfAngle(2 * r), 12);

        var s = Straight();
        Assert.Equal(7, 34 * Math.Sin(s.HalfAngle(34)), 9);
    }

    [Fact]
    public void The_same_spline_entered_by_its_diameters_gives_the_same_result()
    {
        var din = Example();
        var own = Example(e =>
        {
            e.Profile = SplineProfile.Involute;
            (e.InvoluteModule, e.InvoluteTeeth, e.PressureAngle) = (1.25, 30, 30);
            (e.OwnShaftTip, e.OwnShaftRoot, e.OwnHubTip, e.OwnHubRoot, e.OwnToothThickness) = (din.ShaftTip, din.ShaftRoot, din.HubTip, din.HubRoot, din.ShaftTooth);
        });
        Assert.Equal(din.Checks.Select(c => Math.Round(c.Value, 9)), own.Checks.Select(c => Math.Round(c.Value, 9)));
    }

    // ---------- forces and stresses ----------

    /// <summary>p = 4 T / ((d1 + d2) h l i k), h = (d2 - d1) / 2, the form of the German teaching texts.</summary>
    [Fact]
    public void Flank_pressure_of_a_straight_spline()
    {
        var e = Straight();
        Assert.Equal(4 * 300_000.0 / ((28 + 34) * 3 * 40 * 6 * 0.75), e.Pressure, 9);
        Assert.Equal(e.Pressure * 0.75 / 0.9, Straight(x => { x.Centring = SplineCentring.Flank; x.LoadShare = x.UsualLoadShare; }).Pressure, 9);
        Assert.Equal(e.Pressure * 3 / 2.4, Straight(x => x.Chamfer = 0.3).Pressure, 9);
        Assert.Equal(e.Pressure * 1.5, Straight(x => x.ApplicationFactor = 1.5).Pressure, 9);
    }

    /// <summary>The pressures on the carrying flanks, summed as moments about the axis, are the torque again.</summary>
    [Fact]
    public void The_pressure_balances_the_torque()
    {
        foreach (var e in new[] { Example(), Straight() })
        {
            double low = e.MeanDiameter / 2 - e.ContactHeight / 2, sum = 0;
            const int n = 2000;
            for (var i = 0; i < n; i++) sum += e.Pressure * e.ContactHeight / n * e.Length * (low + (i + 0.5) * e.ContactHeight / n);
            Assert.Equal(e.DesignTorque * 1000, sum * e.Teeth * e.LoadShare, 3);
        }
    }

    /// <summary>
    /// F. Cura and A. Mura (Procedia Structural Integrity 5, 2017) give a spline with the factors of Niemann and DIN 5466-1:
    /// k = 1.02 for the teeth, k_l = 1.3 along them, 106.1 MPa at 700 Nm. The load share of 0.75 stands for both.
    /// </summary>
    [Fact]
    public void Flank_pressure_against_the_method_of_DIN_5466()
    {
        var e = Run(new SplineEngine
        {
            Profile = SplineProfile.Involute, InvoluteTeeth = 26, InvoluteModule = 1.27,
            OwnShaftTip = 33.02 + 1.63, OwnHubTip = 33.02 - 1.63, OwnShaftRoot = 31, OwnHubRoot = 36,
            Length = 12.5, HubOutside = 55, Torque = 700, ShaftMaterial = Steel(700), HubMaterial = Steel(700)
        }, null);
        Assert.Equal(1.63, e.ContactHeight, 9);
        Assert.InRange(e.Pressure, 106.1 * 0.99, 106.1 * 1.01);
        Assert.Equal(106.1, e.Pressure * 0.75 * 1.02 * 1.3, 1);
    }

    /// <summary>AGMA 945-A18 Eq. (7) is 5000 D^3.5 / T in inches and pound-inches, as Dudley printed it.</summary>
    [Fact]
    public void The_useful_length_falls_with_the_torque()
    {
        var e = Example();
        double inches = e.MeanDiameter / 25.4, poundInches = e.Torque * 1000 / (25.4 * 4.44822);
        Assert.InRange(e.LongestUsefulLength, 0.99 * 25.4 * 5000 * Math.Pow(inches, 3.5) / poundInches, 1.01 * 25.4 * 5000 * Math.Pow(inches, 3.5) / poundInches);
        Assert.Equal(e.LongestUsefulLength / 2, Example(x => x.Torque *= 2).LongestUsefulLength, 9);
    }

    /// <summary>
    /// A thin hub: the hoop stress from the flanks alone becomes T tan(alpha) / (pi D t l), the term for the radial load
    /// in Dudley's bursting check. Found here from the two halves of the ring being pulled apart.
    /// </summary>
    [Fact]
    public void A_thin_hub_is_a_ring_under_pressure()
    {
        var e = Example();
        double t = 0.05, l = e.Length, q = e.SpreadingForce / (Math.PI * e.HubRoot * l);
        double lame = q * (Math.Pow(e.HubRoot + 2 * t, 2) + e.HubRoot * e.HubRoot) / (Math.Pow(e.HubRoot + 2 * t, 2) - e.HubRoot * e.HubRoot);
        double dudley = e.DesignTorque * 1000 * Math.Tan(Math.PI / 6) / (Math.PI * e.PitchDiameter * t * l);
        Assert.InRange(lame / dudley, 0.99, 1.01);
        Assert.Equal(0, Straight().SpreadingForce);
    }

    [Fact]
    public void Core_torsion_of_a_solid_and_a_hollow_shaft()
    {
        Assert.Equal(16 * 300_000 / (Math.PI * Math.Pow(28, 3)), Straight().ShearCore, 9);
        Assert.Equal(16 * 300_000 * 28 / (Math.PI * (Math.Pow(28, 4) - Math.Pow(14, 4))), Straight(e => e.Bore = 14).ShearCore, 9);
    }

    [Fact]
    public void The_softer_part_sets_the_pressure_limit_and_each_part_its_own_shear()
    {
        var soft = Example(e => e.HubMaterial = Steel(245));
        Assert.Equal(0.9 * 245, soft.AllowablePressure, 9);
        Assert.Equal(Of(Example(), "S_τ1"), Of(soft, "S_τ1"), 9);
        Assert.Equal(Of(Example(), "S_τ2") / 2, Of(soft, "S_τ2"), 9);
    }

    /// <summary>The shear is taken where the flanks have their middle: shaft and hub share the pitch there.</summary>
    [Fact]
    public void The_teeth_are_measured_in_the_middle_of_the_flanks()
    {
        var e = Example();
        Assert.Equal(Math.PI * e.MeanDiameter / 30, e.ShaftToothMiddle + e.HubToothMiddle, 9);
        Assert.InRange(e.ShaftToothMiddle / e.HubToothMiddle, 0.95, 1.05);      // the profile shift moves the tooth, it does not thin it
        Assert.Equal(e.ToothForce / (e.ShaftToothMiddle * 35), e.ShearShaftTooth, 9);
        Assert.Equal(7, Straight().ShaftToothMiddle);
    }

    // ---------- torque cycles, AGMA 945 ----------

    [Theory]
    [InlineData(100, 1.8, 1.8)]
    [InlineData(1e3, 1.8, 1.8)]
    [InlineData(1e4, 1.0, 1.0)]
    [InlineData(1e5, 0.5, 0.4)]
    [InlineData(1e6, 0.4, 0.3)]
    [InlineData(1e7, 0.3, 0.2)]
    [InlineData(1e8, 0.225, 0.4 / 3)]
    public void Life_factors(double cycles, double oneWay, double bothWays)
    {
        Assert.Equal(oneWay, SplineFatigue.LifeFactor(cycles, false), 9);
        Assert.Equal(bothWays, SplineFatigue.LifeFactor(cycles, true), 9);
        Assert.True(SplineFatigue.LifeFactor(cycles * 30, false) < SplineFatigue.LifeFactor(cycles * 25, false) || cycles < 1e3);
    }

    /// <summary>
    /// The formulas of Machinery's Handbook in inches, pounds and psi, with their factors 9, 4 and Y = 1.5 as printed. A
    /// spline of 30 teeth, 20/40 pitch, 1.5 in, flat root: tip and root by ANSI B92.1.
    /// </summary>
    [Fact]
    public void The_handbook_in_inches()
    {
        const double D = 1.5, L = 1.0, ka = 1.25, kf = 0.5, tan = 0.57735026919, psi = 0.00689475729;
        double h = 0.9 / 20, T = 1000 / 0.112984829, w = (2.5 - (30 + 1.35) / 20) / 2, core = (30 - 1.35) / 20;
        var e = Run(new SplineEngine
        {
            Profile = SplineProfile.Involute, InvoluteTeeth = 30, InvoluteModule = 1.27,
            OwnShaftTip = 25.4 * (D + h), OwnHubTip = 25.4 * (D - h), OwnShaftRoot = 25.4 * core, OwnHubRoot = 25.4 * (30 + 1.35) / 20,
            Length = 25.4 * L, HubOutside = 25.4 * 2.5, Torque = 1000, ApplicationFactor = ka, Cycles = 1e5,
            ShaftMaterial = Steel(), HubMaterial = Steel()
        }, null);
        double thickness = Math.PI * D / 60;
        void Same(string symbol, double stress, double limit)
        {
            Assert.InRange(Cycle(e, symbol).Stress / (stress * kf * psi), 0.998, 1.002);
            Assert.InRange(Cycle(e, symbol).Limit / (limit * kf * psi), 0.99, 1.01);
        }
        Same("S_pN", 9 * (2 * T * ka / (9 * D * 30 * L * h * kf)), 9 * 1500);
        Same("S_τ1N", 4 * T * ka / (D * 30 * L * thickness * kf), 20_000);
        Same("S_TN", 16 * T * ka / (Math.PI * Math.Pow(core, 3) * kf), 20_000);
        Same("S_HN", ka * (T * tan / (Math.PI * D * w * L) + 4 * T / (D * D * L * 1.5)) / kf, 22_000);
    }

    [Fact]
    public void Which_steel_the_strength_stands_for()
    {
        Material Of(double strength, double modulus = 210) => new() { TensileStrength = strength, ElasticModulus = modulus };
        Assert.Null(SplineFatigue.SteelOf(Of(500)));
        Assert.Equal(SplineSteel.Hb160, SplineFatigue.SteelOf(Of(650)));
        Assert.Equal(SplineSteel.Hb230, SplineFatigue.SteelOf(Of(1000)));
        Assert.Equal(SplineSteel.Hb302, SplineFatigue.SteelOf(Of(1100)));
        Assert.Null(SplineFatigue.SteelOf(Of(700, 110)));
    }

    [Fact]
    public void The_softer_flank_and_each_parts_own_teeth()
    {
        var e = Cycling(change: x => x.ShaftSteel = SplineSteel.CaseHardened);
        Assert.Equal(93, Cycle(e, "S_pN").Limit, 9);
        Assert.Equal(345, Cycle(e, "S_τ1N").Limit, 9);
        Assert.Equal(138, Cycle(e, "S_τ2N").Limit, 9);
        Assert.Equal(345, Cycle(e, "S_TN").Limit, 9);
    }

    [Fact]
    public void More_cycles_and_a_reversing_torque_are_never_better()
    {
        var before = Cycling(20_000).CycleChecks;
        foreach (var worse in new[] { Cycling(30_000), Cycling(20_000, e => e.Reversing = true), Cycling(20_000, e => e.Length = 30), Cycling(20_000, e => e.Torque = 1100) })
            foreach (var (a, b) in before.Zip(worse.CycleChecks)) Assert.True(b.Check.Value <= a.Check.Value + 1e-12, a.Check.Name);
        Assert.True(Cycling(1e7).LargestTorque < Cycling(1e5).LargestTorque && Cycling(1e5).LargestTorque < Example().LargestTorque);
    }

    /// <summary>With a length above Eq. (7) the counted length changes with the torque, and T_max must allow for it.</summary>
    [Theory]
    [InlineData(35, SplineSteel.FromMaterial)]
    [InlineData(35, SplineSteel.CaseHardened)]
    [InlineData(150, SplineSteel.CaseHardened)]
    public void The_largest_torque_for_the_cycles_is_just_enough(double length, SplineSteel shaft)
    {
        SplineEngine With(double torque) => Cycling(1e5, e =>
        {
            e.Torque = torque; e.Length = length; e.ShaftSteel = shaft; e.HubOutside = 90;
            (e.ShaftMaterial, e.HubMaterial) = (Steel(1500), Steel(1500));
        });
        foreach (var start in new[] { 300.0, 1000, 3000 })
        {
            var most = With(start).LargestTorque;
            Assert.Empty(With(most * 0.9999).Findings);
            Assert.NotEmpty(With(most * 1.0001).Findings);
        }
    }

    [Fact]
    public void The_length_for_the_cycles()
    {
        SplineEngine With(double torque, double length) => Cycling(1e5, e => { e.Torque = torque; e.Length = length; });
        bool Teeth(SplineEngine e) => e.Findings.Any(c => c.Symbol is "S_pN" or "S_τ1N" or "S_τ2N" or "S_HN");
        var needed = With(500, 10).RequiredLength;
        Assert.False(Teeth(With(500, needed)));
        Assert.True(Teeth(With(500, needed - 1)));
        Assert.Equal(double.PositiveInfinity, With(3000, 35).RequiredLength);
        Assert.True(Teeth(With(3000, 500)));
    }

    [Fact]
    public void Cycles_reach_the_findings_and_only_where_there_is_a_method()
    {
        Assert.Contains(Cycling(1e7).Findings, c => c.Symbol == "S_TN" && c.Level == SplineLevel.Fail);
        Assert.Contains(Cycling(1e7).Findings, c => c.Symbol == "S_HN");
        Assert.Contains(Cycling(1e7).Findings, c => c.Symbol == "S_pN");
        Assert.Contains(Cycling(1e7, e => e.Length = 15).Findings, c => c.Symbol == "S_τ1N");
        Assert.Contains(Cycling(1e7, e => e.Length = 15).Findings, c => c.Symbol == "S_τ2N");
        Assert.DoesNotContain(Cycling(change: e => { e.Slides = true; e.OwnPressure = 100; }).CycleChecks, c => c.Check.Symbol == "S_pN");
        Assert.Empty(Straight(e => e.Cycles = 1e7).CycleChecks);
        Assert.Empty(Example().CycleChecks);
        Assert.Contains(Cycling(2e7).Remarks, r => r.Contains("10 million"));
    }

    [Fact]
    public void A_steel_without_limits_is_refused_only_for_cycles()
    {
        var soft = new Material { Name = "S235", YieldStrength = 235, TensileStrength = 360, ElasticModulus = 210 };
        var e = Example(x => x.HubMaterial = soft);
        e.Cycles = 1e5;
        Assert.Contains(e.Validate(), t => t.Contains("the hub's material, S235"));
        e.HubSteel = SplineSteel.CaseHardened;
        Assert.Empty(e.Validate());
        e.Cycles = -1;
        Assert.NotEmpty(e.Validate());
    }

    // ---------- direction, verdict ----------

    [Fact]
    public void More_of_the_good_things_never_lowers_a_safety()
    {
        var before = Example().Checks;
        foreach (var better in new Action<SplineEngine>[] { e => e.Length = 40, e => e.HubOutside = 75, e => e.LoadShare = 0.9, e => e.Torque = 900, e => e.HubMaterial = Steel(600) })
            foreach (var (a, b) in before.Zip(Example(better).Checks)) Assert.True(b.Value >= a.Value - 1e-12, a.Name);
        foreach (var worse in new Action<SplineEngine>[] { e => e.Bore = 20, e => e.Chamfer = 0.1, e => e.ApplicationFactor = 1.5 })
            foreach (var (a, b) in before.Zip(Example(worse).Checks)) Assert.True(b.Value <= a.Value + 1e-12, a.Name);
    }

    [Fact]
    public void The_largest_torque_and_the_required_length_are_just_enough()
    {
        var e = Example();
        var most = Example(x => x.Torque = e.LargestTorque);
        Assert.Empty(most.Findings);
        Assert.NotEmpty(Example(x => x.Torque = e.LargestTorque * 1.001).Findings);

        var tight = Example(x => { x.Torque = 400; x.LoadShare = 0.2; });
        Assert.DoesNotContain(Example(x => { x.Torque = 400; x.LoadShare = 0.2; x.Length = tight.RequiredLength; }).Findings, c => c.Symbol is "S_p" or "S_τ1" or "S_τ2");
        Assert.Contains(Example(x => { x.Torque = 400; x.LoadShare = 0.2; x.Length = tight.RequiredLength - 1; }).Findings, c => c.Symbol is "S_p" or "S_τ1" or "S_τ2");
    }

    [Fact]
    public void Every_check_can_fail_and_reaches_the_findings()
    {
        void Fails(string symbol, Action<SplineEngine> change) => Assert.Contains(Example(change).Findings, c => c.Symbol == symbol && c.Level == SplineLevel.Fail);
        Fails("S_p", e => e.Length = 3);
        Fails("S_τ1", e => e.Length = 2);
        Fails("S_τ2", e => { e.Length = 5; e.HubMaterial = Steel(60); });
        Fails("S_T", e => e.Bore = 35);
        Fails("S_H", e => e.HubOutside = 42);
    }

    [Fact]
    public void A_sliding_hub_needs_a_pressure_of_its_own_and_carries_no_second_margin()
    {
        var e = SplineEngine.Example();
        (e.ShaftMaterial, e.HubMaterial, e.Slides) = (Steel(), Steel(), true);
        Assert.Contains(e.Validate(), t => t.Contains("permissible pressure"));
        var s = Example(x => { x.Slides = true; x.OwnPressure = Example().Pressure * 1.01; });
        Assert.Empty(s.Findings);
        Assert.Equal(1.01, Of(s, "S_p"), 9);
    }

    [Fact]
    public void Remarks()
    {
        Assert.Empty(Example().Remarks);
        Assert.Contains(Example(e => e.Length = 70).Remarks, r => r.Contains("longer than"));
        Assert.Contains(Example(e => { e.ReferenceDiameter = 40.6; }).Remarks, r => r.Contains("profile shift"));
        Assert.Contains(Example(e => e.HubMaterial = new Material { YieldStrength = 250, ElasticModulus = 110 }).Remarks, r => r.Contains("not steel"));
    }

    // ---------- what cannot be made ----------

    [Fact]
    public void Impossible_input_is_refused()
    {
        void Refused(string part, Action<SplineEngine> change, bool straight = false)
        {
            var e = straight ? Straight() : Example();
            change(e);
            Assert.Contains(e.Validate(), t => t.Contains(part));
        }
        Refused("do not fit the reference diameter", e => e.DinTeeth = 20);
        Refused("30 or 31 teeth fit", e => e.DinTeeth = 33);
        Refused("modules from 0.5", e => e.DinModule = 0.2);
        Refused("smaller than its core", e => e.Bore = 38);
        Refused("larger than the root", e => e.HubOutside = 39);
        Refused("chamfer c is too large", e => e.Chamfer = 1);
        Refused("torque T", e => e.Torque = double.NaN);
        Refused("load share", e => e.LoadShare = 1.2);
        Refused("larger than the minor", e => e.MajorDiameter = 27, true);
        Refused("no room", e => e.KeyWidth = 15, true);
        void Own(SplineEngine e, double da1, double df1, double da2, double df2, double s = 0)
        {
            e.Profile = SplineProfile.Involute;
            (e.InvoluteModule, e.InvoluteTeeth) = (2, 20);
            (e.OwnShaftTip, e.OwnShaftRoot, e.OwnHubTip, e.OwnHubRoot, e.OwnToothThickness) = (da1, df1, da2, df2, s);
        }
        Refused("do not reach", e => Own(e, 38, 36, 39, 44));
        Refused("cut into the shaft", e => Own(e, 42, 39, 38, 44));
        Refused("cut into the hub", e => Own(e, 42, 37, 38, 41));
        Refused("do not belong", e => Own(e, 82, 77, 78, 84));
        Refused("smaller than the pitch", e => Own(e, 42, 37, 38, 44, 7));
        Assert.NotEmpty(new SplineEngine().Validate());
        Assert.NotEmpty(new SplineEngine { Profile = SplineProfile.Involute }.Validate());
        Assert.NotEmpty(new SplineEngine { Profile = SplineProfile.StraightSided }.Validate());
    }
}
