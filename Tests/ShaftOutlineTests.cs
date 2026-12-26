using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>The shaft as the form draws it while sizes are still missing.</summary>
public class ShaftOutlineTests
{
    private static List<ShaftSegment> Shaft(params (double Length, double Diameter)[] sizes)
        => sizes.Select(s => new ShaftSegment { Length = s.Length, Diameter = s.Diameter }).ToList();

    [Fact]
    public void A_complete_shaft_is_drawn_as_it_is()
    {
        var engine = ShaftEngine.Example();
        var outline = new ShaftOutline(engine.Segments);
        Assert.Equal("", outline.Missing);
        Assert.Equal(engine.TotalLength, outline.Length, 9);
        for (double x = 0; x <= engine.TotalLength; x += 0.5)
        {
            Assert.Equal(x, outline.Along(x), 9);
            Assert.Equal(engine.SmallerDiameterAt(x), outline.SmallerDiameterAt(x), 9);
        }
    }

    [Fact]
    public void A_new_segment_is_seen_before_it_has_a_length()
    {
        var outline = new ShaftOutline(Shaft((40, 30), (0, 30), (80, 50)));
        Assert.Equal(3, outline.Parts.Count);
        Assert.Equal(60, outline.Parts[1].Length, 9);
        Assert.Equal(new[] { false, true, false }, outline.Parts.Select(p => p.Open));
        Assert.Equal("Dashed: length still missing for segment 2.", outline.Missing);
    }

    /// <summary>The user measures from the left end of the real shaft, which has no stand-in in it.</summary>
    [Fact]
    public void Positions_do_not_count_the_stand_in_length()
    {
        var outline = new ShaftOutline(Shaft((40, 30), (0, 30), (80, 50)));
        Assert.Equal(20, outline.Along(20), 9);
        Assert.Equal(40, outline.Along(40), 9);
        Assert.Equal(110, outline.Along(50), 9);
        Assert.Equal(180, outline.Along(120), 9);
    }

    [Fact]
    public void One_size_is_enough_to_draw()
    {
        Assert.False(ShaftOutline.CanDraw(Shaft((0, 0), (0, 0))));
        Assert.True(ShaftOutline.CanDraw(Shaft((0, 0), (50, 0))));
        Assert.True(ShaftOutline.CanDraw(Shaft((0, 30), (0, 0))));
        Assert.False(ShaftOutline.CanDraw(Shaft((50, 30), (-1, 30))));
        Assert.False(ShaftOutline.CanDraw(Shaft((50, 30), (double.NaN, 30))));

        // Something on a segment is reason enough to draw it, before any size.
        Assert.True(ShaftOutline.CanDraw(Shaft((0, 0), (0, 0)), occupied: true));
        Assert.False(ShaftOutline.CanDraw(Shaft((0, 0), (-1, 0)), occupied: true));

        foreach (var shaft in new[] { Shaft((0, 0), (50, 0)), Shaft((0, 30), (0, 0)), Shaft((0, 0), (0, 0)) })
            Assert.All(new ShaftOutline(shaft).Parts, p => Assert.True(p.Length > 0 && p.Diameter > 0));
    }

    [Fact]
    public void The_sentence_names_what_is_missing()
    {
        Assert.Equal("Dashed: length and diameter still missing for segments 2 and 3.", new ShaftOutline(Shaft((40, 30), (0, 0), (0, 0))).Missing);
        Assert.Equal("Dashed: length still missing for segment 1, diameter for segment 2.", new ShaftOutline(Shaft((0, 30), (40, 0))).Missing);
    }
}
