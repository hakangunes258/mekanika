namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// How a bearing, load or notch was placed: on a segment, at a distance from its left edge (null is
/// its middle), or, without a segment, at a distance from the left end of the shaft. The segment is
/// held itself and not by number, so inserting one before it changes nothing.
/// </summary>
public record ShaftAnchor(ShaftSegment? Segment, double? Distance = null);

/// <summary>
/// One place on the shaft, the same for a bearing, a load and a notch. The calculation reads only the
/// position from the left end; <see cref="ShaftEngine.Follow"/> works it out again from the anchor
/// whenever the segments may have changed.
/// </summary>
public class ShaftSpot(List<ShaftSegment> segments, Func<double> position, Action<double> place, Func<ShaftAnchor?> anchor, Action<ShaftAnchor?> attach)
{
    public double Position => position();
    public ShaftAnchor? Anchor => anchor();
    public ShaftSegment? Segment => Anchor?.Segment;
    /// <summary>The number of the segment it sits on, from 0; -1 when it is measured from the left end.</summary>
    public int Index => Segment is { } s ? segments.IndexOf(s) : -1;
    /// <summary>Nobody has placed it yet. 0 is a real place on the shaft, so it does not stand for this.</summary>
    public bool IsOpen => Anchor == null && double.IsNaN(Position);

    public void PutOn(ShaftSegment segment)
    {
        if (segment == Segment) return;
        // Keeps its place where that is on the segment chosen, and otherwise goes to its middle.
        double start = segments.TakeWhile(s => s != segment).Sum(s => s.Length), inside = Position - start;
        bool stays = Segment == null && segment.Length > 0 && inside >= 0 && inside <= segment.Length;
        Attach(segment, stays ? Math.Round(inside, 9) : null);
    }

    /// <summary>The number of the segment it is found on, also when it is measured from the left end; -1 off the shaft. At a step, the one on the left.</summary>
    public int StandsOn
    {
        get
        {
            if (Index >= 0) return Index;
            double start = 0;
            for (int i = 0; i < segments.Count; start += segments[i++].Length)
                if (Position >= start && Position <= start + segments[i].Length) return i;
            return -1;
        }
    }

    /// <summary>On the segment it stands on already, in the middle where it is exactly there.</summary>
    public void PutOnItsSegment()
    {
        if (StandsOn is not (var i and >= 0)) return;
        var s = segments[i];
        PutOn(s);
        if (Distance is { } d && Math.Abs(d - s.Length / 2) < 1e-9) Attach(s, null);
    }

    /// <summary>From the left end from now on, at the place it has.</summary>
    public void MeasureFromLeftEnd() => attach(new(null));

    public void Remove()
    {
        attach(null);
        place(double.NaN);
    }

    /// <summary>What the field beside it holds: null is the middle of the segment, or not entered.</summary>
    public double? Distance
    {
        get => Segment != null ? Anchor!.Distance : double.IsNaN(Position) ? null : Position;
        set
        {
            if (Segment is { } s) Attach(s, value);
            else { place(value ?? double.NaN); attach(new(null)); }
        }
    }

    public void Follow()
    {
        if (Segment is not { } s) return;
        int i = segments.IndexOf(s);
        if (i < 0) Remove();
        else place(segments.Take(i).Sum(o => o.Length) + (Anchor!.Distance ?? s.Length / 2));
    }

    private void Attach(ShaftSegment segment, double? distance)
    {
        attach(new(segment, distance));
        Follow();
    }
}
