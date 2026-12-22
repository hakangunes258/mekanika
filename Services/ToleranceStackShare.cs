namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The stack's inputs to and from <see cref="CalculationState"/>. This lives outside the page
/// because the keys are numbered per contributor: Tests/ShareStateTests.cs finds a forgotten
/// key by scanning a page for literal ones, and cannot see these. Here a real round trip can
/// be tested instead.
///
/// Inputs only. A material goes in by name together with its expansion coefficient, which is
/// this module's input: a recipient without that library entry keeps the coefficient as a
/// typed-in value instead of silently getting another material's.
/// </summary>
public static class ToleranceStackShare
{
    public const string Module = "tolerance-stack-up";

    public static CalculationState Write(ToleranceStackEngine e)
    {
        var s = new CalculationState(Module)
            .Set("name", e.ClosingName)
            .Set("ms", e.MeanShiftPercent)
            .Set("temp", e.IncludeTemperature)
            .Set("ta", e.AssemblyTemperature)
            .Set("tc", e.ColdTemperature)
            .Set("th", e.HotTemperature)
            .Set("n", e.Contributors.Count);
        SetOptional(s, "gmin", e.RequiredMin);
        SetOptional(s, "gmax", e.RequiredMax);

        for (int i = 0; i < e.Contributors.Count; i++)
        {
            var c = e.Contributors[i];
            string k = $"c{i}.";
            s.Set(k + "nm", c.Name).Set(k + "d", c.Direction).Set(k + "l", c.Nominal).Set(k + "f", c.Factor)
             .Set(k + "tt", c.ToleranceType.ToString()).Set(k + "ds", c.Distribution.ToString())
             .Set(k + "m", c.MaterialName).Set(k + "a", c.Alpha);

            // Only the fields the chosen tolerance type reads: a stack of thirty has to fit a URL.
            switch (c.ToleranceType)
            {
                case StackToleranceType.Symmetric: s.Set(k + "t", c.SymmetricTolerance); break;
                case StackToleranceType.Limits: s.Set(k + "u", c.UpperDeviation).Set(k + "w", c.LowerDeviation); break;
                case StackToleranceType.Iso286: s.Set(k + "i", c.IsoClass); break;
                case StackToleranceType.Iso2768: s.Set(k + "g", c.GeneralClass); break;
            }
            SetOptional(s, k + "tc", c.ColdTemperature);
            SetOptional(s, k + "th", c.HotTemperature);
        }
        return s;
    }

    public static ToleranceStackEngine Read(CalculationState s)
    {
        var e = new ToleranceStackEngine();
        e.ClosingName = s.GetString("name");
        e.MeanShiftPercent = s.GetDouble("ms", e.MeanShiftPercent);
        e.IncludeTemperature = s.GetBool("temp", e.IncludeTemperature);
        e.AssemblyTemperature = s.GetDouble("ta", e.AssemblyTemperature);
        e.ColdTemperature = s.GetDouble("tc", e.ColdTemperature);
        e.HotTemperature = s.GetDouble("th", e.HotTemperature);
        e.RequiredMin = GetOptional(s, "gmin");
        e.RequiredMax = GetOptional(s, "gmax");

        // Clamped: the count comes off a URL, and a hand-edited one must not build a million rows.
        int n = Math.Clamp(s.GetInt("n"), 0, ToleranceStackEngine.MaxContributors);
        for (int i = 0; i < n; i++)
        {
            string k = $"c{i}.";
            var c = new StackContributor();
            c.Name = s.GetString(k + "nm");
            c.Direction = s.GetInt(k + "d", 1) < 0 ? -1 : 1;
            c.Nominal = s.GetDouble(k + "l");
            c.Factor = s.GetDouble(k + "f", 1);
            c.ToleranceType = GetEnum(s, k + "tt", c.ToleranceType);
            c.Distribution = GetEnum(s, k + "ds", c.Distribution);
            c.SymmetricTolerance = s.GetDouble(k + "t");
            c.UpperDeviation = s.GetDouble(k + "u");
            c.LowerDeviation = s.GetDouble(k + "w");
            c.IsoClass = s.GetString(k + "i", c.IsoClass);
            string general = s.GetString(k + "g", c.GeneralClass);
            if (Iso2768.Classes.Any(x => x.Code == general)) c.GeneralClass = general;
            c.Alpha = s.GetDouble(k + "a", c.Alpha);
            string material = s.GetString(k + "m");
            if (MaterialService.GetMaterial(material) is { } found)
            {
                c.MaterialName = found.Name;
                c.Alpha = found.ThermalExpansion;
            }
            c.ColdTemperature = GetOptional(s, k + "tc");
            c.HotTemperature = GetOptional(s, k + "th");
            e.Contributors.Add(c);
        }
        return e;
    }

    private static void SetOptional(CalculationState s, string key, double? value)
    {
        if (value is { } v) s.Set(key, v);
    }

    private static double? GetOptional(CalculationState s, string key)
        => s.Values.ContainsKey(key) && s.GetDouble(key, double.NaN) is var v && !double.IsNaN(v) ? v : null;

    private static T GetEnum<T>(CalculationState s, string key, T fallback) where T : struct, Enum
        => Enum.TryParse<T>(s.GetString(key), out var v) && Enum.IsDefined(v) ? v : fallback;
}
