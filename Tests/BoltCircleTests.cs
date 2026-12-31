using Xunit;
using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;

namespace Mekanika.Tests;

/// <summary>
/// Bolts on a circle. The chain for one bolt is anchored to Example B2 of VDI 2230 Part 1 (2003), a
/// coupling flange; the spread of the loads to equilibrium and to closed forms.
/// </summary>
public class BoltCircleTests
{
    private static Material CastIron() => new() { Name = "GJL-250", ElasticModulus = 110, TensileStrength = 250, YieldStrength = 165 };

    /// <summary>VDI 2230 Example B2: 13 000 Nm on twelve M16 - 10.9 bolts at 258 mm.</summary>
    private static BoltCircleEngine ExampleB2()
    {
        var e = new BoltCircleEngine
        {
            Torque = 13000, BoltCount = 12, PitchCircle = 258, InterfaceInner = 178, InterfaceOuter = 338,
            Thickness1 = 30, Thickness2 = 30, Material1 = CastIron(), Material2 = CastIron(),
            LimitPressure1 = 850, LimitPressure2 = 850,
            BoltSize = "M16", StrengthClass = "10.9", BoltYield = 940, OwnBearingDiameter = 22.5,
            HoleDiameter = 17, HoleChamfer = 17.7, ShankLength = 42,
            FrictionInterface = 0.15, FrictionThread = 0.12, FrictionHead = 0.12, TighteningFactor = 1.6, Embedding = 11
        };
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static BoltCircleEngine Steel(Action<BoltCircleEngine>? change = null)
    {
        var e = BoltCircleEngine.Example();
        (e.Material1, e.Material2) = (TestMaterials.Steel(), TestMaterials.Steel());
        (e.LimitPressure1, e.LimitPressure2) = (490, 490);
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static double Of(BoltCircleEngine e, string symbol) => e.Checks.Single(c => c.Symbol == symbol).Value;

    [Fact]
    public void Example_B2_of_VDI_2230_is_reproduced()
    {
        var e = ExampleB2();
        Assert.Equal(8400, e.MaxTransverse, 5.0);                     // printed as 8,4 kN
        Assert.Equal(56000, e.ClampForSlip, 30.0);
        Assert.Equal(2.249e-6, e.BoltResilience, 0.003e-6);
        Assert.Equal(99, e.SubstituteDiameter, 0.3);
        Assert.Equal(0.598, e.ConeTangent, 0.0006);
        Assert.Equal(58.4, e.LimitDiameter, 0.05);
        Assert.Equal(0.781e-6, e.PlateResilience, 0.001e-6);
        Assert.Equal(3630, e.EmbeddingLoss, 8.0);
        Assert.Equal(59630, e.RequiredMinimum, 40.0);
        Assert.Equal(95408, e.RequiredMaximum, 60.0);
        Assert.Equal(118800, e.PermissiblePreload, 150.0);
        Assert.Equal(784, e.Pressure1, 2.0);
        Assert.Equal(1.26, Of(e, "S_G"), 0.005);
    }

    [Theory]
    [InlineData(3, 0), InlineData(4, 45), InlineData(7, 13), InlineData(12, 15)]
    public void The_bolt_forces_balance_the_loads(int count, double first)
    {
        var e = Steel(x => { x.BoltCount = count; x.FirstBoltAngle = first; x.LoadCase = BoltCircleLoadCase.Static; });
        double r = e.PitchCircle / 2, fx = 0, fy = 0, torque = 0, axial = 0, top = 0, side = 0;
        foreach (var b in e.Bolts)
        {
            double a = b.Angle * Math.PI / 180, x = r * Math.Sin(a), up = r * Math.Cos(a);
            fx += b.TransverseX;
            fy += b.TransverseY;
            torque += b.TransverseX * up + b.TransverseY * x;         // clockwise
            axial += b.Axial;
            top += b.Axial * up;
            side += b.Axial * x;
        }
        Assert.Equal(0, fx, 1e-6);
        Assert.Equal(e.TransverseForce, fy, 1e-6);
        Assert.Equal(e.Torque * 1000, torque, 1e-3);
        Assert.Equal(e.AxialForce, axial, 1e-6);
        Assert.Equal(e.BendingMoment * 1000, top, 1e-3);
        Assert.Equal(0, side, 1e-3);
    }

    [Fact]
    public void A_turning_flange_is_never_better_than_any_standing_position()
    {
        double worstPull = 0, worstPush = 0;
        for (double a = 0; a < 45; a += 1.5)
        {
            var e = Steel(x => { x.LoadCase = BoltCircleLoadCase.Static; x.FirstBoltAngle = a; });
            worstPull = Math.Max(worstPull, e.MaxAxial);
            worstPush = Math.Max(worstPush, e.MaxTransverse);
        }
        var turning = Steel(x => x.LoadCase = BoltCircleLoadCase.Rotating);
        Assert.Equal(worstPull, turning.MaxAxial, 1e-6);
        Assert.Equal(worstPush, turning.MaxTransverse, 1e-6);
    }

    /// <summary>The joint face as a ring: where its edge pressure reaches zero under F_A and M_B.</summary>
    [Fact]
    public void The_opening_limit_is_that_of_a_ring_under_pull_and_bending()
    {
        var e = Steel(x => x.LoadIntroduction = 0);                   // the parts are unloaded by the full force
        double da = e.InterfaceOuter, di = e.InterfaceInner;
        double area = Math.PI / 4 * (da * da - di * di), section = Math.PI / 32 * (Math.Pow(da, 4) - Math.Pow(di, 4)) / da;
        double edge = e.AxialForce / area + e.BendingMoment * 1000 / section;
        Assert.Equal(edge, e.UnloadingAtEdge * e.BoltCount / area, 1e-9);
    }

    [Fact]
    public void The_plate_resilience_is_the_integral_of_the_cones()
    {
        // Unequal flanges of unequal stiffness, wide enough for cones and narrow enough for a sleeve.
        foreach (var (h1, h2, outer) in new[] { (12.0, 40.0, 200.0), (30.0, 30.0, 184.0), (45.0, 10.0, 188.0) })
        {
            var e = Steel(x => { x.Thickness1 = h1; x.Thickness2 = h2; x.InterfaceOuter = outer; x.InterfaceInner = 320 - outer; x.BoltCount = 14; x.Material1 = CastIron(); });
            double sum = 0, grip = h1 + h2;
            const int steps = 200000;
            for (int i = 0; i < steps; i++)
            {
                double z = (i + 0.5) * grip / steps, depth = Math.Min(z, grip - z);
                double width = Math.Min(e.BearingDiameter + 2 * depth * e.ConeTangent, e.SubstituteDiameter);
                double modulus = (z < h1 ? 110 : 210) * 1000.0;
                sum += grip / steps / (modulus * Math.PI / 4 * (width * width - e.HoleDiameter * e.HoleDiameter));
            }
            Assert.Equal(1, e.PlateResilience / sum, 1e-6);
        }
    }

    [Fact]
    public void Tightening_to_the_permissible_preload_uses_the_yield_strength_as_asked()
    {
        var e = Steel(x => x.YieldUtilisation = 0.7);
        Assert.Equal(0.7 * e.BoltYield, e.AssemblyStress, 1e-6);
        // The same torque typed in gives the same joint.
        var own = Steel(x => x.OwnTorque = e.TighteningTorque);
        Assert.Equal(e.AssemblyPreload, own.AssemblyPreload, 1e-6);
        Assert.Contains(own.Checks, c => c.Symbol == "S_M");
        Assert.DoesNotContain(e.Checks, c => c.Symbol == "S_M");       // 1.00 by definition: not a check
    }

    [Fact]
    public void More_load_never_raises_a_safety_factor_and_more_bolts_never_lower_one()
    {
        var before = Steel();
        foreach (var worse in new Action<BoltCircleEngine>[]
                 { x => x.Torque *= 1.5, x => x.TransverseForce *= 2, x => x.AxialForce *= 2, x => x.BendingMoment *= 2,
                   x => x.FrictionInterface = 0.12, x => x.TighteningFactor = 2, x => x.Embedding = 20, x => x.LoadCase = BoltCircleLoadCase.Reversing })
        {
            var after = Steel(worse);
            foreach (var c in before.Checks) Assert.True(Of(after, c.Symbol) <= c.Value + 1e-9, c.Symbol);
        }
        var more = Steel(x => x.BoltCount = 10);
        foreach (var c in before.Checks) Assert.True(Of(more, c.Symbol) >= c.Value - 0.011, c.Symbol);
    }

    [Fact]
    public void Every_failed_check_has_a_sentence_for_the_verdict()
    {
        var e = Steel(x =>
        {
            (x.Torque, x.AxialForce, x.BendingMoment, x.ResidualClamp) = (9000, 300000, 9000, 20000);
            (x.LimitPressure1, x.LimitPressure2, x.OwnTorque) = (100, 100, 150);
            x.LoadCase = BoltCircleLoadCase.Reversing;
        });
        Assert.All(e.Checks, c => { Assert.Equal(BoltCircleLevel.Fail, c.Level); Assert.NotEmpty(c.Text); });
        Assert.Equal(new[] { "S_G", "S_O", "S_K", "S_M", "S_F", "S_D", "S_p1", "S_p2" }, e.Checks.Select(c => c.Symbol));
        Assert.All(e.Checks, c => Assert.True(c.Value >= 0));
    }

    [Fact]
    public void A_tapped_flange_is_not_part_of_the_grip_and_its_thread_is_checked()
    {
        var e = Steel(x => { x.Tapped = true; x.Engagement = 8; });
        Assert.Equal(20, e.ClampLength);
        Assert.Equal(BoltCircleLevel.Fail, e.Checks.Single(c => c.Symbol == "S_m").Level);
        Assert.DoesNotContain(e.Checks, c => c.Symbol == "S_p2");
        Assert.Equal(BoltCircleLevel.Ok, Steel(x => { x.Tapped = true; x.Engagement = 10; }).Checks.Single(c => c.Symbol == "S_m").Level);
    }

    [Fact]
    public void The_smallest_size_passes_and_the_next_smaller_one_does_not()
    {
        var e = Steel();
        string size = Assert.IsType<string>(e.SmallestSize());
        var sizes = BoltService.MetricBolts.OrderBy(b => b.d).Select(b => b.Size).ToList();
        Assert.True(Sized(size).Passes);
        Assert.False(Sized(sizes[sizes.IndexOf(size) - 1]).Passes);

        BoltCircleEngine Sized(string s) => Steel(x => { x.BoltSize = s; x.HoleDiameter = BoltService.GetHoleClearance(s); });
    }

    [Theory]
    [InlineData("overlap"), InlineData("outside"), InlineData("inside"), InlineData("hole"), InlineData("two"), InlineData("deep"), InlineData("nothing"), InlineData("nan")]
    public void What_cannot_be_made_is_refused(string what)
    {
        var e = BoltCircleEngine.Example();
        (e.Material1, e.Material2, e.LimitPressure1, e.LimitPressure2) = (TestMaterials.Steel(), TestMaterials.Steel(), 490, 490);
        Assert.Empty(e.Validate());
        switch (what)
        {
            case "overlap": e.BoltCount = 26; break;
            case "outside": e.InterfaceOuter = 170; break;
            case "inside": e.InterfaceInner = 150; break;
            case "hole": e.HoleDiameter = 12; break;
            case "two": e.BoltCount = 2; break;
            case "deep": e.Tapped = true; e.Engagement = 25; break;
            case "nothing": e.Torque = e.TransverseForce = e.AxialForce = e.BendingMoment = 0; break;
            case "nan": e.PitchCircle = double.NaN; break;
        }
        Assert.NotEmpty(e.Validate());
    }

    /// <summary>The table names the bolt that slips first, and only where one of them does.</summary>
    [Fact]
    public void TheBoltThatSlipsFirstIsNamed()
    {
        var e = Steel();
        Assert.Empty(e.Validate());
        e.Calculate();
        Assert.Equal(2, e.SlipsFirst);
        Assert.Contains("bolt 2", e.Checks.Single(c => c.Symbol == "S_G").Name);

        // The torque alone loads all bolts alike.
        var even = Steel(b => b.TransverseForce = b.AxialForce = b.BendingMoment = 0);
        even.Calculate();
        Assert.Null(even.SlipsFirst);
        Assert.DoesNotContain("bolt", even.Checks.Single(c => c.Symbol == "S_G").Name);
    }
}
