namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// One line of an EN 13906 fatigue strength diagram at N = 10^7: the highest upper
/// stress that belongs to a given lower stress. It rises with the lower stress and then
/// stays level.
/// </summary>
public sealed record SpringFatigueLine(double Start, double Slope, double Plateau, string Source)
{
    /// <summary>Permissible upper stress (MPa) for a lower stress (MPa).</summary>
    public double UpperStress(double lowerStress) =>
        Math.Min(Start + Slope * Math.Max(lowerStress, 0), Plateau);

    /// <summary>
    /// Permissible stress range divided by the actual one. Null when the load does not
    /// move, because there is no range to judge.
    /// </summary>
    public double? SafetyFactor(double lowerStress, double upperStress)
    {
        double range = upperStress - lowerStress;
        if (range <= 0) return null;
        return Math.Max(UpperStress(lowerStress) - lowerStress, 0) / range;
    }
}

/// <summary>
/// Spring wire data shared by the three helical spring modules: minimum tensile strength
/// and the fatigue strength lines of EN 13906-1 (compression) and EN 13906-3 (torsion).
///
/// The lines are straight-line fits in log10(d) to values read off the diagrams, chosen to
/// stay at or just below the printed curves. They are not the standard's own numbers and
/// the pages say so.
/// </summary>
public static class SpringWire
{
    /// <summary>
    /// True when the minimum tensile strength is known as a function of the wire diameter.
    /// Only SH and DH: a published wire data sheet for EN 10270-1 was available for those
    /// two and for no other grade. SL and SM follow a similar curve, but it could not be
    /// checked, so they keep a single value and the pages say so.
    /// </summary>
    public static bool HasSizeDependentStrength(string grade) => grade is "SH" or "DH";

    /// <summary>
    /// Minimum tensile strength of SH and DH wire, MPa: 2220 - 820 log10(d). Compared
    /// with the data sheet it is at most 15 MPa low between 0,2 and 20 mm. DH is stronger
    /// than SH only below 0,2 mm, which is outside this formula's range; the cap keeps it
    /// from running away there.
    /// </summary>
    private static double PatentedHighStrength(double wireDiameter) =>
        Math.Min(2220 - 820 * Math.Log10(wireDiameter), 2800);

    /// <summary>
    /// Minimum tensile strength for a grade and wire diameter, rounded to 10 MPa as the
    /// wire standard states it. Falls back to <paramref name="constant"/> for a grade
    /// without a size curve, and while no diameter has been chosen yet.
    /// </summary>
    public static double TensileStrength(string grade, double wireDiameter, double constant) =>
        HasSizeDependentStrength(grade) && wireDiameter > 0
            ? Math.Round(PatentedHighStrength(wireDiameter) / 10.0, MidpointRounding.AwayFromZero) * 10.0
            : constant;

    /// <summary>
    /// Until December 2026 every grade had one strength for all diameters, and links carry
    /// it without saying whether it was typed in. A link from that time that holds exactly
    /// the old default was not a choice, so it gets the value for its wire diameter.
    /// </summary>
    public static bool IsAutomaticInLink(CalculationState state, string grade, double oldDefault)
    {
        if (state.Values.ContainsKey("rma")) return state.GetBool("rma", true);
        return !state.Values.ContainsKey("Rm")
               || Math.Abs(state.GetDouble("Rm", oldDefault) - oldDefault) < 0.5;
    }

    // ------------------------------------------------------------------ fatigue

    /// <summary>
    /// Fatigue line for a cold coiled compression spring (corrected shear stress), or null
    /// with the reason when EN 13906-1 has no diagram for this wire.
    /// </summary>
    public static SpringFatigueLine? CompressionLine(string grade, double wireDiameter, bool peened, out string note)
    {
        note = "";
        if (wireDiameter <= 0) { note = "No wire diameter."; return null; }

        double largest = grade switch
        {
            "SH" or "DH" => 10,
            "VDC" or "VDSiCr" => 7,
            "1.4310" or "1.4568" => 6,
            _ => 0
        };

        if (largest == 0)
        {
            note = $"EN 13906-1 has no fatigue diagram for {grade} wire, so no fatigue safety is given.";
            return null;
        }
        if (wireDiameter > largest)
        {
            note = $"The EN 13906-1 fatigue diagram for {grade} wire ends at d = {largest:0} mm, so no fatigue safety is given for this diameter.";
            return null;
        }

        var notes = new List<string>();
        if (wireDiameter < 1)
            notes.Add("The diagram starts at d = 1 mm; its 1 mm line is used for this thinner wire, which is on the safe side.");

        double lg = Math.Log10(Math.Max(wireDiameter, 1));
        SpringFatigueLine line;

        switch (grade)
        {
            case "SH" or "DH":
                double plateau = 0.50 * PatentedHighStrength(Math.Max(wireDiameter, 1));
                line = peened
                    ? new(595 - 190 * lg, 0.735, plateau, "EN 13906-1 Figure 15 (SH and DH wire, shot peened)")
                    : new(500 - 175 * lg, 0.735, plateau, "EN 13906-1 Figure 16 (SH and DH wire, not shot peened)");
                break;

            case "VDC" or "VDSiCr":
                line = peened
                    ? new(620 - 118 * lg, 0.750, 822 - 225 * lg, "EN 13906-1 Figure 19 (valve spring wire, shot peened)")
                    : new(525 - 170 * lg, 0.725, 822 - 225 * lg, "EN 13906-1 Figure 20 (valve spring wire, not shot peened)");
                break;

            case "1.4310":
                line = new(Math.Max(490 - 275 * lg, 325), 0.655, 1000 - 420 * lg, "EN 13906-1 Figure 21 (1.4310, not shot peened)");
                break;

            default:
                line = new(Math.Max(515 - 275 * lg, 350), 0.800, 1050 - 500 * lg, "EN 13906-1 Figure 22 (1.4568, not shot peened)");
                break;
        }

        if (peened && grade.StartsWith("1."))
            notes.Add("The standard has no diagram for shot peened stainless wire, so the line for wire that is not shot peened is used.");

        note = string.Join(" ", notes);
        return line;
    }

    /// <summary>
    /// Fatigue line for a torsion spring loaded in the closing direction (corrected bending
    /// stress), or null with the reason. EN 13906-3 has one diagram: DH wire, not shot
    /// peened, up to 4 mm.
    /// </summary>
    public static SpringFatigueLine? TorsionLine(string grade, double wireDiameter, bool closing, out string note)
    {
        note = "";
        if (grade != "DH")
        {
            note = $"EN 13906-3 gives fatigue values for DH wire only, not for {grade}. No fatigue safety is given; life has to be shown by test.";
            return null;
        }
        if (!closing)
        {
            note = "The EN 13906-3 fatigue diagram is for loading in the winding direction. A spring that is opened lasts a shorter time, and the standard gives no value for it; life has to be shown by test.";
            return null;
        }
        if (wireDiameter <= 0 || wireDiameter > 4)
        {
            note = "The EN 13906-3 fatigue diagram ends at d = 4 mm, so no fatigue safety is given for this diameter.";
            return null;
        }
        if (wireDiameter < 1)
            note = "The diagram starts at d = 1 mm; its 1 mm line is used for this thinner wire, which is on the safe side.";

        double lg = Math.Log10(Math.Max(wireDiameter, 1));
        return new(680, 0.827, 1590 - 690 * lg, "EN 13906-3 Figure 10 (DH wire, not shot peened)");
    }
}
