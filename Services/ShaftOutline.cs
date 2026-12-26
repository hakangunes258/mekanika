namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The shaft as the form draws it while it is still being filled in. A segment without a length or a
/// diameter gets a stand-in, so that a new segment is seen at once and in its place. Only the drawing
/// uses these sizes; the calculation asks for every one of them.
/// </summary>
public class ShaftOutline
{
    /// <summary>Open: a size is missing and a stand-in is drawn.</summary>
    public record Part(double Start, double Length, double Diameter, bool Open);

    public List<Part> Parts { get; } = new();
    public double Length => Parts[^1].Start + Parts[^1].Length;
    public double LargestDiameter => Parts.Max(p => p.Diameter);

    /// <summary>What is still missing, as a sentence. Empty for a complete shaft.</summary>
    public string Missing { get; }

    private readonly List<ShaftSegment> segments;

    /// <summary>At least one size is entered, or something sits on a segment, and no size is out of range.</summary>
    public static bool CanDraw(List<ShaftSegment> segments, bool occupied = false)
        => (occupied || segments.Any(s => s.Length > 0 || s.Diameter > 0))
           && segments.All(s => s.Length is >= 0 and <= ShaftEngine.MaxDimension && s.Diameter is >= 0 and <= ShaftEngine.MaxDimension);

    public ShaftOutline(List<ShaftSegment> segments)
    {
        this.segments = segments;
        var lengths = segments.Where(s => s.Length > 0).Select(s => s.Length).ToList();
        var diameters = segments.Where(s => s.Diameter > 0).Select(s => s.Diameter).ToList();
        double length = lengths.Count > 0 ? lengths.Average() : diameters.Count > 0 ? diameters.Average() : 40;
        double total = segments.Sum(s => s.Length > 0 ? s.Length : length), start = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            // The neighbour's diameter, the one on the left first, as "Insert after" does it.
            double diameter = s.Diameter > 0 ? s.Diameter
                : segments.Take(i).LastOrDefault(o => o.Diameter > 0)?.Diameter
                  ?? segments.Skip(i).FirstOrDefault(o => o.Diameter > 0)?.Diameter ?? total / 8;
            var part = new Part(start, s.Length > 0 ? s.Length : length, diameter, !(s.Length > 0 && s.Diameter > 0));
            Parts.Add(part);
            start += part.Length;
        }

        string noLength = Names(s => !(s.Length > 0)), noDiameter = Names(s => !(s.Diameter > 0));
        Missing = noLength == "" && noDiameter == "" ? ""
            : noLength == noDiameter ? $"Dashed: length and diameter still missing for {noLength}."
            : noDiameter == "" ? $"Dashed: length still missing for {noLength}."
            : noLength == "" ? $"Dashed: diameter still missing for {noDiameter}."
            : $"Dashed: length still missing for {noLength}, diameter for {noDiameter}.";
    }

    /// <summary>Where a position the user entered lies in the drawing: stand-in lengths do not count in it.</summary>
    public double Along(double position)
    {
        if (position <= 0) return position;
        double start = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            double length = segments[i].Length;
            if (length > 0 && position <= start + length + 1e-6) return Parts[i].Start + position - start;
            start += length;
        }
        return Length + position - start;
    }

    /// <summary>Where a bearing, load or notch is drawn; null when it has no place on the shaft.</summary>
    public double? Along(ShaftSpot spot)
    {
        if (spot.Index is var i and >= 0)
        {
            var part = Parts[i];
            double length = segments[i].Length;
            return spot.Distance is not { } d ? part.Start + part.Length / 2
                : d < 0 || length > 0 && d > length ? null : part.Start + Math.Min(d, part.Length);
        }
        return spot.Position >= 0 && spot.Position <= segments.Sum(s => s.Length) ? Along(spot.Position) : null;
    }

    /// <summary>At a step the smaller of the two, as in the engine.</summary>
    public double SmallerDiameterAt(double drawn)
        => Parts.Where(p => drawn >= p.Start - 1e-6 && drawn <= p.Start + p.Length + 1e-6)
                .Select(p => p.Diameter).DefaultIfEmpty(Parts[^1].Diameter).Min();

    private string Names(Func<ShaftSegment, bool> missing)
    {
        var numbers = segments.Select((s, i) => (s, i)).Where(p => missing(p.s)).Select(p => $"{p.i + 1}").ToList();
        return numbers.Count == 0 ? "" : numbers.Count == 1 ? $"segment {numbers[0]}"
            : $"segments {string.Join(", ", numbers.Take(numbers.Count - 1))} and {numbers[^1]}";
    }
}
