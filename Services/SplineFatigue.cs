using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

/// <summary>The steels of the limits, by hardness. FromMaterial takes the row from the tensile strength.</summary>
public enum SplineSteel { FromMaterial, Hb160, Hb230, Hb302, SurfaceHardened, CaseHardened }

/// <summary>One stress for many torque cycles. <see cref="Limit"/> already holds the life factor.</summary>
public sealed record SplineCycleCheck(SplineCheck Check, string StressSymbol, double Stress, double Limit);

/// <summary>
/// Limits of an involute spline whose torque comes and goes: Dudley's method for a hub that is fixed on its shaft, as
/// AGMA 945-A18, Clause 10, and Machinery's Handbook print it. All values below were compared in both, except the
/// tensile limits, which only the handbook has.
///
/// The factors belong together. The load share k and the limits of <see cref="SplineEngine"/> must not be mixed in.
/// AGMA 945 has L_f and L_w the wrong way round in Eq. (9) and (10); its text and the handbook take L_f, the torque
/// cycles, for a fixed spline.
/// </summary>
public static class SplineFatigue
{
    /// <summary>K_ls: the tooth that carries most has twice the mean load.</summary>
    public const double LoadSharing = 2;
    /// <summary>Y of the hub's teeth, for a pressure angle of 30 degrees.</summary>
    public const double HubFormFactor = 1.5;
    /// <summary>The table of life factors ends here.</summary>
    public const double LastCycles = 1e7;
    /// <summary>Tensile strength in MPa per point of Brinell hardness, roughly, for steel.</summary>
    public const double StrengthPerBrinell = 3.4;

    private static readonly double[] OneWay = { 1.8, 1.0, 0.5, 0.4, 0.3 };      // at 10^3 to 10^7 torque cycles
    private static readonly double[] BothWays = { 1.8, 1.0, 0.4, 0.3, 0.2 };

    /// <summary>L_f. Between the points of the table on a straight line in log-log; beyond its end the last line goes on.</summary>
    public static double LifeFactor(double cycles, bool reversing)
    {
        var table = reversing ? BothWays : OneWay;
        var x = Math.Log10(Math.Max(cycles, 1000)) - 3;
        var i = Math.Min((int)x, table.Length - 2);
        return table[i] * Math.Pow(table[i + 1] / table[i], x - i);
    }

    /// <summary>MPa: pressure on the flanks of a fixed spline, shear, and tension in the hub.</summary>
    public static (double Pressure, double Shear, double Tension) Limits(SplineSteel steel) => steel switch
    {
        SplineSteel.Hb160 => (93, 138, 152),
        SplineSteel.Hb230 => (124, 207, 221),
        SplineSteel.Hb302 => (186, 276, 310),
        SplineSteel.SurfaceHardened => (248, 276, 310),
        SplineSteel.CaseHardened => (310, 345, 379),
        _ => throw new ArgumentOutOfRangeException(nameof(steel))
    };

    /// <summary>The row a steel reaches with its tensile strength; null if it is no steel, or softer than the first row.</summary>
    public static SplineSteel? SteelOf(Material material)
    {
        if (material.ElasticModulus is < 180 or > 230) return null;
        return (material.TensileStrength / StrengthPerBrinell) switch
        {
            >= 302 => SplineSteel.Hb302,
            >= 230 => SplineSteel.Hb230,
            >= 160 => SplineSteel.Hb160,
            _ => null
        };
    }

    public static string Name(SplineSteel steel) => steel switch
    {
        SplineSteel.Hb160 => "160 to 200 HB",
        SplineSteel.Hb230 => "230 to 260 HB",
        SplineSteel.Hb302 => "302 to 351 HB",
        SplineSteel.SurfaceHardened => "surface-hardened (48 to 53 HRC)",
        SplineSteel.CaseHardened => "case-hardened (58 to 63 HRC)",
        _ => "from the material"
    };
}
