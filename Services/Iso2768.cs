namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// General tolerances for linear dimensions, ISO 2768-1:1989 Table 1 (all linear dimensions
/// except broken edges, which have their own Table 2 and are not covered here).
///
/// Read cell by cell off the published page of IS 2102 (Part 1):1993, the identical Indian
/// adoption that BIS makes public. A web search summary gave 0.2 for class c above 3 up to
/// 6 mm; the page says 0.3.
///
/// A second edition, ISO 2768 without a part number, is being published to replace it. It has
/// not been compared, so everything that quotes this table names the 1989 edition.
/// </summary>
public static class Iso2768
{
    public const double MinNominalSize = 0.5;
    public const double MaxNominalSize = 4000;

    /// <summary>Upper bound of each size range, mm. The first range starts AT 0.5; the others are "over .. up to".</summary>
    private static readonly double[] UpTo = { 3, 6, 30, 120, 400, 1000, 2000, 4000 };

    /// <summary>Permissible deviation, plus or minus, mm. Null where the table prints a dash.</summary>
    private static readonly Dictionary<string, double?[]> Table = new()
    {
        ["f"] = new double?[] { 0.05, 0.05, 0.1, 0.15, 0.2, 0.3, 0.5, null },
        ["m"] = new double?[] { 0.1, 0.1, 0.2, 0.3, 0.5, 0.8, 1.2, 2 },
        ["c"] = new double?[] { 0.2, 0.3, 0.5, 0.8, 1.2, 2, 3, 4 },
        ["v"] = new double?[] { null, 0.5, 1, 1.5, 2.5, 4, 6, 8 },
    };

    public static readonly (string Code, string Name)[] Classes =
    {
        ("f", "fine"), ("m", "medium"), ("c", "coarse"), ("v", "very coarse")
    };

    /// <summary>The permissible deviation, or false with the reason the table gives none.</summary>
    public static bool TryGet(string? code, double size, out double deviation, out string error)
    {
        deviation = 0;
        error = "";
        if (code is null || !Table.TryGetValue(code, out var row))
        {
            error = $"\"{code}\" is not an ISO 2768-1 tolerance class (f, m, c or v).";
            return false;
        }
        if (!(size >= MinNominalSize) || size > MaxNominalSize)
        {
            error = "ISO 2768-1 gives general tolerances from 0.5 up to 4000 mm. Outside that the deviation has to be stated with the dimension.";
            return false;
        }

        int i = Array.FindIndex(UpTo, u => size <= u);
        if (row[i] is not { } value)
        {
            string from = i == 0 ? "0.5" : $"above {UpTo[i - 1]:0}";
            error = $"ISO 2768-1 gives no value for class {code} from {from} up to {UpTo[i]:0} mm.";
            return false;
        }
        deviation = value;
        return true;
    }
}
