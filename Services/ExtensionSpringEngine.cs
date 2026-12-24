namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// Helical extension spring calculation engine based on EN 13906-2
/// </summary>
public class ExtensionSpringEngine
{
    // Input Parameters - Geometry
    public double WireDiameter { get; set; }          // d (mm)
    public double MeanCoilDiameter { get; set; }      // Dm (mm)
    public double BodyLength { get; set; }            // LK (mm) - coil body length
    public double FreeLength { get; set; }            // L0 (mm) - total free length including hooks (calculated)
    public double ActiveCoils { get; set; }           // n (number)
    public string HookType { get; set; } = "German";  // German, English, Raised, Side, DoubleLoop, Threaded
    
    // Hook-specific parameters
    public double RaiseAmount { get; set; }           // For Raised Hook - raise height (mm)
    public double ThreadLength { get; set; }          // For Threaded Insert - thread length (mm)

    // Input Parameters - Material
    public double ShearModulus { get; set; } = 81500; // G (MPa)
    public double ElasticModulus { get; set; } = 206000; // E (MPa)
    public double TensileStrength { get; set; } = 1700; // Rm (MPa)
    /// <summary>
    /// τzul = 0,45·Rm (MPa), EN 13906-2, for the uncorrected stress. Always derived from
    /// the current Rm, so a changed Rm cannot keep the first calculation's limit.
    /// </summary>
    public double AllowableShearStress { get; private set; }
    public string MaterialGrade { get; set; } = "SH";

    // Input Parameters - Loading (deflection-based)
    /// <summary>F0 as entered (N); 0 means "work it out".</summary>
    public double InitialTensionInput { get; set; }
    /// <summary>
    /// How the spring is wound. It decides how much initial tension can be wound in:
    /// more on a winding bench than on an automatic coiler.
    /// </summary>
    public string CoilingMethod { get; set; } = CoilingAutomatic;
    public const string CoilingAutomatic = "Automatic";
    public const string CoilingBench = "WindingBench";
    public double Deflection1Input { get; set; }      // s1 - deflection at position 1 (mm)
    public double Deflection2Input { get; set; }      // s2 - deflection at position 2 (mm)

    // Calculated Values - Geometry
    public double SpringIndex { get; set; }           // w = Dm/d
    public double OuterDiameter { get; set; }         // De (mm)
    public double InnerDiameter { get; set; }         // Di (mm)
    public double CoilPitch { get; set; }             // p (mm) - typically equals d for extension springs
    public double WireLength { get; set; }            // Ld (mm)
    public double SpringMass { get; set; }            // m (g)
    public double HookOpeningInner { get; set; }      // LH inner dimension (mm)
    public double HookLength1 { get; set; }           // First hook length (mm)
    public double HookLength2 { get; set; }           // Second hook length (mm)

    // Calculated Values - Mechanical
    public double SpringRate { get; set; }            // R (N/mm)
    public double SpringRateCalculated { get; set; }  // R from formula
    public double MaxDeflection { get; set; }         // smax (mm)
    public double MaxForce { get; set; }              // Fn (N), the governing limit
    /// <summary>Force the BODY alone allows (N).</summary>
    public double MaxForceBody { get; set; }
    /// <summary>Force the HOOK allows (N). Infinite for a threaded insert.</summary>
    public double MaxForceHook { get; set; }
    /// <summary>"body" or "hook", whichever set the maximum force.</summary>
    public string MaxForceLimitedBy { get; set; } = "";
    public double StrokeLength { get; set; }          // sh = s2 - s1 (mm)
    public double Deflection1 { get; set; }           // s1 at position 1 (mm)
    public double Deflection2 { get; set; }           // s2 at position 2 (mm)
    public double Force1 { get; set; }                // F1 at s1 (N)
    public double Force2 { get; set; }                // F2 at s2 (N)

    // Calculated Values - Lengths
    public double Length1 { get; set; }               // L1 = L0 + s1 (mm)
    public double Length2 { get; set; }               // L2 = L0 + s2 (mm)
    public double MaxLength { get; set; }             // Lmax = L0 + smax (mm)

    // Calculated Values - Initial Tension
    /// <summary>
    /// F0 used in the calculation (N): the entered value, or the achievable one. Kept
    /// apart from the input, because writing it back there froze the first automatic
    /// value and every later run used it, whatever the wire diameter had become.
    /// </summary>
    public double InitialTension { get; private set; }
    /// <summary>F0 that can be wound in, EN 13906-2 Eq. (13) and (14) (N).</summary>
    public double InitialTensionMax { get; private set; }
    public double InitialStress { get; set; }         // τ0 (MPa)

    // Calculated Values - Body Stress. The static check runs on the uncorrected stress.
    /// <summary>k by Bergstraesser, (w + 0,5)/(w - 0,75), for the dynamic stresses only.</summary>
    public double CorrectionFactor { get; private set; }
    public double ShearStress0 { get; set; }          // τ0 at F0 (MPa) - uncorrected
    public double ShearStress1 { get; set; }          // τ1 at F1 (MPa) - uncorrected
    public double ShearStress2 { get; set; }          // τ2 at F2 (MPa) - uncorrected
    public double ShearStressMax { get; set; }        // τn at Fn (MPa) - uncorrected
    public double ShearStress1Corrected { get; set; } // τk1 at F1 (MPa)
    public double ShearStress2Corrected { get; set; } // τk2 at F2 (MPa)
    public double StressRange { get; set; }           // τ2 - τ1 (MPa) - uncorrected
    public double CorrectedStressRange { get; private set; } // τkh (MPa)

    // Calculated Values - Hook Stress
    public double HookBendingStress { get; set; }     // σB (MPa)
    public double HookShearStress { get; set; }       // τH (MPa)
    public double HookStressFactor { get; set; }      // Hook stress concentration
    public double HookRadius { get; set; }            // R1 - hook bend radius (mm)
    /// <summary>Bending moment arm at the body-to-hook section (mm): the loop radius, not R1.</summary>
    public double HookBendingMomentArm { get; set; }
    /// <summary>K1, bending concentration from the loop radius. Never below 1.</summary>
    public double HookBendingFactor { get; set; }
    /// <summary>K2, torsional concentration from the bend radius. Never below 1.</summary>
    public double HookShearFactor { get; set; }

    /// <summary>True when at least one working deflection was given. Without one there is
    /// no load to judge, so the safety factors stay 0 and the page does not show them.</summary>
    public bool HasWorkingPosition => Deflection1Input > 0 || Deflection2Input > 0;
    /// <summary>The larger of F1 and F2 (N), whichever position was entered first.</summary>
    public double WorkingForce { get; private set; }

    // Calculated Values - Safety at the working force
    public double SafetyFactorBody { get; set; }      // νs body
    public double SafetyFactorHook { get; set; }      // νs hook - the lower of the two below
    public double SafetyFactorHookBending { get; set; } // σB against 0.70·Rm
    public double SafetyFactorHookShear { get; set; }   // τH against τzul
    public string HookCriticalMode { get; set; } = ""; // "Bending" or "Shear" - which governs the hook
    public string CriticalLocation { get; set; } = "Body"; // "Body" or "Hook"
    public double CriticalSafetyFactor { get; set; } // The lower of body/hook

    // Calculated Values - Natural Frequency
    public double NaturalFrequency { get; set; }      // fe (Hz)

    // Hook type dimensions and properties
    public static readonly Dictionary<string, HookTypeInfo> HookTypes = new()
    {
        { "German", new HookTypeInfo(0.5, 0.95, 1.0, "German Hook (Full Loop)", "Standard, most common, good general use") },
        { "English", new HookTypeInfo(0.4, 0.85, 0.9, "English Hook (Machine Loop)", "Machine formed, slightly lower stress") },
        { "Raised", new HookTypeInfo(0.6, 1.1, 0.75, "Raised Hook (Elevated)", "Lowest stress concentration, requires raise amount") },
        { "Side", new HookTypeInfo(0.5, 0.7, 1.0, "Side Hook (90° offset)", "Compact, hooks at 90° to each other") },
        { "DoubleLoop", new HookTypeInfo(0.5, 1.0, 0.85, "Double Loop", "Two full loops, high strength connection") },
        { "Threaded", new HookTypeInfo(0.0, 0.0, 0.0, "Threaded Insert", "No hook stress, highest strength, requires thread length") }
    };

    public class HookTypeInfo
    {
        public double R1Factor { get; }
        public double HookLengthFactor { get; }
        /// <summary>
        /// How much of the full loop radius D/2 the bending moment arm actually
        /// is. This used to be a reduction applied to the stress CONCENTRATION,
        /// which let the factor fall below 1 - a bend that relieved stress. The
        /// geometry is where a raised hook earns its lower stress: it brings the
        /// load line closer to the body axis.
        /// </summary>
        public double MomentArmFactor { get; }
        public string DisplayName { get; }
        public string Description { get; }

        public HookTypeInfo(double r1, double hookLen, double momentArm, string name, string desc)
        {
            R1Factor = r1;
            HookLengthFactor = hookLen;
            MomentArmFactor = momentArm;
            DisplayName = name;
            Description = desc;
        }
    }

    // Material properties
    public static readonly Dictionary<string, (double G, double E, double Rm, string Name)> Materials = new()
    {
        { "SH", (81500, 206000, 1700, "EN 10270-1 SH - Patented Spring Steel") },
        { "SL", (81500, 206000, 1400, "EN 10270-1 SL - Patented Spring Steel") },
        { "SM", (81500, 206000, 1550, "EN 10270-1 SM - Patented Spring Steel") },
        { "DH", (81500, 206000, 1900, "EN 10270-1 DH - Patented Spring Steel") },
        { "VDC", (79500, 206000, 1800, "EN 10270-2 VDC - Oil Hardened Steel") },
        { "VDSiCr", (79500, 206000, 1900, "EN 10270-2 VDSiCr - Oil Hardened SiCr") },
        { "1.4310", (73000, 185000, 1600, "EN 10270-3 1.4310 - Stainless Steel") },
        { "1.4568", (75000, 190000, 1900, "EN 10270-3 1.4568 - Stainless Steel") },
        { "CuSn8", (42000, 118000, 700, "EN 12166 CuSn8 - Phosphor Bronze") },
        { "CuBe2", (47000, 131000, 1200, "EN 12166 CuBe2 - Beryllium Copper") },
        { "Inconel", (77000, 214000, 1250, "Inconel X-750 - High Temperature") }
    };

    // Standard wire diameters (mm) - EN 10270-1
    public static readonly double[] StandardWireDiameters = 
    { 
        0.20, 0.22, 0.25, 0.28, 0.30, 0.32, 0.35, 0.40, 0.45, 0.50,
        0.55, 0.60, 0.65, 0.70, 0.80, 0.90, 1.00, 1.10, 1.20, 1.40,
        1.60, 1.80, 2.00, 2.20, 2.50, 2.80, 3.00, 3.20, 3.50, 4.00,
        4.50, 5.00, 5.50, 6.00, 6.50, 7.00, 8.00, 9.00, 10.00, 11.00,
        12.00, 13.00, 14.00, 15.00, 16.00
    };

    public void Calculate()
    {
        CalculateGeometry();
        CalculateInitialTension();
        CalculateSpringRate();
        CalculateWorkingConditions();
        CalculateBodyStresses();
        CalculateHookStresses();
        // After the hook stresses, because the maximum force is whichever of the
        // body and the hook reaches its limit first.
        ApplyHookForceLimit();
        CalculateSafety();
        CalculateNaturalFrequency();
    }

    private void CalculateGeometry()
    {
        // Spring index
        SpringIndex = MeanCoilDiameter / WireDiameter;

        // Diameters
        OuterDiameter = MeanCoilDiameter + WireDiameter;
        InnerDiameter = MeanCoilDiameter - WireDiameter;

        // Extension springs are typically wound with coils touching
        CoilPitch = WireDiameter;

        // Body length (coils touching)
        BodyLength = (ActiveCoils + 1) * WireDiameter;

        // Hook opening (inner dimension)
        HookOpeningInner = MeanCoilDiameter - WireDiameter;

        // Calculate hook lengths based on hook type
        CalculateHookLengths();

        // Free length = Body length + Hook lengths
        FreeLength = BodyLength + HookLength1 + HookLength2;

        // Wire length (body + hooks)
        double bodyWireLength = Math.PI * MeanCoilDiameter * (ActiveCoils + 1);
        double hookWireLength = CalculateHookWireLength();
        WireLength = bodyWireLength + hookWireLength;

        // Spring mass (steel density ~7850 kg/m³)
        double wireVolume = Math.PI * Math.Pow(WireDiameter / 2, 2) * WireLength;
        SpringMass = wireVolume * 7.85e-6 * 1000; // grams
    }

    private void CalculateHookLengths()
    {
        var hookInfo = HookTypes.GetValueOrDefault(HookType, HookTypes["German"]);
        
        if (HookType == "Threaded")
        {
            HookLength1 = ThreadLength > 0 ? ThreadLength : InnerDiameter * 0.8;
            HookLength2 = HookLength1;
        }
        else if (HookType == "Raised")
        {
            double baseHookLength = InnerDiameter * hookInfo.HookLengthFactor;
            double raise = RaiseAmount > 0 ? RaiseAmount : InnerDiameter * 0.3;
            HookLength1 = baseHookLength + raise;
            HookLength2 = HookLength1;
        }
        else
        {
            HookLength1 = InnerDiameter * hookInfo.HookLengthFactor;
            HookLength2 = HookLength1;
        }
    }

    private double CalculateHookWireLength()
    {
        if (HookType == "Threaded")
        {
            return 0;
        }
        
        var hookInfo = HookTypes.GetValueOrDefault(HookType, HookTypes["German"]);
        double hookArcLength = Math.PI * InnerDiameter * hookInfo.R1Factor;
        double straightLength = HookLength1 - (InnerDiameter * hookInfo.R1Factor);
        
        return 2 * (hookArcLength + Math.Max(0, straightLength));
    }

    private void CalculateInitialTension()
    {
        // The initial stress that can be wound in, EN 13906-2 Eq. (13) and (14). It falls
        // with the spring index, because a slack coil cannot be pressed against its
        // neighbour. The equations are given for patented drawn wire and for oil tempered
        // FD wire; for other grades they are an estimate, and the page says so.
        double achievable = CoilingMethod == CoilingBench
            ? (0.135 - 0.00625 * SpringIndex) * TensileStrength
            : (0.075 - 0.00375 * SpringIndex) * TensileStrength;

        // Convert stress to force: F0 = τ0 × π × d³ / (8 × Dm)
        double forceConstant = (Math.PI * Math.Pow(WireDiameter, 3)) / (8 * MeanCoilDiameter);
        InitialTensionMax = Math.Max(achievable, 0) * forceConstant;

        InitialTension = InitialTensionInput > 0 ? InitialTensionInput : InitialTensionMax;

        // Calculate actual initial stress
        InitialStress = InitialTension / forceConstant;
    }

    private void CalculateSpringRate()
    {
        // Spring rate: R = (G × d⁴) / (8 × Dm³ × n)
        SpringRateCalculated = (ShearModulus * Math.Pow(WireDiameter, 4)) / 
                               (8 * Math.Pow(MeanCoilDiameter, 3) * ActiveCoils);

        SpringRate = SpringRateCalculated;

        CorrectionFactor = SpringIndex > 0.75 ? (SpringIndex + 0.5) / (SpringIndex - 0.75) : 1;

        // EN 13906-2: 0,45·Rm for a statically loaded spring, on the UNCORRECTED stress.
        AllowableShearStress = 0.45 * TensileStrength;

        // Maximum force and deflection (theoretical limits)
        // τmax = (8 × F × Dm) / (π × d³) → F = τmax × π × d³ / (8 × Dm)
        double stressConstant = (8 * MeanCoilDiameter) / (Math.PI * Math.Pow(WireDiameter, 3));
        MaxForceBody = AllowableShearStress / stressConstant;
        MaxForce = MaxForceBody;
        MaxForceLimitedBy = "body";
        MaxDeflection = SpringRate > 0 ? Math.Max((MaxForce - InitialTension) / SpringRate, 0) : 0;
        MaxLength = FreeLength + MaxDeflection;
    }

    /// <summary>
    /// The maximum force was taken from the BODY alone, and on this spring the
    /// hook can reach its limit first, so the stated maximum extension was not a
    /// safe one.
    ///
    /// Both hook stresses are linear in the force, so each limit is found by
    /// scaling from the design force the hook stresses were computed at. Runs
    /// after CalculateHookStresses, which needs MaxForce to exist first.
    /// </summary>
    private void ApplyHookForceLimit()
    {
        MaxForceHook = double.PositiveInfinity;
        if (HookType == "Threaded") return;

        double designForce = HasWorkingPosition ? WorkingForce : MaxForceBody;
        if (designForce <= 0) return;

        double allowableBending = 0.70 * TensileStrength;

        if (HookBendingStress > 0)
            MaxForceHook = Math.Min(MaxForceHook, designForce * allowableBending / HookBendingStress);
        if (HookShearStress > 0)
            MaxForceHook = Math.Min(MaxForceHook, designForce * AllowableShearStress / HookShearStress);

        if (MaxForceHook < MaxForce)
        {
            MaxForce = MaxForceHook;
            MaxForceLimitedBy = "hook";
            MaxDeflection = SpringRate > 0 ? (MaxForce - InitialTension) / SpringRate : 0;
            if (MaxDeflection < 0) MaxDeflection = 0;
            MaxLength = FreeLength + MaxDeflection;
        }

        // Without a working position the stresses are shown at the largest force. They were
        // worked out at the force the body allows, which the hook may not reach.
        if (!HasWorkingPosition && MaxForceBody > 0)
        {
            double share = MaxForce / MaxForceBody;
            HookBendingStress *= share;
            HookShearStress *= share;
            ShearStressMax *= share;
        }
    }

    private void CalculateWorkingConditions()
    {
        Deflection1 = Deflection1Input;
        Deflection2 = Deflection2Input;

        if (Deflection1 > 0)
        {
            Force1 = InitialTension + SpringRate * Deflection1;
            Length1 = FreeLength + Deflection1;
        }
        else
        {
            Force1 = InitialTension;
            Length1 = FreeLength;
        }

        if (Deflection2 > 0)
        {
            Force2 = InitialTension + SpringRate * Deflection2;
            Length2 = FreeLength + Deflection2;
        }
        else
        {
            Force2 = Force1;
            Length2 = Length1;
        }

        WorkingForce = Math.Max(Force1, Force2);
        StrokeLength = Math.Abs(Deflection2 - Deflection1);
    }

    private void CalculateBodyStresses()
    {
        // Shear stress formula, uncorrected:
        // τ = (8 × F × Dm) / (π × d³)
        double stressConstant = (8 * MeanCoilDiameter) / (Math.PI * Math.Pow(WireDiameter, 3));

        // Stress at initial tension
        ShearStress0 = stressConstant * InitialTension;

        // Stress at Position 1 (uncorrected)
        if (Deflection1 > 0)
        {
            ShearStress1 = stressConstant * Force1;
        }
        else
        {
            ShearStress1 = stressConstant * InitialTension;
        }

        // Stress at Position 2 (uncorrected)
        if (Deflection2 > 0)
        {
            ShearStress2 = stressConstant * Force2;
        }
        else
        {
            ShearStress2 = ShearStress1;
        }

        // Corrected for the curvature of the wire. Only a dynamic load needs these.
        ShearStress1Corrected = CorrectionFactor * ShearStress1;
        ShearStress2Corrected = CorrectionFactor * ShearStress2;
        CorrectedStressRange = Math.Abs(ShearStress2Corrected - ShearStress1Corrected);

        // Maximum stress (uncorrected)
        ShearStressMax = stressConstant * MaxForce;

        StressRange = Math.Abs(ShearStress2 - ShearStress1);
    }

    private void CalculateHookStresses()
    {
        var hookInfo = HookTypes.GetValueOrDefault(HookType, HookTypes["German"]);
        
        if (HookType == "Threaded")
        {
            HookBendingStress = 0;
            HookShearStress = 0;
            HookStressFactor = 0;
            HookRadius = 0;
            HookBendingMomentArm = 0;
            return;
        }

        // Hook bend radius, at the transition from the body into the hook.
        HookRadius = hookInfo.R1Factor * InnerDiameter / 2;
        if (HookRadius < WireDiameter)
        {
            HookRadius = WireDiameter;
        }

        // ---- Two separate stress concentration factors ----
        //
        // These were one factor, computed from the BEND radius and applied to
        // both the bending and the shear stress, with a per-hook-type reduction
        // multiplier on top. Three things were wrong with that:
        //
        //  * The bending moment arm is the radius of the hook LOOP, not the bend
        //    radius. The load comes in through the middle of the loop, so the
        //    section where the hook meets the body carries M = F·D/2. Using R1
        //    (3,5 mm against 8 mm on the default spring) halved the bending
        //    stress: 298 MPa reported against 575 actual, a hook bending safety
        //    of 3,99 where the real figure is 2,07.
        //  * It also made the model run backwards. A LARGER bend radius came out
        //    as more stress, where in reality a generous bend relieves the stress
        //    concentration.
        //  * The per-type reduction multiplier could take the factor BELOW 1 - a
        //    raised hook gave 0,91 - so the hook came out less stressed than the
        //    plain body, which no bend can do. A bend always concentrates.
        //
        // Bending, at the body-to-hook section, on the loop radius:
        //   K1 = (4 C1² − C1 − 1) / (4 C1 (C1 − 1)),   C1 = D/d
        // Torsion, at the bend itself, on the bend radius:
        //   K2 = (4 C2 − 1) / (4 C2 − 4),              C2 = 2 R1/d
        double c1 = WireDiameter > 0 ? MeanCoilDiameter / WireDiameter : 0;
        HookBendingFactor = c1 > 1.1
            ? (4 * c1 * c1 - c1 - 1) / (4 * c1 * (c1 - 1))
            : 1.5;

        double c2 = WireDiameter > 0 ? 2 * HookRadius / WireDiameter : 0;
        HookShearFactor = c2 > 1.1
            ? (4 * c2 - 1) / (4 * c2 - 4)
            : 1.5;

        // A bend cannot relieve stress, so neither factor may drop below 1.
        // The hook TYPE changes the geometry - a raised hook shortens the bending
        // moment arm, which the arm itself has to express - not the concentration.
        if (HookBendingFactor < 1.0) HookBendingFactor = 1.0;
        if (HookShearFactor < 1.0) HookShearFactor = 1.0;

        // Reported as the governing one of the two, for the single-value row.
        HookStressFactor = Math.Max(HookBendingFactor, HookShearFactor);

        // At the working force, or at the force the body allows when none was given.
        double designForce = HasWorkingPosition ? WorkingForce : MaxForce;

        // Hook bending stress, moment arm D/2 reduced by the hook type: a raised
        // hook brings the load line closer to the body axis, which is the real
        // mechanism behind its lower stress.
        HookBendingMomentArm = MeanCoilDiameter / 2.0 * hookInfo.MomentArmFactor;
        double bendingMoment = (32 * designForce * HookBendingMomentArm) / (Math.PI * Math.Pow(WireDiameter, 3));
        double directStress = (4 * designForce) / (Math.PI * Math.Pow(WireDiameter, 2));
        HookBendingStress = HookBendingFactor * bendingMoment + directStress;

        // Hook shear stress
        HookShearStress = HookShearFactor * (8 * designForce * MeanCoilDiameter) /
                          (Math.PI * Math.Pow(WireDiameter, 3));
    }

    private void CalculateSafety()
    {
        SafetyFactorBody = SafetyFactorHook = SafetyFactorHookBending = SafetyFactorHookShear = 0;
        CriticalSafetyFactor = 0;
        CriticalLocation = "";
        HookCriticalMode = "";
        if (!HasWorkingPosition) return;

        // EN 13906-2 compares the UNCORRECTED stress with 0,45·Rm.
        double bodyStress = Math.Max(ShearStress1, ShearStress2);
        SafetyFactorBody = bodyStress > 0 ? AllowableShearStress / bodyStress : 0;

        // Hook safety factor.
        //
        // This is an extra check, not one of EN 13906-2: the standard has set its limit for
        // the body low enough to cover the bent loops and asks for no separate loop stress.
        // It is common practice all the same, and it is the stricter of the two here, so it
        // stays and governs. The hook is checked in bending at the transition from the body
        // and in torsion in the bend itself.
        if (HookType == "Threaded")
        {
            // A threaded insert has no hook bend to check.
            SafetyFactorHookBending = 999;
            SafetyFactorHookShear = 999;
            SafetyFactorHook = 999;
            HookCriticalMode = "";
        }
        else
        {
            double allowableBendingStress = 0.70 * TensileStrength;

            SafetyFactorHookBending = HookBendingStress > 0
                ? allowableBendingStress / HookBendingStress
                : 999;

            SafetyFactorHookShear = HookShearStress > 0
                ? AllowableShearStress / HookShearStress
                : 999;

            SafetyFactorHook = Math.Min(SafetyFactorHookBending, SafetyFactorHookShear);
            HookCriticalMode = SafetyFactorHookShear < SafetyFactorHookBending ? "Shear" : "Bending";
        }

        // Determine critical location and safety factor
        if (SafetyFactorHook < SafetyFactorBody && SafetyFactorHook < 999)
        {
            CriticalLocation = "Hook";
            CriticalSafetyFactor = SafetyFactorHook;
        }
        else
        {
            CriticalLocation = "Body";
            CriticalSafetyFactor = SafetyFactorBody;
        }
    }

    private void CalculateNaturalFrequency()
    {
        double rho = 7850; // kg/m³
        NaturalFrequency = (WireDiameter / 1000) / 
                          (Math.PI * ActiveCoils * Math.Pow(MeanCoilDiameter / 1000, 2)) * 
                          Math.Sqrt(ShearModulus * 1e6 / (8 * rho));
    }

    /// <summary>True when more initial tension was entered than can be wound in. The
    /// tolerance is the last digit the forces are printed to.</summary>
    public bool InitialTensionTooHigh => InitialTension > InitialTensionMax + 0.05;

    public List<string> Validate()
    {
        var errors = new List<string>();

        if (WireDiameter <= 0)
            errors.Add("Wire diameter must be positive");
        
        if (MeanCoilDiameter <= 0)
            errors.Add("Mean coil diameter must be positive");
        
        if (SpringIndex < 3 || SpringIndex > 20)
            errors.Add($"Spring index {SpringIndex:F1} is outside recommended range (3-20)");
        
        if (ActiveCoils < 3)
            errors.Add("Minimum 3 active coils recommended for extension springs");
        
        if (InitialTensionTooHigh)
            errors.Add($"Initial tension {InitialTension:F1} N is more than the {InitialTensionMax:F1} N that EN 13906-2 gives for {(CoilingMethod == CoilingBench ? "a winding bench" : "an automatic coiler")}. Ask your spring maker before relying on it. ");

        if (InitialTension > MaxForce)
            errors.Add($"Initial tension {InitialTension:F1} N is already above the largest force the spring allows, {MaxForce:F1} N. ");

        double largestDeflection = Math.Max(Deflection1, Deflection2);
        if (largestDeflection > MaxDeflection)
            errors.Add($"Working deflection {largestDeflection:F1} mm exceeds the maximum {MaxDeflection:F1} mm. ");

        if (HasWorkingPosition && CriticalSafetyFactor < 1.0)
            errors.Add($"Safety factor {CriticalSafetyFactor:F2} is below 1.0 - UNSAFE DESIGN. ");

        if (HasWorkingPosition && SafetyFactorHook < 1.2 && HookType != "Threaded")
            errors.Add($"Hook safety factor {SafetyFactorHook:F2} is low - consider Raised Hook or Threaded Insert. ");

        return errors;
    }

    public static double CalculateActiveCoils(double wireDia, double meanDia, double rate, double G)
    {
        return (G * Math.Pow(wireDia, 4)) / (8 * Math.Pow(meanDia, 3) * rate);
    }

    public static double CalculateInitialTensionFromStress(double wireDia, double meanDia, double tau0)
    {
        return tau0 * (Math.PI * Math.Pow(wireDia, 3)) / (8 * meanDia);
    }
}
