namespace MechanicalCalculatorWeb.Services;

/// <summary>Kind of fit, by ISO 286-1 3.3.3.</summary>
public enum FitType
{
    /// <summary>Always a clearance: the hole's lower limit is at or above the shaft's upper limit.</summary>
    Clearance,
    /// <summary>Either a clearance or an interference, depending on the actual sizes.</summary>
    Transition,
    /// <summary>Always an interference: the hole's upper limit is at or below the shaft's lower limit.</summary>
    Interference
}

/// <summary>One entry of ISO 286-1 Figure 12 (hole-basis) or Figure 13 (shaft-basis).</summary>
public sealed record PreferableFit(string Hole, string Shaft, bool FirstChoice, bool HoleBasis)
{
    public string Designation => $"{Hole}/{Shaft}";
}

/// <summary>
/// Limits and fits to ISO 286-1:2010. A hole class, a shaft class, or both at one nominal size:
/// each part's limit deviations from <see cref="Iso286"/>, and, when both are given, the fit
/// they make, with the clearances and interferences of 3.3 and the span of 3.3.4.
///
/// Sign convention is the standard's own (Annex B.2): a clearance is positive, an interference
/// negative. Both quantities come out of the same two differences,
///
///   lower limit of the hole - upper limit of the shaft  (minimum clearance or maximum interference)
///   upper limit of the hole - lower limit of the shaft  (maximum clearance or minimum interference)
///
/// and their signs decide the type of fit. The results report magnitudes, as B.2 says to.
/// </summary>
public class LimitsFitsEngine
{
    // ============ INPUT PARAMETERS ============

    public double NominalSize { get; set; } = 36;     // mm, common to both parts (3.4.1, Note)
    public string HoleClass { get; set; } = "H7";     // "" when only a shaft is looked up
    public string ShaftClass { get; set; } = "g6";    // "" when only a hole is looked up

    // ============ CALCULATED VALUES ============

    public Iso286.Limits? Hole { get; private set; }
    public Iso286.Limits? Shaft { get; private set; }

    /// <summary>Why a part could not be resolved, one sentence each.</summary>
    public List<string> Errors { get; } = new();

    public bool HasFit => Hole != null && Shaft != null;

    /// <summary>Lower limit of the hole minus upper limit of the shaft, um.</summary>
    public double LowerDifference { get; private set; }

    /// <summary>Upper limit of the hole minus lower limit of the shaft, um.</summary>
    public double UpperDifference { get; private set; }

    public FitType Type { get; private set; }

    /// <summary>Span of the fit, um: the sum of the two tolerances (3.3.4).</summary>
    public double Span => UpperDifference - LowerDifference;

    /// <summary>Mean of the two differences, um. Positive: a clearance on average.</summary>
    public double MeanDifference => (UpperDifference + LowerDifference) / 2;

    public double? MinimumClearance => HasFit && Type == FitType.Clearance ? LowerDifference : null;
    public double? MaximumClearance => HasFit && Type != FitType.Interference ? UpperDifference : null;
    public double? MinimumInterference => HasFit && Type == FitType.Interference ? -UpperDifference : null;
    public double? MaximumInterference => HasFit && Type != FitType.Clearance ? -LowerDifference : null;

    /// <summary>Hole-basis when the hole is H, shaft-basis when the shaft is h (3.4.1.1, 3.4.1.2).</summary>
    public string FitSystem =>
        !HasFit ? "" :
        Hole!.Class.Identifier == "H" && Shaft!.Class.Identifier == "h" ? "Hole-basis and shaft-basis (H/h)" :
        Hole!.Class.Identifier == "H" ? "Hole-basis" :
        Shaft!.Class.Identifier == "h" ? "Shaft-basis" :
        "Neither (no basic hole or shaft)";

    /// <summary>The entry of Figure 12 or 13 this fit matches, if any.</summary>
    public PreferableFit? Preferable { get; private set; }

    // ============ STANDARD DATA (ISO 286-1:2010, Figures 10 to 13) ============

    /// <summary>Hole classes framed in Figure 10: the first choice for general purposes.</summary>
    public static readonly HashSet<string> FirstChoiceHoles = new()
    {
        "G7", "H7", "JS7", "K7", "N7", "P7", "R7", "S7", "F8", "H8", "E9", "H9", "D10", "A11", "B11", "C11", "H11"
    };

    /// <summary>Shaft classes framed in Figure 11.</summary>
    public static readonly HashSet<string> FirstChoiceShafts = new()
    {
        "g6", "h6", "js6", "k6", "n6", "p6", "r6", "s6", "f7", "h7", "e8", "d9", "h9", "a11", "b11", "c11", "h11"
    };

    /// <summary>
    /// Figures 12 and 13, row by row. "First choice" is a fit whose basic part is printed bold
    /// and whose mating class is framed. The framed d9 and h9 in the H10 row and E9 in the h8
    /// row do not count: H10 and h8 themselves are not first choices (Figures 10 and 11).
    /// </summary>
    public static readonly IReadOnlyList<PreferableFit> PreferableFits = Build();

    private static List<PreferableFit> Build()
    {
        var list = new List<PreferableFit>();
        void Row(string basic, bool holeBasis, string others, string firstChoice)
        {
            var first = new HashSet<string>(firstChoice.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            foreach (var mate in others.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                list.Add(holeBasis
                    ? new PreferableFit(basic, mate, first.Contains(mate), true)
                    : new PreferableFit(mate, basic, first.Contains(mate), false));
        }

        // Figure 12, hole-basis
        Row("H6", true, "g5 h5 js5 k5 m5 n5 p5", "");
        Row("H7", true, "f6 g6 h6 js6 k6 m6 n6 p6 r6 s6 t6 u6 x6", "g6 h6 js6 k6 n6 p6 r6 s6");
        Row("H8", true, "e7 f7 h7 js7 k7 m7 s7 u7 d8 e8 f8 h8", "f7 h7 e8");
        Row("H9", true, "d8 e8 f8 h8", "e8");
        Row("H10", true, "b9 c9 d9 e9 h9", "");
        Row("H11", true, "b11 c11 d10 h10", "b11 c11");

        // Figure 13, shaft-basis
        Row("h5", false, "G6 H6 JS6 K6 M6 N6 P6", "");
        Row("h6", false, "F7 G7 H7 JS7 K7 M7 N7 P7 R7 S7 T7 U7 X7", "G7 H7 JS7 K7 N7 P7 R7 S7");
        Row("h7", false, "E8 F8 H8", "F8 H8");
        Row("h8", false, "D9 E9 F9 H9", "");
        Row("h9", false, "E8 F8 H8 D9 E9 F9 H9 B11 C10 D10 H10", "F8 H8 E9 H9 B11 D10");
        return list;
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        Errors.Clear();
        Hole = Resolve(HoleClass, "Hole");
        Shaft = Resolve(ShaftClass, "Shaft");
        CalculateFit();
    }

    private Iso286.Limits? Resolve(string code, string part)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        if (Iso286.TryResolve(code, NominalSize, out var limits, out var error)) return limits;
        Errors.Add($"{part}: {error}");
        return null;
    }

    private void CalculateFit()
    {
        LowerDifference = UpperDifference = 0;
        Preferable = null;
        if (!HasFit) return;

        LowerDifference = Hole!.Lower - Shaft!.Upper;
        UpperDifference = Hole.Upper - Shaft.Lower;

        Type = LowerDifference >= 0 ? FitType.Clearance
             : UpperDifference <= 0 ? FitType.Interference
             : FitType.Transition;

        Preferable = PreferableFits.FirstOrDefault(f =>
            f.Hole == Hole.Class.Code && f.Shaft == Shaft.Class.Code);
    }
}
