using System.Globalization;

namespace MechanicalCalculatorWeb.Services;

/// <summary>How a contributor's tolerance is entered. Append only: the name rides in shared links.</summary>
public enum StackToleranceType
{
    /// <summary>± t about the nominal.</summary>
    Symmetric,
    /// <summary>Upper and lower limit deviation, as on a drawing.</summary>
    Limits,
    /// <summary>An ISO 286-1 tolerance class, e.g. H7.</summary>
    Iso286,
    /// <summary>An ISO 2768-1 general tolerance class, f, m, c or v.</summary>
    Iso2768
}

/// <summary>What is assumed about the parts inside their tolerance. Append only, as above.</summary>
public enum StackDistribution
{
    /// <summary>Normal, limits at ±3 sigma.</summary>
    NormalCp100,
    /// <summary>Normal, limits at ±4 sigma.</summary>
    NormalCp133,
    /// <summary>Normal, limits at ±5 sigma.</summary>
    NormalCp167,
    Triangular,
    /// <summary>Any size inside the limits equally likely: the cautious choice with no process data.</summary>
    Uniform
}

public enum StackVerdict
{
    /// <summary>No requirement was entered, so there is nothing to judge.</summary>
    NoRequirement,
    /// <summary>Every combination of in-tolerance parts meets the requirement.</summary>
    WorstCaseMet,
    /// <summary>The statistical range meets it, the worst case does not.</summary>
    StatisticalOnly,
    NotMet
}

/// <summary>One dimension of the chain.</summary>
public class StackContributor
{
    // ============ INPUT ============
    public string Name { get; set; } = "";
    /// <summary>+1 when a larger dimension makes the closing dimension larger, -1 when smaller.</summary>
    public int Direction { get; set; } = 1;
    public double Nominal { get; set; }                  // mm
    /// <summary>Magnitude of the sensitivity: 1 for a length in line, 0.5 for a diameter that acts as a radius.</summary>
    public double Factor { get; set; } = 1;

    public StackToleranceType ToleranceType { get; set; } = StackToleranceType.Symmetric;
    public double SymmetricTolerance { get; set; }       // mm, the t of ± t
    public double UpperDeviation { get; set; }           // mm
    public double LowerDeviation { get; set; }           // mm
    public string IsoClass { get; set; } = "h9";
    public string GeneralClass { get; set; } = "m";

    public StackDistribution Distribution { get; set; } = StackDistribution.NormalCp100;

    /// <summary>Library material by name, or "" when Alpha was typed in.</summary>
    public string MaterialName { get; set; } = "";
    public double Alpha { get; set; } = 11.5;            // 10^-6/K
    /// <summary>This part's own temperature in the cold / hot state; null follows the assembly's.</summary>
    public double? ColdTemperature { get; set; }         // °C
    public double? HotTemperature { get; set; }          // °C

    // ============ RESOLVED ============
    public double Upper { get; internal set; }           // mm, upper limit deviation
    public double Lower { get; internal set; }           // mm, lower limit deviation
    public double Coefficient => Direction * Factor;
    public double Mid => Nominal + (Upper + Lower) / 2;  // mm
    public double HalfTolerance => (Upper - Lower) / 2;  // mm
    public double Sigma { get; internal set; }           // mm, of this part alone

    // ============ RESULTS, at 20 °C ============
    /// <summary>Share of the worst-case tolerance, 0..1.</summary>
    public double WorstCaseShare { get; internal set; }
    /// <summary>Share of the variance, 0..1.</summary>
    public double VarianceShare { get; internal set; }
    /// <summary>What this part's expansion does to the closing dimension, mm.</summary>
    public double ColdMovement { get; internal set; }
    public double HotMovement { get; internal set; }

    public bool IsBounded => Distribution is StackDistribution.Uniform or StackDistribution.Triangular;
}

/// <summary>The closing dimension in one temperature state, mm.</summary>
public sealed class StackState
{
    public string Name { get; init; } = "";
    public double Temperature { get; init; }             // °C, of the assembly
    public bool HasOwnTemperatures { get; init; }        // some contributor departs from Temperature
    public double Nominal { get; init; }
    public double Mean { get; init; }                    // all contributors mid-tolerance
    public double ThermalShift { get; init; }            // Mean minus the mean at 20 °C
    public double WorstMin { get; init; }
    public double WorstMax { get; init; }
    public double StatMin { get; init; }
    public double StatMax { get; init; }
    public double StdDev { get; init; }
    public double MeanShift { get; init; }               // arithmetic part of the statistical range
    public double? MarginMin { get; init; }              // WorstMin - required minimum
    public double? MarginMax { get; init; }              // required maximum - WorstMax
    /// <summary>Expected share of assemblies outside the requirement, 0..1; null when it cannot be stated.</summary>
    public double? RejectRate { get; init; }
    public StackVerdict Verdict { get; init; }
}

/// <summary>
/// One-dimensional (linear) tolerance stack-up, with the thermal expansion of each part.
///
///   G = sum of a_i * L_i              a_i = direction * factor
///
/// Worst case: every part at the limit that hurts, T = sum |a_i| t_i  (t = half tolerance).
///
/// Statistical: the estimated mean shift model (Mansoor 1963; Greenwood and Chase 1987; set
/// out in Scholz, Tolerance Stack Analysis Methods, 1995). A share m of each half tolerance is
/// taken as an unknown offset of that process mean and stacked arithmetically; what is left
/// varies at random and is stacked as a root sum of squares:
///
///   T_stat = sum m |a_i| t_i + 3 sqrt( sum ( (1 - m) |a_i| sigma_i )^2 )
///
/// m = 0 with limits at ±3 sigma is the plain RSS, and m = 1 is exactly the worst case - which
/// is what makes the two ends of the model checkable without a reference report.
///
/// The range is never allowed past the worst case. It would otherwise go there: three sigma of
/// a uniform distribution is 1.73 times its half width.
///
/// Expansion is free expansion from 20 °C (the reference temperature of ISO 1), applied to the
/// actual size: L(T) = L (1 + alpha (T - 20)). No part is restrained and nothing is stressed.
/// </summary>
public class ToleranceStackEngine
{
    public const double ReferenceTemperature = 20;
    public const int MaxContributors = 30;
    public const int MinContributors = 2;

    /// <summary>
    /// Half the last digit the page prints. Two values that print the same are the same: a
    /// verdict must not turn on a difference the reader cannot see.
    /// </summary>
    public const double DisplayTolerance = 5e-4;

    // ============ INPUT PARAMETERS ============

    public string ClosingName { get; set; } = "";
    public List<StackContributor> Contributors { get; set; } = new();
    public double? RequiredMin { get; set; }             // mm
    public double? RequiredMax { get; set; }             // mm
    /// <summary>m, the share of each half tolerance by which a process mean may sit off centre, %.</summary>
    public double MeanShiftPercent { get; set; }
    public bool IncludeTemperature { get; set; }
    public double AssemblyTemperature { get; set; } = 20;
    public double ColdTemperature { get; set; } = -20;
    public double HotTemperature { get; set; } = 80;

    // ============ CALCULATED VALUES ============

    /// <summary>One state at 20 °C, or assembly, cold and hot when temperature is included.</summary>
    public List<StackState> States { get; private set; } = new();
    /// <summary>What a reader has to know before relying on the statistical numbers.</summary>
    public List<string> Notes { get; } = new();

    public double WindowWorstMin { get; private set; }   // lowest worst case over all states
    public double WindowWorstMax { get; private set; }
    public double WindowStatMin { get; private set; }
    public double WindowStatMax { get; private set; }
    public StackVerdict Verdict { get; private set; }
    public double? MaxRejectRate { get; private set; }

    /// <summary>Required maximum minus required minimum; null unless both are given.</summary>
    public double? RequiredRange => RequiredMax - RequiredMin;
    public double WorstRange => WindowWorstMax - WindowWorstMin;
    public double StatRange => WindowStatMax - WindowStatMin;

    /// <summary>
    /// Change of the nominal closing dimension that puts the worst-case window in the middle of
    /// the requirement, or, with one limit only, exactly on it. Null without a requirement.
    /// </summary>
    public double? NominalCorrection { get; private set; }

    public bool HasRequirement => RequiredMin != null || RequiredMax != null;

    // ============ VALIDATION ============

    /// <summary>A contributor's name as messages and tables print it.</summary>
    public string Label(int index)
    {
        var name = Contributors[index].Name.Trim();
        return name.Length > 0 ? name : $"Contributor {index + 1}";
    }

    /// <summary>
    /// Resolves every tolerance to deviations and returns what is missing or impossible. The
    /// results mean nothing unless this comes back empty.
    /// </summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (Contributors.Count < MinContributors)
            errors.Add("A stack needs at least two contributors.");
        if (Contributors.Count > MaxContributors)
            errors.Add($"At most {MaxContributors} contributors can be calculated.");

        for (int i = 0; i < Contributors.Count; i++)
        {
            var c = Contributors[i];
            string who = Contributors[i].Name.Trim().Length > 0 ? $"A{i + 1} ({Label(i)})" : $"A{i + 1}";

            // A zero nominal is allowed: a runout or a coaxiality enters a stack as 0 ± t.
            if (!InRange(c.Nominal, 0, 100000))
            {
                errors.Add(c.Nominal < 0
                    ? $"{who}: enter the nominal as a positive size and use the direction for its sign."
                    : $"{who}: the nominal must be between 0 and 100 000 mm.");
                continue;
            }
            if (!(c.Factor > 0) || c.Factor > 100)
                errors.Add($"{who}: the factor must be above 0 and at most 100. Use the direction for its sign.");
            if (c.Direction != 1 && c.Direction != -1)
                errors.Add($"{who}: the direction must be + or −.");

            if (!Resolve(c, out var error))
            {
                errors.Add($"{who}: {error}");
                continue;
            }
            if (c.Nominal == 0 && c.Upper == 0 && c.Lower == 0)
                errors.Add($"{who} is empty. Enter its dimension and tolerance, or remove it.");
            else if (c.Nominal > 0 && c.Nominal + c.Lower < 0)
                errors.Add($"{who}: the lower deviation makes the dimension negative.");

            if (IncludeTemperature)
            {
                if (!InRange(c.Alpha, -100, 1000))
                    errors.Add($"{who}: the expansion coefficient must be between −100 and 1000 ×10⁻⁶/K.");
                if (!TemperatureOk(c.ColdTemperature ?? 20) || !TemperatureOk(c.HotTemperature ?? 20))
                    errors.Add($"{who}: its own temperatures must be between −273 and 1500 °C.");
            }
        }

        if (RequiredMin is { } lo && !InRange(lo, -100000, 100000)
            || RequiredMax is { } hi && !InRange(hi, -100000, 100000))
            errors.Add("The required limits must be between −100 000 and 100 000 mm.");
        else if (RequiredMin >= RequiredMax)
            errors.Add("The required minimum must be smaller than the required maximum.");

        if (!InRange(MeanShiftPercent, 0, 100))
            errors.Add("The mean shift must be between 0 and 100 %.");

        if (IncludeTemperature)
        {
            if (!TemperatureOk(AssemblyTemperature) || !TemperatureOk(ColdTemperature) || !TemperatureOk(HotTemperature))
                errors.Add("Temperatures must be between −273 and 1500 °C.");
            else if (ColdTemperature > HotTemperature)
                errors.Add("The lowest operating temperature is above the highest one.");
        }
        return errors;
    }

    private static bool InRange(double v, double min, double max) => v >= min && v <= max;   // false for NaN
    private static bool TemperatureOk(double t) => InRange(t, -273.15, 1500);

    /// <summary>Turns the entered tolerance into two limit deviations in mm.</summary>
    public static bool Resolve(StackContributor c, out string error)
    {
        error = "";
        c.Upper = c.Lower = 0;
        switch (c.ToleranceType)
        {
            case StackToleranceType.Symmetric:
                if (!InRange(c.SymmetricTolerance, 0, 10000))
                {
                    error = "the ± tolerance must be zero or positive.";
                    return false;
                }
                c.Upper = c.SymmetricTolerance;
                c.Lower = -c.SymmetricTolerance;
                return true;

            case StackToleranceType.Limits:
                if (!InRange(c.UpperDeviation, -10000, 10000) || !InRange(c.LowerDeviation, -10000, 10000)
                    || c.UpperDeviation < c.LowerDeviation)
                {
                    error = "the upper deviation must not be below the lower one. Enter both with their signs, e.g. 0 and −0.12.";
                    return false;
                }
                c.Upper = c.UpperDeviation;
                c.Lower = c.LowerDeviation;
                return true;

            case StackToleranceType.Iso286:
                if (!Iso286.TryResolve(c.IsoClass, c.Nominal, out var limits, out error)) return false;
                c.Upper = limits.Upper / 1000;
                c.Lower = limits.Lower / 1000;
                return true;

            default:
                if (!Iso2768.TryGet(c.GeneralClass, c.Nominal, out var t, out error)) return false;
                c.Upper = t;
                c.Lower = -t;
                return true;
        }
    }

    // ============ MAIN CALCULATION METHOD ============

    /// <summary>Call only when <see cref="Validate"/> returned nothing; it resolves the tolerances.</summary>
    public void Calculate()
    {
        CalculateContributors();
        CalculateStates();
        CalculateWindow();
        CollectNotes();
    }

    /// <summary>Half tolerance divided by sigma.</summary>
    public static double SigmaDivisor(StackDistribution d) => d switch
    {
        StackDistribution.NormalCp133 => 4,
        StackDistribution.NormalCp167 => 5,
        StackDistribution.Triangular => Math.Sqrt(6),
        StackDistribution.Uniform => Math.Sqrt(3),
        _ => 3
    };

    private void CalculateContributors()
    {
        foreach (var c in Contributors)
            c.Sigma = c.HalfTolerance / SigmaDivisor(c.Distribution);

        double worst = Contributors.Sum(c => Math.Abs(c.Coefficient) * c.HalfTolerance);
        double variance = Contributors.Sum(c => Square(c.Coefficient * c.Sigma));

        foreach (var c in Contributors)
        {
            c.WorstCaseShare = worst > 0 ? Math.Abs(c.Coefficient) * c.HalfTolerance / worst : 0;
            c.VarianceShare = variance > 0 ? Square(c.Coefficient * c.Sigma) / variance : 0;
            c.ColdMovement = IncludeTemperature ? c.Coefficient * c.Mid * (Growth(c, c.ColdTemperature ?? ColdTemperature) - 1) : 0;
            c.HotMovement = IncludeTemperature ? c.Coefficient * c.Mid * (Growth(c, c.HotTemperature ?? HotTemperature) - 1) : 0;
        }
    }

    private static double Growth(StackContributor c, double temperature)
        => 1 + c.Alpha * 1e-6 * (temperature - ReferenceTemperature);

    private void CalculateStates()
    {
        States = IncludeTemperature
            ? new List<StackState>
            {
                CalculateState("Assembly", AssemblyTemperature, _ => null),
                CalculateState("Cold", ColdTemperature, c => c.ColdTemperature),
                CalculateState("Hot", HotTemperature, c => c.HotTemperature)
            }
            : new List<StackState> { CalculateState("Reference", ReferenceTemperature, _ => null) };
    }

    private StackState CalculateState(string name, double temperature, Func<StackContributor, double?> own)
    {
        double m = MeanShiftPercent / 100;
        double nominal = 0, mean = 0, meanAt20 = 0, half = 0, variance = 0;

        foreach (var c in Contributors)
        {
            double g = IncludeTemperature ? Growth(c, own(c) ?? temperature) : 1;
            double a = c.Coefficient;
            nominal += a * c.Nominal * g;
            mean += a * c.Mid * g;
            meanAt20 += a * c.Mid;
            half += Math.Abs(a) * c.HalfTolerance * g;
            variance += Square((1 - m) * a * c.Sigma * g);
        }

        double sigma = Math.Sqrt(variance);
        double shift = m * half;
        double statHalf = Math.Min(shift + 3 * sigma, half);

        return new StackState
        {
            Name = name,
            Temperature = temperature,
            HasOwnTemperatures = Contributors.Any(c => own(c) != null),
            Nominal = nominal,
            Mean = mean,
            ThermalShift = mean - meanAt20,
            WorstMin = mean - half,
            WorstMax = mean + half,
            StatMin = mean - statHalf,
            StatMax = mean + statHalf,
            StdDev = sigma,
            MeanShift = shift,
            MarginMin = mean - half - RequiredMin,
            MarginMax = RequiredMax - (mean + half),
            RejectRate = RejectRate(mean, half, shift, sigma),
            Verdict = Judge(mean - half, mean + half, mean - statHalf, mean + statHalf)
        };
    }

    private StackVerdict Judge(double worstMin, double worstMax, double statMin, double statMax)
        => !HasRequirement ? StackVerdict.NoRequirement
         : Meets(worstMin, worstMax) ? StackVerdict.WorstCaseMet
         : Meets(statMin, statMax) ? StackVerdict.StatisticalOnly
         : StackVerdict.NotMet;

    /// <summary>Whether a range lies inside the requirement; a missing limit is always met.</summary>
    public bool Meets(double min, double max)
        => (RequiredMin is not { } lo || min >= lo - DisplayTolerance)
        && (RequiredMax is not { } hi || max <= hi + DisplayTolerance);

    /// <summary>
    /// Share of assemblies outside the requirement, with the closing dimension taken as normal
    /// and its mean moved by the whole arithmetic shift towards the worse side.
    /// </summary>
    private double? RejectRate(double mean, double half, double shift, double sigma)
    {
        if (!HasRequirement || sigma <= 0) return null;

        // With bounded distributions only, nothing can fall outside the worst case. A normal
        // one has tails past its own limits, so there the estimate stands.
        bool bounded = Contributors.All(c => c.IsBounded || c.HalfTolerance == 0);

        double Outside(double centre)
        {
            double below = RequiredMin is { } lo && !(bounded && mean - half >= lo) ? NormalCdf((lo - centre) / sigma) : 0;
            double above = RequiredMax is { } hi && !(bounded && mean + half <= hi) ? NormalCdf((centre - hi) / sigma) : 0;
            return below + above;
        }
        return Math.Min(1, Math.Max(Outside(mean - shift), Outside(mean + shift)));
    }

    private void CalculateWindow()
    {
        WindowWorstMin = States.Min(s => s.WorstMin);
        WindowWorstMax = States.Max(s => s.WorstMax);
        WindowStatMin = States.Min(s => s.StatMin);
        WindowStatMax = States.Max(s => s.StatMax);

        // One set of parts has to work in every state, so the window is what gets judged.
        Verdict = Judge(WindowWorstMin, WindowWorstMax, WindowStatMin, WindowStatMax);
        MaxRejectRate = States.Max(s => s.RejectRate);

        NominalCorrection =
            RequiredMin is { } lo && RequiredMax is { } hi ? (lo + hi) / 2 - (WindowWorstMin + WindowWorstMax) / 2
            : RequiredMin is { } onlyLo ? onlyLo - WindowWorstMin
            : RequiredMax is { } onlyHi ? onlyHi - WindowWorstMax
            : null;
    }

    private void CollectNotes()
    {
        Notes.Clear();
        int random = Contributors.Count(c => c.HalfTolerance > 0);

        if (random is > 0 and < 4)
            Notes.Add($"Only {random} of the contributors {(random == 1 ? "has" : "have")} a tolerance. Statistical stacking relies on many independent deviations cancelling out; with fewer than about four, use the worst case.");

        int top = -1;
        for (int i = 0; i < Contributors.Count; i++)
            if (top < 0 || Contributors[i].VarianceShare > Contributors[top].VarianceShare) top = i;
        if (random >= 4 && Contributors[top].VarianceShare > 0.5)
            Notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{Label(top)} alone carries {Contributors[top].VarianceShare * 100:0} % of the variance, so its real distribution decides the result. The others hardly help to average it out."));

        if (States.Any(s => s.MeanShift + 3 * s.StdDev > (s.WorstMax - s.WorstMin) / 2 + 1e-9))
            Notes.Add("Three standard deviations would reach past the worst case here, which is impossible for parts inside their limits. The statistical range is held at the worst case.");

        if (Contributors.Any(c => c.ToleranceType == StackToleranceType.Iso2768))
            Notes.Add("ISO 2768-1 general tolerances are not hard limits: by its clause 6, a part beyond them is not automatically rejected if its function is not impaired. A dimension the gap depends on should carry its own tolerance on the drawing.");

        for (int i = 0; i < Contributors.Count; i++)
            if (Contributors[i].ToleranceType == StackToleranceType.Iso286
                && Iso286.TryResolve(Contributors[i].IsoClass, Contributors[i].Nominal, out var l, out _)
                && l.Note is { } note)
                Notes.Add($"{Label(i)}: {note}");
    }

    private static double Square(double v) => v * v;

    /// <summary>
    /// Standard normal distribution function, from the complementary error function so that the
    /// far tail - parts per million, the only part of it used here - keeps its relative accuracy
    /// (Chebyshev fit, Numerical Recipes erfcc, relative error below 1.2e-7).
    /// </summary>
    public static double NormalCdf(double z)
    {
        double x = Math.Abs(z) / Math.Sqrt(2);
        double t = 1 / (1 + 0.5 * x);
        double erfc = t * Math.Exp(-x * x - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418
            + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587
            + t * (-0.82215223 + t * 0.17087277)))))))));
        return z <= 0 ? erfc / 2 : 1 - erfc / 2;
    }

    // ============ WORKED EXAMPLE ============

    /// <summary>
    /// The example behind the page's "Load example" button and its reference section: the axial
    /// play of a steel shaft assembly in an aluminium housing. Tests pin the printed numbers.
    /// </summary>
    public static ToleranceStackEngine Example()
    {
        const string steel = "C45", aluminium = "AlMgSi1 (6082)";
        return new ToleranceStackEngine
        {
            ClosingName = "Axial play",
            RequiredMin = 0.1,
            RequiredMax = 0.8,
            IncludeTemperature = true,
            Contributors =
            {
                new() { Name = "Housing depth", Direction = 1, Nominal = 130.4, SymmetricTolerance = 0.05, MaterialName = aluminium, Alpha = 23 },
                new() { Name = "Bearing 1 width", Direction = -1, Nominal = 15, ToleranceType = StackToleranceType.Limits, UpperDeviation = 0, LowerDeviation = -0.12, MaterialName = steel, Alpha = 11.5 },
                new() { Name = "Shaft shoulder length", Direction = -1, Nominal = 90, ToleranceType = StackToleranceType.Iso286, IsoClass = "h9", MaterialName = steel, Alpha = 11.5 },
                new() { Name = "Bearing 2 width", Direction = -1, Nominal = 15, ToleranceType = StackToleranceType.Limits, UpperDeviation = 0, LowerDeviation = -0.12, MaterialName = steel, Alpha = 11.5 },
                new() { Name = "Cover spigot", Direction = -1, Nominal = 10, ToleranceType = StackToleranceType.Iso2768, GeneralClass = "f", MaterialName = aluminium, Alpha = 23 },
            }
        };
    }
}
