using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

public enum SplineProfile { StraightSided, Din5480, Involute }

public enum SplineCentring { Minor, Flank }

public enum SplineLevel { Ok, Warn, Fail }

/// <summary>One row of the safety table. <see cref="Text"/> is the sentence for the verdict.</summary>
public sealed record SplineCheck(string Name, string Symbol, double Value, double Required, SplineLevel Level, string Text);

/// <summary>
/// A splined shaft in its hub under torque. Straight-sided teeth, involute teeth by DIN 5480, or any other
/// involute spline from its diameters.
///
/// The flank pressure is the usual one for shaft-hub connections, p = 2 T / (d_m h l z k), with h the height
/// on which the teeth touch and k the share of the teeth that carry. It is the mean pressure: DIN 5466, which
/// spreads the load along and around the spline, was not to hand. Its result is known for one spline, from a paper
/// by Curà and Mura that quotes the factors; k = 0.75 gives the same pressure within 1 % (SplineTests).
///
/// Those limits are static. For a torque that comes and goes, <see cref="SplineFatigue"/> adds a second set of checks
/// for involute splines. There is no published method for straight-sided ones.
///
/// Millimetres, newtons and MPa throughout, except the torque in Nm.
/// </summary>
public class SplineEngine
{
    // ============ INPUT PARAMETERS ============

    public SplineProfile Profile { get; set; } = SplineProfile.Din5480;

    // Straight-sided
    public int StraightTeeth { get; set; } = 6;
    public double MinorDiameter { get; set; }               // d
    public double MajorDiameter { get; set; }               // D
    public double KeyWidth { get; set; }                    // b
    public SplineCentring Centring { get; set; } = SplineCentring.Minor;

    // DIN 5480
    public double ReferenceDiameter { get; set; }           // d_B
    public double DinModule { get; set; }                   // m
    public int DinTeeth { get; set; }                       // z
    /// <summary>Dedendum of the shaft as a multiple of m: how it is made decides it.</summary>
    public double ShaftDedendum { get; set; } = 0.60;
    public double HubDedendum { get; set; } = 0.55;

    // Any other involute spline
    public int InvoluteTeeth { get; set; }
    public double InvoluteModule { get; set; }
    public double PressureAngle { get; set; } = 30;         // degrees
    public double OwnShaftTip { get; set; }                 // d_a1
    public double OwnShaftRoot { get; set; }                // d_f1
    public double OwnHubTip { get; set; }                   // d_a2
    public double OwnHubRoot { get; set; }                  // d_f2
    /// <summary>Tooth of the shaft on the reference circle; 0 = half the pitch.</summary>
    public double OwnToothThickness { get; set; }

    // Both
    public double Chamfer { get; set; }                     // c, on the edges of shaft and hub
    public double Bore { get; set; }                        // of the shaft
    public double HubOutside { get; set; }                  // D_a
    public double Length { get; set; }                      // l, on which the teeth touch

    public double Torque { get; set; }                      // Nm
    public double ApplicationFactor { get; set; } = 1;      // K_A
    /// <summary>k: the share of the teeth that carry.</summary>
    public double LoadShare { get; set; } = 0.75;
    /// <summary>The hub is moved along the shaft while the torque acts: wear decides, not yield.</summary>
    public bool Slides { get; set; }
    /// <summary>MPa; 0 = from the yield strength.</summary>
    public double OwnPressure { get; set; }

    /// <summary>How often the torque comes and goes in the whole life. 0 = not checked.</summary>
    public double Cycles { get; set; }
    /// <summary>The torque turns round, instead of only going to zero.</summary>
    public bool Reversing { get; set; }
    public SplineSteel ShaftSteel { get; set; }
    public SplineSteel HubSteel { get; set; }

    public Material ShaftMaterial { get; set; } = new();
    public Material HubMaterial { get; set; } = new();

    // ============ CONSTANTS ============

    /// <summary>Of the yield strength, for a mean pressure. The parallel key calculator uses the same.</summary>
    public const double PressureFactor = 0.9;
    public const double TargetSafety = 1.5;

    /// <summary>
    /// The share of the teeth that carry, as teaching texts on machine elements give it: 0.75 with centring on the
    /// minor diameter, 0.9 on the flanks, 0.75 for involute teeth (0.5 for serrations by DIN 5481).
    /// </summary>
    public double UsualLoadShare => Profile == SplineProfile.StraightSided && Centring == SplineCentring.Flank ? 0.9 : 0.75;

    /// <summary>Profile shift x m of DIN 5480-1 as a multiple of m: the usual range, and the largest exception.</summary>
    public const double ShiftMin = -0.05, ShiftMax = 0.45, ShiftException = 0.879;

    /// <summary>
    /// AGMA 945-A18 Eq. (7), mm: a fixed spline should not be counted longer than this, because shaft and hub
    /// twist against each other. The more torque, the shorter.
    /// </summary>
    public double LongestUsefulLength => 174 * Math.Pow(MeanDiameter, 3.5) / (1000 * Torque);

    /// <summary>Whether the torque cycles are checked: an involute spline and a number of cycles.</summary>
    public bool CountsCycles => IsInvolute && Cycles > 0;
    /// <summary>b_e, mm: the length that the limits for torque cycles count.</summary>
    public double CountedLength => Math.Min(Length, LongestUsefulLength);
    public SplineSteel? ShaftSteelUsed => ShaftSteel == SplineSteel.FromMaterial ? SplineFatigue.SteelOf(ShaftMaterial) : ShaftSteel;
    public SplineSteel? HubSteelUsed => HubSteel == SplineSteel.FromMaterial ? SplineFatigue.SteelOf(HubMaterial) : HubSteel;

    // ============ GEOMETRY (from the inputs, so the drawings can use it before Calculate) ============

    public int Teeth => Profile switch { SplineProfile.StraightSided => StraightTeeth, SplineProfile.Din5480 => DinTeeth, _ => InvoluteTeeth };
    public double Module => Profile switch { SplineProfile.Din5480 => DinModule, SplineProfile.Involute => InvoluteModule, _ => 0 };
    public bool IsInvolute => Profile != SplineProfile.StraightSided;
    /// <summary>Radians; 0 for straight-sided teeth.</summary>
    private double Alpha => Profile switch { SplineProfile.Din5480 => Math.PI / 6, SplineProfile.Involute => PressureAngle * Math.PI / 180, _ => 0 };

    /// <summary>x m of DIN 5480: moves the profile so that it fits the reference diameter. d_B = m z + 2 x m + 1.1 m.</summary>
    public double ProfileShift => (ReferenceDiameter - DinModule * DinTeeth - 1.1 * DinModule) / 2;

    /// <summary>d_a1</summary>
    public double ShaftTip => Profile switch
    {
        SplineProfile.StraightSided => MajorDiameter,
        SplineProfile.Din5480 => DinModule * DinTeeth + 2 * ProfileShift + 0.9 * DinModule,
        _ => OwnShaftTip
    };

    /// <summary>d_f1, the core that carries the torque.</summary>
    public double ShaftRoot => Profile switch
    {
        SplineProfile.StraightSided => MinorDiameter,
        SplineProfile.Din5480 => DinModule * DinTeeth + 2 * ProfileShift - 2 * ShaftDedendum * DinModule,
        _ => OwnShaftRoot
    };

    /// <summary>d_a2</summary>
    public double HubTip => Profile switch
    {
        SplineProfile.StraightSided => MinorDiameter,
        SplineProfile.Din5480 => DinModule * DinTeeth + 2 * ProfileShift - 0.9 * DinModule,
        _ => OwnHubTip
    };

    /// <summary>d_f2, where the ring of the hub begins.</summary>
    public double HubRoot => Profile switch
    {
        SplineProfile.StraightSided => MajorDiameter,
        SplineProfile.Din5480 => DinModule * DinTeeth + 2 * ProfileShift + 2 * HubDedendum * DinModule,
        _ => OwnHubRoot
    };

    /// <summary>d_m, the middle of the height on which the teeth touch.</summary>
    public double MeanDiameter => (ShaftTip + HubTip) / 2;

    /// <summary>The circle on which the tooth thickness is given: m z, or the mean diameter of straight teeth.</summary>
    public double PitchDiameter => IsInvolute ? Module * Teeth : MeanDiameter;
    public double BaseDiameter => PitchDiameter * Math.Cos(Alpha);

    /// <summary>Tooth of the shaft on <see cref="PitchDiameter"/>; the space of the hub there is as wide.</summary>
    public double ShaftTooth => Profile switch
    {
        SplineProfile.StraightSided => KeyWidth,
        SplineProfile.Din5480 => DinModule * Math.PI / 2 + 2 * ProfileShift * Math.Tan(Math.PI / 6),
        _ => OwnToothThickness > 0 ? OwnToothThickness : Math.PI * InvoluteModule / 2
    };

    /// <summary>
    /// Teeth of shaft and hub at <see cref="MeanDiameter"/>, where their shear is taken. The reference circle will not do:
    /// the profile shift of DIN 5480 can put it at the tip of the hub's teeth.
    /// </summary>
    public double ShaftToothMiddle => IsInvolute ? MeanDiameter * HalfAngle(MeanDiameter) : KeyWidth;
    public double HubToothMiddle => Math.PI * MeanDiameter / Teeth - ShaftToothMiddle;

    /// <summary>h: where shaft and hub overlap, on the involute, without the chamfers of both.</summary>
    public double ContactHeight => (ShaftTip - Math.Max(HubTip, IsInvolute ? BaseDiameter : 0)) / 2 - 2 * Chamfer;

    /// <summary>Half the angle a tooth of the shaft takes at a diameter. The space of the hub is the same outline.</summary>
    public double HalfAngle(double diameter)
    {
        if (!IsInvolute) return Math.Asin(Math.Min(1, KeyWidth / diameter));
        double Inv(double a) => Math.Tan(a) - a;
        return ShaftTooth / PitchDiameter + Inv(Alpha) - Inv(Math.Acos(Math.Min(1, BaseDiameter / diameter)));
    }

    /// <summary>The numbers of teeth DIN 5480 allows for d_B and m, by its usual range of the profile shift.</summary>
    public (int From, int To)? DinTeethRange
    {
        get
        {
            if (!(ReferenceDiameter > 0) || !(DinModule > 0) || ReferenceDiameter / DinModule > 1000) return null;
            var most = ReferenceDiameter / DinModule - 1.1;
            var (from, to) = ((int)Math.Ceiling(most - 2 * ShiftMax - 1e-9), (int)Math.Floor(most - 2 * ShiftMin + 1e-9));
            return from <= to && to >= 6 ? (Math.Max(from, 6), to) : null;
        }
    }

    // ============ CALCULATED VALUES ============

    public double DesignTorque { get; private set; }            // K_A T, Nm
    public double TangentialForce { get; private set; }         // at d_m, N
    public double ToothForce { get; private set; }              // on one of the teeth that carry, N
    /// <summary>All flanks together push the hub apart with this, N. 0 for straight-sided teeth.</summary>
    public double SpreadingForce { get; private set; }
    public double Pressure { get; private set; }
    public double AllowablePressure { get; private set; }
    public double ShearShaftTooth { get; private set; }
    public double ShearHubTooth { get; private set; }
    public double ShearCore { get; private set; }
    /// <summary>von Mises in the ring of the hub, at the edge that has more.</summary>
    public double HubStress { get; private set; }
    /// <summary>Whether that edge is the inner one.</summary>
    public bool HubInside { get; private set; }

    public List<SplineCheck> Checks { get; private set; } = new();
    /// <summary>The checks for torque cycles; empty when they are not counted.</summary>
    public List<SplineCycleCheck> CycleChecks { get; private set; } = new();
    public double LifeFactor { get; private set; }              // L_f
    public IEnumerable<SplineCheck> Findings => Checks.Concat(CycleChecks.Select(c => c.Check)).Where(c => c.Level != SplineLevel.Ok);
    /// <summary>What a reader should know that no safety factor says.</summary>
    public List<string> Remarks { get; private set; } = new();

    /// <summary>With every required safety kept, Nm (without K_A).</summary>
    public double LargestTorque { get; private set; }
    /// <summary>Length that the teeth need, mm. Infinite when no length is enough.</summary>
    public double RequiredLength { get; private set; }

    // ============ VALIDATION ============

    public List<string> Validate()
    {
        var m = new List<string>();
        void Positive(double v, string name) { if (!double.IsFinite(v) || v <= 0) m.Add($"{name} must be greater than 0."); }

        switch (Profile)
        {
            case SplineProfile.StraightSided:
                if (StraightTeeth is < 2 or > 60) m.Add("The number of teeth must be between 2 and 60.");
                Positive(MinorDiameter, "The minor diameter d");
                Positive(MajorDiameter, "The major diameter D");
                Positive(KeyWidth, "The tooth width b");
                if (m.Count > 0) break;
                if (MajorDiameter <= MinorDiameter) m.Add("The major diameter D must be larger than the minor diameter d.");
                else if (HalfAngle(MinorDiameter) >= Math.PI / StraightTeeth * 0.98) m.Add($"The teeth leave no room for the teeth of the hub: {StraightTeeth} teeth of {KeyWidth:0.###} mm do not fit on d = {MinorDiameter:0.###} mm.");
                break;

            case SplineProfile.Din5480:
                Positive(ReferenceDiameter, "The reference diameter d_B");
                if (!(DinModule >= 0.5 && DinModule <= 10)) m.Add("DIN 5480 covers modules from 0.5 to 10 mm.");
                if (m.Count > 0) break;
                if (DinTeeth is < 6 or > 82) m.Add("DIN 5480 covers 6 to 82 teeth." + Fitting());
                else if (ProfileShift / DinModule < ShiftMin - 1e-9 || ProfileShift / DinModule > ShiftException + 1e-9)
                    m.Add($"{DinTeeth} teeth of module {DinModule:0.###} do not fit the reference diameter {ReferenceDiameter:0.###} mm." + Fitting());
                if (ShaftDedendum is < 0.45 or > 1 || HubDedendum is < 0.45 or > 1) m.Add("The dedendum must be between 0.45 and 1 times the module.");
                break;

            default:
                if (InvoluteTeeth is < 6 or > 200) m.Add("The number of teeth must be between 6 and 200.");
                Positive(InvoluteModule, "The module m");
                if (!(PressureAngle >= 14.5 && PressureAngle <= 50)) m.Add("The pressure angle must be between 14.5 and 50 degrees.");
                Positive(OwnShaftTip, "The tip diameter of the shaft d_a1");
                Positive(OwnShaftRoot, "The root diameter of the shaft d_f1");
                Positive(OwnHubTip, "The tip diameter of the hub d_a2");
                Positive(OwnHubRoot, "The root diameter of the hub d_f2");
                if (OwnToothThickness < 0 || !double.IsFinite(OwnToothThickness)) m.Add("The tooth thickness cannot be negative.");
                if (m.Count > 0) break;
                if (OwnShaftTip <= OwnHubTip) m.Add("The teeth do not reach into each other: the tip diameter of the shaft d_a1 must be larger than that of the hub d_a2.");
                if (OwnShaftRoot >= OwnHubTip) m.Add("The hub would cut into the shaft: the root diameter d_f1 must be smaller than the tip diameter of the hub d_a2.");
                if (OwnHubRoot <= OwnShaftTip) m.Add("The shaft would cut into the hub: the root diameter d_f2 must be larger than the tip diameter of the shaft d_a1.");
                if (ShaftTooth >= Math.PI * InvoluteModule) m.Add("The tooth thickness must be smaller than the pitch π·m.");
                if (m.Count == 0 && (OwnShaftTip <= BaseDiameter || OwnHubTip > PitchDiameter * 1.5 || OwnShaftTip < PitchDiameter * 0.7))
                    m.Add($"The diameters do not belong to {InvoluteTeeth} teeth of module {InvoluteModule:0.###}: their reference circle is {PitchDiameter:0.##} mm.");
                break;
        }

        if (m.Count == 0 && IsInvolute)
        {
            if (HalfAngle(ShaftTip) <= 0) m.Add("The teeth of the shaft run to a point before they reach their tip diameter.");
            if (Math.PI / Teeth - HalfAngle(Math.Max(HubTip, BaseDiameter)) <= 0) m.Add("The teeth of the hub run to a point before they reach their tip diameter.");
        }

        if (Chamfer < 0 || !double.IsFinite(Chamfer)) m.Add("The chamfer cannot be negative.");
        else if (m.Count == 0 && ContactHeight <= 0) m.Add("Nothing is left of the flanks: the chamfer c is too large for the height of the teeth.");

        Positive(Length, "The length of the spline l");
        if (Bore < 0 || !double.IsFinite(Bore)) m.Add("The bore of the shaft cannot be negative.");
        Positive(HubOutside, "The outside diameter of the hub D_a");
        if (m.Count == 0)
        {
            if (Bore >= ShaftRoot) m.Add($"The bore of the shaft must be smaller than its core of {ShaftRoot:0.##} mm.");
            if (HubOutside <= HubRoot) m.Add($"The outside diameter of the hub must be larger than the root of its teeth, {HubRoot:0.##} mm.");
        }

        Positive(Torque, "The torque T");
        if (!(ApplicationFactor >= 1 && ApplicationFactor <= 10)) m.Add("The application factor K_A must be between 1 and 10.");
        if (!(LoadShare > 0 && LoadShare <= 1)) m.Add("The load share k must be above 0 and not above 1.");
        if (OwnPressure < 0 || !double.IsFinite(OwnPressure)) m.Add("The permissible pressure cannot be negative.");
        else if (Slides && OwnPressure == 0) m.Add("Enter the permissible pressure: for a hub that slides under torque it comes from wear, not from the yield strength.");
        if (!(ShaftMaterial.YieldStrength > 0) || !(HubMaterial.YieldStrength > 0)) m.Add("Both materials need a yield strength.");
        if (!(Cycles >= 0 && Cycles <= 1e12)) m.Add("The number of torque cycles must be between 0 and 10¹².");
        else if (CountsCycles)
        {
            if (ShaftSteelUsed == null) m.Add(NoSteel("shaft", ShaftMaterial));
            if (HubSteelUsed == null) m.Add(NoSteel("hub", HubMaterial));
        }
        return m;

        static string NoSteel(string part, Material material)
            => $"There are no limits for torque cycles for the {part}'s material, {material.Name}: they start with steel of about 160 HB. Choose the hardness of the {part} if it is a hardened steel, or enter 0 torque cycles.";
        string Fitting() => DinTeethRange is { } r ? r.From == r.To ? $" {r.From} teeth fit." : $" {r.From} or {r.To} teeth fit." : " Choose another module.";
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        CalculateForces();
        CalculateStresses();
        CalculateSafetyFactors();
        CalculateCycles();
        CalculateRequiredValues();
        FindRemarks();
    }

    private void CalculateForces()
    {
        DesignTorque = Torque * ApplicationFactor;
        TangentialForce = 2000 * DesignTorque / MeanDiameter;
        ToothForce = TangentialForce / (Teeth * LoadShare);
        // The flank is tilted by alpha on the pitch circle, so the force on it has a part that points outwards.
        SpreadingForce = 2000 * DesignTorque / PitchDiameter * Math.Tan(Alpha);
    }

    private void CalculateStresses()
    {
        Pressure = ToothForce / (ContactHeight * Length);

        ShearShaftTooth = ToothForce / (ShaftToothMiddle * Length);
        ShearHubTooth = ToothForce / (HubToothMiddle * Length);

        ShearCore = Twist(ShaftRoot, ShaftRoot, Bore);

        // The hub as a thick ring outside its teeth: pushed apart by the flanks, and twisted by the whole torque,
        // as it is where the torque leaves the hub at one end.
        double q = SpreadingForce / (Math.PI * HubRoot * Length), i2 = HubRoot * HubRoot, o2 = HubOutside * HubOutside;
        var inside = Mises(q * (o2 + i2) / (o2 - i2), -q, Twist(HubRoot, HubOutside, HubRoot));
        var outside = Mises(2 * q * i2 / (o2 - i2), 0, Twist(HubOutside, HubOutside, HubRoot));
        HubInside = inside >= outside;
        HubStress = Math.Max(inside, outside);

        double Twist(double at, double outer, double inner) => 16000 * DesignTorque * at / (Math.PI * (Math.Pow(outer, 4) - Math.Pow(inner, 4)));
        static double Mises(double hoop, double radial, double shear) => Math.Sqrt(hoop * hoop - hoop * radial + radial * radial + 3 * shear * shear);
    }

    private void CalculateSafetyFactors()
    {
        Checks = new();
        AllowablePressure = OwnPressure > 0 ? OwnPressure : PressureFactor * Math.Min(ShaftMaterial.YieldStrength, HubMaterial.YieldStrength);
        double shaft = ShaftMaterial.YieldStrength / Math.Sqrt(3), hub = HubMaterial.YieldStrength / Math.Sqrt(3);

        // A permissible pressure that somebody has set carries its own margin.
        Add("Pressure on the flanks", "S_p", AllowablePressure / Pressure, OwnPressure > 0 ? 1 : TargetSafety, Slides
            ? "The pressure on the flanks is higher than the hub may have while it slides: make the spline longer or larger."
            : "The pressure on the flanks is too high: make the spline longer or larger, or the softer part stronger.");
        Add("Shear of the shaft's teeth", "S_τ1", shaft / ShearShaftTooth, TargetSafety, "The teeth of the shaft are close to being sheared off: make the spline longer or larger.");
        Add("Shear of the hub's teeth", "S_τ2", hub / ShearHubTooth, TargetSafety, "The teeth of the hub are close to being sheared off: make the spline longer or larger.");
        Add("Torsion of the shaft's core", "S_T", shaft / ShearCore, TargetSafety, Bore > 0
            ? "The core of the shaft is twisted too much: a larger spline, a smaller bore or a stronger steel is needed. A longer hub does not help."
            : "The core of the shaft is twisted too much: a larger spline or a stronger steel is needed. A longer hub does not help.");
        Add("Ring of the hub", "S_H", HubMaterial.YieldStrength / HubStress, TargetSafety, "The hub is too thin outside its teeth: give it a larger outside diameter.");

        void Add(string name, string symbol, double value, double required, string text)
            => Checks.Add(new(name, symbol, value, required, value < 1 ? SplineLevel.Fail : value < required ? SplineLevel.Warn : SplineLevel.Ok, text));
    }

    /// <summary>
    /// AGMA 945-A18, 10.3: Eq. (9), (27), (31) to (33) with K_m = 1 for a fixed hub, and the torsion under the teeth from
    /// Machinery's Handbook. The pitch diameter d of its splines is the middle of the flanks, here d_m. Not included:
    /// the speed, the bending of the shaft's teeth (no limit is given), and the run-out of the teeth.
    /// </summary>
    private void CalculateCycles()
    {
        CycleChecks = new();
        LifeFactor = 0;
        if (!CountsCycles) return;

        LifeFactor = SplineFatigue.LifeFactor(Cycles, Reversing);
        var shaft = SplineFatigue.Limits(ShaftSteelUsed!.Value);
        var hub = SplineFatigue.Limits(HubSteelUsed!.Value);
        double b = CountedLength, tooth = TangentialForce / Teeth;

        // A hub that slides wears; the pressure entered for it is the limit then.
        if (!Slides)
            Add("Pressure on the flanks", "S_pN", "S_c", tooth / (ContactHeight * b), Math.Min(shaft.Pressure, hub.Pressure), "The flanks do not stand the pressure for this many torque cycles: make the spline longer or larger, or the softer part harder.");
        Add("Shear of the shaft's teeth", "S_τ1N", "S_s1", SplineFatigue.LoadSharing * tooth / (ShaftToothMiddle * b), shaft.Shear, "The teeth of the shaft can crack under this many torque cycles: make the spline longer or larger, or the shaft harder.");
        Add("Shear of the hub's teeth", "S_τ2N", "S_s2", SplineFatigue.LoadSharing * tooth / (HubToothMiddle * b), hub.Shear, "The teeth of the hub can crack under this many torque cycles: make the spline longer or larger, or the hub harder.");
        Add("Torsion of the shaft's core", "S_TN", "S_sT", ShearCore, shaft.Shear, "The core of the shaft can crack under this many torque cycles: a larger spline or a harder shaft is needed. A longer hub does not help.");

        var bending = SplineFatigue.LoadSharing * 2000 * DesignTorque / (MeanDiameter * MeanDiameter * b * SplineFatigue.HubFormFactor);
        var hoop = SpreadingForce / (Math.PI * (HubOutside - HubRoot) * b);
        Add("Tension at the root of the hub's teeth", "S_HN", "S_e", bending + hoop, hub.Tension, "The hub can crack at the root of its teeth under this many torque cycles: make the spline longer or larger, or the hub harder or thicker.");

        // The limits hold their own margin, so 1 is enough.
        void Add(string name, string symbol, string stressSymbol, double stress, double limit, string text)
        {
            var value = LifeFactor * limit / stress;
            CycleChecks.Add(new(new(name, symbol, value, 1, value < 1 ? SplineLevel.Fail : SplineLevel.Ok, text), stressSymbol, stress, LifeFactor * limit));
        }
    }

    private void CalculateRequiredValues()
    {
        // Every stress grows in step with the torque; pressure and tooth shear fall in step with the length.
        LargestTorque = Torque * Checks.Min(c => c.Value / c.Required);
        RequiredLength = Length * Checks.Take(3).Max(c => c.Required / c.Value);

        foreach (var c in CycleChecks.Select(k => k.Check))
        {
            if (c.Symbol == "S_TN") { LargestTorque = Math.Min(LargestTorque, Torque * c.Value); continue; }
            // The counted length is min(l, L/T) with L from Eq. (7), so it shrinks as the torque grows.
            var perLength = c.Value * Torque / CountedLength;
            LargestTorque = Math.Min(LargestTorque, Math.Min(perLength * Length, Math.Sqrt(perLength * LongestUsefulLength * Torque)));
            var needed = CountedLength / c.Value;
            RequiredLength = Math.Max(RequiredLength, needed > LongestUsefulLength * (1 + 1e-9) ? double.PositiveInfinity : needed);
        }
        RequiredLength = Math.Ceiling(RequiredLength - 1e-9);
    }

    private void FindRemarks()
    {
        Remarks = new();
        if (Length > LongestUsefulLength)
            Remarks.Add($"The spline is longer than the {LongestUsefulLength:0} mm that AGMA 945 counts for this diameter and torque. Shaft and hub twist against each other, so one end carries more than the mean shown here, and more length does not help.");
        if (CountsCycles && Cycles > SplineFatigue.LastCycles)
            Remarks.Add("The limits for torque cycles are given up to 10 million. Beyond that they are continued on the same line here.");
        if (CountsCycles && Math.Abs(Alpha - Math.PI / 6) > 0.01)
            Remarks.Add("For torque cycles, the bending of the hub's teeth uses a form factor for a pressure angle of 30°. For other angles it is only a rough value.");
        if (Profile == SplineProfile.Din5480 && ProfileShift / DinModule > ShiftMax + 1e-9)
            Remarks.Add($"The profile shift of {ProfileShift / DinModule:0.00} m is above the usual 0.45 m of DIN 5480." + (DinTeethRange is { } r ? $" With {r.To} teeth it would be inside." : ""));
        if (IsInvolute && HubTip < BaseDiameter - 1e-9)
            Remarks.Add("The teeth of the hub reach below the base circle of the shaft's teeth. Only the part above it is counted.");
        if (HubMaterial.ElasticModulus < 180 && !Slides && OwnPressure == 0)
            Remarks.Add("The hub is not steel. The limit taken from its yield strength is a rough one for cast iron and light metal: enter a permissible pressure if you have one.");
    }

    /// <summary>The page's "Load example".</summary>
    public static SplineEngine Example() => new()
    {
        Profile = SplineProfile.Din5480, ReferenceDiameter = 40, DinModule = 1.25, DinTeeth = 30, Length = 35, HubOutside = 65,
        Torque = 1000, ApplicationFactor = 1.25, Cycles = 10_000
    };
}
