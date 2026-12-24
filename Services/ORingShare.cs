namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The O-ring inputs to and from <see cref="CalculationState"/>. Outside the page, like the
/// stack-up's, because the dimension keys are built from a prefix: Tests/ShareStateTests.cs only
/// sees literal keys, and here a real round trip can be tested. Inputs only.
/// </summary>
public static class ORingShare
{
    public const string Module = "o-ring";

    private static (string Key, ORingDimension Dimension)[] Dimensions(ORingEngine e) => e.IsFace
        ? new[] { ("fo", e.FaceOuter), ("fi", e.FaceInner), ("fd", e.FaceDepth) }
        : new[] { ("bo", e.Bore), ("sh", e.Shaft), ("gr", e.Groove), ("wi", e.Width) };

    public static CalculationState Write(ORingEngine e)
    {
        var s = new CalculationState(Module)
            .Set("arr", e.Arrangement.ToString()).Set("dyn", e.Dynamic).Set("gas", e.Pneumatic)
            .Set("gap", e.JointGap).Set("r", e.CornerRadius).Set("rt", e.CornerRadiusTolerance)
            .Set("dash", e.Dash).Set("tol", e.RingTolerance.ToString())
            .Set("mat", e.MaterialCode).Set("ar", e.RingExpansion).Set("hs", e.Hardness)
            .Set("p", e.Pressure).Set("bu", e.BackupRing)
            .Set("op", e.IncludeOperating);
        foreach (var (key, d) in Dimensions(e))
        {
            s.Set(key + "n", d.Nominal).Set(key + "c", d.IsoClass);
            if (d.IsoClass == "") s.Set(key + "u", d.Upper).Set(key + "l", d.Lower);
        }
        // A listed ring is stored by its number; the list supplies the sizes.
        if (e.Dash == "") s.Set("d1", e.RingInside).Set("d2", e.RingSection);
        if (e.RingTolerance == ORingTolerance.Own) s.Set("t1", e.OwnInsideTolerance).Set("t2", e.OwnSectionTolerance);
        if (e.IncludeOperating)
            s.Set("tc", e.ColdTemperature).Set("th", e.HotTemperature).Set("sw", e.Swell)
             .Set("mo", e.OuterMaterial).Set("ao", e.OuterExpansion).Set("mi", e.InnerMaterial).Set("ai", e.InnerExpansion);
        return s;
    }

    public static ORingEngine Read(CalculationState s)
    {
        var e = new ORingEngine();
        e.Arrangement = GetEnum(s, "arr", e.Arrangement);
        e.Dynamic = s.GetBool("dyn", e.Dynamic);
        e.Pneumatic = s.GetBool("gas", e.Pneumatic);
        e.JointGap = s.GetDouble("gap", e.JointGap);
        e.CornerRadius = s.GetDouble("r", e.CornerRadius);
        e.CornerRadiusTolerance = s.GetDouble("rt", e.CornerRadiusTolerance);
        foreach (var (key, d) in Dimensions(e))
        {
            d.Nominal = s.GetDouble(key + "n", d.Nominal);
            d.IsoClass = s.Values.ContainsKey(key + "c") ? s.GetString(key + "c") : d.IsoClass;
            d.Upper = s.GetDouble(key + "u", d.Upper);
            d.Lower = s.GetDouble(key + "l", d.Lower);
        }
        e.Dash = s.GetString("dash");
        if (ORingSizes.Find(e.Dash) is { } size) (e.RingInside, e.RingSection) = (size.Inside, size.Section);
        e.RingInside = s.GetDouble("d1", e.RingInside);
        e.RingSection = s.GetDouble("d2", e.RingSection);
        e.RingTolerance = GetEnum(s, "tol", e.RingTolerance);
        e.OwnInsideTolerance = s.GetDouble("t1", e.OwnInsideTolerance);
        e.OwnSectionTolerance = s.GetDouble("t2", e.OwnSectionTolerance);

        string material = s.GetString("mat", e.MaterialCode);
        if (ORingEngine.Materials.FirstOrDefault(m => m.Code == material) is { } known) e.MaterialCode = known.Code;
        e.RingExpansion = s.GetDouble("ar", e.Material.Expansion);
        int hardness = s.GetInt("hs", e.Hardness);
        if (hardness is 70 or 80 or 90) e.Hardness = hardness;
        e.Pressure = s.GetDouble("p", e.Pressure);
        e.BackupRing = s.GetBool("bu", e.BackupRing);

        e.IncludeOperating = s.GetBool("op", e.IncludeOperating);
        e.ColdTemperature = s.GetDouble("tc", e.ColdTemperature);
        e.HotTemperature = s.GetDouble("th", e.HotTemperature);
        e.Swell = s.GetDouble("sw", e.Swell);
        // As on the stack-up: a recipient without the library entry keeps its coefficient.
        e.OuterExpansion = s.GetDouble("ao", e.OuterExpansion);
        e.OuterMaterial = MaterialService.GetMaterial(s.GetString("mo"))?.Name ?? "";
        e.InnerExpansion = s.GetDouble("ai", e.InnerExpansion);
        e.InnerMaterial = MaterialService.GetMaterial(s.GetString("mi"))?.Name ?? "";
        return e;
    }

    private static T GetEnum<T>(CalculationState s, string key, T fallback) where T : struct, Enum
        => Enum.TryParse<T>(s.GetString(key), out var v) && Enum.IsDefined(v) ? v : fallback;
}
