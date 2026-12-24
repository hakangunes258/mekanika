using System.Globalization;

namespace MechanicalCalculatorWeb.Shared;

/// <summary>Helpers for the drawings beside the input fields (Shared/*Drawing.razor).</summary>
public static class Svg
{
    /// <summary>A coordinate, always with a decimal point.</summary>
    public static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Path data. Every number in it is a coordinate and is written by <see cref="F"/>.</summary>
    public static string P(FormattableString path)
        => string.Format(CultureInfo.InvariantCulture, path.Format,
            path.GetArguments().Select(a => a is double d ? F(d) : a).ToArray());

    /// <summary>A closed outline.</summary>
    public static string Poly(params (double X, double Y)[] points) => Poly(points.AsEnumerable());

    public static string Poly(IEnumerable<(double X, double Y)> points)
        => "M" + string.Join("L", points.Select(p => $"{F(p.X)} {F(p.Y)}")) + "Z";

    /// <summary>
    /// The outline of a gear with involute flanks about (cx, cy), its first tooth pointing along
    /// <paramref name="angle"/> (radians, clockwise from the right as the screen has it). For an
    /// internal gear the same outline is the inner edge of the ring.
    /// </summary>
    public static string Gear(double cx, double cy, int teeth, double module, double angle, bool ring = false)
    {
        const double pressure = 20 * Math.PI / 180;
        double r = module * teeth / 2, rb = r * Math.Cos(pressure);
        double tip = ring ? r - 0.9 * module : r + module, root = ring ? r + 1.2 * module : r - 1.2 * module;
        double low = Math.Max(rb, Math.Min(tip, root)), high = Math.Max(tip, root);
        double Inv(double a) => Math.Tan(a) - a;
        double Half(double x)
        {
            var spread = Inv(pressure) - Inv(Math.Acos(Math.Min(1, rb / x)));
            return Math.PI / 2 / teeth + (ring ? -spread : spread);
        }
        var flank = Enumerable.Range(0, 6).Select(i => low + (high - low) * i / 5).ToList();
        if (ring) flank.Reverse();                                       // from the root to the tip
        if (!ring && root < low) flank.Insert(0, root);
        var points = new List<(double, double)>();
        for (var k = 0; k < teeth; k++)
        {
            var middle = angle + 2 * Math.PI * k / teeth;
            foreach (var x in flank) points.Add(At(x, middle - Half(Math.Max(x, low))));
            foreach (var x in Enumerable.Reverse(flank)) points.Add(At(x, middle + Half(Math.Max(x, low))));
        }
        return Poly(points);

        (double, double) At(double radius, double a) => (cx + radius * Math.Cos(a), cy + radius * Math.Sin(a));
    }
}
