using MechanicalCalculatorWeb.Services;

namespace MechanicalCalculatorWeb.Shared;

/// <summary>What <c>ShaftSymbol</c> can draw on a shaft.</summary>
public enum ShaftShape { Ball, Roller, Tapered, SelfAligning, Gear, BevelTipLeft, BevelTipRight, VBeltPulley, FlatPulley, Sprocket, Coupling, Force, Keyway, Ring, Mark, Hole }

public static class ShaftShapes
{
    public static ShaftShape Of(ShaftBearingType type) => type switch
    {
        ShaftBearingType.CylindricalRoller => ShaftShape.Roller,
        ShaftBearingType.TaperedRoller => ShaftShape.Tapered,
        ShaftBearingType.SelfAligning => ShaftShape.SelfAligning,
        _ => ShaftShape.Ball
    };

    public static ShaftShape Of(ShaftLoad l) => l.Kind switch
    {
        ShaftLoadKind.Gear => ShaftShape.Gear,
        ShaftLoadKind.BevelGear => l.TipRight ? ShaftShape.BevelTipRight : ShaftShape.BevelTipLeft,
        ShaftLoadKind.Pulley => l.PullType switch { ShaftPullType.Chain => ShaftShape.Sprocket, ShaftPullType.FlatBelt => ShaftShape.FlatPulley, _ => ShaftShape.VBeltPulley },
        ShaftLoadKind.Coupling => ShaftShape.Coupling,
        _ => ShaftShape.Force
    };

    public static ShaftShape Of(ShaftNotch n) => n.Type switch
    {
        ShaftNotchType.Keyway => ShaftShape.Keyway,
        ShaftNotchType.RetainingRing => ShaftShape.Ring,
        ShaftNotchType.TransverseHole => ShaftShape.Hole,
        _ => ShaftShape.Mark
    };

    private static double Size(ShaftLoad l) => (l.HasTeeth || l.Kind == ShaftLoadKind.Pulley && l.PullType != ShaftPullType.Known) && l.Diameter > 0 && double.IsFinite(l.Diameter) ? l.Diameter : 0;

    /// <summary>
    /// The drawn diameter of the thickest segment: to the scale of the lengths where that gives a readable shaft, and
    /// lower where a large gear would otherwise have to be squeezed beside it.
    /// </summary>
    /// <param name="natural">Its diameter in the scale of the lengths.</param>
    public static double Height(double natural, double largest, IEnumerable<ShaftLoad> loads)
    {
        double gear = loads.Select(Size).DefaultIfEmpty(0).Max();
        return Math.Clamp(gear > 0 ? Math.Min(natural, 2 * MostReach * largest / gear) : natural, 54, 130);
    }

    /// <summary>The furthest a gear or pulley may stand out from the axis.</summary>
    public const double MostReach = 118;

    /// <summary>Height of a bearing's section and of a coupling: more on a thick shaft.</summary>
    public static double Rise(double shaft) => Math.Clamp(0.42 * shaft, 18, 27);

    /// <summary>Half the width of a part where nothing is in its way.</summary>
    public static double Half(ShaftShape shape, double shaft) => shape switch
    {
        <= ShaftShape.SelfAligning => Rise(shaft) * 0.56,
        ShaftShape.Keyway => 13,
        _ => Math.Clamp(0.3 * shaft, 13, 19)
    };

    /// <summary>Narrows parts that stand close together until they no longer cover each other.</summary>
    public static double[] Apart(IReadOnlyList<double> x, IReadOnlyList<double> half)
    {
        double[] fit = [.. half];
        int[] order = [.. Enumerable.Range(0, x.Count).OrderBy(i => x[i])];
        for (int k = 1; k < order.Length; k++)
        {
            var (a, b) = (order[k - 1], order[k]);
            double room = x[b] - x[a] - 1.5;
            if (room < 1 || fit[a] + fit[b] <= room) continue;       // at one and the same place nothing helps
            double left = Math.Max(room / 2, room - fit[b]);
            fit[b] = Math.Max(3, Math.Min(fit[b], Math.Max(room / 2, room - fit[a])));
            fit[a] = Math.Max(3, Math.Min(fit[a], left));
        }
        return fit;
    }

    /// <summary>Where a force entered by hand ends: on the part that sits at its place, or on the shaft.</summary>
    public static double Surface(double x, double shaft, IEnumerable<(double X, double Half, double Reach)> parts)
        => parts.Where(p => Math.Abs(p.X - x) < p.Half).Select(p => p.Reach).Append(shaft).Max();

    /// <summary>
    /// Where the arrows of a load stand. Level: the distance from the axis they start at. Side: the side of the circle
    /// for F_z, 1 is right; F_x is on the other one. Open: a load by hand without any force yet.
    /// </summary>
    public record ForceMark(double Level, int Side, bool Open, double From, double To)
    {
        public const double Tall = 30;
        public double Top => Level + Tall;
    }

    /// <summary>Puts the arrows of every load above its part, and higher where another part or its arrows are in the way.</summary>
    /// <param name="loads">Each load resolved into forces, whether it was entered as a force by hand, where it is drawn and how far its part reaches; null when it is not drawn.</param>
    /// <param name="parts">Everything that stands out from the shaft.</param>
    /// <param name="lines">Where the lines of the dimensions above run.</param>
    public static ForceMark?[] Marks(IReadOnlyList<(ShaftLoad Force, bool ByHand, double X, double Reach)?> loads, IReadOnlyList<(double X, double Half, double Reach)> parts, IReadOnlyList<double> lines)
    {
        var marks = new ForceMark?[loads.Count];
        foreach (int i in Enumerable.Range(0, loads.Count).Where(i => loads[i] != null).OrderBy(i => loads[i]!.Value.Reach))
        {
            var (f, byHand, x, reach) = loads[i]!.Value;
            bool open = f.ForceY == 0 && f.ForceZ == 0 && f.ForceX == 0;
            if (open && !byHand) continue;
            bool upright = open || f.ForceY != 0;
            bool Crossed(int way) => lines.Any(l => (l - x) * way is > 5 and < 25);
            int side = Crossed(1) && !Crossed(-1) ? -1 : 1;
            double circle = f.ForceZ == 0 ? 6 : upright ? 24 : 9, arrow = f.ForceX == 0 ? 6 : upright || f.ForceZ != 0 ? 31 : 11;
            double from = x - (side > 0 ? arrow : circle), to = x + (side > 0 ? circle : arrow), level = reach;
            for (bool moved = true; moved;)
            {
                moved = false;
                foreach (var p in parts.Where(p => p.X + p.Half > from && p.X - p.Half < to && p.Reach > level + 0.01))
                    (level, moved) = (p.Reach + 3, true);
                foreach (var m in marks)
                    if (m != null && m.To > from && m.From < to && m.Level < level + ForceMark.Tall && m.Top > level)
                        (level, moved) = (m.Top + 3, true);
            }
            marks[i] = new(level, side, open, from, to);
        }
        return marks;
    }

    /// <summary>
    /// How far each gear, pulley and coupling stands out from the axis in the drawing. In the scale of the shaft while
    /// the largest one fits; otherwise smaller, but still in proportion to each other. The symbol always clears the shaft.
    /// </summary>
    /// <param name="shaft">Radius of the shaft under each element, as drawn.</param>
    /// <param name="scale">Drawn length per mm of diameter.</param>
    public static double[] Reaches(IReadOnlyList<ShaftLoad> loads, IReadOnlyList<double> shaft, double scale)
    {
        double largest = loads.Select(Size).DefaultIfEmpty(0).Max();
        double fit = largest > 0 ? Math.Min(scale, 2 * MostReach / largest) : 0;
        return loads.Select((l, i) => l.Kind switch
        {
            ShaftLoadKind.Force => shaft[i],
            ShaftLoadKind.Coupling => shaft[i] + Rise(shaft[i]),
            _ => Size(l) is var d and > 0 ? Math.Max(shaft[i] + 14, d * fit / 2) : shaft[i] + 24
        }).ToArray();
    }
}
