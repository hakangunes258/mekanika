namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The shaft's inputs to and from <see cref="CalculationState"/>. Outside the page for the same
/// reason as <see cref="ToleranceStackShare"/>: the keys are numbered per row, so only a round
/// trip can show that none was forgotten.
/// </summary>
public static class ShaftShare
{
    public const string Module = "shaft";

    /// <summary>A row as it starts out: what a link leaves away.</summary>
    private static readonly ShaftLoad Usual = new();

    public static CalculationState Write(ShaftEngine e)
    {
        var s = new CalculationState(Module)
            .Set("xa", e.BearingA).Set("xb", e.BearingB)
            .Set("ta", e.BearingTypeA.ToString()).Set("tb", e.BearingTypeB.ToString())
            .Set("ax", e.AxialBearing)
            .Set("ccw", e.CounterClockwise).Set("pwr", e.LoadsByPower)
            .Set("cyc", e.TorqueCycle.ToString())
            .Set("wt", e.IncludeWeight)
            .Set("rpm", e.Speed)
            .Set("ovl", e.OverloadFactor)
            .Set("mat", e.Material.Name)
            .Set("sf", e.Surface.ToString())
            .Set("rel", e.Reliability)
            .Set("sn", e.TargetSafety)
            .Set("n", e.Segments.Count).Set("nl", e.Loads.Count).Set("nn", e.Notches.Count);
        if (e.AllowableDeflection is { } y) s.Set("ymax", y);
        if (e.BearingStiffnessA is { } ca) s.Set("ca", ca);
        if (e.BearingStiffnessB is { } cb) s.Set("cb", cb);
        if (e.BearingC is { } xc)
        {
            s.Set("xc", xc).Set("tc", e.BearingTypeC.ToString()).Set("oy", e.BearingOffsetCY).Set("oz", e.BearingOffsetCZ);
            if (e.BearingStiffnessC is { } cc) s.Set("cc", cc);
        }

        // The position from the left end goes along as well, for a link with a segment it does not have.
        void Place(string segment, string distance, ShaftSpot spot)
        {
            if (spot.Index < 0) return;
            s.Set(segment, spot.Index);
            if (spot.Distance is { } d) s.Set(distance, d);
        }
        Place("ga", "ea", e.Spot("A"));
        Place("gb", "eb", e.Spot("B"));
        if (e.BearingC != null) Place("gc", "ec", e.Spot("C"));

        for (int i = 0; i < e.Segments.Count; i++)
        {
            var g = e.Segments[i];
            s.Set($"s{i}.l", g.Length).Set($"s{i}.d", g.Diameter).Set($"s{i}.r", g.FilletRadius);
            if (g.Bore != 0) s.Set($"s{i}.b", g.Bore);
        }
        for (int i = 0; i < e.Loads.Count; i++)
        {
            var l = e.Loads[i];
            string k = $"l{i}.";
            s.Set(k + "nm", l.Name).Set(k + "x", l.Position);
            Place(k + "g", k + "e", e.Spot(l));
            // Most of a load's values are at their defaults, and the link has to fit a URL.
            foreach (var (key, value, normal) in new[]
            {
                ("fy", l.ForceY, 0), ("fz", l.ForceZ, 0), ("fx", l.ForceX, 0), ("my", l.CoupleY, 0), ("mz", l.CoupleZ, 0), ("t", l.Torque, 0), ("m", l.Mass, 0),
                ("tq", l.Transmitted, 0), ("pw", l.Power, 0), ("dir", l.Direction, 0), ("d", l.Diameter, 0), ("al", l.PressureAngle, Usual.PressureAngle), ("be", l.HelixAngle, 0), ("cn", l.ConeAngle, 0), ("sd", l.SideForce, 0)
            })
                if (value != normal) s.Set(k + key, value);
            if (l.Kind != Usual.Kind) s.Set(k + "kd", l.Kind.ToString());
            if (l.PullType != Usual.PullType) s.Set(k + "pt", l.PullType.ToString());
            if (l.Delivers) s.Set(k + "out", true);
            if (l.LeftHand) s.Set(k + "lh", true);
            if (l.TipRight) s.Set(k + "tr", true);
        }
        for (int i = 0; i < e.Notches.Count; i++)
        {
            var n = e.Notches[i];
            string k = $"n{i}.";
            s.Set(k + "ty", n.Type.ToString()).Set(k + "x", n.Position);
            Place(k + "g", k + "e", e.Spot(n));
            if (n.Type is ShaftNotchType.RetainingRing or ShaftNotchType.Custom) s.Set(k + "d", n.RootDiameter).Set(k + "r", n.Radius);
            if (n.Type == ShaftNotchType.Custom) s.Set(k + "kt", n.Kt).Set(k + "ks", n.Kts);
            if (n.Type == ShaftNotchType.TransverseHole) s.Set(k + "h", n.HoleDiameter);
        }
        return s;
    }

    public static ShaftEngine Read(CalculationState s)
    {
        var e = new ShaftEngine();
        double through = s.GetDouble("bore");            // links from before the segments had a bore each
        e.BearingA = s.GetDouble("xa");
        e.BearingB = s.GetDouble("xb");
        e.BearingTypeA = GetEnum(s, "ta", e.BearingTypeA);
        e.BearingTypeB = GetEnum(s, "tb", e.BearingTypeB);
        e.AxialBearing = s.GetString("ax", e.AxialBearing);
        e.CounterClockwise = s.GetBool("ccw");
        e.LoadsByPower = s.GetBool("pwr");
        e.TorqueCycle = GetEnum(s, "cyc", e.TorqueCycle);
        e.IncludeWeight = s.GetBool("wt", e.IncludeWeight);
        e.Speed = s.GetDouble("rpm");
        e.OverloadFactor = s.GetDouble("ovl", e.OverloadFactor);
        e.Surface = GetEnum(s, "sf", e.Surface);
        double reliability = s.GetDouble("rel", e.Reliability);
        if (ShaftFatigue.Reliabilities.Any(r => r.Percent == reliability)) e.Reliability = reliability;
        e.TargetSafety = s.GetDouble("sn", e.TargetSafety);
        if (s.Values.ContainsKey("ymax")) e.AllowableDeflection = s.GetDouble("ymax");
        if (s.Values.ContainsKey("ca")) e.BearingStiffnessA = s.GetDouble("ca");
        if (s.Values.ContainsKey("cb")) e.BearingStiffnessB = s.GetDouble("cb");
        if (s.Values.ContainsKey("xc"))
        {
            e.BearingC = s.GetDouble("xc");
            e.BearingTypeC = GetEnum(s, "tc", e.BearingTypeC);
            e.BearingOffsetCY = s.GetDouble("oy");
            e.BearingOffsetCZ = s.GetDouble("oz");
            if (s.Values.ContainsKey("cc")) e.BearingStiffnessC = s.GetDouble("cc");
        }
        // A steel the recipient does not have stays empty, and Validate asks for one. Falling
        // back to another steel would give a strength nobody chose.
        e.Material = MaterialService.GetMaterial(s.GetString("mat")) ?? new();

        // Clamped: the counts come off a URL.
        for (int i = 0; i < Math.Clamp(s.GetInt("n"), 0, ShaftEngine.MaxSegments); i++)
            e.Segments.Add(new() { Length = s.GetDouble($"s{i}.l"), Diameter = s.GetDouble($"s{i}.d"), Bore = s.GetDouble($"s{i}.b", through), FilletRadius = s.GetDouble($"s{i}.r") });
        if (e.Segments.Count == 0) e.Segments.Add(new());   // a damaged link: the form needs one to go on from
        for (int i = 0; i < Math.Clamp(s.GetInt("nl"), 0, ShaftEngine.MaxLoads); i++)
        {
            string k = $"l{i}.";
            e.Loads.Add(new()
            {
                Kind = GetEnum(s, k + "kd", Usual.Kind), PullType = GetEnum(s, k + "pt", Usual.PullType),
                Delivers = s.GetBool(k + "out"), LeftHand = s.GetBool(k + "lh"), ConeAngle = s.GetDouble(k + "cn"), TipRight = s.GetBool(k + "tr"),
                Transmitted = s.GetDouble(k + "tq"), Power = s.GetDouble(k + "pw"), Direction = s.GetDouble(k + "dir"), Diameter = s.GetDouble(k + "d"),
                PressureAngle = s.GetDouble(k + "al", Usual.PressureAngle), HelixAngle = s.GetDouble(k + "be"), SideForce = s.GetDouble(k + "sd"),
                Name = s.GetString(k + "nm"), Position = s.GetDouble(k + "x"),
                ForceY = s.GetDouble(k + "fy"), ForceZ = s.GetDouble(k + "fz"), ForceX = s.GetDouble(k + "fx"),
                CoupleY = s.GetDouble(k + "my"), CoupleZ = s.GetDouble(k + "mz"), Torque = s.GetDouble(k + "t"), Mass = s.GetDouble(k + "m")
            });
        }
        for (int i = 0; i < Math.Clamp(s.GetInt("nn"), 0, ShaftEngine.MaxNotches); i++)
        {
            string k = $"n{i}.";
            var n = new ShaftNotch { Position = s.GetDouble(k + "x") };
            n.Type = GetEnum(s, k + "ty", n.Type);
            n.RootDiameter = s.GetDouble(k + "d");
            n.Radius = s.GetDouble(k + "r", n.Radius);
            n.Kt = s.GetDouble(k + "kt", n.Kt);
            n.Kts = s.GetDouble(k + "ks", n.Kts);
            n.HoleDiameter = s.GetDouble(k + "h");
            e.Notches.Add(n);
        }

        // A link from before places had a segment names none, and stays measured from the left end.
        void Place(string segment, string distance, ShaftSpot spot)
        {
            int i = s.GetInt(segment, -1);
            if (i < 0 || i >= e.Segments.Count) return;
            spot.PutOn(e.Segments[i]);
            spot.Distance = s.Values.ContainsKey(distance) ? s.GetDouble(distance) : null;
        }
        Place("ga", "ea", e.Spot("A"));
        Place("gb", "eb", e.Spot("B"));
        if (e.BearingC != null) Place("gc", "ec", e.Spot("C"));
        for (int i = 0; i < e.Loads.Count; i++) Place($"l{i}.g", $"l{i}.e", e.Spot(e.Loads[i]));
        for (int i = 0; i < e.Notches.Count; i++) Place($"n{i}.g", $"n{i}.e", e.Spot(e.Notches[i]));
        return e;
    }

    private static T GetEnum<T>(CalculationState s, string key, T fallback) where T : struct, Enum
        => Enum.TryParse<T>(s.GetString(key), out var v) && Enum.IsDefined(v) ? v : fallback;
}
