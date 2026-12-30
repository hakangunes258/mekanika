using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The shaft calculator against the worked examples of Shigley's Chapter 7 (in inch units, as
/// printed) and against closed-form beam theory.
/// </summary>
public class ShaftTests
{
    private const double In = 25.4, Lbf = 4.4482216, LbfIn = 0.11298483, Ksi = 6.894757;

    private static Material Steel(double sut, double sy, double e = 206, double density = 7850) => new()
    {
        Name = "Test steel", TensileStrength = sut, YieldStrength = sy, ElasticModulus = e, PoissonRatio = 0.3, Density = density
    };

    /// <summary>One plain length on bearings at both ends, weightless unless asked.</summary>
    private static ShaftEngine Plain(double length, double d, params ShaftLoad[] loads) => new()
    {
        Segments = { new() { Length = length, Diameter = d } },
        BearingA = 0, BearingB = length, Loads = loads.ToList(), IncludeWeight = false, Material = Steel(650, 430)
    };

    private static void Near(double expected, double actual, double relative)
        => Assert.True(Math.Abs(actual - expected) <= Math.Abs(expected) * relative, $"expected {expected}, got {actual}");

    // ============ SHIGLEY, EXAMPLE 7-1 ============

    /// <summary>
    /// d 1.100, D 1.65, r 0.11 in, M 1260 and T 1100 lbf in, Sut 105, Sy 82 kpsi. The book reads
    /// its notch factors off charts, so the criteria are fed the book's stresses here; the test
    /// after this one covers our own factors.
    /// </summary>
    [Fact]
    public void Criteria_reproduce_example_7_1()
    {
        const double sa = 15.235, sm = 10.134, se = 29.3, sut = 105, sy = 82;
        Assert.Equal(1.62, ShaftFatigue.Goodman(sa, sm, se, sut), 2);
        Near(1.87, ShaftFatigue.Gerber(sa, sm, se, sut), 0.006);   // the book rounds on the way
        Near(1.88, ShaftFatigue.AsmeElliptic(sa, sm, se, sy), 0.006);
        Near(1.56, ShaftFatigue.Soderberg(sa, sm, se, sy), 0.006);
    }

    [Fact]
    public void Notch_factors_agree_with_the_charts_of_example_7_1()
    {
        var (kt, kts, _) = ShaftFatigue.ShoulderFillet(1.65 * In, 1.1 * In, 0.11 * In);
        Near(1.68, kt, 0.045);
        Near(1.42, kts, 0.01);
        Assert.Equal(0.85, ShaftFatigue.NotchSensitivity(105 * Ksi, 0.11 * In, false), 2);
        Near(0.870, ShaftFatigue.SizeFactor(1.1 * In), 0.003);      // (d/0.3)^-0.107 against the rounded 1.24 d^-0.107
        Assert.Equal(0.814, ShaftFatigue.ReliabilityFactor(99));
    }

    /// <summary>The whole chain on the same shoulder: a few per cent below the book, and below on purpose.</summary>
    [Fact]
    public void Engine_lands_just_below_example_7_1()
    {
        var e = new ShaftEngine
        {
            Segments =
            {
                new() { Length = 100, Diameter = 1.65 * In, FilletRadius = 0.11 * In },
                new() { Length = 100, Diameter = 1.1 * In }
            },
            BearingA = 0, BearingB = 200, IncludeWeight = false, Material = Steel(105 * Ksi, 82 * Ksi),
            // A constant moment over the span, and the torque through it.
            Loads =
            {
                new() { Position = 0, CoupleY = -1260 * LbfIn, Torque = 1100 * LbfIn },
                new() { Position = 200, CoupleY = 1260 * LbfIn, Torque = -1100 * LbfIn }
            }
        };
        Assert.Empty(e.Validate());
        e.Calculate();
        var s = e.Sections.Single(x => x.IsShoulder);
        Near(1260 * LbfIn, s.Moment, 1e-9);
        Near(1100 * LbfIn, Math.Abs(s.Torque), 1e-9);
        Assert.InRange(s.FatigueSafety, 1.62 * 0.90, 1.62);
        Assert.InRange(s.YieldSafety, 4.48 * 0.94, 4.48 * 1.02);
    }

    // ============ SHIGLEY, EXAMPLES 7-2 AND 7-3 ============

    private static ShaftEngine Countershaft()
    {
        // Read off Figure 7-10: D2 ends at the ring groove E, D5 at the groove L.
        double[] ends = { 1.25, 1.75, 3.5, 7.5, 9.75, 10.25, 11.5 };
        double[] d = { 1.0, 1.4, 1.625, 2.0, 1.625, 1.4, 1.0 };
        var e = new ShaftEngine
        {
            BearingA = 0.75 * In, BearingB = 10.75 * In, IncludeWeight = false, Material = Steel(100 * Ksi, 84 * Ksi, 30e3 * Ksi / 1000),
            Loads =
            {
                new() { Position = 2.75 * In, ForceY = -197 * Lbf, ForceZ = 540 * Lbf, Torque = 3240 * LbfIn },
                new() { Position = 8.5 * In, ForceY = -885 * Lbf, ForceZ = -2431 * Lbf, Torque = -3240 * LbfIn }
            }
        };
        for (int i = 0; i < d.Length; i++)
            e.Segments.Add(new() { Length = (ends[i] - (i == 0 ? 0 : ends[i - 1])) * In, Diameter = d[i] * In, FilletRadius = 1 });
        return e;
    }

    [Fact]
    public void Reactions_and_moments_reproduce_example_7_2()
    {
        var e = Countershaft();
        Assert.Empty(e.Validate());
        e.Calculate();
        Near(356.7, e.ReactionA.Y / Lbf, 1e-3);
        Near(115.0, Math.Abs(e.ReactionA.Z) / Lbf, 1e-3);
        Near(725.3, e.ReactionB.Y / Lbf, 1e-3);
        Near(1776.0, e.ReactionB.Z / Lbf, 1e-3);
        Near(3651, e.ResultantMomentAt(7.5 * In) / LbfIn, 2e-3);
        Near(4316, e.ResultantMomentAt(8.5 * In) / LbfIn, 2e-3);
        Near(2398, e.ResultantMomentAt(9.5 * In) / LbfIn, 2e-3);
        Near(4316, e.MaxMoment / LbfIn, 2e-3);
        Assert.Equal(8.5 * In, e.MaxMomentPosition, 6);
        Near(3240, e.MaxTorque / LbfIn, 1e-9);
    }

    /// <summary>
    /// Table 7-3, from a commercial beam program: slopes in rad, deflections in inch. The table is
    /// bending alone, so the shear part is taken off before comparing.
    /// </summary>
    [Fact]
    public void Deflections_and_slopes_reproduce_example_7_3()
    {
        var e = Countershaft();
        e.Calculate();
        var bending = BendingOnly(e);
        ShaftNode At(double inch) => bending.MinBy(n => Math.Abs(n.X - inch * In));
        Near(0.000501, At(0.75).Slope, 0.01);
        Near(0.001095, At(10.75).Slope, 0.01);
        Near(0.0009155, At(2.75).Deflection / In, 0.01);
        Near(0.0017567, At(8.5).Deflection / In, 0.01);
        Near(0.000414, At(2.75).Slope, 0.01);
        Near(0.000426, At(8.5).Slope, 0.01);
        Assert.True(e.MaxDeflection.Deflection > bending.Max(n => n.Deflection) * 1.02);
    }

    // ============ SHIGLEY, EXAMPLE 7-5 ============

    /// <summary>
    /// 1 in shaft, 31 in span, 35 and 55 lbf. The book brackets the answer: Dunkerley 1149 rpm from
    /// below, Rayleigh 1192 from above, both without the shaft's own mass; 1120 with it.
    /// </summary>
    [Fact]
    public void Critical_speed_lies_between_the_estimates_of_example_7_5()
    {
        var e = Plain(31 * In, In, new ShaftLoad { Position = 7 * In, Mass = 35 * 0.45359237 }, new ShaftLoad { Position = 20 * In, Mass = 55 * 0.45359237 });
        e.Material = Steel(650, 430, 30e3 * Ksi / 1000, 1e-3);
        e.Calculate();
        Assert.InRange(e.CriticalSpeed, 1149, 1192);
        double massless = e.CriticalSpeed;

        e.Material = Steel(650, 430, 30e3 * Ksi / 1000, 0.282 * 27679.905);
        e.Calculate();
        Assert.InRange(e.CriticalSpeed, 1120, massless);

        e.Loads.Clear();
        e.Calculate();
        Near(4970, e.CriticalSpeed, 0.002);
    }

    // ============ GEARS, PULLEYS, COUPLINGS ============

    /// <summary>
    /// The same countershaft entered as two gears. Example 7-2 takes its loads from the gear
    /// forces: 540 / 197 lbf at the 12 in gear, 2431 / 885 lbf at the 2.67 in pinion.
    /// </summary>
    [Fact]
    public void Gear_rows_reproduce_the_loads_of_example_7_2()
    {
        var e = Countershaft();
        var forces = e.Loads;
        e.Loads = new()
        {
            new() { Kind = ShaftLoadKind.Gear, Position = 2.75 * In, Transmitted = 3240 * LbfIn, Diameter = 12 * In },
            new() { Kind = ShaftLoadKind.Gear, Position = 8.5 * In, Transmitted = 3240 * LbfIn, Diameter = 16.0 / 6 * In, Delivers = true }
        };
        Assert.Empty(e.Validate());
        for (int i = 0; i < 2; i++)
        {
            var f = e.Resolve(e.Loads[i]);
            Near(forces[i].ForceY, f.ForceY, 0.003);
            Near(forces[i].ForceZ, f.ForceZ, 0.003);
            Near(forces[i].Torque, f.Torque, 1e-9);
            Assert.Equal(0, f.ForceX);
        }
        e.Calculate();
        Near(4316, e.MaxMoment / LbfIn, 2e-3);
    }

    private static ShaftLoad Gear(double d, double torque, bool delivers, double direction, double helix = 0, bool left = false) => new()
    {
        Kind = ShaftLoadKind.Gear, Position = 50, Diameter = d, Transmitted = torque, Delivers = delivers, Direction = direction, HelixAngle = helix, LeftHand = left
    };

    /// <summary>
    /// What a tooth force has to be, checked from outside the formula: it turns the shaft with
    /// the torque, it is square to the tooth, and it pushes the gears apart. The tooth is walked
    /// along a right- or left-hand screw line, not taken from the formula's own derivation.
    /// </summary>
    [Fact]
    public void Tooth_force_is_square_to_the_tooth_and_carries_the_torque()
    {
        foreach (bool ccw in new[] { false, true })
            foreach (bool delivers in new[] { false, true })
                foreach (bool left in new[] { false, true })
                    foreach (double direction in new[] { 0.0, 35, 90, 180, 250, 330 })
                    {
                        var e = new ShaftEngine { CounterClockwise = ccw };
                        var l = Gear(120, 200, delivers, direction, 18, left);
                        var f = e.Resolve(l);
                        double r = 60, a = direction * Math.PI / 180, y = r * Math.Cos(a), z = r * Math.Sin(a);

                        double sign = (ccw ? -1 : 1) * (delivers ? -1 : 1);
                        Near(sign * 200_000, y * f.ForceZ - z * f.ForceY, 1e-9);
                        Near(sign * 200, f.Torque, 1e-12);

                        // A right-hand screw line goes forward along x while it turns y towards z.
                        double lead = Math.PI * 120 / Math.Tan(18 * Math.PI / 180) * (left ? -1 : 1), h = 1e-6;
                        double ty = (r * Math.Cos(a + h) - r * Math.Cos(a - h)) / (2 * h), tz = (r * Math.Sin(a + h) - r * Math.Sin(a - h)) / (2 * h), tx = lead / (2 * Math.PI);
                        // The radial part is square to the line anyway; the rest must balance out.
                        double size = Math.Sqrt(f.ForceX * f.ForceX + f.ForceY * f.ForceY + f.ForceZ * f.ForceZ) * Math.Sqrt(tx * tx + ty * ty + tz * tz);
                        Assert.InRange((f.ForceX * tx + f.ForceY * ty + f.ForceZ * tz) / size, -1e-6, 1e-6);

                        // Towards the shaft's own axis, that is away from the mating gear.
                        double inward = -(f.ForceY * Math.Cos(a) + f.ForceZ * Math.Sin(a));
                        var parts = e.ElementForces(l);
                        Near(parts.Radial, inward, 1e-9);
                        // The normal force and its angle: tan(alpha_n) = radial over the tangential plane's part.
                        Near(Math.Tan(20 * Math.PI / 180), inward / Math.Sqrt(parts.Tangential * parts.Tangential + parts.Axial * parts.Axial), 1e-9);

                        // The axial force at the tooth, moved to the axis.
                        Assert.Equal(-f.ForceX * y / 1000, f.CoupleY, 6);
                        Assert.Equal(-f.ForceX * z / 1000, f.CoupleZ, 6);
                    }
    }

    /// <summary>Two gears in mesh push on each other with equal and opposite forces, whatever way they turn.</summary>
    [Fact]
    public void Mating_gears_get_equal_and_opposite_forces()
    {
        foreach (bool ccw in new[] { false, true })
            foreach (bool left in new[] { false, true })
                foreach (double direction in new[] { 0.0, 72, 145, 200, 300 })
                {
                    var driver = new ShaftEngine { CounterClockwise = ccw }.Resolve(Gear(60, 100, true, direction, 15, left));
                    // The wheel turns the other way, has the other hand, takes u times the torque, and sees its partner opposite.
                    var driven = new ShaftEngine { CounterClockwise = !ccw }.Resolve(Gear(180, 300, false, (direction + 180) % 360, 15, !left));
                    Assert.Equal(driver.ForceX, -driven.ForceX, 6);
                    Assert.Equal(driver.ForceY, -driven.ForceY, 6);
                    Assert.Equal(driver.ForceZ, -driven.ForceZ, 6);
                }
    }

    private static ShaftLoad Bevel(double d, double torque, bool delivers, double direction, double cone, bool tipRight, double spiral = 0, bool left = false)
    {
        var l = Gear(d, torque, delivers, direction, spiral, left);
        l.Kind = ShaftLoadKind.BevelGear; l.ConeAngle = cone; l.TipRight = tipRight;
        return l;
    }

    /// <summary>
    /// The same outside check as for the cylindrical gear, on the cone: the force carries the
    /// torque, is square to a tooth walked along a screw line on the cone, and leans away from the
    /// flank by the pressure angle. The hand is read as gear makers do, from the small end: on a
    /// right-hand gear the outer half of a tooth leans clockwise.
    /// </summary>
    [Fact]
    public void Bevel_tooth_force_is_square_to_the_tooth_and_carries_the_torque()
    {
        foreach (bool ccw in new[] { false, true })
            foreach (bool delivers in new[] { false, true })
                foreach (bool left in new[] { false, true })
                    foreach (bool tipRight in new[] { false, true })
                        foreach (double cone in new[] { 12.0, 45, 78, 90 })
                            foreach (double direction in new[] { 0.0, 90, 205 })
                            {
                                var e = new ShaftEngine { CounterClockwise = ccw };
                                var l = Bevel(120, 200, delivers, direction, cone, tipRight, 35, left);
                                var f = e.Resolve(l);
                                double a = direction * Math.PI / 180, d = cone * Math.PI / 180, r = 60;
                                double sign = (ccw ? -1 : 1) * (delivers ? -1 : 1);
                                Near(sign * 200_000, r * Math.Cos(a) * f.ForceZ - r * Math.Sin(a) * f.ForceY, 1e-9);

                                // One step outwards along the tooth: the radius grows, x goes away from the tip, and
                                // the tooth turns clockwise for someone who looks at the small end.
                                double step = 1e-6, tip = tipRight ? 1 : -1;
                                double clockwiseSeenFromTip = tipRight ? -1 : 1;     // about +x
                                double turn = (left ? -1 : 1) * clockwiseSeenFromTip * step * Math.Tan(35 * Math.PI / 180) / r;
                                double r2 = r + step * Math.Sin(d), tx = -tip * step * Math.Cos(d);
                                double ty = r2 * Math.Cos(a + turn) - r * Math.Cos(a), tz = r2 * Math.Sin(a + turn) - r * Math.Sin(a);
                                double force = Math.Sqrt(f.ForceX * f.ForceX + f.ForceY * f.ForceY + f.ForceZ * f.ForceZ);
                                Assert.InRange((f.ForceX * tx + f.ForceY * ty + f.ForceZ * tz) / force / Math.Sqrt(tx * tx + ty * ty + tz * tz), -1e-6, 1e-6);

                                // Square to the cone and into the gear: the sine of the pressure angle.
                                double inward = -((f.ForceY * Math.Cos(a) + f.ForceZ * Math.Sin(a)) * Math.Cos(d) + f.ForceX * tip * Math.Sin(d));
                                Near(Math.Sin(20 * Math.PI / 180), inward / force, 1e-9);

                                Assert.Equal(-f.ForceX * r * Math.Cos(a) / 1000, f.CoupleY, 6);
                                Assert.Equal(-f.ForceX * r * Math.Sin(a) / 1000, f.CoupleZ, 6);
                            }
    }

    /// <summary>
    /// A pinion along X with its tip on the right, its wheel along Y above it. The wheel's own axes
    /// (x along Y, y along -X, z along Z) see the tip on the left and the pinion at 0 degrees.
    /// </summary>
    [Fact]
    public void Mating_bevel_gears_get_equal_and_opposite_forces()
    {
        foreach (bool ccw in new[] { false, true })
            foreach (bool left in new[] { false, true })
                foreach (double spiral in new[] { 0.0, 35 })
                {
                    double cone = Math.Atan(1 / 2.5) * 180 / Math.PI;
                    var e = new ShaftEngine { CounterClockwise = ccw };
                    var pinion = e.Resolve(Bevel(60, 100, true, 0, cone, true, spiral, left));
                    var wheel = e.Resolve(Bevel(150, 250, false, 0, 90 - cone, false, spiral, !left));
                    Assert.Equal(pinion.ForceX, wheel.ForceY, 6);
                    Assert.Equal(pinion.ForceY, -wheel.ForceX, 6);
                    Assert.Equal(pinion.ForceZ, -wheel.ForceZ, 6);
                }
    }

    /// <summary>
    /// A straight bevel gear is always pushed away from its cone tip. With a spiral the hand decides:
    /// Machinery's Handbook gives a left-hand pinion that drives clockwise, seen from its large end,
    /// as pushed out of mesh, and the mirror case as pulled in.
    /// </summary>
    [Fact]
    public void Bevel_thrust_goes_the_way_the_handbook_says()
    {
        foreach (bool tipRight in new[] { false, true })
            foreach (bool ccw in new[] { false, true })
            {
                var e = new ShaftEngine { CounterClockwise = ccw };
                Near(2000 * Math.Tan(20 * Math.PI / 180) * Math.Sin(30 * Math.PI / 180), e.ElementForces(Bevel(100, 100, true, 0, 30, tipRight)).Axial, 1e-12);
                Assert.Equal(tipRight ? -1 : 1, Math.Sign(e.Resolve(Bevel(100, 100, true, 0, 30, tipRight)).ForceX));

                // The large end faces left when the tip is on the right, and is then seen from the left end.
                bool clockwiseFromLargeEnd = tipRight != ccw;
                foreach (bool left in new[] { false, true })
                    Assert.Equal(left == clockwiseFromLargeEnd, e.ElementForces(Bevel(100, 100, true, 0, 20, tipRight, 35, left)).Axial > 0);
            }
    }

    /// <summary>With no cone left, a bevel gear is the cylindrical gear. The row itself is refused there.</summary>
    [Fact]
    public void Bevel_gear_without_a_cone_is_a_helical_gear()
    {
        var e = new ShaftEngine();
        foreach (bool tipRight in new[] { false, true })
        {
            var (b, g) = (e.Resolve(Bevel(100, 100, true, 40, 0, tipRight, 25)), e.Resolve(Gear(100, 100, true, 40, 25)));
            Assert.Equal((g.ForceX, g.ForceY, g.ForceZ, g.Torque), (b.ForceX, b.ForceY, b.ForceZ, b.Torque));
        }
    }

    /// <summary>F1/F2 of 5 and 3 give 1.5 and 2 times the tangential force; a chain has no slack-side pull.</summary>
    [Fact]
    public void Belts_and_chains_pull_towards_the_other_pulley()
    {
        var e = new ShaftEngine();
        ShaftLoad Pulley(ShaftPullType type, double direction) => new() { Kind = ShaftLoadKind.Pulley, PullType = type, Diameter = 200, Transmitted = 100, Direction = direction, SideForce = 777 };
        Near((5.0 + 1) / (5 - 1) * 1000, e.Resolve(Pulley(ShaftPullType.VBelt, 0)).ForceY, 1e-12);
        Near((3.0 + 1) / (3 - 1) * 1000, e.Resolve(Pulley(ShaftPullType.FlatBelt, 90)).ForceZ, 1e-12);
        Near(-1000, e.Resolve(Pulley(ShaftPullType.Chain, 180)).ForceY, 1e-12);
        Near(-777, e.Resolve(Pulley(ShaftPullType.Known, 270)).ForceZ, 1e-12);
        Assert.Equal(0, e.Resolve(Pulley(ShaftPullType.VBelt, 90)).ForceY);     // a clean zero, not 1e-13
        Assert.All(Enum.GetValues<ShaftPullType>(), t => Assert.Equal(100, e.Resolve(Pulley(t, 30)).Torque));
    }

    [Fact]
    public void Coupling_passes_its_torque_and_side_force_on()
    {
        var c = new ShaftLoad { Kind = ShaftLoadKind.Coupling, Transmitted = 80, SideForce = 300, Direction = 180, Delivers = true, Mass = 2, Diameter = 90, HelixAngle = 20 };
        var f = new ShaftEngine().Resolve(c);
        Assert.Equal((-80.0, -300.0, 0.0, 0.0, 0.0, 0.0, 2.0), (f.Torque, f.ForceY, f.ForceZ, f.ForceX, f.CoupleY, f.CoupleZ, f.Mass));
    }

    [Fact]
    public void Power_and_torque_entry_agree()
    {
        var byTorque = ShaftEngine.Example();
        var byPower = ShaftEngine.Example();
        byPower.LoadsByPower = true;
        foreach (var l in byPower.Loads) { l.Power = 150 * 2 * Math.PI * 750 / 60 / 1000; l.Transmitted = 9999; }
        foreach (var e in new[] { byTorque, byPower }) { e.Material = Steel(650, 430); Assert.Empty(e.Validate()); e.Calculate(); }
        Near(byTorque.MinimumSafety, byPower.MinimumSafety, 1e-12);
        Near(9549.3 * 11.78 / 750, new ShaftEngine { LoadsByPower = true, Speed = 750 }.TransmittedTorque(new() { Kind = ShaftLoadKind.Gear, Power = 11.78 }), 1e-5);
    }

    [Fact]
    public void Gears_and_their_written_out_forces_give_one_result()
    {
        var e = ShaftEngine.Example();
        e.Loads[1].HelixAngle = 20;
        e.Material = Steel(650, 430);
        Assert.Empty(e.Validate());
        e.Calculate();
        var f = ShaftEngine.Example();
        f.Loads[1].HelixAngle = 20;
        f.Loads = f.Loads.Select(f.Resolve).ToList();
        f.Material = e.Material;
        f.Calculate();
        Assert.Equal(e.MinimumSafety, f.MinimumSafety, 12);
        Assert.Equal(e.MaxDeflection.Deflection, f.MaxDeflection.Deflection, 12);
        Assert.NotEqual(0, e.ReactionA.Axial);
    }

    /// <summary>Turning the shaft the other way mirrors the tangential forces, so the bearings are loaded differently.</summary>
    [Fact]
    public void Reversing_drive_is_told_to_run_both_ways()
    {
        var e = ShaftEngine.Example();
        e.Material = Steel(650, 430);
        e.Loads[0].Direction = 90;
        e.Calculate();
        double one = e.ReactionB.Radial;
        Assert.DoesNotContain(e.Remarks(), r => r.Contains("other rotation"));
        e.CounterClockwise = true; e.TorqueCycle = ShaftTorqueCycle.Reversing;
        e.Calculate();
        Assert.True(Math.Abs(e.ReactionB.Radial - one) > 0.01 * one);
        Assert.Contains(e.Remarks(), r => r.Contains("other rotation"));
    }

    // ============ CLOSED FORMS ============

    /// <summary>k G A of a steel round section, k as the closed form for a solid circle or a tube.</summary>
    private static double ShearStiffness(double d, double bore = 0)
    {
        double m = bore / d, k = 7.8 * Math.Pow(1 + m * m, 2) / (8.8 * Math.Pow(1 + m * m, 2) + 23.6 * m * m);
        return k * 206000 / 2.6 * Math.PI / 4 * (d * d - bore * bore);
    }

    /// <summary>
    /// The shear part of the deflection, from the moment line alone: the shear force is the slope
    /// of the moment, and the line it bends is then hung on the two bearings. The engine gets the
    /// same thing out of its stiffness matrix, so this is a second way to it.
    /// </summary>
    private static (double[] Y, double[] Z, double TurnY, double TurnZ) ShearLine(ShaftEngine e)
    {
        int n = e.Nodes.Count;
        double g = e.Material.ElasticModulus * 1000 / 2.6;
        double[] Line(Func<double, bool, double> moment, out double turn)
        {
            var y = new double[n];
            for (int i = 0; i + 1 < n; i++)
            {
                double p = e.Nodes[i].X, q = e.Nodes[i + 1].X;
                double stiffness = ShearStiffness(e.SmallerDiameterAt((p + q) / 2), e.LargerBoreAt((p + q) / 2)) * g / (206000 / 2.6);
                y[i + 1] = y[i] - (moment(q, false) - moment(p, true)) * 1000 / stiffness;
            }
            int a = e.Nodes.ToList().IndexOf(e.NodeA), b = e.Nodes.ToList().IndexOf(e.NodeB);
            double t = turn = -(y[b] - y[a]) / (e.Nodes[b].X - e.Nodes[a].X), atA = y[a];
            return y.Select((v, i) => v - atA + t * (e.Nodes[i].X - e.Nodes[a].X)).ToArray();
        }
        var lineY = Line((x, right) => e.MomentAt(x, right).Item1, out double turnY);
        var lineZ = Line((x, right) => e.MomentAt(x, right).Item2, out double turnZ);
        return (lineY, lineZ, turnY, turnZ);
    }

    private static List<ShaftNode> BendingOnly(ShaftEngine e)
    {
        var (y, z, ty, tz) = ShearLine(e);
        return e.Nodes.Select((n, i) => n with { DeflectionY = n.DeflectionY - y[i], DeflectionZ = n.DeflectionZ - z[i], SlopeY = n.SlopeY - ty, SlopeZ = n.SlopeZ - tz }).ToList();
    }

    [Fact]
    public void Central_load_gives_the_textbook_deflection()
    {
        // Bending F L^3 / 48 EI and shear F L / 4 kGA, from slender to stubby, solid and hollow.
        foreach (var (length, bore) in new[] { (900.0, 0.0), (400, 0), (120, 0), (120, 18), (120, 27) })
        {
            var e = Plain(length, 30, new ShaftLoad { Position = length / 2, ForceY = -1000 });
            e.BoreThrough(bore);
            e.Calculate();
            double ei = 206000 * Math.PI / 64 * (Math.Pow(30, 4) - Math.Pow(bore, 4));
            Near(-1000 * Math.Pow(length, 3) / (48 * ei) - 1000 * length / (4 * ShearStiffness(30, bore)), e.MaxDeflection.DeflectionY, 1e-7);
            Near(1000 * length * length / (16 * ei), e.NodeA.Slope, 1e-7);    // shear does not tilt the bearings here
            Assert.Equal(length / 4, e.MaxMoment, 6);
        }
    }

    [Fact]
    public void Shear_coefficient_meets_its_known_ends()
    {
        Assert.Equal(6 * 1.3 / 8.8, ShaftEngine.ShearCoefficient(0.3, 0), 12);
        Near(2 * 1.3 / 4.9, ShaftEngine.ShearCoefficient(0.3, 1), 1e-12);      // thin tube
        Assert.Equal(6.0 / 7, ShaftEngine.ShearCoefficient(0, 0), 12);
        for (double m = 0; m < 0.95; m += 0.05) Assert.True(ShaftEngine.ShearCoefficient(0.3, m + 0.05) < ShaftEngine.ShearCoefficient(0.3, m));
    }

    /// <summary>
    /// A short stepped shaft with a bore of its own in each segment (one is solid), with loads in both planes, one overhung, and a couple: bending
    /// integrated twice from M / EI, shear from the moment line, against the engine's matrix.
    /// </summary>
    [Fact]
    public void Short_stepped_shaft_agrees_with_direct_integration()
    {
        var e = new ShaftEngine
        {
            Segments = { new() { Length = 45, Diameter = 35, Bore = 14, FilletRadius = 1 }, new() { Length = 60, Diameter = 52, Bore = 26, FilletRadius = 1 }, new() { Length = 70, Diameter = 44, FilletRadius = 1 }, new() { Length = 38, Diameter = 30, Bore = 12, FilletRadius = 1 } },
            BearingA = 22, BearingB = 158, IncludeWeight = false, Material = Steel(650, 430),
            Loads = { new() { Position = 75, ForceY = -6200, ForceZ = 2300, CoupleY = 45 }, new() { Position = 128, ForceY = 1700, ForceZ = -5100 }, new() { Position = 200, ForceY = -1450, ForceZ = 900 } }
        };
        Assert.Empty(e.Validate());
        e.Calculate();
        var (shearY, _, _, _) = ShearLine(e);
        // The moment is straight inside an element, so Simpson's rule is exact for both integrals.
        int n = e.Nodes.Count;
        double[] slope = new double[n], y = new double[n];
        for (int i = 0; i + 1 < n; i++)
        {
            double p = e.Nodes[i].X, h = e.Nodes[i + 1].X - p, d = e.SmallerDiameterAt(p + h / 2);
            double ei = 206000 * Math.PI / 64 * (Math.Pow(d, 4) - Math.Pow(e.LargerBoreAt(p + h / 2), 4));
            double m0 = e.MomentAt(p, true).Item1 * 1000 / ei, m1 = e.MomentAt(p + h, false).Item1 * 1000 / ei;
            slope[i + 1] = slope[i] + (m0 + m1) / 2 * h;
            y[i + 1] = y[i] + slope[i] * h + (2 * m0 + m1) / 6 * h * h;
        }
        int a = e.Nodes.ToList().IndexOf(e.NodeA), b = e.Nodes.ToList().IndexOf(e.NodeB);
        double chord = (y[b] - y[a]) / (e.NodeB.X - e.NodeA.X), largest = e.Nodes.Max(p => Math.Abs(p.DeflectionY));
        for (int i = 0; i < n; i++)
            Assert.InRange(y[i] - y[a] - chord * (e.Nodes[i].X - e.NodeA.X) + shearY[i] - e.Nodes[i].DeflectionY, -1e-6 * largest, 1e-6 * largest);
        // The case is only worth something if shear matters in it.
        Assert.True(shearY.Max(Math.Abs) > 0.15 * largest);
    }

    /// <summary>
    /// Uniform shaft on its ends, no rotary inertia: the half sine is still the exact shape and
    /// w^2 = w_b^2 / (1 + pi^2 EI / kGA L^2).
    /// </summary>
    [Fact]
    public void Shear_lowers_the_critical_speed_by_the_closed_form()
    {
        foreach (double length in new[] { 1000.0, 300, 120 })
        {
            var e = Plain(length, 40);
            e.Calculate();
            double ei = 206000 * Math.PI / 64 * Math.Pow(40, 4), mass = Math.PI / 4 * 1600 * 7850e-12;
            double bending = Math.Pow(Math.PI / length, 2) * Math.Sqrt(ei / mass);
            double expected = bending / Math.Sqrt(1 + Math.PI * Math.PI * ei / (ShearStiffness(40) * length * length)) * 30 / Math.PI;
            Near(expected, e.CriticalSpeed, 2e-5);      // what dividing it into 80 elements costs at L = 3 d
        }
    }

    [Fact]
    public void Weight_gives_the_textbook_deflection_and_moment()
    {
        var e = Plain(1000, 40);
        e.IncludeWeight = true;
        e.Calculate();
        double w = Math.PI / 4 * 1600 * 7850e-9 * 9.80665, ei = 206000 * Math.PI / 64 * Math.Pow(40, 4);
        Near(5 * w * 1e12 / (384 * ei) + w * 1e6 / (8 * ShearStiffness(40)), e.MaxDeflection.Deflection, 1e-6);
        Near(w * 1e6 / 8 / 1000, e.MaxMoment, 1e-9);
        Near(w * 500, e.ReactionA.Y, 1e-9);
    }

    [Fact]
    public void Overhung_load_and_couple_are_carried_right()
    {
        // F at the free end, a = 100 beyond B, span 300: y = F a^2 (L + a) / 3EI + F a (1 + a / L) / kGA.
        var e = Plain(400, 30, new ShaftLoad { Position = 400, ForceZ = 500 });
        e.BearingB = 300;
        e.Calculate();
        double ei = 206000 * Math.PI / 64 * Math.Pow(30, 4), shear = ShearStiffness(30);
        Near(500 * 100.0 * 100 * 400 / (3 * ei) + 500 * 100 * (1 + 100.0 / 300) / shear, e.Nodes[^1].DeflectionZ, 1e-7);
        Near(-500.0 / 3, -e.ReactionA.Z, 1e-9);
        Near(50, e.ResultantMomentAt(300), 1e-9);

        // Couple M at A: slope there M L / 3EI, at B half of it the other way. The shear force M / L
        // tilts both by M / (L kGA) more in the sense of the couple.
        var c = Plain(300, 30, new ShaftLoad { Position = 0, CoupleY = 60 });
        c.Calculate();
        Near(60000.0 * 300 / (3 * ei) + 60000 / (300 * shear), c.NodeA.SlopeY, 1e-7);
        Near(-60000.0 * 300 / (6 * ei) + 60000 / (300 * shear), c.NodeB.SlopeY, 1e-7);
        Near(60, c.ResultantMomentAt(0, right: true), 1e-9);
        Assert.Equal(0, c.ResultantMomentAt(300), 9);
    }

    /// <summary>The drawn moment and the solved deflection must be the same beam: the section turns by M / EI.</summary>
    [Fact]
    public void Curvature_of_the_deflection_is_the_moment()
    {
        var e = ShaftEngine.Example();
        e.Material = Steel(650, 430);
        e.Calculate();
        int checkedNodes = 0;
        for (int i = 1; i + 1 < e.Nodes.Count; i++)
        {
            var (p, q) = (e.Nodes[i], e.Nodes[i + 1]);
            double h = q.X - p.X, middle = (p.X + q.X) / 2, d = e.SmallerDiameterAt(middle);
            double ei = 206000 * Math.PI / 64 * Math.Pow(d, 4);
            var (my, mz) = e.MomentAt(middle);
            Assert.Equal(my, (q.SlopeY - p.SlopeY) / h * ei / 1000, 2);
            Assert.Equal(mz, (q.SlopeZ - p.SlopeZ) / h * ei / 1000, 2);
            checkedNodes++;
        }
        Assert.True(checkedNodes > 50);
    }

    // ============ BEARING STIFFNESS ============

    /// <summary>
    /// Two bearings carry whatever statics gives them, stiff or not. So each gives way by R / c,
    /// and the shaft moves by the straight line between the two on top of its own bending.
    /// </summary>
    [Fact]
    public void Soft_bearings_add_a_straight_line_and_change_no_force()
    {
        foreach (var (ca, cb) in new (double?, double?)[] { (120, 45), (null, 45), (120, null) })
        {
            var rigid = Calculated();
            var soft = Calculated(e => { e.BearingStiffnessA = ca; e.BearingStiffnessB = cb; });
            Assert.Equal(rigid.ReactionA, soft.ReactionA);
            Assert.Equal(rigid.ReactionB, soft.ReactionB);
            Assert.Equal(rigid.MinimumSafety, soft.MinimumSafety, 12);
            double Give(double reaction, double? c) => c is { } v ? -reaction / (v * 1000) : 0;
            double ay = Give(rigid.ReactionA.Y, ca), az = Give(rigid.ReactionA.Z, ca), by = Give(rigid.ReactionB.Y, cb), bz = Give(rigid.ReactionB.Z, cb);
            double span = rigid.BearingB - rigid.BearingA;
            foreach (var (p, q) in rigid.Nodes.Zip(soft.Nodes))
            {
                double t = (p.X - rigid.BearingA) / span;
                Assert.Equal(p.DeflectionY + ay + t * (by - ay), q.DeflectionY, 9);
                Assert.Equal(p.DeflectionZ + az + t * (bz - az), q.DeflectionZ, 9);
                Assert.Equal(p.SlopeY + (by - ay) / span, q.SlopeY, 10);
                Assert.Equal(p.SlopeZ + (bz - az) / span, q.SlopeZ, 10);
            }
            Assert.True(soft.CriticalSpeed < rigid.CriticalSpeed);
        }
    }

    /// <summary>One mass in the middle of a weightless shaft: the shaft and the bearings are springs in series.</summary>
    [Fact]
    public void Critical_speed_on_soft_bearings_is_springs_in_series()
    {
        foreach (var (length, c) in new[] { (500.0, 20.0), (150, 200), (150, 5) })
        {
            var e = Plain(length, 40, new ShaftLoad { Position = length / 2, Mass = 12, ForceY = -10 });
            e.Material = Steel(650, 430, density: 1e-3);
            e.BearingStiffnessA = e.BearingStiffnessB = c;
            Assert.Empty(e.Validate());
            e.Calculate();
            double ei = 206000 * Math.PI / 64 * Math.Pow(40, 4);
            double flexibility = Math.Pow(length, 3) / (48 * ei) + length / (4 * ShearStiffness(40)) + 1 / (2 * c * 1000);
            Near(Math.Sqrt(1 / (0.012 * flexibility)) * 30 / Math.PI, e.CriticalSpeed, 1e-5);
        }
    }

    [Fact]
    public void Very_stiff_bearings_are_rigid_ones_and_bad_values_are_refused()
    {
        var rigid = Calculated();
        var stiff = Calculated(e => e.BearingStiffnessA = e.BearingStiffnessB = ShaftEngine.MaxBearingStiffness);
        Near(rigid.MaxDeflection.Deflection, stiff.MaxDeflection.Deflection, 0.005);
        Near(rigid.CriticalSpeed, stiff.CriticalSpeed, 0.005);
        Assert.Contains(rigid.Remarks(), r => r.Contains("They are taken as rigid"));
        Assert.Contains(Calculated(e => e.BearingStiffnessA = 100).Remarks(), r => r.Contains("Bearing B is taken as rigid"));
        Assert.DoesNotContain(stiff.Remarks(), r => r.Contains("rigid"));
        foreach (double bad in new[] { 0, -50, 0.5, 1e6, double.NaN, double.PositiveInfinity })
        {
            rigid.BearingStiffnessB = bad;
            Assert.Contains(rigid.Validate(), m => m.Contains("stiffness of bearing B"));
        }
    }

    /// <summary>The advice "all diameters x % larger" must do what it says, and must not be given when the bearings use the limit up.</summary>
    [Fact]
    public void Advice_on_the_diameter_leaves_the_bearings_out()
    {
        var e = Plain(900, 40, new ShaftLoad { Position = 450, ForceY = -3000 });
        e.BearingStiffnessA = e.BearingStiffnessB = 50;       // 1500 N each: 0.030 mm
        e.Calculate();
        Assert.Null(e.GrowthForDeflection(0.029));
        double limit = e.MaxDeflection.Deflection * 0.6, growth = e.GrowthForDeflection(limit)!.Value;
        e.Segments[0].Diameter *= growth;
        e.Calculate();
        Near(limit, e.MaxDeflection.Deflection, 0.01);
    }

    // ============ THREE BEARINGS ============

    private static readonly double Ei40 = 206000 * Math.PI / 64 * Math.Pow(40, 4);

    /// <summary>
    /// Two equal spans, bearing C in the middle. What C pushes with is what brings the middle back:
    /// the sag of the shaft on two bearings over its flexibility there, both in closed form with
    /// their shear terms. For a slender shaft that is the textbook 11/8 P and 5/4 wL.
    /// </summary>
    [Fact]
    public void Two_equal_spans_follow_the_closed_form()
    {
        const double p = 4000;
        foreach (double span in new[] { 120.0, 400, 2000 })
        {
            double length = 2 * span, gs = ShearStiffness(40), flexibility = Math.Pow(length, 3) / (48 * Ei40) + length / (4 * gs);
            var point = Plain(length, 40, new ShaftLoad { Position = span / 2, ForceY = -p }, new ShaftLoad { Position = 1.5 * span, ForceY = -p });
            point.BearingC = span;
            Assert.Empty(point.Validate());
            point.Calculate();
            // Middle of a beam under P at a quarter length from either end, plus the shear angle P/GAk up to the load.
            double sag = 2 * p * (span / 2) * (3 * length * length - span * span) / (48 * Ei40) + p * (span / 2) / gs;
            Near(sag / flexibility, point.Bearings[2].Reaction.Y, 1e-7);
            if (span == 2000) Near(11.0 / 8 * p, point.Bearings[2].Reaction.Y, 1e-3);
            Assert.Equal(point.ReactionA.Y, point.ReactionB.Y, 4);
            Assert.Equal(2 * p, point.Bearings.Sum(b => b.Reaction.Y), 6);

            var line = Plain(length, 40);
            line.Loads.Add(new() { Position = 1, Torque = 0, ForceZ = 1e-9 });
            (line.IncludeWeight, line.BearingC) = (true, span);
            line.Calculate();
            double w = line.ShaftMass * 9.80665 / length;
            double lineSag = 5 * w * Math.Pow(length, 4) / (384 * Ei40) + w * length * length / (8 * gs);
            Near(lineSag / flexibility, line.Bearings[2].Reaction.Y, 1e-7);
            if (span == 2000) Near(1.25 * w * span, line.Bearings[2].Reaction.Y, 1e-3);
        }
    }

    /// <summary>Two equal spans swing against each other first, each like a span on its own.</summary>
    [Fact]
    public void Critical_speed_of_two_equal_spans_is_that_of_one()
    {
        foreach (double span in new[] { 200.0, 800 })
        {
            var one = Plain(span, 40, new ShaftLoad { Position = span / 2, ForceY = -10, Mass = 5 });
            var two = Plain(2 * span, 40, new ShaftLoad { Position = span / 2, ForceY = -10, Mass = 5 }, new ShaftLoad { Position = 1.5 * span, ForceY = -10, Mass = 5 });
            two.BearingC = span;
            one.Calculate(); two.Calculate();
            Near(one.CriticalSpeed, two.CriticalSpeed, 1e-4);
        }
    }

    /// <summary>A bearing out of line loads all three as a bent beam does, without any load on the shaft.</summary>
    [Fact]
    public void Misalignment_alone_bends_the_shaft()
    {
        var e = Plain(600, 40, new ShaftLoad { Position = 100, ForceY = -1e-6 });
        (e.BearingC, e.BearingOffsetCY, e.BearingOffsetCZ) = (300, 0.02, -0.05);
        Assert.Empty(e.Validate());
        e.Calculate();
        double flexibility = Math.Pow(600, 3) / (48 * Ei40) + 600 / (4 * ShearStiffness(40));
        var c = e.Bearings[2];
        Near(0.02 / flexibility, c.Reaction.Y, 1e-6);
        Near(-0.05 / flexibility, c.Reaction.Z, 1e-6);
        Near(-0.01 / flexibility, e.ReactionA.Y, 1e-6);
        Assert.Equal(0.02, c.Node.DeflectionY, 12);
        Assert.Equal(-0.05, c.Node.DeflectionZ, 12);
        Assert.Equal(0, c.Give, 12);
        // The reported sensitivity is the same thing per hundredth of a millimetre.
        Near(ShaftEngine.MisalignmentStep / flexibility, c.MisalignmentForce, 1e-9);
        Near(c.MisalignmentForce / 2, e.Bearings[0].MisalignmentForce, 1e-9);
    }

    /// <summary>A shaft far stiffer than its bearings moves as a rigid body on three springs.</summary>
    [Fact]
    public void Stiff_shaft_on_soft_bearings_shares_the_load_like_a_rigid_body()
    {
        var e = Plain(300, 200, new ShaftLoad { Position = 80, ForceY = -9000 });
        e.BearingC = 120;
        e.BearingStiffnessA = e.BearingStiffnessB = e.BearingStiffnessC = 1;
        Assert.Empty(e.Validate());
        e.Calculate();
        double mean = 140, sxx = 140 * 140 + 160 * 160 + 20 * 20;
        foreach (var b in e.Bearings)
        {
            Near(9000 * (1.0 / 3 + (80 - mean) * (b.Position - mean) / sxx), b.Reaction.Y, 1e-3);
            Near(Math.Abs(b.Reaction.Y) / 1000, b.Give, 1e-9);
        }
    }

    /// <summary>The give of the third bearing is a spring in series with the shaft: from no force at all up to that of a rigid one.</summary>
    [Fact]
    public void Third_bearing_fades_in_as_a_spring_in_series()
    {
        double flexibility = Math.Pow(1000, 3) / (48 * Ei40) + 1000 / (4 * ShearStiffness(40));
        ShaftEngine With(double? c)
        {
            var e = Plain(1000, 40, new ShaftLoad { Position = 300, ForceY = -500 });
            (e.BearingC, e.BearingStiffnessC) = (500, c);
            e.Calculate();
            return e;
        }
        double rigid = With(null).Bearings[2].Reaction.Y;
        foreach (double c in new[] { 1.0, 7, 60, 900, ShaftEngine.MaxBearingStiffness })
            Near(rigid * flexibility / (flexibility + 1 / (c * 1000)), With(c).Bearings[2].Reaction.Y, 1e-7);
    }

    /// <summary>Which bearing is called C changes nothing: neither forces nor bending nor the sensitivity.</summary>
    [Fact]
    public void Naming_the_bearings_otherwise_changes_nothing()
    {
        double[] at = { 10, 110, 210 };
        double?[] stiffness = { 300, null, 120 };
        ShaftEngine Named(int a, int b, int c) => Calculated(e =>
        {
            (e.BearingA, e.BearingB, e.BearingC) = (at[a], at[b], at[c]);
            (e.BearingStiffnessA, e.BearingStiffnessB, e.BearingStiffnessC) = (stiffness[a], stiffness[b], stiffness[c]);
        });
        var first = Named(0, 2, 1);
        foreach (var other in new[] { Named(0, 1, 2), Named(1, 2, 0) })
        {
            foreach (var (p, q) in first.Bearings.OrderBy(b => b.Position).Zip(other.Bearings.OrderBy(b => b.Position)))
            {
                Near(p.Reaction.Radial, q.Reaction.Radial, 1e-6);
                Near(p.MisalignmentForce, q.MisalignmentForce, 1e-6);
                Near(p.Node.Slope, q.Node.Slope, 1e-5);
            }
            Near(first.MaxDeflection.Deflection, other.MaxDeflection.Deflection, 1e-6);
            Near(first.CriticalSpeed, other.CriticalSpeed, 1e-6);
            Near(first.MinimumSafety, other.MinimumSafety, 1e-6);
        }
    }

    /// <summary>
    /// The forces come from the beam and the moments from the forces. So the bending of the beam has
    /// to give those moments back, the moment has to end at zero, and each bearing has to stand where
    /// its stiffness and its offset put it.
    /// </summary>
    [Fact]
    public void Moment_line_and_beam_agree_on_three_bearings()
    {
        var random = new Random(3);
        for (int run = 0; run < 40; run++)
        {
            double? Spring() => random.Next(2) == 0 ? null : 20 + random.Next(800);
            var e = Calculated(x =>
            {
                (x.BearingC, x.BearingOffsetCY, x.BearingOffsetCZ) = (60 + random.Next(140), random.Next(-20, 20) / 1000.0, random.Next(-20, 20) / 1000.0);
                if (run % 4 == 0) (x.BearingB, x.BearingC) = (120, 210);
                (x.BearingStiffnessA, x.BearingStiffnessB, x.BearingStiffnessC) = (Spring(), Spring(), Spring());
                x.Loads[0].ForceX = 500; x.AxialBearing = "C";
            });
            Assert.True(e.ResultantMomentAt(e.TotalLength, right: true) < 1e-6 * e.MaxMoment);
            Assert.Equal(-500, e.Bearings[2].Reaction.Axial, 9);
            Assert.Equal(0, e.AxialAt(e.TotalLength, true), 9);
            foreach (var b in e.Bearings)
            {
                double give = b.Stiffness is { } c ? 1 / (c * 1000) : 0;
                Assert.Equal(b.OffsetY - b.Reaction.Y * give, b.Node.DeflectionY, 9);
                Assert.Equal(b.OffsetZ - b.Reaction.Z * give, b.Node.DeflectionZ, 9);
            }
            foreach (var (p, q) in e.Nodes.Zip(e.Nodes.Skip(1)))
            {
                double middle = (p.X + q.X) / 2, h = q.X - p.X, ei = 206000 * Math.PI / 64 * Math.Pow(e.SmallerDiameterAt(middle), 4);
                var (my, mz) = e.MomentAt(middle);
                Assert.Equal(my, (q.SlopeY - p.SlopeY) / h * ei / 1000, 1);
                Assert.Equal(mz, (q.SlopeZ - p.SlopeZ) / h * ei / 1000, 1);
            }
        }
    }

    /// <summary>A shaft whose bearing forces are mostly alignment must not come out as a plain OK.</summary>
    [Fact]
    public void Sensitive_alignment_reaches_the_findings()
    {
        var stiff = Calculated(e => e.BearingC = 110);
        Assert.True(stiff.AlignmentShare > ShaftEngine.AlignmentLimit);
        Assert.Contains(stiff.Findings(), f => !f.Fails && f.Text.Contains("alignment"));
        Assert.Contains(stiff.Remarks(), r => r.Contains("three bearings"));

        var slender = Plain(4000, 40, new ShaftLoad { Position = 1000, ForceY = -3000 });
        slender.BearingC = 2000;
        slender.Calculate();
        Assert.True(slender.AlignmentShare < 0.01);
        Assert.DoesNotContain(slender.Findings(), f => f.Text.Contains("alignment"));

        Assert.Equal(0, Calculated().AlignmentShare);
        Assert.DoesNotContain(Calculated().Remarks(), r => r.Contains("three bearings"));
    }

    [Fact]
    public void Third_bearing_is_checked_for_tilt_and_input()
    {
        var e = Plain(1200, 40, new ShaftLoad { Position = 1100, ForceY = -5000 });
        (e.BearingA, e.BearingC, e.BearingB, e.BearingTypeB) = (0, 700, 300, ShaftBearingType.SelfAligning);
        e.BearingTypeA = ShaftBearingType.SelfAligning;
        Assert.Empty(e.Validate());
        e.Calculate();
        Assert.Contains(e.Findings(), f => f.Fails && f.Text.StartsWith("Bearing C is tilted"));

        foreach (var (change, message) in new (Action, string)[]
        {
            (() => e.BearingC = 1300, "Bearing C: the position must be between 0 and"), (() => e.BearingC = double.NaN, "Bearing C is missing"),
            (() => e.BearingC = 300, "another place"), (() => (e.BearingC, e.BearingOffsetCY) = (700, 11), "offset of bearing C"),
            (() => (e.BearingOffsetCY, e.BearingOffsetCZ) = (0, double.NaN), "offset of bearing C"),
            (() => (e.BearingOffsetCZ, e.BearingStiffnessC) = (0, 0), "stiffness of bearing C"),
            (() => (e.BearingC, e.BearingStiffnessC, e.AxialBearing) = (null, null, "C"), "takes the axial force")
        })
        {
            change();
            Assert.Contains(message, Assert.Single(e.Validate()));
        }
    }

    [Fact]
    public void Twist_and_axial_force_follow_the_load_path()
    {
        var e = Plain(300, 20, new ShaftLoad { Position = 50, Torque = 80, ForceX = 1000 }, new ShaftLoad { Position = 250, Torque = -80 });
        e.Calculate();
        double g = 206000 / 2.6;
        Near(80000.0 * 200 / (g * Math.PI / 32 * Math.Pow(20, 4)), e.TotalTwist, 1e-9);
        Assert.Equal(0, e.TorqueAt(25), 9);
        Assert.Equal(-80, e.TorqueAt(150), 9);
        Assert.Equal(0, e.TorqueAt(275), 9);
        Assert.Equal(1000, e.AxialAt(25), 9);          // pulled away from bearing A
        Assert.Equal(0, e.AxialAt(150), 9);

        e.AxialBearing = "B";
        e.Calculate();
        Assert.Equal(0, e.AxialAt(25), 9);
        Assert.Equal(-1000, e.AxialAt(150), 9);        // pushed against bearing B
    }

    [Fact]
    public void Splitting_a_segment_changes_nothing()
    {
        var one = ShaftEngine.Example();
        var two = ShaftEngine.Example();
        two.Segments[2].Length = 30;
        two.Segments.Insert(2, new() { Length = 50, Diameter = 40, FilletRadius = 0 });
        foreach (var e in new[] { one, two }) { e.Material = Steel(650, 430); Assert.Empty(e.Validate()); e.Calculate(); }
        Near(one.MaxDeflection.Deflection, two.MaxDeflection.Deflection, 1e-4);
        Near(one.CriticalSpeed, two.CriticalSpeed, 1e-5);
        Near(one.MinimumSafety, two.MinimumSafety, 1e-9);
    }

    // ============ STRENGTH: CURVES AND DIRECTIONS ============

    [Fact]
    public void Size_factor_pieces_meet_and_fall()
    {
        Near(1.24 * Math.Pow(51, -0.107), 1.51 * Math.Pow(51, -0.157), 1e-3);
        Assert.Equal(1, ShaftFatigue.SizeFactor(5));
        Assert.Equal(1, ShaftFatigue.SizeFactor(7.62), 2);
        double previous = 2;
        for (double d = 8; d <= 254; d += 2) { double k = ShaftFatigue.SizeFactor(d); Assert.True(k < previous); previous = k; }
    }

    /// <summary>k_a = 0.2921 for a forged surface at 1000 MPa is a published check value for the 11th edition's table.</summary>
    [Fact]
    public void Surface_factor_matches_the_published_value_and_orders_the_finishes()
    {
        Assert.Equal(0.2921, ShaftFatigue.SurfaceFactor(ShaftSurface.Forged, 1000), 4);
        foreach (double sut in new[] { 400.0, 650, 1000, 1400 })
        {
            var k = Enum.GetValues<ShaftSurface>().Select(s => ShaftFatigue.SurfaceFactor(s, sut)).ToArray();
            Assert.True(k[0] > k[1] && k[1] > k[2] && k[2] > k[3], $"order at {sut}");
            Assert.All(k, v => Assert.InRange(v, 0.05, 1));
        }
    }

    [Fact]
    public void Shoulder_factor_agrees_with_Table_7_1_and_behaves()
    {
        // Table 7-1, D/d = 1.5: sharp (r/d 0.02) 2.7 / 2.2 / 3.0, well rounded (0.1) 1.7 / 1.5 / 1.9.
        // The table is meant for first estimates; the equations may lie above it, hardly below.
        void FirstEstimate(double table, double value) => Assert.InRange(value, table * 0.92, table * 1.12);
        var sharp = ShaftFatigue.ShoulderFillet(75, 50, 1);
        FirstEstimate(2.7, sharp.Bending); FirstEstimate(2.2, sharp.Torsion); FirstEstimate(3.0, sharp.Axial);
        var round = ShaftFatigue.ShoulderFillet(75, 50, 5);
        FirstEstimate(1.7, round.Bending); FirstEstimate(1.5, round.Torsion); FirstEstimate(1.9, round.Axial);

        foreach (double ratio in new[] { 1.05, 1.2, 1.5, 2.0, 3.0 })
        {
            var last = (Bending: 99.0, Torsion: 99.0, Axial: 99.0);
            for (double r = 0.25; r <= 10; r *= 1.15)
            {
                var k = ShaftFatigue.ShoulderFillet(50 * ratio, 50, r);
                Assert.True(k.Bending >= 1 && k.Torsion >= 1 && k.Axial >= 1);
                Assert.True(k.Bending <= last.Bending * 1.03 && k.Torsion <= last.Torsion * 1.03 && k.Axial <= last.Axial * 1.03, $"D/d {ratio}, r {r}: {k} after {last}");
                last = k;
            }
        }
        Assert.Equal((1.0, 1.0, 1.0), ShaftFatigue.ShoulderFillet(50, 50, 1));
    }

    [Fact]
    public void Notch_sensitivity_grows_with_radius_and_strength_and_is_higher_in_torsion()
    {
        Assert.True(ShaftFatigue.NotchSensitivity(650, 2, false) > ShaftFatigue.NotchSensitivity(650, 0.5, false));
        Assert.True(ShaftFatigue.NotchSensitivity(1000, 1, false) > ShaftFatigue.NotchSensitivity(500, 1, false));
        for (double s = 340; s <= 1700; s += 20)
        {
            Assert.InRange(ShaftFatigue.NotchSensitivity(s, 1, false), 0.4, 1);
            Assert.True(ShaftFatigue.NotchSensitivity(s, 1, true) >= ShaftFatigue.NotchSensitivity(s, 1, false));
        }
        Assert.Equal(1, ShaftFatigue.NotchSensitivity(650, 0, false));
    }

    [Fact]
    public void Gerber_without_mean_stress_is_plain_Se_over_sigma()
    {
        Assert.Equal(2, ShaftFatigue.Gerber(100, 0, 200, 600), 12);
        Assert.Equal(6, ShaftFatigue.Gerber(0, 100, 200, 600), 12);
        // And on its own curve: n sa / Se + (n sm / Sut)^2 = 1.
        double n = ShaftFatigue.Gerber(80, 120, 200, 600);
        Assert.Equal(1, n * 80 / 200 + Math.Pow(n * 120 / 600, 2), 12);
        Assert.Equal(double.PositiveInfinity, ShaftFatigue.Goodman(0, 0, 200, 600));
    }

    /// <summary>The page's example with its gears written out as plain forces, which a test can then change one by one.</summary>
    private static ShaftEngine ExampleAsForces()
    {
        var e = ShaftEngine.Example();
        e.Loads = e.Loads.Select(e.Resolve).ToList();
        return e;
    }

    private static ShaftEngine Calculated(Action<ShaftEngine>? change = null)
    {
        var e = ExampleAsForces();
        e.Material = Steel(650, 430);
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    [Fact]
    public void More_load_never_helps_and_better_surface_never_hurts()
    {
        double n = Calculated().MinimumSafety;
        Assert.True(Calculated(e => e.Loads[1].ForceZ *= 1.5).GoverningFatigue.FatigueSafety < n);
        Assert.True(Calculated(e => { e.Loads[0].Torque *= 2; e.Loads[1].Torque *= 2; }).MinimumSafety < n);
        Assert.True(Calculated(e => e.Surface = ShaftSurface.Forged).MinimumSafety < n);
        Assert.True(Calculated(e => e.Surface = ShaftSurface.Ground).MinimumSafety > n);
        Assert.True(Calculated(e => e.Reliability = 99.9).MinimumSafety < n);
        double pulsating = Calculated(e => e.TorqueCycle = ShaftTorqueCycle.Pulsating).GoverningFatigue.FatigueSafety;
        double reversing = Calculated(e => e.TorqueCycle = ShaftTorqueCycle.Reversing).GoverningFatigue.FatigueSafety;
        Assert.True(n > pulsating && pulsating > reversing);
    }

    [Fact]
    public void Overload_reaches_the_yield_check_only()
    {
        var plain = Calculated();
        var peak = Calculated(e => e.OverloadFactor = 2);
        Near(plain.GoverningYield.YieldSafety / 2, peak.GoverningYield.YieldSafety, 1e-12);
        Near(plain.GoverningFatigue.FatigueSafety, peak.GoverningFatigue.FatigueSafety, 1e-12);
    }

    [Fact]
    public void Compression_is_not_credited()
    {
        double pull = Calculated(e => { e.Loads[0].ForceX = 5000; e.AxialBearing = "A"; }).MinimumSafety;
        double push = Calculated(e => { e.Loads[0].ForceX = -5000; e.AxialBearing = "A"; }).MinimumSafety;
        Near(pull, push, 1e-12);
        Assert.True(pull <= Calculated().MinimumSafety);
    }

    /// <summary>The recommended diameter, fed back in with everything scaled, gives the target.</summary>
    [Fact]
    public void Required_diameter_reaches_the_target()
    {
        var e = Calculated();
        double scale = e.RequiredDiameter!.Value / e.Governing.Diameter;
        var g = e.Governing;
        double d = g.Diameter * scale, r = g.Radius * scale, w = Math.PI / 32 * d * d * d;
        double kf = 1 + ShaftFatigue.NotchSensitivity(650, r, false) * (g.Kt - 1), kfs = 1 + ShaftFatigue.NotchSensitivity(650, r, true) * (g.Kts - 1);
        double se = e.SurfaceFactor * ShaftFatigue.SizeFactor(d) * e.ReliabilityFactor * e.SpecimenLimit;
        double n = ShaftFatigue.Goodman(kf * g.Moment * 1000 / w, Math.Sqrt(3) * kfs * Math.Abs(g.Torque) * 500 / w, se, 650);
        Assert.Equal(1.5, n, 6);
    }

    [Fact]
    public void Notch_at_a_step_uses_the_smaller_diameter_and_the_larger_load()
    {
        var e = Calculated();
        Assert.Equal(25, e.SmallerDiameterAt(25));
        Assert.Equal(32, e.SmallerDiameterAt(26));
        // The keyway sits where the torque enters: zero on one side, 150 Nm on the other.
        Assert.Equal(150, Math.Abs(e.Sections.First(s => s.Name.StartsWith("Keyway")).Torque), 9);
    }

    [Fact]
    public void Bore_weakens_and_lightens()
    {
        var solid = Calculated();
        var hollow = Calculated(e => e.BoreThrough(15));
        Assert.True(hollow.MinimumSafety < solid.MinimumSafety);
        Assert.True(hollow.ShaftMass < solid.ShaftMass);
        Assert.True(hollow.MaxDeflection.Deflection > solid.MaxDeflection.Deflection);
        Assert.Contains(hollow.Remarks(), n => n.Contains("bore"));
    }

    /// <summary>The same engine calculated twice must not carry anything over.</summary>
    [Fact]
    public void Recalculating_carries_nothing_over()
    {
        var e = Calculated();
        double n = e.MinimumSafety;
        int sections = e.Sections.Count;
        e.Notches.Clear();
        e.Calculate();
        Assert.Equal(sections - 2, e.Sections.Count);
        e.Notches.AddRange(ShaftEngine.Example().Notches);
        e.Calculate();
        Assert.Equal(n, e.MinimumSafety, 12);
    }

    // ============ FINDINGS: what the verdict is made of ============

    [Fact]
    public void Every_failed_check_reaches_the_findings()
    {
        Assert.DoesNotContain(Calculated().Findings(), f => f.Fails);
        Assert.Contains(Calculated(e => { foreach (var l in e.Loads) { l.ForceZ *= 6; l.ForceY *= 6; } }).Findings(), f => f.Fails && f.Text.Contains("fatigue"));
        Assert.Contains(Calculated(e => e.OverloadFactor = 20).Findings(), f => f.Fails && f.Text.Contains("yield"));
        Assert.Contains(Calculated(e => e.AllowableDeflection = 1e-4).Findings(), f => f.Fails && f.Text.Contains("deflection"));
        Assert.Contains(Calculated(e => e.Speed = Calculated().CriticalSpeed).Findings(), f => f.Fails && f.Text.Contains("critical speed"));
        Assert.Contains(Calculated(e => e.Speed = Calculated().CriticalSpeed / 1.6).Findings(), f => !f.Fails && f.Text.Contains("critical speed"));
        Assert.Contains(Calculated(e => { foreach (var l in e.Loads) { l.ForceZ *= 6; l.ForceY *= 6; } e.BearingTypeB = ShaftBearingType.TaperedRoller; }).Findings(), f => f.Fails && f.Text.Contains("Bearing B"));
        Assert.Contains(Calculated(e => e.TargetSafety = 90).Findings(), f => !f.Fails && f.Text.Contains("target"));
        Assert.Contains(Calculated(e => e.Segments[0].FilletRadius = 0.05).Findings(), f => !f.Fails && f.Text.Contains("range"));
    }

    /// <summary>The numbers wwwroot/content/shaft.html prints, read off the page. Change both together.</summary>
    [Fact]
    public void Worked_example_matches_the_reference_text()
    {
        // The gears themselves here, not their forces: that is what the page loads.
        var e = ShaftEngine.Example();
        e.Material = MaterialService.GetMaterial("C45")!;
        Assert.Empty(e.Validate());
        e.Calculate();
        Assert.Equal(new[] { -728.0, 2000, -1560, -4286 }, e.Loads.Select(e.Resolve).SelectMany(l => new[] { Math.Round(l.ForceY), Math.Round(l.ForceZ) }));
        Assert.Equal(1259, e.ReactionA.Radial, 0);
        Assert.Equal(3524, e.ReactionB.Radial, 0);
        Assert.Equal(112.7, e.MaxMoment, 1);
        Assert.Equal(35.0, e.Governing.BendingStress, 1);
        Assert.Equal(63.1, e.Governing.Alternating, 1);
        Assert.Equal(101.5, e.Governing.Midrange, 1);
        Assert.Equal(1.89, e.Governing.FatigueSafety, 2);
        Assert.Equal(3.60, e.Governing.YieldSafety, 2);
        Assert.Equal(168.8, e.Governing.EnduranceLimit, 1);
        Assert.Equal(0.0163, e.MaxDeflection.Deflection, 4);
        Assert.Equal(0.000432, e.NodeB.Slope, 6);
        Assert.Equal(59077, e.CriticalSpeed, 0);
        var soft = ShaftEngine.Example();
        soft.Material = e.Material; soft.BearingStiffnessA = soft.BearingStiffnessB = 200;
        soft.Calculate();
        Assert.Equal(0.0289, soft.MaxDeflection.Deflection, 4);
        Assert.Equal(47433, soft.CriticalSpeed, 0);
        Assert.Equal(e.MinimumSafety, soft.MinimumSafety, 12);
        double Shoulder34(ShaftEngine x) => x.Sections.Single(s => s.Name == "Shoulder 3/4").FatigueSafety;
        Assert.Equal(2.57, Shoulder34(e), 2);
        Assert.Equal(1.71, Shoulder34(Calculated(x => { x.Material = e.Material; x.Segments[2].FilletRadius = 0.2; })), 2);
        Assert.Equal(2.53, Calculated(x => x.Material = MaterialService.GetMaterial("42CrMo4")!).MinimumSafety, 2);
        var hollow = Calculated(x => { x.Material = e.Material; x.BoreThrough(12); });
        Assert.Equal(1.85, hollow.MinimumSafety, 2);
        Assert.Equal(0.0176, hollow.MaxDeflection.Deflection, 4);
        Assert.Equal((1.56, 1.37), (Math.Round(Calculated().ShaftMass, 2), Math.Round(hollow.ShaftMass, 2)));
        double Hole(double at) => Calculated(x => { x.Material = e.Material; x.Notches.Add(new() { Type = ShaftNotchType.TransverseHole, Position = at, HoleDiameter = 5 }); })
            .Sections.Single(s => s.HoleDiameter > 0).FatigueSafety;
        Assert.Equal(5.10, Hole(115), 2);
        Assert.Equal(1.49, Hole(177.5), 2);
        Assert.Equal(1.41, Calculated(x => { x.Material = e.Material; x.TorqueCycle = ShaftTorqueCycle.Reversing; }).MinimumSafety, 2);
    }

    /// <summary>A bore in one segment only: its weight, and the section it weakens. The others keep their stress.</summary>
    [Fact]
    public void Bore_belongs_to_its_segment()
    {
        var solid = Calculated();
        var one = Calculated(e => e.Segments[^1].Bore = 10);
        var last = one.Segments[^1];
        Near(Math.PI / 4 * 100 * last.Length * 7850e-9, solid.ShaftMass - one.ShaftMass, 1e-9);
        double step = one.TotalLength - last.Length;
        Assert.Equal(10, one.LargerBoreAt(step));
        Assert.Equal(0, one.LargerBoreAt(step - 1));
        foreach (var (was, now) in solid.Sections.Zip(one.Sections).Where(p => p.First.Position < step - 1))
            Near(was.TorsionStress + 1, now.TorsionStress + 1, 1e-9);
        Assert.Contains(one.Remarks(), n => n.Contains("The bore changes at x ="));
        Assert.DoesNotContain(Calculated(e => e.BoreThrough(10)).Remarks(), n => n.Contains("The bore changes"));
    }

    /// <summary>A bore needs a way in from one end. Bores of the example's five segments, and which of them cannot be made or are recesses.</summary>
    [Theory]
    [InlineData("0 0 0 0 0", "", "")]
    [InlineData("0 10 0 0 0", "2", "")]
    [InlineData("0 10 12 0 8", "2 3", "")]
    [InlineData("8 10 12 0 0", "", "2, 3")]     // from the left, through 8 mm
    [InlineData("12 10 8 0 0", "", "")]
    [InlineData("0 0 8 10 12", "", "")]
    [InlineData("8 12 10 10 10", "", "2")]
    [InlineData("8 12 12 12 12", "", "")]       // from the right
    public void A_bore_needs_a_way_in(string bores, string closed, string recesses)
    {
        var e = ExampleAsForces();
        e.Material = Steel(650, 430);
        foreach (var (s, b) in e.Segments.Zip(bores.Split(' ').Select(double.Parse))) s.Bore = b;
        Assert.Equal(closed, string.Join(' ', Enumerable.Range(0, 5).Where(i => e.BoreProblem(i) != null).Select(i => i + 1)));
        Assert.Equal(closed == "" ? [] : closed.Split(' '), e.Validate().Where(m => m.Contains("bore cannot be made")).Select(m => m["Segment ".Length..m.IndexOf(':')]));
        if (closed != "") return;
        e.Calculate();
        var remark = e.Remarks().SingleOrDefault(n => n.Contains("wider than the way in"));
        Assert.Equal(recesses == "" ? null : $"The bore of segment {recesses} is wider", remark?[..remark.IndexOf(" than the way")]);
    }

    // ============ HOLE ACROSS THE SHAFT ============

    /// <summary>
    /// A few cells of Shigley's Table A-16 as K / A, the peak stress over the stress of the full section.
    /// The fits may be off, but hardly to the unsafe side.
    /// </summary>
    [Theory]
    [InlineData(0.05, 0.0, 2.42 / 0.88, 1.77 / 0.95)]
    [InlineData(0.10, 0.0, 2.27 / 0.83, 1.68 / 0.92)]
    [InlineData(0.20, 0.0, 2.07 / 0.68, 1.58 / 0.83)]
    [InlineData(0.30, 0.0, 1.94 / 0.54, 1.51 / 0.74)]
    [InlineData(0.10, 0.6, 2.36 / 0.85, 1.69 / 0.87)]
    [InlineData(0.20, 0.6, 2.23 / 0.72, 1.76 / 0.77)]
    [InlineData(0.30, 0.6, 2.14 / 0.58, 1.89 / 0.68)]
    [InlineData(0.10, 0.9, 2.49 / 0.86, 1.76 / 0.94)]
    [InlineData(0.20, 0.9, 2.39 / 0.73, 1.96 / 0.88)]
    [InlineData(0.30, 0.9, 2.52 / 0.64, 2.18 / 0.80)]
    public void Transverse_hole_follows_the_table(double hole, double bore, double bending, double torsion)
    {
        var (kt, kts, a, aS) = ShaftFatigue.TransverseHole(hole, bore);
        Assert.InRange(kt / a / bending, 0.99, 1.04);
        Assert.InRange(kts / aS / torsion, 0.98, 1.12);
    }

    /// <summary>A vanishing hole is one in a wide plate, and nothing jumps where the fits begin.</summary>
    [Fact]
    public void Small_hole_runs_down_to_the_wide_plate()
    {
        foreach (double m in new[] { 0, 0.5, 0.9 })
        {
            Assert.Equal((3.0, 2.0, 1.0, 1.0), ShaftFatigue.TransverseHole(0, m));
            var (below, at) = (ShaftFatigue.TransverseHole(0.05 - 1e-9, m), ShaftFatigue.TransverseHole(0.05, m));
            Near(at.Kt, below.Kt, 1e-6); Near(at.Kts, below.Kts, 1e-6);
            Near(at.BendingShare, below.BendingShare, 1e-6); Near(at.TorsionShare, below.TorsionShare, 1e-6);
        }
    }

    /// <summary>The stresses of a hole through a hollow shaft, with the area left counted in thin strips.</summary>
    [Fact]
    public void Transverse_hole_takes_its_share_of_the_section()
    {
        const double d = 40, bore = 16, hole = 8;
        ShaftEngine With(ShaftNotchType type) => new()
        {
            Segments = { new() { Length = 300, Diameter = d, Bore = bore } },
            BearingA = 0, BearingB = 300, IncludeWeight = false, Material = Steel(650, 430), AxialBearing = "A",
            Loads = { new() { Position = 50, Torque = 200 }, new() { Position = 150, ForceY = -4000 }, new() { Position = 250, Torque = -200, ForceX = 9000 } },
            Notches = { new() { Type = type, Position = 100, HoleDiameter = hole, Kt = 1, Kts = 1 } }
        };
        var e = With(ShaftNotchType.TransverseHole);
        Assert.Empty(e.Validate());
        e.Calculate();
        var s = e.Sections.Single(s => s.HoleDiameter > 0);
        var (kt, kts, a, aS) = ShaftFatigue.TransverseHole(hole / d, bore / d);
        double w = Math.PI / 32 * (Math.Pow(d, 4) - Math.Pow(bore, 4)) / d, area = Math.PI / 4 * (d * d - bore * bore);
        const int strips = 100_000;
        double Half(double circle, double y) => Math.Sqrt(Math.Max(0, circle * circle / 4 - y * y));
        double gone = Enumerable.Range(0, strips).Sum(i => { double y = hole * ((i + 0.5) / strips - 0.5); return 2 * (Half(d, y) - Half(bore, y)) * hole / strips; });
        Near(200_000 / (w * a), s.BendingStress, 1e-9);
        Near(200_000 / (2 * w * aS), s.TorsionStress, 1e-9);
        Near(9000 / (area - gone), Math.Abs(s.AxialStress), 1e-6);
        Assert.Equal(kt, s.Kt, 12);
        // The free edge of the hole: the equivalent stress sqrt(3) K tau has to be twice the shear peak.
        Near(2 * kts, Math.Sqrt(3) * s.Kts, 1e-12);

        var plain = With(ShaftNotchType.Custom);
        plain.Calculate();
        Assert.True(s.FatigueSafety < plain.Sections.Single(p => p.Name.StartsWith("Notch 1")).FatigueSafety / 2);
        Assert.Contains(e.Remarks(), n => n.Contains("transverse hole"));
        Assert.DoesNotContain(e.Remarks(), n => n.Contains("two notches that meet"));
        Assert.Contains(Calculated(x => x.Notches.Add(new() { Type = ShaftNotchType.TransverseHole, Position = 60, HoleDiameter = 4 })).Remarks(), n => n.Contains("10 mm from Keyway"));

        // The diameter found is one at which the same section, all in proportion, just meets the target.
        double scale = e.RequiredDiameter!.Value / e.Governing.Diameter;
        Assert.Same(s, e.Governing);
        e.Segments[0].Diameter *= scale; e.Segments[0].Bore *= scale; e.Notches[0].HoleDiameter *= scale;
        e.Calculate();
        Near(e.TargetSafety, e.MinimumSafety, 1e-3);
    }

    // ============ SHARE LINK ============

    [Fact]
    public void Share_link_brings_every_input_back()
    {
        var e = ShaftEngine.Example();
        e.Material = MaterialService.GetMaterial("42CrMo4")!;
        e.BoreThrough(8); e.Segments[2].Bore = 12.5; e.Segments[4].Bore = 0; e.BearingTypeA = ShaftBearingType.TaperedRoller; e.BearingTypeB = ShaftBearingType.SelfAligning; e.AxialBearing = "B";
        e.TorqueCycle = ShaftTorqueCycle.Pulsating; e.IncludeWeight = false; e.OverloadFactor = 1.75; e.Surface = ShaftSurface.Forged;
        e.Reliability = 99.9; e.TargetSafety = 2; e.AllowableDeflection = 0.05; e.BearingStiffnessA = 210; e.BearingStiffnessB = 95.5;
        e.CounterClockwise = true; e.LoadsByPower = true;
        (e.BearingC, e.BearingTypeC, e.BearingStiffnessC, e.BearingOffsetCY, e.BearingOffsetCZ) = (120.5, ShaftBearingType.CylindricalRoller, 330, -0.015, 0.02);
        e.Loads[1].Name = "Pinion; 3=~x"; e.Loads[1].LeftHand = true; e.Loads[1].HelixAngle = 12.5; e.Loads[1].PressureAngle = 25; e.Loads[1].Direction = 210;
        e.Loads.Add(new() { Position = 5, ForceX = 321, ForceY = 1, ForceZ = 2, CoupleY = 12.5, CoupleZ = -7, Torque = 3, Mass = 4 });
        e.Loads.Add(new() { Kind = ShaftLoadKind.Pulley, PullType = ShaftPullType.Known, SideForce = 900, Power = 5.5, Direction = 90 });
        e.Loads.Add(new() { Kind = ShaftLoadKind.Coupling, Transmitted = 12, Power = 7.5 });
        e.Loads.Add(new() { Kind = ShaftLoadKind.BevelGear, Diameter = 88, ConeAngle = 26.5, TipRight = true, HelixAngle = 35, Power = 2 });
        e.Notches.Add(new() { Type = ShaftNotchType.RetainingRing, Position = 100, RootDiameter = 37.5, Radius = 0.3 });
        e.Notches.Add(new() { Type = ShaftNotchType.Custom, Position = 120, RootDiameter = 38, Radius = 0.4, Kt = 2.3, Kts = 1.7 });
        e.Notches.Add(new() { Type = ShaftNotchType.TransverseHole, Position = 130, HoleDiameter = 6.5 });
        e.Spot("A").PutOn(e.Segments[0]); e.Spot("C").PutOn(e.Segments[2]); e.Spot("C").Distance = 45.5;
        e.Spot(e.Loads[0]).PutOn(e.Segments[1]); e.Spot(e.Notches[1]).PutOn(e.Segments[4]); e.Spot(e.Notches[1]).Distance = 0;

        var back = ShaftShare.Read(CalculationState.Deserialize(ShaftShare.Write(e).Serialize())!);
        static string Dump(ShaftEngine x) => System.Text.Json.JsonSerializer.Serialize(new
        {
            x.Segments, x.BearingA, x.BearingB, x.BearingTypeA, x.BearingTypeB, x.BearingStiffnessA, x.BearingStiffnessB, x.AxialBearing,
            x.BearingC, x.BearingTypeC, x.BearingStiffnessC, x.BearingOffsetCY, x.BearingOffsetCZ, x.CounterClockwise, x.LoadsByPower, x.Loads, x.AnchorA, x.AnchorB, x.AnchorC,
            Notches = x.Notches.Select(n => new { n.Type, n.Position, n.Anchor, n.RootDiameter, n.HoleDiameter, Rest = n.Type == ShaftNotchType.Custom ? $"{n.Kt} {n.Kts} {n.Radius}" : "" }),
            x.TorqueCycle, x.IncludeWeight, x.Speed, x.OverloadFactor, Material = x.Material.Name, x.Surface, x.Reliability, x.TargetSafety, x.AllowableDeflection
        });
        Assert.Equal(Dump(e), Dump(back));
        // Every settable input of the engine is in that dump: a new one has to be added here and to the link.
        Assert.Equal(29, typeof(ShaftEngine).GetProperties().Count(q => q.SetMethod?.IsPublic == true));
    }

    /// <summary>A link from before the segments had a bore each carries one for the whole shaft.</summary>
    [Fact]
    public void Old_link_with_one_bore_gives_it_to_every_segment()
    {
        var s = ShaftShare.Write(ShaftEngine.Example()).Set("bore", 11.0);
        Assert.All(ShaftShare.Read(s).Segments, g => Assert.Equal(11, g.Bore));
    }

    [Fact]
    public void Damaged_or_unknown_link_values_do_not_pass_silently()
    {
        var s = ShaftShare.Write(ShaftEngine.Example()).Set("mat", "Unobtainium").Set("sf", "Polished?").Set("rel", 42.0);
        var e = ShaftShare.Read(s);
        Assert.Contains(e.Validate(), m => m.Contains("Select a steel"));
        Assert.Equal(ShaftEngine.MaxSegments, ShaftShare.Read(s.Set("n", 1_000_000)).Segments.Count);
        Assert.Equal(ShaftSurface.Machined, e.Surface);
        Assert.Contains(ShaftFatigue.Reliabilities, r => r.Percent == e.Reliability);
    }

    // ============ TO THE BEARING CALCULATORS ============

    /// <summary>What arrives on the bearing page is what the shaft page printed, through the real link text.</summary>
    [Fact]
    public void Bearing_loads_arrive_as_calculated()
    {
        var e = Calculated(x => { x.Loads[0].ForceX = -640; x.BearingTypeB = ShaftBearingType.TaperedRoller; x.AxialBearing = "B"; x.Speed = 750; });
        foreach (var sent in BearingHandoff.From(e))
        {
            var state = CalculationState.Deserialize(sent.Write().Serialize())!;
            Assert.Equal(sent, BearingHandoff.Read(state));
            Assert.Equal(sent.Name == "B" ? "roller-bearing" : "ball-bearing", state.Module);
        }
        var b = BearingHandoff.From(e).Last();
        Assert.Equal(("B", 640.0, 750.0, 25.0), (b.Name, b.Axial, b.Speed, b.Seat));
        Assert.Equal(e.ReactionB.Radial, b.Radial, 0);
        Assert.Equal(e.ReactionA.Radial, b.OtherRadial, 0);
        Assert.Equal(0, BearingHandoff.From(e).First().Axial);

        e.BearingC = 110; e.AxialBearing = "C";
        e.Calculate();
        var c = BearingHandoff.From(e).Last();
        Assert.Equal(("C", 640.0, 40.0, 0.0), (c.Name, c.Axial, c.Seat, c.OtherRadial));
        Assert.Equal(c, BearingHandoff.Read(CalculationState.Deserialize(c.Write().Serialize())!));
        Assert.Contains(c.Notes("Tapered", 40), n => n.Contains("another bearing on the shaft"));
    }

    [Fact]
    public void Ordinary_links_are_no_handoff_and_self_aligning_bearings_have_no_calculator()
    {
        Assert.Null(BearingHandoff.Read(new CalculationState("ball-bearing").Set("type", "DeepGroove").Set("Fr", 1000.0)));
        Assert.Null(BearingHandoff.Read(new CalculationState("ball-bearing").Set("shaft", "<b>")));
        Assert.Null(BearingHandoff.From(Calculated(x => x.BearingTypeA = ShaftBearingType.SelfAligning)).First().Module);
    }

    [Fact]
    public void Handoff_names_what_the_bearing_page_leaves_out()
    {
        var h = new BearingHandoff("A", ShaftBearingType.CylindricalRoller, 1259, 640, 750, 25, 3524);
        Assert.Contains(h.Notes("Cylindrical", null), n => n.Contains("640 N") && n.Contains("carries none"));
        Assert.Contains(h.Notes("Tapered", 25), n => n.Contains("3524 N"));
        Assert.Contains(h.Notes("AngularContact", 25), n => n.Contains("Work out the pair"));
        Assert.Contains(h.Notes("DeepGroove", 30), n => n.Contains("bore of 30 mm") && n.Contains("25 mm thick"));
        Assert.Contains("fits the shaft", Assert.Single(h.Notes("DeepGroove", 25)));
        Assert.Contains((h with { Speed = 0 }).Notes("DeepGroove", 25), n => n.Contains("no speed"));

        void Axial(ShaftEngine x) { x.Loads[0].ForceX = -640; x.BearingTypeA = ShaftBearingType.CylindricalRoller; }
        Assert.Contains(Calculated(Axial).Remarks(), r => r.Contains("NU carry none"));
        Assert.DoesNotContain(Calculated(x => { Axial(x); x.AxialBearing = "B"; }).Remarks(), r => r.Contains("NU carry none"));
        Assert.DoesNotContain(Calculated(x => x.BearingTypeA = ShaftBearingType.CylindricalRoller).Remarks(), r => r.Contains("NU carry none"));
    }

    // ============ VALIDATION ============

    [Theory]
    [InlineData("length", "length must be")]
    [InlineData("diameter", "diameter must be")]
    [InlineData("bore", "larger than the bore")]
    [InlineData("borenegative", "Segment 2: the bore cannot be negative")]
    [InlineData("boreapart", "Step 1 to 2: the bore of the one segment is as wide")]
    [InlineData("nohole", "enter the diameter of the hole")]
    [InlineData("holelarge", "at most 0.3 times")]
    [InlineData("holethin", "at most 0.9 times")]
    [InlineData("fillet", "fillet radius")]
    [InlineData("bearing", "right of bearing A")]
    [InlineData("torque", "add up to")]
    [InlineData("noload", "no load yet")]
    [InlineData("loadposition", "position must be")]
    [InlineData("groove", "bottom of the groove")]
    [InlineData("rootlarge", "cannot be larger")]
    [InlineData("kt", "between 1 and 20")]
    [InlineData("material", "Select a steel")]
    [InlineData("nan", "not a usable number")]
    public void Bad_input_is_refused_by_name(string what, string message)
    {
        var e = ExampleAsForces();
        e.Material = Steel(650, 430);
        switch (what)
        {
            case "length": e.Segments[0].Length = 0; break;
            case "diameter": e.Segments[1].Diameter = -5; break;
            case "bore": e.BoreThrough(25); break;
            case "borenegative": e.Segments[1].Bore = -1; break;
            case "boreapart": e.Segments[1].Bore = e.Segments[0].Diameter; break;
            case "nohole": e.Notches[0] = new() { Type = ShaftNotchType.TransverseHole, Position = 50 }; break;
            case "holelarge": e.Notches[0] = new() { Type = ShaftNotchType.TransverseHole, Position = 50, HoleDiameter = 15 }; break;
            case "holethin": e.Segments.ForEach(g => (g.Diameter, g.Bore) = (40, 37)); e.Notches[0] = new() { Type = ShaftNotchType.TransverseHole, Position = 50, HoleDiameter = 3 }; break;
            case "fillet": e.Segments[0].FilletRadius = 0; break;
            case "bearing": e.BearingB = 5; break;
            case "torque": e.Loads[1].Torque = 150; break;
            case "noload": e.Loads.Clear(); break;
            case "loadposition": e.Loads[0].Position = 900; break;
            case "groove": e.Notches[0] = new() { Type = ShaftNotchType.RetainingRing, Position = 50 }; break;
            case "rootlarge": e.Notches[0] = new() { Type = ShaftNotchType.RetainingRing, Position = 50, RootDiameter = 60 }; break;
            case "kt": e.Notches[0] = new() { Type = ShaftNotchType.Custom, Position = 50, Kt = 0.5 }; break;
            case "material": e.Material = new Material { ElasticModulus = 70, TensileStrength = 290, YieldStrength = 250 }; break;
            case "nan": e.Loads[0].ForceY = double.NaN; break;
        }
        Assert.Contains(e.Validate(), m => m.Contains(message));
    }

    [Theory]
    [InlineData("diameter", "Pinion 3: enter the pitch diameter")]
    [InlineData("negative", "Pinion 3: enter the torque or power as a size")]
    [InlineData("helix", "Pinion 3: the helix angle")]
    [InlineData("pressure", "Pinion 3: the pressure angle")]
    [InlineData("direction", "Pinion 3: the direction")]
    [InlineData("bothin", "as much power has to leave")]
    [InlineData("nospeed", "Enter the speed")]
    [InlineData("pull", "Pinion 3: enter the force on the shaft")]
    [InlineData("side", "Pinion 3: the force on the shaft must be entered as a size")]
    [InlineData("nan", "Pinion 3: enter the pitch diameter")]
    [InlineData("nantorque", "Pinion 3: enter the torque or power as a size")]
    [InlineData("nocone", "Pinion 3: enter the pitch cone angle")]
    [InlineData("internal", "Pinion 3: enter the pitch cone angle")]
    [InlineData("spiral", "Pinion 3: the spiral angle")]
    [InlineData("bevelpressure", "Pinion 3: the pressure angle")]
    [InlineData("beveldiameter", "Pinion 3: enter the pitch diameter")]
    public void Bad_element_is_refused_by_name(string what, string message)
    {
        var e = ShaftEngine.Example();
        e.Material = Steel(650, 430);
        Assert.Empty(e.Validate());
        var l = e.Loads[1];
        switch (what)
        {
            case "diameter": l.Diameter = 0; break;
            case "negative": l.Transmitted = -150; break;
            case "helix": l.HelixAngle = -15; break;
            case "pressure": l.PressureAngle = 0; break;
            case "direction": l.Direction = 400; break;
            case "bothin": l.Delivers = false; break;
            case "nospeed": e.LoadsByPower = true; e.Speed = 0; break;
            case "pull": l.Kind = ShaftLoadKind.Pulley; l.PullType = ShaftPullType.Known; break;
            case "side": l.Kind = ShaftLoadKind.Coupling; l.SideForce = -5; break;
            case "nan": l.Diameter = double.NaN; break;
            case "nantorque": l.Transmitted = double.NaN; break;
            case "nocone": l.Kind = ShaftLoadKind.BevelGear; break;
            case "internal": l.Kind = ShaftLoadKind.BevelGear; l.ConeAngle = 100; break;
            case "spiral": l.Kind = ShaftLoadKind.BevelGear; l.ConeAngle = 45; l.HelixAngle = -35; break;
            case "bevelpressure": l.Kind = ShaftLoadKind.BevelGear; l.ConeAngle = 45; l.PressureAngle = 0; break;
            case "beveldiameter": l.Kind = ShaftLoadKind.BevelGear; l.ConeAngle = 45; l.Diameter = 0; break;
        }
        Assert.Contains(e.Validate(), m => m.Contains(message));
    }

    [Fact]
    public void Everything_accepted_gives_finite_results()
    {
        var random = new Random(743);
        int accepted = 0;
        for (int run = 0; run < 400; run++)
        {
            var e = new ShaftEngine { Material = Steel(300 + random.Next(1500), 200 + random.Next(900)), Speed = random.Next(5000), IncludeWeight = run % 2 == 0 };
            for (int i = random.Next(1, 9); i > 0; i--)
                e.Segments.Add(new() { Length = Math.Pow(10, random.NextDouble() * 3), Diameter = Math.Pow(10, 0.5 + random.NextDouble() * 2), FilletRadius = Math.Pow(10, random.NextDouble() * 2 - 1.5) });
            double length = e.TotalLength;
            e.BearingA = length * random.NextDouble() * 0.5;
            e.BearingB = length * (0.5 + random.NextDouble() * 0.5);
            if (run % 3 == 0) e.BearingC = length * random.NextDouble();
            double torque = random.Next(-500, 500);
            e.Loads.Add(new() { Position = length * random.NextDouble(), ForceY = random.Next(-9000, 9000), ForceX = random.Next(-900, 900), CoupleZ = random.Next(-50, 50), Torque = torque, Mass = random.Next(50) });
            e.Loads.Add(new() { Position = length * random.NextDouble(), ForceZ = random.Next(-9000, 9000), Torque = -torque });
            e.Notches.Add(new() { Position = length * random.NextDouble() });
            if (e.Validate().Count > 0) continue;
            accepted++;
            e.Calculate();
            Assert.True(double.IsFinite(e.MaxDeflection.Deflection) && double.IsFinite(e.TotalTwist), $"run {run}");
            Assert.True(double.IsFinite(e.CriticalSpeed) && e.CriticalSpeed > 0, $"run {run}: critical speed {e.CriticalSpeed}");
            Assert.All(e.Sections, s => Assert.True(s.FatigueSafety > 0 && s.YieldSafety > 0, $"run {run}: {s.Name}"));
            // Equilibrium: the moment is back at zero beyond the right end.
            Assert.True(e.ResultantMomentAt(length, right: true) < 1e-6 * Math.Max(1, e.MaxMoment), $"run {run}");
        }
        Assert.True(accepted > 150, $"only {accepted} accepted");
    }
}
