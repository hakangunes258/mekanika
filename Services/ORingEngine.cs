namespace MechanicalCalculatorWeb.Services;

public enum ORingArrangement
{
    /// <summary>Groove in the piston, the ring seals against the bore.</summary>
    Piston,
    /// <summary>Groove in the housing, the ring seals against the rod.</summary>
    Rod,
    /// <summary>Groove in a flat face, pressure from the inside.</summary>
    FaceInternal,
    /// <summary>Groove in a flat face, pressure from the outside.</summary>
    FaceExternal
}

public enum ORingTolerance { ClassB, ClassA, Own }

/// <summary>A housing dimension with an ISO 286 class, or with its own deviations when the class is empty.</summary>
public sealed class ORingDimension
{
    public double Nominal { get; set; }
    /// <summary>For example "H8". Empty means <see cref="Upper"/> and <see cref="Lower"/> apply.</summary>
    public string IsoClass { get; set; } = "";
    public double Upper { get; set; }
    public double Lower { get; set; }

    public double Min { get; private set; }
    public double Max { get; private set; }

    public bool Resolve(out string error)
    {
        error = "";
        double up = Upper, lo = Lower;
        if (IsoClass != "")
        {
            if (!Iso286.TryResolve(IsoClass, Nominal, out var limits, out error)) return false;
            up = limits.Upper / 1000;   // µm there
            lo = limits.Lower / 1000;
        }
        if (up < lo) { error = "the upper deviation is below the lower one"; return false; }
        Min = Nominal + lo;
        Max = Nominal + up;
        if (Min <= 0) { error = "the smallest size is not above 0"; return false; }
        return true;
    }
}

/// <summary>
/// An elastomer. The expansion coefficients and temperature ranges are a seal manufacturer's
/// published values for the family; a compound's own data sheet always comes first.
/// </summary>
public sealed record ORingMaterial(string Code, string Name, double Expansion, double MinTemperature, double MaxTemperature, bool Silicone = false);

public sealed record ORingFinding(bool Fails, string Text);

public enum ORingLevel { Ok, Warn, Fail }

/// <summary>One row of the checks table. The symbol carries its index after an underscore.</summary>
public sealed record ORingCheck(string Name, string Symbol, string Value, ORingLevel Level);

/// <summary>The seal in one temperature state. Lengths in mm, ratios as fractions.</summary>
public sealed class ORingState
{
    public string Name { get; init; } = "";
    public double Temperature { get; init; }

    /// <summary>Radial gap with the parts concentric. On a face seal, the joint gap.</summary>
    public double GapMin, GapMax;
    /// <summary>The largest gap on one side, with the parts pushed fully to the other.</summary>
    public double GapEccentric;
    /// <summary>Gland depth: groove bottom to the sealing surface.</summary>
    public double DepthMin, DepthMax, DepthEccentricMin, DepthEccentricMax;
    public double WidthMin, WidthMax;
    public double InsideMin, InsideMax;
    /// <summary>How far the ring is stretched at its inside diameter. Negative: loose.</summary>
    public double StretchMin, StretchMax;
    /// <summary>How far the outside diameter is pushed in. Negative: it does not touch.</summary>
    public double OutsideMin, OutsideMax;
    public double ReductionMin, ReductionMax;
    /// <summary>Cross-section after the stretch has thinned it.</summary>
    public double SectionMin, SectionMax;
    public double SqueezeMin, SqueezeMax, SqueezeEccentricMin, SqueezeEccentricMax;
    public double FillMin, FillMax;
    public double ForceMin, ForceMax;

    public double SqueezeMinMm => SectionMin - DepthMax;
    public double SqueezeMaxMm => SectionMax - DepthMin;
    public double SqueezeEccentricMinMm => SectionMin - DepthEccentricMax;
    public double SqueezeEccentricMaxMm => SectionMax - DepthEccentricMin;
}

/// <summary>
/// O-ring gland: squeeze, stretch, gland fill and extrusion, from the smallest and largest sizes the
/// tolerances allow, with the parts concentric and pushed to one side, cold and hot.
///
/// The geometry is plain arithmetic. The recommended ranges are the ones seal manufacturers publish
/// with reference to ISO 3601-2, the thinning by stretch and the extrusion limits come from a seal
/// manufacturer's handbook, and the squeeze force is Lindley's equation with Gent's modulus.
/// </summary>
public sealed class ORingEngine
{
    public const double ReferenceTemperature = 20;
    /// <summary>The extrusion curves were measured up to this temperature.</summary>
    public const double ExtrusionTemperature = 71;
    public const double RequiredExtrusionSafety = 1.5;
    /// <summary>Below this many millimetres the compression set alone can use the squeeze up.</summary>
    public const double SmallestSqueeze = 0.2;
    public const double MaxFill = 0.85;

    // ============ INPUT ============

    public ORingArrangement Arrangement { get; set; } = ORingArrangement.Piston;
    public bool Dynamic { get; set; }

    /// <summary>Piston: the cylinder bore. Rod: the bore of the housing around the rod.</summary>
    public ORingDimension Bore { get; set; } = new() { IsoClass = "H8" };
    /// <summary>The piston or the rod.</summary>
    public ORingDimension Shaft { get; set; } = new() { IsoClass = "f7" };
    /// <summary>Diameter at the groove bottom.</summary>
    public ORingDimension Groove { get; set; } = new() { IsoClass = "h9" };
    public ORingDimension Width { get; set; } = new() { Upper = 0.25 };
    public ORingDimension FaceOuter { get; set; } = new() { IsoClass = "H11" };
    public ORingDimension FaceInner { get; set; } = new() { IsoClass = "h11" };
    public ORingDimension FaceDepth { get; set; } = new() { Upper = 0.05, Lower = -0.05 };
    /// <summary>Gap between the faces in service, mm.</summary>
    public double JointGap { get; set; }
    public double CornerRadius { get; set; } = 0.3;
    public double CornerRadiusTolerance { get; set; } = 0.1;

    /// <summary>AS568 dash number, or empty for own dimensions.</summary>
    public string Dash { get; set; } = "";
    public double RingInside { get; set; }
    public double RingSection { get; set; }
    public ORingTolerance RingTolerance { get; set; } = ORingTolerance.ClassB;
    public double OwnInsideTolerance { get; set; }
    public double OwnSectionTolerance { get; set; }

    public string MaterialCode { get; set; } = "NBR";
    /// <summary>10⁻⁶/K.</summary>
    public double RingExpansion { get; set; } = 112;
    /// <summary>Shore A: 70, 80 or 90.</summary>
    public int Hardness { get; set; } = 70;
    /// <summary>MPa. 0 leaves the extrusion check out.</summary>
    public double Pressure { get; set; }
    public bool BackupRing { get; set; }

    public bool IncludeOperating { get; set; }
    public double ColdTemperature { get; set; } = -20;
    public double HotTemperature { get; set; } = 80;
    /// <summary>Volume change in the medium, %. Swelling is positive.</summary>
    public double Swell { get; set; }
    public string OuterMaterial { get; set; } = "C45";
    public double OuterExpansion { get; set; } = 11.5;
    public string InnerMaterial { get; set; } = "C45";
    public double InnerExpansion { get; set; } = 11.5;

    // ============ RESULTS ============

    public List<ORingState> States { get; } = new();
    public List<ORingFinding> Findings { get; } = new();
    public List<ORingCheck> Checks { get; } = new();
    public double InsideTolerance { get; private set; }
    public double SectionTolerance { get; private set; }
    /// <summary>The clearance the extrusion curve is read at, mm.</summary>
    public double ExtrusionClearance { get; private set; }
    /// <summary>MPa. 0 when the clearance is beyond the end of the curve.</summary>
    public double PermissiblePressure { get; private set; }
    /// <summary>The clearance the entered pressure would allow, mm.</summary>
    public double PermissibleClearance { get; private set; }
    public double ExtrusionSafety => Pressure > 0 ? PermissiblePressure / Pressure : 0;

    public bool IsFace => Arrangement is ORingArrangement.FaceInternal or ORingArrangement.FaceExternal;
    public bool IsDynamic => Dynamic && !IsFace;
    public bool ChecksExtrusion => Pressure > 0 && !BackupRing && ExtrusionClearance > 0;
    public ORingMaterial Material => Materials.FirstOrDefault(m => m.Code == MaterialCode) ?? Materials[0];
    /// <summary>The ring is held at its inside diameter, so its stretch has a limit.</summary>
    public bool ChecksStretch => Arrangement is ORingArrangement.Piston or ORingArrangement.FaceExternal || States.Any(s => s.StretchMax > 0);
    public bool ChecksOutside => Arrangement is ORingArrangement.Rod or ORingArrangement.FaceInternal;

    public static readonly ORingMaterial[] Materials =
    {
        new("NBR", "Nitrile", 112, -34, 121),
        new("HNBR", "Hydrogenated nitrile", 112, -32, 149),   // expansion as nitrile
        new("EPDM", "Ethylene propylene", 160, -57, 121),
        new("FKM", "Fluorocarbon", 162, -26, 205),
        new("CR", "Chloroprene", 137, -37, 107),
        new("VMQ", "Silicone", 180, -54, 232, true),
        // The handbook's coefficient for fluorosilicone is four times silicone's and is printed
        // without the contraction and expansion figures the other rows carry. Silicone's is used.
        new("FVMQ", "Fluorosilicone", 180, -73, 177, true),
        // Expands far more than the others, and no published coefficient was to hand: 0 makes the
        // page ask for the data sheet's.
        new("FFKM", "Perfluoroelastomer", 0, -26, 260),
    };

    // ============ RECOMMENDED RANGES ============

    private bool Perfluoro => MaterialCode == "FFKM";

    public (double Min, double Max) SqueezeRange =>
        Perfluoro ? (0.12, 0.18) : IsFace ? (0.13, 0.36) : IsDynamic ? (0.06, 0.27) : (0.10, 0.35);

    /// <summary>Only a piston seal needs a least stretch, to hold the ring in its groove.</summary>
    public double? StretchLow => Arrangement == ORingArrangement.Piston ? 0.005 : null;

    public double StretchHigh => Perfluoro || IsFace ? 0.03 : IsDynamic ? 0.06 : 0.09;

    public double OutsideHigh => IsFace ? 0.02 : RingInside > 250 ? 0.03 : 0.05;

    // ============ PUBLISHED RELATIONS ============

    /// <summary>ISO 3601-1 class B tolerance of the inside diameter, mm. Reproduces the standard's Table 2.</summary>
    public static double ClassBInside(double inside) => Math.Round(0.009 * Math.Pow(inside, 0.95) + 0.11, 2);

    /// <summary>Class B tolerance of the cross-section (Table A.1 with Amendment 1), or null outside 0.8 to 14 mm.</summary>
    public static double? ClassBSection(double section) => section switch
    {
        < 0.8 => null,
        <= 2.25 => 0.08,
        <= 3.15 => 0.09,
        <= 4.5 => 0.10,
        <= 6.3 => 0.13,
        <= 8.4 => 0.15,
        <= 10 => 0.20,
        <= 12 => 0.25,
        <= 14 => 0.28,
        _ => null
    };

    /// <summary>
    /// Thinning of the cross-section by stretch, both as fractions. Two published fits to measured
    /// values, below and above 3 %, larger at small stretch than constant volume gives. The upper one
    /// starts 0.2 points lower than the lower one ends; the higher value is held until it catches
    /// up, so that more stretch never means a thicker ring.
    /// </summary>
    public static double Reduction(double stretch)
    {
        double x = stretch * 100;
        if (x <= 0) return 0;
        double low = Math.Min(x, 3);
        double y = -0.005 + 1.19 * low - 0.19 * low * low - 0.001 * low * low * low + 0.008 * low * low * low * low;
        if (x > 3)
        {
            double high = Math.Min(x, 25);   // the end of the measured range
            y = Math.Max(y, 0.56 + 0.59 * high - 0.0046 * high * high);
        }
        return Math.Max(y, 0) / 100;
    }

    /// <summary>Gent's modulus from Shore A hardness, MPa.</summary>
    public static double Modulus(double shoreA) => 0.0981 * (56 + 7.62336 * shoreA) / (0.137505 * (254 - 2.54 * shoreA));

    /// <summary>Lindley's force to squeeze a whole ring between two plates, N.</summary>
    public static double SqueezeForce(double meanDiameter, double section, double squeeze, double modulus)
        => squeeze <= 0 ? 0 : Math.PI * meanDiameter * section * modulus * (1.25 * Math.Pow(squeeze, 1.5) + 50 * Math.Pow(squeeze, 6));

    // Pressure (bar) a ring without back-up ring stands at total diametral clearances of 0, 0.05,
    // 0.10 … mm. Read off a published chart by pixel position and rounded down; the curves were
    // measured with 100 000 pressure cycles at up to 71 °C.
    private const double CurveStep = 0.05;
    private static readonly double[] Curve70 = { 207, 135, 109, 84, 66, 54, 47, 42, 37, 31, 26, 21, 17, 13, 10, 8 };
    private static readonly double[] Curve80 = { 414, 241, 167, 126, 105, 85, 71, 62, 53, 46, 39, 32, 26, 21, 16, 11, 7 };
    private static readonly double[] Curve90 = { 690, 445, 307, 231, 179, 141, 119, 105, 88, 75, 61, 49, 38, 28, 22, 16, 12 };

    private static double[] Curve(int hardness) => hardness >= 90 ? Curve90 : hardness >= 80 ? Curve80 : Curve70;

    /// <summary>MPa. Beyond the end of the curve nothing is permitted.</summary>
    public static double ExtrusionPressure(int hardness, double clearance)
    {
        var c = Curve(hardness);
        double at = Math.Max(clearance, 0) / CurveStep;
        int i = (int)at;
        if (i >= c.Length - 1) return i == c.Length - 1 && at - i < 1e-9 ? c[^1] / 10 : 0;
        return Math.Exp(Math.Log(c[i]) + (at - i) * Math.Log(c[i + 1] / c[i])) / 10;
    }

    /// <summary>The clearance a pressure allows, mm. 0 when no clearance does.</summary>
    public static double ExtrusionGap(int hardness, double pressure)
    {
        var c = Curve(hardness);
        double bar = pressure * 10;
        if (bar >= c[0]) return 0;
        for (int i = 0; i < c.Length - 1; i++)
            if (bar >= c[i + 1]) return CurveStep * (i + Math.Log(c[i] / bar) / Math.Log(c[i] / c[i + 1]));
        return CurveStep * (c.Length - 1);
    }

    // ============ VALIDATION ============

    public string BoreName => Arrangement == ORingArrangement.Piston ? "bore diameter" : "housing bore";
    public string ShaftName => Arrangement == ORingArrangement.Piston ? "piston diameter" : "rod diameter";

    private IEnumerable<(ORingDimension Dimension, string Name)> UsedDimensions()
    {
        if (IsFace)
        {
            yield return (FaceOuter, "groove outside diameter");
            yield return (FaceInner, "groove inside diameter");
            yield return (FaceDepth, "groove depth");
        }
        else
        {
            yield return (Bore, BoreName);
            yield return (Shaft, ShaftName);
            yield return (Groove, "groove diameter");
            yield return (Width, "groove width");
        }
    }

    public List<string> Validate()
    {
        var m = new List<string>();
        static bool Bad(double v) => !double.IsFinite(v);

        bool sizes = true;
        foreach (var (d, name) in UsedDimensions())
        {
            if (Bad(d.Nominal) || d.Nominal <= 0 || d.Nominal > 3150) { m.Add($"Enter the {name}: above 0 and at most 3150 mm."); sizes = false; }
            else if (Bad(d.Upper) || Bad(d.Lower)) { m.Add($"Enter both deviations of the {name}."); sizes = false; }
            else if (!d.Resolve(out var error)) { m.Add($"Check the {name}: {error}."); sizes = false; }
        }

        if (sizes)
        {
            if (Arrangement == ORingArrangement.Piston && Groove.Max >= Shaft.Min) m.Add("The groove diameter must be smaller than the piston diameter: the groove is cut into the piston.");
            if (Arrangement == ORingArrangement.Rod && Groove.Min <= Bore.Max) m.Add("The groove diameter must be larger than the housing bore: the groove is cut into the housing.");
            if (!IsFace && Shaft.Max > Bore.Min && Shaft.Nominal > Bore.Nominal) m.Add($"The {ShaftName} must not be larger than the {BoreName}.");
            if (IsFace && FaceInner.Max >= FaceOuter.Min) m.Add("The groove inside diameter must be smaller than its outside diameter.");
        }

        if (Bad(CornerRadius) || CornerRadius < 0 || Bad(CornerRadiusTolerance) || CornerRadiusTolerance < 0) m.Add("The groove corner radius and its tolerance must not be negative.");
        else if (sizes && 2 * (CornerRadius + CornerRadiusTolerance) > (IsFace ? (FaceOuter.Min - FaceInner.Max) / 2 : Width.Min))
            m.Add("The two corner radii are wider than the groove.");
        if (IsFace && (Bad(JointGap) || JointGap < 0)) m.Add("The joint gap must not be negative.");

        if (Dash != "" && ORingSizes.Find(Dash) is null) m.Add("Choose an O-ring size from the list, or enter its dimensions.");
        else
        {
            if (Dash == "" && (Bad(RingInside) || RingInside <= 0 || RingInside > 3000)) m.Add("Enter the O-ring inside diameter: above 0 and at most 3000 mm.");
            if (Dash == "" && (Bad(RingSection) || RingSection < 0.8 || RingSection > 14)) m.Add("Enter the O-ring cross-section: 0.8 to 14 mm.");
            if (Dash == "" && RingTolerance == ORingTolerance.ClassA) m.Add("Class A only exists for the listed sizes. Choose class B or enter your own tolerances.");
            if (RingTolerance == ORingTolerance.Own && (Bad(OwnInsideTolerance) || Bad(OwnSectionTolerance) || OwnInsideTolerance < 0 || OwnSectionTolerance < 0))
                m.Add("The O-ring tolerances must not be negative.");
            else if (RingTolerance == ORingTolerance.Own && (OwnInsideTolerance >= RingInside || OwnSectionTolerance >= RingSection) && RingInside > 0 && RingSection > 0)
                m.Add("The O-ring tolerances must be smaller than the sizes themselves.");
        }

        if (Bad(Pressure) || Pressure < 0) m.Add("The pressure must not be negative.");
        if (Hardness is not (70 or 80 or 90)) m.Add("Choose a hardness of 70, 80 or 90 Shore A.");

        if (IncludeOperating)
        {
            if (Bad(ColdTemperature) || Bad(HotTemperature) || ColdTemperature < -273 || HotTemperature > 400) m.Add("Enter the lowest and highest operating temperature, at most 400 °C.");
            else if (ColdTemperature > HotTemperature) m.Add("The lowest operating temperature is above the highest.");
            if (Perfluoro && RingExpansion == 0) m.Add("Enter the thermal expansion of the FFKM compound from its data sheet. It differs too much between compounds for a preset.");
            else if (Bad(RingExpansion) || RingExpansion < 0 || RingExpansion > 1000) m.Add("The expansion of the O-ring must be between 0 and 1000 ·10⁻⁶/K.");
            if (new[] { OuterExpansion, InnerExpansion }.Any(a => Bad(a) || a < 0 || a > 500)) m.Add("The expansion of the metal parts must be between 0 and 500 ·10⁻⁶/K.");
            if (Bad(Swell) || Swell < -30 || Swell > 100) m.Add("The volume change in the medium must be between −30 and +100 %.");
        }
        return m;
    }

    // ============ CALCULATION ============

    public void Calculate()
    {
        foreach (var (d, _) in UsedDimensions()) d.Resolve(out string _);
        if (ORingSizes.Find(Dash) is { } size)
        {
            RingInside = size.Inside;
            RingSection = size.Section;
        }
        (InsideTolerance, SectionTolerance) = RingTolerance switch
        {
            ORingTolerance.Own => (OwnInsideTolerance, OwnSectionTolerance),
            ORingTolerance.ClassA when ORingSizes.Find(Dash) is { } listed => (listed.InsideTolerance, listed.SectionTolerance),
            _ => (ClassBInside(RingInside), ClassBSection(RingSection) ?? 0)
        };

        States.Clear();
        States.Add(State("Assembly", ReferenceTemperature, false));
        if (IncludeOperating)
        {
            States.Add(State("Cold", ColdTemperature, true));
            States.Add(State("Hot", HotTemperature, true));
        }

        CalculateExtrusion();
        CollectFindings();
    }

    private ORingState State(string name, double temperature, bool operating)
    {
        double dT = temperature - ReferenceTemperature;
        double outer = operating ? 1 + OuterExpansion * 1e-6 * dT : 1;
        double inner = operating ? 1 + InnerExpansion * 1e-6 * dT : 1;
        double ring = operating ? 1 + RingExpansion * 1e-6 * dT : 1;
        // The volume change may or may not have happened yet: whichever is worse counts.
        double shrunk = operating ? Math.Cbrt(1 + Math.Min(Swell, 0) / 100) : 1;
        double swollen = operating ? Math.Cbrt(1 + Math.Max(Swell, 0) / 100) : 1;

        var s = new ORingState { Name = name, Temperature = temperature };
        s.InsideMin = (RingInside - InsideTolerance) * ring * shrunk;
        s.InsideMax = (RingInside + InsideTolerance) * ring * swollen;
        double freeMin = (RingSection - SectionTolerance) * ring * shrunk;
        double freeMax = (RingSection + SectionTolerance) * ring * swollen;

        double rMin = Math.Max(CornerRadius - CornerRadiusTolerance, 0), rMax = CornerRadius + CornerRadiusTolerance;
        static double Corner(double r) => r * r * (1 - Math.PI / 4);
        static double Annulus(double outside, double inside, double length) => Math.PI / 4 * (outside * outside - inside * inside) * length;
        double holdMin, holdMax, volumeMin, volumeMax;

        if (IsFace)
        {
            double outMin = FaceOuter.Min * outer, outMax = FaceOuter.Max * outer;
            double inMin = FaceInner.Min * outer, inMax = FaceInner.Max * outer;
            s.GapMin = s.GapMax = s.GapEccentric = JointGap;
            // The groove depth is what is entered; a joint that stands open adds its gap.
            s.DepthMin = s.DepthEccentricMin = FaceDepth.Min * outer;
            s.DepthMax = s.DepthEccentricMax = FaceDepth.Max * outer + JointGap;
            s.WidthMin = (outMin - inMax) / 2;
            s.WidthMax = (outMax - inMin) / 2;
            (holdMin, holdMax) = (inMin, inMax);
            s.OutsideMin = 1 - outMax / (s.InsideMin + 2 * freeMin);
            s.OutsideMax = 1 - outMin / (s.InsideMax + 2 * freeMax);
            volumeMin = Annulus(outMin, inMax, FaceDepth.Min * outer) - Corner(rMax) * Math.PI * (outMin + inMax);
            volumeMax = Annulus(outMax, inMin, FaceDepth.Max * outer) - Corner(rMin) * Math.PI * (outMax + inMin);
        }
        else
        {
            double boreMin = Bore.Min * outer, boreMax = Bore.Max * outer;
            double shaftMin = Shaft.Min * inner, shaftMax = Shaft.Max * inner;
            double grooved = Arrangement == ORingArrangement.Piston ? inner : outer;
            double grooveMin = Groove.Min * grooved, grooveMax = Groove.Max * grooved;
            s.WidthMin = Width.Min * grooved;
            s.WidthMax = Width.Max * grooved;
            s.GapMin = (boreMin - shaftMax) / 2;
            s.GapMax = (boreMax - shaftMin) / 2;
            s.GapEccentric = boreMax - shaftMin;

            if (Arrangement == ORingArrangement.Piston)
            {
                s.DepthMin = (boreMin - grooveMax) / 2;
                s.DepthMax = (boreMax - grooveMin) / 2;
                // Pushed aside by the largest clearance that goes with this bore.
                s.DepthEccentricMin = s.DepthMin - Math.Max((boreMin - shaftMin) / 2, 0);
                (holdMin, holdMax) = (grooveMin, grooveMax);
                s.OutsideMin = s.OutsideMax = 0;
                volumeMin = Annulus(boreMin, grooveMax, s.WidthMin) - 2 * Corner(rMax) * Math.PI * grooveMax;
                volumeMax = Annulus(boreMax, grooveMin, s.WidthMax) - 2 * Corner(rMin) * Math.PI * grooveMin;
            }
            else
            {
                s.DepthMin = (grooveMin - shaftMax) / 2;
                s.DepthMax = (grooveMax - shaftMin) / 2;
                s.DepthEccentricMin = s.DepthMin - Math.Max((boreMax - shaftMax) / 2, 0);
                (holdMin, holdMax) = (shaftMin, shaftMax);
                s.OutsideMin = 1 - grooveMax / (s.InsideMin + 2 * freeMin);
                s.OutsideMax = 1 - grooveMin / (s.InsideMax + 2 * freeMax);
                volumeMin = Annulus(grooveMin, shaftMax, s.WidthMin) - 2 * Corner(rMax) * Math.PI * grooveMin;
                volumeMax = Annulus(grooveMax, shaftMin, s.WidthMax) - 2 * Corner(rMin) * Math.PI * grooveMax;
            }
            s.DepthEccentricMax = s.DepthMax + Math.Max(s.GapMax, 0);
        }

        s.StretchMin = holdMin / s.InsideMax - 1;
        s.StretchMax = holdMax / s.InsideMin - 1;
        s.ReductionMin = Reduction(s.StretchMin);
        s.ReductionMax = Reduction(s.StretchMax);
        s.SectionMin = freeMin * (1 - s.ReductionMax);
        s.SectionMax = freeMax * (1 - s.ReductionMin);

        s.SqueezeMin = s.SqueezeMinMm / s.SectionMin;
        s.SqueezeMax = s.SqueezeMaxMm / s.SectionMax;
        s.SqueezeEccentricMin = s.SqueezeEccentricMinMm / s.SectionMin;
        s.SqueezeEccentricMax = s.SqueezeEccentricMaxMm / s.SectionMax;

        // Volumes, so that the stretch needs no correction: rubber keeps its volume.
        static double Torus(double inside, double section) => Math.PI * Math.PI / 4 * section * section * (inside + section);
        s.FillMin = Torus(s.InsideMin, freeMin) / volumeMax;
        s.FillMax = volumeMin > 0 ? Torus(s.InsideMax, freeMax) / volumeMin : double.PositiveInfinity;

        double e = Modulus(Hardness);
        s.ForceMin = SqueezeForce(Math.Max(s.InsideMin, holdMin) + s.SectionMin, s.SectionMin, s.SqueezeMin, e);
        s.ForceMax = SqueezeForce(Math.Max(s.InsideMax, holdMax) + s.SectionMax, s.SectionMax, s.SqueezeMax, e);
        return s;
    }

    private void CalculateExtrusion()
    {
        // The curves are drawn over the whole diametral clearance, all of it on one side.
        double clearance = States.Max(s => s.GapEccentric);
        // The chart's own rule for the weak silicones: only 40 % of the clearance is allowed.
        double strength = Material.Silicone ? 0.4 : 1;
        ExtrusionClearance = Math.Max(clearance, 0);
        PermissiblePressure = ExtrusionPressure(Hardness, ExtrusionClearance / strength);
        PermissibleClearance = Pressure > 0 ? ExtrusionGap(Hardness, Pressure) * strength : 0;
    }

    /// <summary>Two values that print the same on the page count as the same.</summary>
    private static bool Below(double value, double limit) => value < limit - 5e-5;

    private void CollectFindings()
    {
        Findings.Clear();
        Checks.Clear();
        string At(ORingState s) => States.Count > 1 ? $" ({s.Name.ToLowerInvariant()}, {F(s.Temperature, "0.#")} °C)" : "";

        // One call per check, so that the table row and the verdict can never disagree.
        void Check(string name, string symbol, string value, ORingLevel level, string finding)
        {
            Checks.Add(new(name, symbol, value, level));
            if (level != ORingLevel.Ok) Findings.Add(new(level == ORingLevel.Fail, finding));
        }
        static ORingLevel Level(bool fails, bool warns) => fails ? ORingLevel.Fail : warns ? ORingLevel.Warn : ORingLevel.Ok;

        var (lo, hi) = SqueezeRange;
        string deeper = Arrangement switch
        {
            ORingArrangement.Piston => "a smaller groove diameter",
            ORingArrangement.Rod => "a larger groove diameter",
            _ => "a deeper groove"
        };
        string shallower = Arrangement switch
        {
            ORingArrangement.Piston => "a larger groove diameter",
            ORingArrangement.Rod => "a smaller groove diameter",
            _ => "a shallower groove"
        };
        string aside = IsFace ? "" : ", parts off-centre";

        var loose = States.MinBy(s => s.SqueezeEccentricMin)!;
        bool lost = loose.SqueezeEccentricMin <= 0, little = Below(loose.SqueezeEccentricMin, lo), thin = Below(loose.SqueezeEccentricMinMm, SmallestSqueeze);
        Check($"Smallest squeeze{aside}{At(loose)}: at least {P(lo, "0")}", "C_min", P(loose.SqueezeEccentricMin), Level(lost, little || thin),
            lost ? $"The ring can lose contact{At(loose)}: with the smallest ring in the deepest gland there is no squeeze left. Use {shallower}, a thicker ring or tighter tolerances."
            : little ? $"The squeeze can fall to {P(loose.SqueezeEccentricMin)}{At(loose)}, below the recommended {P(lo, "0")}. Use {shallower} or tighter tolerances."
            : $"The squeeze can fall to {F(loose.SqueezeEccentricMinMm, "0.00")} mm{At(loose)}. Below about {F(SmallestSqueeze, "0.0")} mm the ring's own permanent set can use it up; a thicker cross-section is safer.");

        var pressed = States.MaxBy(s => s.SqueezeEccentricMax)!;
        Check($"Largest squeeze{aside}{At(pressed)}: at most {P(hi, "0")}", "C_max", P(pressed.SqueezeEccentricMax), Level(false, Below(hi, pressed.SqueezeEccentricMax)),
            $"The squeeze can reach {P(pressed.SqueezeEccentricMax)}{At(pressed)}, above the recommended {P(hi, "0")}. The ring is overstressed and hard to fit; use {deeper}.");

        var full = States.MaxBy(s => s.FillMax)!;
        string more = IsFace ? "a wider or deeper groove" : "a wider groove";
        Check($"Largest gland fill{At(full)}: at most {P(MaxFill, "0")}", "V_max", P(full.FillMax), Level(full.FillMax >= 1, Below(MaxFill, full.FillMax)),
            full.FillMax >= 1
                ? $"The ring can be larger than the space it has: {P(full.FillMax)} fill{At(full)}. Rubber cannot be compressed, so it is forced into the gap or pushes the parts apart. Use {more}."
                : $"The gland can be filled to {P(full.FillMax)}{At(full)}, above the recommended {P(MaxFill, "0")}. Use {more}.");

        if (ChecksStretch)
        {
            var stretched = States.MaxBy(s => s.StretchMax)!;
            Check($"Largest stretch of the inside diameter{At(stretched)}: at most {P(StretchHigh, "0")}", "S_max", P(stretched.StretchMax), Level(false, Below(StretchHigh, stretched.StretchMax)),
                $"The ring can be stretched by {P(stretched.StretchMax)}{At(stretched)}, above the recommended {P(StretchHigh, "0")}. Stretch thins the ring and shortens its life; use a ring with a larger inside diameter.");
            // Assembly only: heat grows rubber faster than metal, and by then the bore holds the ring.
            if (StretchLow is { } least)
                Check($"Smallest stretch when fitted: at least {P(least)}", "S_min", P(States[0].StretchMin), Level(false, Below(States[0].StretchMin, least)),
                    $"The ring can be fitted with only {P(States[0].StretchMin)} stretch, below the recommended {P(least)}. It may then hang loose and be caught when the piston goes in; a ring with a smaller inside diameter sits tighter.");
        }
        if (ChecksOutside)
        {
            var pushed = States.MaxBy(s => s.OutsideMax)!;
            Check($"Outside diameter pushed in{At(pushed)}: at most {P(OutsideHigh, "0")}", "U_max", pushed.OutsideMax < 0 ? "none" : P(pushed.OutsideMax), Level(false, Below(OutsideHigh, pushed.OutsideMax)),
                $"The ring's outside diameter can be pushed in by {P(pushed.OutsideMax)}{At(pushed)}, above the recommended {P(OutsideHigh, "0")}. It may buckle instead of lying round; use a ring with a smaller inside diameter.");
        }

        if (!IsFace)
        {
            var tight = States.MinBy(s => s.GapMin)!;
            Check($"Smallest clearance between the parts{At(tight)}: above 0", "2g_min", F(2 * tight.GapMin, "0.000") + " mm", Level(tight.GapMin < 0, false),
                $"The {ShaftName.Split(' ')[0]} can be {F(-2 * tight.GapMin, "0.000")} mm larger than its bore{At(tight)}, so the parts do not go together.");
        }

        if (ChecksExtrusion)
        {
            string gap = IsFace ? "joint gap" : "diametral clearance";
            string cure = "Use a back-up ring" + (Hardness < 90 ? ", a harder compound" : "") + (IsFace ? " or a joint that stays closed." : " or a closer fit.");
            Check($"Safety against extrusion: at least 1.0, {F(RequiredExtrusionSafety, "0.0")} preferred", "p_perm / p", F(ExtrusionSafety, "0.00"),
                Level(ExtrusionSafety < 1, ExtrusionSafety < RequiredExtrusionSafety),
                ExtrusionSafety < 1
                    ? $"The pressure of {F(Pressure, "0.###")} MPa can push the ring into the gap: at {F(ExtrusionClearance, "0.000")} mm {gap} " +
                      (PermissiblePressure > 0 ? $"{Hardness} Shore A stands {F(PermissiblePressure, "0.0")} MPa. " : $"{Hardness} Shore A is outside the published limits altogether. ") + cure
                    : $"The pressure is close to the extrusion limit: safety {F(ExtrusionSafety, "0.00")} against the preferred {F(RequiredExtrusionSafety, "0.0")}. {cure}");
        }

        // Without a number of their own: only in the verdict.
        void Warn(string t) => Findings.Add(new(false, t));
        var narrow = States.MinBy(s => s.WidthMin - s.SectionMax)!;
        if (narrow.WidthMin < narrow.SectionMax)
            Warn($"The groove can be narrower ({F(narrow.WidthMin, "0.00")} mm) than the ring is thick ({F(narrow.SectionMax, "0.00")} mm){At(narrow)}, so the side walls squeeze it as well.");
        if (Arrangement == ORingArrangement.FaceInternal && States[0].OutsideMax < 0)
            Warn("The ring never reaches the outer wall of its groove, so the pressure pushes it there and stretches it. Use a ring with a larger inside diameter.");
        if (Arrangement == ORingArrangement.FaceExternal && States[0].StretchMax < 0)
            Warn("The ring never reaches the inner wall of its groove, so the outside pressure pushes it there. Use a ring with a smaller inside diameter.");

        if (IncludeOperating)
        {
            var m = Material;
            if (ChecksExtrusion && HotTemperature > ExtrusionTemperature)
                Warn($"The extrusion limits were measured up to {F(ExtrusionTemperature, "0")} °C. At {F(HotTemperature, "0.#")} °C the rubber is softer and stands less.");
            if (ColdTemperature < m.MinTemperature) Warn($"{F(ColdTemperature, "0.#")} °C is below the usual range of {m.Code}, which starts at about {F(m.MinTemperature, "0")} °C. The rubber stiffens and stops following the surface.");
            if (HotTemperature > m.MaxTemperature) Warn($"{F(HotTemperature, "0.#")} °C is above the usual range of {m.Code}, which ends at about {F(m.MaxTemperature, "0")} °C.");
        }
    }

    private static string F(double v, string format) => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture).Replace('-', '−');
    private static string P(double fraction, string format = "0.0") => F(Math.Round(fraction * 100, 6), format) + " %";

    // ============ SUGGESTION ============

    /// <summary>The one diameter a design starts from: bore, rod, or the groove wall the pressure pushes against.</summary>
    public ORingDimension Leading => Arrangement switch
    {
        ORingArrangement.Piston => Bore,
        ORingArrangement.Rod => Shaft,
        ORingArrangement.FaceInternal => FaceOuter,
        _ => FaceInner
    };

    public string LeadingName => Arrangement switch
    {
        ORingArrangement.Piston => BoreName,
        ORingArrangement.Rod => ShaftName,
        ORingArrangement.FaceInternal => "groove outside diameter",
        _ => "groove inside diameter"
    };

    /// <summary>
    /// Fills in a groove and a listed ring of this cross-section for the leading diameter: the depth
    /// that puts the squeeze window in the middle of the recommended range, the ring that keeps
    /// closest to the stretch limits, and the narrowest groove that is not overfilled. It searches
    /// with the calculation itself, so tolerances, temperature and swelling are all in it.
    /// Returns why nothing could be suggested, or null.
    /// </summary>
    public string? Suggest(double section)
    {
        double d = Leading.Nominal;
        if (!double.IsFinite(d) || d <= 0) return $"Enter the {LeadingName} first.";
        var series = ORingSizes.All.Where(r => r.Section == section).ToList();
        if (series.Count == 0) return "Choose a listed cross-section first.";
        if (d <= 3 * section) return $"A {F(section, "0.00")} mm cross-section is too thick for Ø{F(d, "0.###")} mm. Choose a thinner one.";

        var (lo, hi) = SqueezeRange;
        double target = (lo + hi) / 2, depth = section * (1 - target);
        CornerRadius = section > 4 ? 0.6 : 0.3;
        CornerRadiusTolerance = section > 4 ? 0.2 : 0.1;
        if (RingTolerance == ORingTolerance.Own) RingTolerance = ORingTolerance.ClassB;
        if (Arrangement == ORingArrangement.Piston) Shaft.Nominal = d;
        if (Arrangement == ORingArrangement.Rod) Bore.Nominal = d;

        void SetDepth(double t)
        {
            double tenth(double v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);
            if (Arrangement == ORingArrangement.Piston) Groove.Nominal = tenth(d - 2 * t);
            else if (Arrangement == ORingArrangement.Rod) Groove.Nominal = tenth(d + 2 * t);
            else FaceDepth.Nominal = Math.Round(t * 20, MidpointRounding.AwayFromZero) / 20;
        }
        void SetWidth(double b)
        {
            if (Arrangement == ORingArrangement.FaceInternal) FaceInner.Nominal = Math.Round(d - 2 * b, 1);
            else if (Arrangement == ORingArrangement.FaceExternal) FaceOuter.Nominal = Math.Round(d + 2 * b, 1);
            else Width.Nominal = Math.Round(b, 1);
        }

        double width = Math.Ceiling(section * 1.3 * 10) / 10;
        SetDepth(depth);
        SetWidth(width);

        for (int pass = 0; pass < 2; pass++)
        {
            double Miss(ORingSize r)
            {
                Dash = r.Dash;
                Calculate();
                // The assembly state decides: the ring is bought and fitted at room temperature.
                var s = States[0];
                // Outside the recommended range counts in full. A little loose is no fault on a rod
                // or a face, so it only counts in part.
                double over = 0, middle;
                if (Arrangement is ORingArrangement.Piston or ORingArrangement.FaceExternal)
                {
                    over = Math.Max(s.StretchMax - StretchHigh, 0)
                         + (StretchLow is { } least ? Math.Max(least - s.StretchMin, 0) : 0.3 * Math.Max(-s.StretchMin, 0) + Math.Max(-s.StretchMax, 0));
                    middle = Math.Abs((s.StretchMin + s.StretchMax) / 2 - 0.02);
                }
                else
                {
                    over = Math.Max(s.OutsideMax - OutsideHigh, 0) + 0.3 * Math.Max(-s.OutsideMin, 0) + Math.Max(-s.OutsideMax, 0) + Math.Max(s.StretchMax, 0);
                    middle = Math.Abs((s.OutsideMin + s.OutsideMax) / 2 - 0.015);
                }
                return over * 100 + middle;
            }
            string best = series.MinBy(Miss)!.Dash;
            Dash = best;
            Calculate();

            // Shift the depth until the window sits in the middle of the range.
            for (int i = 0; i < 6; i++)
            {
                double middle = (States.Min(s => s.SqueezeEccentricMin) + States.Max(s => s.SqueezeEccentricMax)) / 2;
                depth += (middle - target) * section;
                SetDepth(depth);
                Calculate();
            }
        }

        while (width < 3 * section && (States.Max(s => s.FillMax) > MaxFill || States.Any(s => s.WidthMin < s.SectionMax)))
        {
            width += 0.1;
            SetWidth(width);
            Calculate();
        }

        if (IsFace && (FaceInner.Nominal <= 0 || FaceOuter.Nominal <= FaceInner.Nominal)) return "This cross-section leaves no room inside the groove. Choose a thinner one.";
        return null;
    }

    /// <summary>The page's example: a static piston seal, chosen for this site.</summary>
    public static ORingEngine Example()
    {
        var e = new ORingEngine { Pressure = 6, IncludeOperating = true, HotTemperature = 70 };
        e.Bore.Nominal = 80;
        e.Suggest(5.33);
        return e;
    }
}
