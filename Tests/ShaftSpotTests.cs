using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>Bearings, loads and notches that sit on a segment go where it goes.</summary>
public class ShaftSpotTests
{
    private static ShaftEngine OnSegments()
    {
        var e = ShaftEngine.Example();
        e.Material = MaterialService.GetMaterial("C45")!;
        e.PutAllOnTheirSegments();
        return e;
    }

    [Fact]
    public void Putting_the_example_on_its_segments_moves_nothing()
    {
        var (plain, e) = (ShaftEngine.Example(), OnSegments());
        plain.Material = e.Material;
        Assert.Empty(e.Validate());
        e.Calculate();
        plain.Calculate();
        Assert.Equal(new[] { 0, 4 }, new[] { e.Spot("A").Index, e.Spot("B").Index });
        Assert.Equal(new[] { 1, 3 }, e.Loads.Select(l => e.Spot(l).Index));
        Assert.Null(e.Spot(e.Loads[0]).Distance);            // 50 is the middle of 25 to 75
        Assert.Equal(23, e.Spot(e.Loads[1]).Distance);
        Assert.Equal(plain.MinimumSafety, e.MinimumSafety, 12);
        Assert.Equal(plain.CriticalSpeed, e.CriticalSpeed, 6);
        Assert.Equal(plain.ReactionB.Radial, e.ReactionB.Radial, 9);
    }

    [Fact]
    public void A_longer_segment_takes_everything_behind_it_along()
    {
        var e = OnSegments();
        e.Segments[0].Length += 20;                          // before everything but bearing A
        e.Follow();
        Assert.Equal((10, 230), (e.BearingA, e.BearingB));
        Assert.Equal(new[] { 70.0, 198 }, e.Loads.Select(l => l.Position));
        Assert.Equal(new[] { 70.0, 198 }, e.Notches.Select(n => n.Position));

        e.Segments[1].Length += 10;                          // the middle stays the middle, a distance stays
        e.Follow();
        Assert.Equal(new[] { 75.0, 208 }, e.Loads.Select(l => l.Position));
    }

    [Fact]
    public void Inserting_a_segment_keeps_every_part_on_its_own_one()
    {
        var e = OnSegments();
        e.Segments.Insert(1, new() { Length = 30, Diameter = 28 });
        e.Follow();
        Assert.Equal(new[] { 2, 4 }, e.Loads.Select(l => e.Spot(l).Index));
        Assert.Equal(new[] { 80.0, 208 }, e.Loads.Select(l => l.Position));
    }

    /// <summary>Calculate works out the places itself, whatever the page did before.</summary>
    [Fact]
    public void The_calculation_never_uses_an_old_place()
    {
        var e = OnSegments();
        e.Segments[0].Length += 20;
        e.Calculate();
        Assert.Equal(230, e.BearingB);
        Assert.Contains(e.Nodes, n => Math.Abs(n.X - 198) < 1e-9);
    }

    [Fact]
    public void What_sat_on_a_removed_segment_has_to_be_placed_again()
    {
        var e = OnSegments();
        e.Segments.RemoveAt(1);
        var messages = e.Validate();
        Assert.True(e.Spot(e.Loads[0]).IsOpen && e.Spot(e.Notches[0]).IsOpen);
        Assert.Contains(messages, m => m.StartsWith("Gear 2: choose the segment"));
        Assert.Contains(messages, m => m.StartsWith("Notch 1: choose the segment"));
        Assert.Equal(2, messages.Count);
    }

    [Theory]
    [InlineData(-1.0, false)]
    [InlineData(0.0, true)]
    [InlineData(45.0, true)]
    [InlineData(45.5, false)]
    public void The_distance_has_to_be_on_the_segment(double distance, bool fits)
    {
        var e = OnSegments();
        e.Spot(e.Loads[1]).Distance = distance;
        Assert.Equal(fits, !e.Validate().Any(m => m.Contains("left edge of segment 4 must be between 0 and 45 mm")));
        Assert.Equal(fits, new ShaftOutline(e.Segments).Along(e.Spot(e.Loads[1])) != null);
    }

    [Fact]
    public void Changing_the_way_of_measuring_keeps_the_place()
    {
        var e = OnSegments();
        var pinion = e.Spot(e.Loads[1]);
        pinion.MeasureFromLeftEnd();
        Assert.Equal((178, 178, -1), (pinion.Position, pinion.Distance!.Value, pinion.Index));
        pinion.PutOn(e.Segments[3]);
        Assert.Equal((178, 23), (pinion.Position, pinion.Distance!.Value));
        pinion.PutOn(e.Segments[2]);                         // it was not on this one: its middle
        Assert.Equal((115, true), (pinion.Position, pinion.Distance is null));
    }

    [Fact]
    public void Nothing_is_placed_until_somebody_does()
    {
        var e = OnSegments();
        e.Loads.Add(new() { Kind = ShaftLoadKind.Coupling, Position = double.NaN });
        e.AnchorB = null; e.BearingB = double.NaN;
        var messages = e.Validate();
        Assert.Contains(messages, m => m.StartsWith("Bearing B is missing"));
        Assert.Contains(messages, m => m.Contains("Coupling") && m.Contains("choose the segment"));
        Assert.DoesNotContain(messages, m => m.Contains("to the right"));
        e.Spot("B").MeasureFromLeftEnd();                    // chosen, but still without a distance
        Assert.False(e.Spot("B").IsOpen);
        Assert.Contains(e.Validate(), m => m.StartsWith("Bearing B: choose the segment"));
    }

    // ============ ADDING AND REMOVING ON A SEGMENT ============

    private static ShaftEngine Bare(params double[] lengths)
    {
        var e = new ShaftEngine { BearingA = double.NaN, BearingB = double.NaN };
        e.Segments.AddRange(lengths.Select(l => new ShaftSegment { Length = l, Diameter = 30 }));
        return e;
    }

    [Theory]
    [InlineData(20, 30, 40)]
    [InlineData(0, 0, 0)]                                    // nobody has entered a length yet
    public void The_left_bearing_is_A_in_whichever_order_they_are_added(double a, double b, double c)
    {
        var e = Bare(a, b, c);
        Assert.Equal("A", e.AddBearing(e.Segments[2]));
        e.BearingTypeA = ShaftBearingType.TaperedRoller; e.BearingStiffnessA = 200;
        Assert.Equal("A", e.AddBearing(e.Segments[0]));      // this one is left of it, so the first is B now
        Assert.Equal((0, 2), (e.Spot("A").Index, e.Spot("B").Index));
        Assert.Equal((ShaftBearingType.DeepGrooveBall, ShaftBearingType.TaperedRoller), (e.BearingTypeA, e.BearingTypeB));
        Assert.Equal((null, 200.0), (e.BearingStiffnessA, e.BearingStiffnessB));
        Assert.Equal("B", e.AxialBearing);
        Assert.Equal("C", e.AddBearing(e.Segments[1]));
        Assert.Null(e.AddBearing(e.Segments[1]));
        Assert.Equal(3, e.Supports.Count());
    }

    [Theory]
    [InlineData("A", 1, 2)]
    [InlineData("B", 0, 1)]
    [InlineData("C", 0, 2)]
    public void Removing_one_of_three_bearings_leaves_an_A_and_a_B(string name, int a, int b)
    {
        var e = Bare(20, 30, 40);
        e.AddBearing(e.Segments[0]); e.AddBearing(e.Segments[2]); e.AddBearing(e.Segments[1]);
        (e.BearingOffsetCY, e.BearingStiffnessC, e.AxialBearing) = (0.2, 300, "C");
        e.RemoveBearing(name);
        Assert.Equal((a, b), (e.Spot("A").Index, e.Spot("B").Index));
        Assert.Null(e.BearingC);
        Assert.Equal(0, e.BearingOffsetCY);
        Assert.Equal(name != "C", new[] { e.BearingStiffnessA, e.BearingStiffnessB }.Contains(300));
        // The axial force stays with the bearing that took it, as long as that is there.
        Assert.Equal(name == "C" ? 0 : 1, e.Spot(e.AxialBearing).Index);
        e.RemoveBearing("A");
        Assert.True(e.Spot("A").IsOpen);
        Assert.Contains(e.Validate(), m => m.StartsWith("Bearing A is missing"));
    }

    [Fact]
    public void A_segment_takes_its_bearings_along_and_leaves_its_loads()
    {
        var e = OnSegments();
        int loads = e.Loads.Count, notches = e.Notches.Count;
        e.AddBearing(e.Segments[2]);
        e.RemoveSegment(0);                                  // that of bearing A: the third one takes its place
        Assert.Null(e.BearingC);
        Assert.Equal((1, 3), (e.Spot("A").Index, e.Spot("B").Index));
        e.RemoveSegment(e.Spot(e.Loads[0]).Index);
        Assert.Equal((loads, notches), (e.Loads.Count, e.Notches.Count));
        Assert.True(e.Spot(e.Loads[0]).IsOpen);
        Assert.Equal(-1, e.Spot(e.Loads[0]).StandsOn);
    }

    [Fact]
    public void A_part_measured_from_the_left_end_is_found_on_the_segment_under_it()
    {
        var e = ShaftEngine.Example();
        Assert.Equal((-1, 0), (e.Spot("A").Index, e.Spot("A").StandsOn));
        Assert.Equal(new[] { 1, 3 }, e.Loads.Select(l => e.Spot(l).StandsOn));
        e.Loads[0].Position = 25;                            // at a step, the one on the left
        Assert.Equal(0, e.Spot(e.Loads[0]).StandsOn);
        e.Loads[0].Position = 221;
        Assert.Equal(-1, e.Spot(e.Loads[0]).StandsOn);
    }

    [Fact]
    public void An_old_link_stays_measured_from_the_left_end()
    {
        var old = ShaftShare.Read(ShaftShare.Write(ShaftEngine.Example()));
        Assert.All(old.Loads, l => Assert.Null(l.Anchor));
        Assert.Equal(178, old.Loads[1].Position);

        var state = ShaftShare.Write(OnSegments());
        var back = ShaftShare.Read(state);
        Assert.Equal((3, 23.0), (back.Spot(back.Loads[1]).Index, back.Spot(back.Loads[1]).Distance!.Value));
        var damaged = ShaftShare.Read(state.Set("l1.g", 99));
        Assert.Equal((-1, 178), (damaged.Spot(damaged.Loads[1]).Index, damaged.Loads[1].Position));
    }

    /// <summary>A gear on a segment without a length yet is drawn in the middle of its stand-in.</summary>
    [Fact]
    public void A_part_is_drawn_on_its_segment_before_that_has_a_length()
    {
        var e = new ShaftEngine { Segments = { new() { Length = 40, Diameter = 30 }, new(), new() { Length = 80, Diameter = 50 } }, Loads = { new() } };
        e.Spot(e.Loads[0]).PutOn(e.Segments[1]);
        e.Follow();
        Assert.Equal(70, new ShaftOutline(e.Segments).Along(e.Spot(e.Loads[0]))!.Value, 9);
    }
}
