using MechanicalCalculatorWeb.Services;
using MechanicalCalculatorWeb.Shared;
using Xunit;

namespace Mekanika.Tests;

/// <summary>The layout of the shaft drawing: parts beside each other, and the arrows of the forces above them.</summary>
public class ShaftShapesTests
{
    private static ShaftLoad Gear(double diameter) => new() { Kind = ShaftLoadKind.Gear, Diameter = diameter };

    [Theory]
    [InlineData(20)]
    [InlineData(12)]
    [InlineData(9)]
    public void Parts_close_together_do_not_cover_each_other(double gap)
    {
        double[] x = [100, 100 + gap, 200], half = ShaftShapes.Apart(x, [13, 10, 13]);
        Assert.True(half[0] + half[1] < gap);
        Assert.Equal(13, half[2]);
        Assert.All(half, h => Assert.True(h >= 3));
    }

    [Fact]
    public void The_arrows_of_a_low_part_stand_above_the_higher_one_beside_it()
    {
        var f = new ShaftLoad { ForceY = -1, ForceZ = 1, ForceX = 1 };
        var marks = ShaftShapes.Marks([(f, false, 100, 40), (f, false, 130, 90)], [(100, 13, 40), (130, 13, 90)], []);
        Assert.True(marks[0]!.Level > 90);
        // And not on the arrows of the other one either.
        Assert.True(marks[0]!.Level >= marks[1]!.Top || marks[1]!.Level >= marks[0]!.Top);
        Assert.Null(ShaftShapes.Marks([(new ShaftLoad(), false, 100, 40)], [], [])[0]);
        Assert.True(ShaftShapes.Marks([(new ShaftLoad(), true, 100, 40)], [], [])[0]!.Open);
    }

    [Fact]
    public void A_force_by_hand_ends_on_the_part_at_its_place()
    {
        Assert.Equal(70, ShaftShapes.Surface(105, 40, [(100, 13, 70)]));
        Assert.Equal(40, ShaftShapes.Surface(120, 40, [(100, 13, 70)]));
    }

    [Fact]
    public void The_circle_keeps_clear_of_a_dimension_line_beside_it()
    {
        var f = new ShaftLoad { ForceY = -1, ForceZ = 1 };
        Assert.Equal(1, ShaftShapes.Marks([(f, false, 100, 40)], [], [100])[0]!.Side);
        Assert.Equal(-1, ShaftShapes.Marks([(f, false, 100, 40)], [], [100, 115])[0]!.Side);
    }

    [Fact]
    public void A_gear_is_drawn_in_proportion_to_the_shaft_while_that_leaves_the_shaft_readable()
    {
        var gear = Gear(150);
        double height = ShaftShapes.Height(180, 64, [gear]), reach = ShaftShapes.Reaches([gear], [height / 2], height / 64)[0];
        Assert.Equal(150.0 / 64, 2 * reach / height, 6);
        Assert.Equal(130, ShaftShapes.Height(180, 64, []));
        Assert.Equal(54, ShaftShapes.Height(180, 20, [Gear(900)]));
    }
}
