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

    /// <summary>
    /// How far each gear, pulley and coupling stands out from the axis in the drawing. In the scale of the shaft while
    /// the largest one fits; otherwise smaller, but still in proportion to each other. The symbol always clears the shaft.
    /// </summary>
    /// <param name="shaft">Radius of the shaft under each element, as drawn.</param>
    /// <param name="scale">Drawn length per mm of diameter.</param>
    /// <param name="most">The furthest any of them may reach.</param>
    public static double[] Reaches(IReadOnlyList<ShaftLoad> loads, IReadOnlyList<double> shaft, double scale, double most)
    {
        static double Size(ShaftLoad l) => (l.HasTeeth || l.Kind == ShaftLoadKind.Pulley && l.PullType != ShaftPullType.Known) && l.Diameter > 0 && double.IsFinite(l.Diameter) ? l.Diameter : 0;
        double largest = loads.Select(Size).DefaultIfEmpty(0).Max();
        double fit = largest > 0 ? Math.Min(scale, 2 * most / largest) : 0;
        return loads.Select((l, i) => l.Kind switch
        {
            ShaftLoadKind.Force => shaft[i],
            ShaftLoadKind.Coupling => shaft[i] + 18,
            _ => Size(l) is var d and > 0 ? Math.Max(shaft[i] + 14, d * fit / 2) : shaft[i] + 24
        }).ToArray();
    }
}
