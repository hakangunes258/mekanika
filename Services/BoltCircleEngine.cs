using System.Globalization;
using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

public enum BoltCircleLoadCase
{
    /// <summary>The loads stand still.</summary>
    Static,
    /// <summary>All loads go from zero to their value and back.</summary>
    Pulsating,
    /// <summary>All loads change their direction.</summary>
    Reversing,
    /// <summary>The flange turns under a transverse force and a moment that stand still.</summary>
    Rotating
}

public enum BoltCircleLevel { Ok, Warn, Fail }

/// <summary>One bolt of the circle. The angle runs clockwise from the top, as on a clock.</summary>
public record BoltOnCircle(int Number, double Angle, double Axial, double TransverseX, double TransverseY)
{
    public double Transverse => Math.Sqrt(TransverseX * TransverseX + TransverseY * TransverseY);
}

/// <summary>One check. Text is the sentence for the verdict when it does not pass.</summary>
public record BoltCircleCheck(string Name, string Symbol, double Value, double Required, BoltCircleLevel Level, string Text);

/// <summary>
/// Bolts on a circle between two rigid flanges: how torque, transverse force, axial force and bending
/// moment spread over them, and the most loaded bolt by the steps of VDI 2230 Part 1 (2003).
///
/// This is deliberately not a wrapper around <see cref="BoltCalculationEngine"/>. That engine departs
/// from VDI 2230 in several places that wait for a decision (permissible preload with elastic torsion,
/// life exponent), and this one is checked against Example B2 of the
/// guideline. Shared are the bolt data, the engagement rule and the fatigue limit.
/// </summary>
public class BoltCircleEngine
{
    // ============ INPUTS ============

    // Loads
    public double Torque { get; set; }                  // Nm, about the flange axis
    public double TransverseForce { get; set; }         // N, downwards
    public double AxialForce { get; set; }              // N, pulls the flanges apart
    public double BendingMoment { get; set; }           // Nm, pulls at the top
    public BoltCircleLoadCase LoadCase { get; set; } = BoltCircleLoadCase.Static;
    public double Cycles { get; set; } = 2e6;

    // Flange
    public int BoltCount { get; set; } = 8;
    public double PitchCircle { get; set; }             // D_t, mm
    public double FirstBoltAngle { get; set; }          // degrees, clockwise from the top
    public double InterfaceInner { get; set; }          // D_i, mm; 0 = full face
    public double InterfaceOuter { get; set; }          // D_a, mm
    public double Thickness1 { get; set; }              // h1, under the head, mm
    public double Thickness2 { get; set; }              // h2, under the nut or tapped, mm
    public Material Material1 { get; set; } = new();
    public Material Material2 { get; set; } = new();
    /// <summary>Limiting surface pressure under the head and under the nut, MPa.</summary>
    public double LimitPressure1 { get; set; }
    public double LimitPressure2 { get; set; }

    // Bolt
    public string BoltStandard { get; set; } = "hex";   // "hex" or "socket"
    public string BoltSize { get; set; } = "M12";
    public string StrengthClass { get; set; } = "8.8";
    public double BoltYield { get; set; } = 640;        // R_p0.2, MPa
    public double HoleDiameter { get; set; } = 13.5;    // d_h, mm
    public double HoleChamfer { get; set; }             // d_ha, mm; 0 = none
    public double ShankLength { get; set; }             // l1, unthreaded length inside the grip, mm
    public bool Tapped { get; set; }
    public double Engagement { get; set; }              // m, thread engaged in flange 2, mm

    // Friction and tightening
    public double FrictionInterface { get; set; } = 0.15;
    public double FrictionThread { get; set; } = 0.12;
    public double FrictionHead { get; set; } = 0.12;
    public double TighteningFactor { get; set; } = 1.7; // alpha_A
    public double YieldUtilisation { get; set; } = 0.9; // nu
    /// <summary>0 = tighten to the permissible preload.</summary>
    public double OwnTorque { get; set; }               // Nm
    public double Embedding { get; set; } = 11;         // f_Z, µm
    public double LoadIntroduction { get; set; } = 0.5; // n
    public double ResidualClamp { get; set; }           // N per bolt, for example for a seal

    /// <summary>Own bearing diameter, only for reproducing a published example; 0 = from the bolt.</summary>
    public double OwnBearingDiameter { get; set; }

    public const double SteelModulus = 205000;          // MPa, the value VDI 2230 uses

    // ============ RESULTS ============

    public BoltDimension Bolt { get; private set; } = new();
    public double BearingDiameter { get; private set; }     // d_w
    public double StressArea { get; private set; }          // A_S
    public double StressDiameter { get; private set; }      // d_S
    public double ClampLength { get; private set; }         // l_K
    public double Spacing { get; private set; }             // chord between two bolts

    public List<BoltOnCircle> Bolts { get; private set; } = new();
    /// <summary>The bolt with the smallest safety against slipping, null when they are all alike.</summary>
    public int? SlipsFirst { get; private set; }
    public double TorqueShare { get; private set; }         // N, tangential on every bolt
    public double TransverseShare { get; private set; }     // N
    public double AxialShare { get; private set; }          // N
    public double MomentShare { get; private set; }         // N, on the bolt furthest from the middle
    public double MaxAxial { get; private set; }
    public double MaxTransverse { get; private set; }
    public int AxialBolt { get; private set; }
    public int TransverseBolt { get; private set; }

    public double BoltResilience { get; private set; }      // delta_S, mm/N
    public double PlateResilience { get; private set; }     // delta_P, mm/N
    public double ConeTangent { get; private set; }
    public double SubstituteDiameter { get; private set; }  // D_A
    public double LimitDiameter { get; private set; }       // D_A,Gr
    public double LoadFactor { get; private set; }          // Phi_n
    public double AdditionalBoltForce { get; private set; } // F_SA of the most pulled bolt

    public double PermissiblePreload { get; private set; }  // F_M,zul
    public double AssemblyPreload { get; private set; }     // F_M, the largest that tightening gives
    public double MinimumPreload { get; private set; }      // F_M/alpha_A - F_Z
    public double EmbeddingLoss { get; private set; }       // F_Z
    public double TighteningTorque { get; private set; }    // Nm
    public double ClampForSlip { get; private set; }        // F_KQ of the bolt that needs the most
    public double UnloadingAtEdge { get; private set; }     // N per bolt, at the outer edge of the joint
    public double RequiredMinimum { get; private set; }     // F_M,min
    public double RequiredMaximum { get; private set; }     // alpha_A F_M,min

    public double WorkingStress { get; private set; }       // sigma_red,B
    public double AssemblyStress { get; private set; }      // sigma_red,M
    public double StressAmplitude { get; private set; }
    public double FatigueLimit { get; private set; }
    public double Pressure1 { get; private set; }
    public double Pressure2 { get; private set; }
    public double ShearIfSlipping { get; private set; }
    public double ShearYield { get; private set; }
    public double RequiredEngagement { get; private set; }

    public List<BoltCircleCheck> Checks { get; private set; } = new();
    public IEnumerable<BoltCircleCheck> Findings => Checks.Where(c => c.Level != BoltCircleLevel.Ok);

    public bool HasAxialLoad => AxialForce > 0 || BendingMoment > 0;
    public bool HasTransverseLoad => Torque > 0 || TransverseForce > 0;
    /// <summary>VDI 2230 asks for 1.2, and for 1.8 where the slipping load alternates.</summary>
    public double RequiredSlipSafety => LoadCase == BoltCircleLoadCase.Reversing
        || LoadCase == BoltCircleLoadCase.Rotating && TransverseForce > 0 ? 1.8 : 1.2;

    public BoltDimension? FindBolt()
        => (BoltStandard == "socket" ? BoltService.SocketHeadBolts : BoltService.MetricBolts).FirstOrDefault(b => b.Size == BoltSize);

    /// <summary>The width a head needs beside its neighbours: across the corners, or the round head.</summary>
    private double HeadWidth(BoltDimension b) => BoltStandard == "socket" ? b.dk : b.e;

    // ============ CHECKING THE INPUTS ============

    public List<string> Validate()
    {
        var m = new List<string>();
        void Need(bool ok, string text) { if (!ok) m.Add(text); }
        static bool Finite(double v) => double.IsFinite(v);

        var loads = new[] { Torque, TransverseForce, AxialForce, BendingMoment };
        Need(loads.All(v => Finite(v) && v >= 0), "Loads cannot be negative. Enter their size; the drawing shows their direction.");
        Need(loads.Any(v => v > 0) || ResidualClamp > 0, "Enter at least one load.");
        Need(BoltCount is >= 2 and <= 100, "The number of bolts must be between 2 and 100.");
        Need(BendingMoment <= 0 || BoltCount >= 3, "A bending moment needs at least three bolts on the circle.");

        var bolt = FindBolt();
        if (bolt == null) { m.Add($"{BoltSize} is not listed for this head. Choose another size."); return m; }

        Need(PitchCircle > 0 && Finite(PitchCircle), "Enter the pitch circle diameter D_t.");
        Need(InterfaceOuter > 0 && Finite(InterfaceOuter), "Enter the outer diameter of the joint face D_a.");
        Need(InterfaceInner >= 0 && Finite(InterfaceInner), "The inner diameter of the joint face D_i cannot be negative.");
        Need(Thickness1 > 0 && Finite(Thickness1), "Enter the thickness of flange 1.");
        Need(Thickness2 > 0 && Finite(Thickness2), "Enter the thickness of flange 2.");
        Need(HoleDiameter > bolt.d && Finite(HoleDiameter), $"The hole must be larger than the bolt ({N(bolt.d)} mm).");
        double dw = OwnBearingDiameter > 0 ? OwnBearingDiameter : bolt.dw;
        Need(Math.Max(HoleDiameter, HoleChamfer) < dw, $"The hole with its chamfer must be smaller than the bearing face of the head ({N(dw)} mm).");
        Need(HoleChamfer == 0 || HoleChamfer >= HoleDiameter, "The chamfer cannot be smaller than the hole. Leave it 0 for none.");

        if (PitchCircle > 0 && InterfaceOuter > 0)
        {
            double head = HeadWidth(bolt);
            Need(InterfaceInner < InterfaceOuter, "D_i must be smaller than D_a.");
            Need(PitchCircle + dw <= InterfaceOuter, $"The bolt heads stand over the outer edge. D_a must be at least {N(PitchCircle + dw)} mm for this pitch circle.");
            Need(PitchCircle - dw >= InterfaceInner, $"The bolt heads stand over the inner edge. D_i can be {N(PitchCircle - dw)} mm at most for this pitch circle.");
            double chord = PitchCircle * Math.Sin(Math.PI / Math.Max(BoltCount, 2));
            Need(chord >= head, $"The heads of neighbouring bolts overlap: they stand {N(chord)} mm apart and are {N(head)} mm wide. Use fewer bolts, a smaller size or a larger pitch circle.");
        }

        double grip = Tapped ? Thickness1 : Thickness1 + Thickness2;
        Need(ShankLength >= 0 && ShankLength <= grip, $"The unthreaded shank inside the grip must be between 0 and the grip length ({N(grip)} mm).");
        if (Tapped)
        {
            Need(Engagement > 0, "Enter how deep the thread is engaged in flange 2.");
            Need(Engagement <= Thickness2, $"The thread cannot be engaged deeper than flange 2 is thick ({N(Thickness2)} mm).");
        }

        Need(BoltYield > 0 && Finite(BoltYield), "Enter the yield strength of the bolt.");
        Need(Material1.ElasticModulus > 0 && Material2.ElasticModulus > 0, "Choose a material for both flanges.");
        Need(LimitPressure1 > 0, "Enter the limiting surface pressure of flange 1.");
        Need(Tapped || LimitPressure2 > 0, "Enter the limiting surface pressure of flange 2.");
        Need(!HasTransverseLoad || FrictionInterface is > 0 and <= 1, "The friction between the flanges must be above 0 and at most 1.");
        Need(FrictionThread is > 0 and <= 1 && FrictionHead is > 0 and <= 1, "The friction in the thread and under the head must be above 0 and at most 1.");
        Need(TighteningFactor is >= 1 and <= 5, "The tightening factor α_A must be between 1 and 5.");
        Need(YieldUtilisation is > 0 and <= 1, "The use of the yield strength must be above 0 and at most 100 %.");
        Need(OwnTorque >= 0 && Finite(OwnTorque), "The tightening torque cannot be negative. Leave it 0 to tighten to the permissible preload.");
        Need(Embedding >= 0 && Finite(Embedding), "The embedding cannot be negative.");
        Need(LoadIntroduction is >= 0 and <= 1, "The load introduction factor n must be between 0 and 1.");
        Need(ResidualClamp >= 0 && Finite(ResidualClamp), "The clamp force that must remain cannot be negative.");
        Need(LoadCase == BoltCircleLoadCase.Static || Cycles >= 1e4 && Finite(Cycles), "The number of load cycles must be at least 10 000: the fatigue rule does not go lower.");
        return m;
    }

    // ============ CALCULATION ============

    public void Calculate()
    {
        CalculateGeometry();
        CalculateLoads();
        CalculateResilience();
        CalculatePreload();
        CalculateStresses();
        CollectChecks();
    }

    private void CalculateGeometry()
    {
        Bolt = FindBolt() ?? new BoltDimension();
        BearingDiameter = OwnBearingDiameter > 0 ? OwnBearingDiameter : Bolt.dw;
        StressDiameter = (Bolt.d2_coarse + Bolt.d3_coarse) / 2;
        StressArea = Math.PI / 4 * StressDiameter * StressDiameter;
        ClampLength = Tapped ? Thickness1 : Thickness1 + Thickness2;
        Spacing = PitchCircle * Math.Sin(Math.PI / BoltCount);
    }

    /// <summary>
    /// Rigid flanges on equal bolts: the torque and the transverse force go equally to all of them,
    /// the moment in proportion to the distance from the middle, F = M y / Σy² with Σy² = i D_t²/8.
    /// </summary>
    private void CalculateLoads()
    {
        TorqueShare = 2 * Torque * 1000 / (BoltCount * PitchCircle);
        TransverseShare = TransverseForce / BoltCount;
        AxialShare = AxialForce / BoltCount;
        MomentShare = 4 * BendingMoment * 1000 / (BoltCount * PitchCircle);

        Bolts = Enumerable.Range(0, BoltCount).Select(k =>
        {
            double a = FirstBoltAngle + 360.0 * k / BoltCount;
            a = (a % 360 + 360) % 360;
            double r = a * Math.PI / 180;
            // Seen from the front, x to the right and y down: a clockwise torque moves the top to the right.
            return new BoltOnCircle(k + 1, a, AxialShare + MomentShare * Math.Cos(r),
                TorqueShare * Math.Cos(r), TorqueShare * Math.Sin(r) + TransverseShare);
        }).ToList();

        var pulled = Bolts.MaxBy(b => Pull(b))!;
        var pushed = Bolts.MaxBy(b => b.Transverse)!;
        (AxialBolt, TransverseBolt) = (pulled.Number, pushed.Number);
        // On a turning flange every bolt comes to the worst place.
        MaxAxial = LoadCase == BoltCircleLoadCase.Rotating ? AxialShare + MomentShare : Pull(pulled);
        MaxTransverse = LoadCase == BoltCircleLoadCase.Rotating ? TorqueShare + TransverseShare : pushed.Transverse;
    }

    /// <summary>The largest pull the bolt sees. When the loads reverse, the pushed side is pulled as well.</summary>
    private double Pull(BoltOnCircle b) => LoadCase == BoltCircleLoadCase.Reversing ? Math.Abs(b.Axial) : Math.Max(b.Axial, 0);

    /// <summary>VDI 2230 Section 5.1.1 and 5.1.2: substitutional lengths of the bolt, cones and sleeve in the parts.</summary>
    private void CalculateResilience()
    {
        double d = Bolt.d, an = Math.PI / 4 * d * d, ad3 = Math.PI / 4 * Bolt.d3_coarse * Bolt.d3_coarse;
        double e2 = Material2.ElasticModulus * 1000;
        double head = (BoltStandard == "socket" ? 0.4 : 0.5) * d / an;
        double nut = Tapped ? 0.33 * d / (an * e2) : 0.4 * d / (an * SteelModulus);
        BoltResilience = (head + ShankLength / an + (ClampLength - ShankLength) / ad3 + 0.5 * d / ad3) / SteelModulus + nut;

        double t = Math.PI * PitchCircle / BoltCount;
        SubstituteDiameter = ((InterfaceOuter - InterfaceInner) / 2 + 2 * t - HoleDiameter) / 2;
        SubstituteDiameter = Math.Max(SubstituteDiameter, BearingDiameter);
        double w = Tapped ? 2 : 1, beta = ClampLength / BearingDiameter, y = SubstituteDiameter / BearingDiameter;
        ConeTangent = Tapped
            ? 0.348 + 0.013 * Math.Log(beta) + 0.193 * Math.Log(y)
            : 0.362 + 0.032 * Math.Log(beta / 2) + 0.153 * Math.Log(y);
        LimitDiameter = BearingDiameter + w * ClampLength * ConeTangent;

        // The cone opens from the head (and from the nut) until it meets the other one or D_A.
        PlateResilience = Tapped ? Piece(0, ClampLength, Material1) : Part(Thickness1, Material1) + Part(Thickness2, Material2);

        // The two cones meet in the middle of the grip, so the thicker flange carries part of the other one.
        double Part(double thickness, Material m)
            => Piece(0, Math.Min(thickness, ClampLength / 2), m) + Piece(ClampLength - thickness, ClampLength / 2, m);
    }

    /// <summary>∫ dz / (E A) of the widening body between two depths below its bearing face.</summary>
    private double Piece(double from, double to, Material material)
    {
        if (to <= from) return 0;
        double e = material.ElasticModulus * 1000;
        double dw = BearingDiameter, dh = HoleDiameter, reach = (SubstituteDiameter - dw) / (2 * ConeTangent), sum = 0;
        double coneEnd = Math.Min(to, reach);
        if (coneEnd > from)
        {
            double a = dw + 2 * from * ConeTangent, b = dw + 2 * coneEnd * ConeTangent;
            sum += Math.Log((b - dh) * (a + dh) / ((b + dh) * (a - dh))) / (e * Math.PI * dh * ConeTangent);
        }
        double start = Math.Max(from, Math.Max(reach, 0));
        if (to > start) sum += 4 * (to - start) / (e * Math.PI * (SubstituteDiameter * SubstituteDiameter - dh * dh));
        return sum;
    }

    private void CalculatePreload()
    {
        double d2 = Bolt.d2_coarse, p = Bolt.P_coarse, d0 = StressDiameter;
        double inner = Math.Max(HoleDiameter, HoleChamfer), dkm = (BearingDiameter + inner) / 2;

        // Eq. (5.5/7): the torsion of tightening counted as fully plastic.
        double thread = p / (Math.PI * d2) + 1.155 * FrictionThread;
        double torsion = 1.5 * d2 / d0 * thread;
        PermissiblePreload = YieldUtilisation * BoltYield / Math.Sqrt(1 + 3 * torsion * torsion) * StressArea;

        double arm = 0.16 * p + 0.58 * d2 * FrictionThread + dkm / 2 * FrictionHead;
        AssemblyPreload = OwnTorque > 0 ? OwnTorque * 1000 / arm : PermissiblePreload;
        TighteningTorque = AssemblyPreload * arm / 1000;
        AssemblyStress = AssemblyPreload / StressArea * Math.Sqrt(1 + 3 * torsion * torsion);

        LoadFactor = LoadIntroduction * PlateResilience / (BoltResilience + PlateResilience);
        AdditionalBoltForce = LoadFactor * MaxAxial;
        EmbeddingLoss = Embedding / 1000 / (BoltResilience + PlateResilience);
        MinimumPreload = AssemblyPreload / TighteningFactor - EmbeddingLoss;

        // Slip: every bolt with its own pull and its own transverse force. A bolt on the pressed side
        // gets no credit for it.
        ClampForSlip = MaxTransverse / FrictionInterface;
        double slipNeed = LoadCase == BoltCircleLoadCase.Rotating
            ? ClampForSlip + (1 - LoadFactor) * MaxAxial
            : Bolts.Max(b => b.Transverse / FrictionInterface + (1 - LoadFactor) * Pull(b));
        // Opening starts at the outer edge, where the pressure from the moment is lowest.
        double da = InterfaceOuter, di = InterfaceInner;
        UnloadingAtEdge = (1 - LoadFactor) * (AxialShare + 8 * BendingMoment * 1000 * da / (BoltCount * (da * da + di * di)));
        double residualNeed = ResidualClamp + (1 - LoadFactor) * MaxAxial;
        RequiredMinimum = Math.Max(HasTransverseLoad ? slipNeed : 0, Math.Max(UnloadingAtEdge, residualNeed)) + EmbeddingLoss;
        RequiredMaximum = TighteningFactor * RequiredMinimum;
    }

    private void CalculateStresses()
    {
        double d2 = Bolt.d2_coarse, d0 = StressDiameter;
        double axial = (AssemblyPreload + AdditionalBoltForce) / StressArea;
        double tau = AssemblyPreload * d2 / 2 * (Bolt.P_coarse / (Math.PI * d2) + 1.155 * FrictionThread) / (Math.PI / 16 * d0 * d0 * d0);
        WorkingStress = Math.Sqrt(axial * axial + 3 * 0.25 * tau * tau);

        // Only the part of the pull that changes: on a turning flange the axial force stands still.
        StressAmplitude = LoadCase switch
        {
            BoltCircleLoadCase.Pulsating => LoadFactor * MaxAxial / (2 * StressArea),
            BoltCircleLoadCase.Reversing => LoadFactor * MaxAxial / StressArea,
            BoltCircleLoadCase.Rotating => LoadFactor * MomentShare / StressArea,
            _ => 0
        };
        FatigueLimit = BoltCalculationEngine.EnduranceLimit(Bolt.d);
        if (Cycles < 2e6) FatigueLimit *= Math.Cbrt(2e6 / Cycles);

        double inner = Math.Max(HoleDiameter, HoleChamfer);
        double Area(double dw) => Math.PI / 4 * (dw * dw - inner * inner);
        double force = AssemblyPreload + AdditionalBoltForce;
        double nutFace = OwnBearingDiameter > 0 ? OwnBearingDiameter : Bolt.dw_nut;
        Pressure1 = force / Area(BearingDiameter);
        Pressure2 = Tapped ? 0 : nutFace > inner ? force / Area(nutFace) : double.PositiveInfinity;

        ShearIfSlipping = MaxTransverse / StressArea;
        ShearYield = BoltYield / Math.Sqrt(3);
        RequiredEngagement = Tapped ? BoltCalculationEngine.MinEngagementFactor(Material2.Name, out _) * Bolt.d : 0;
    }

    private void CollectChecks()
    {
        var list = new List<BoltCircleCheck>();
        void Add(string name, string symbol, double value, double fail, double enough, string text)
        {
            // Two numbers that print the same are the same.
            double shown = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            var level = shown < fail ? BoltCircleLevel.Fail : shown < enough ? BoltCircleLevel.Warn : BoltCircleLevel.Ok;
            list.Add(new(name, symbol, Math.Max(shown, 0), enough, level, text));
        }

        SlipsFirst = null;
        if (HasTransverseLoad)
        {
            // On a turning flange every bolt comes through the worst place, otherwise one of them slips first.
            var each = LoadCase == BoltCircleLoadCase.Rotating
                ? new List<double> { (MinimumPreload - (1 - LoadFactor) * MaxAxial) / ClampForSlip }
                : Bolts.Where(b => b.Transverse > 1e-9).Select(b => (MinimumPreload - (1 - LoadFactor) * Pull(b)) * FrictionInterface / b.Transverse).ToList();
            double s = each.DefaultIfEmpty(double.PositiveInfinity).Min();
            SlipsFirst = each.Count > 1 && each.Max() - s > 1e-6 * Math.Abs(s)
                ? Bolts.Where(b => b.Transverse > 1e-9).ElementAt(each.IndexOf(s)).Number : null;
            if (double.IsFinite(s))
                Add("Slipping between the flanges" + (SlipsFirst is { } first ? $", first at bolt {first}" : ""), "S_G", s, 1, RequiredSlipSafety,
                    "The clamp force does not hold the transverse load by friction with enough margin: use more or larger bolts, a larger pitch circle, or a face with more friction.");
        }
        if (HasAxialLoad)
            Add("Opening of the joint at its edge", "S_O", UnloadingAtEdge > 0 ? MinimumPreload / UnloadingAtEdge : 0, 1, 1.2,
                "The joint opens at its outer edge or is close to it. The calculation holds only for a closed joint: raise the preload or use more bolts.");
        if (ResidualClamp > 0)
            Add("Clamp force that remains", "S_K", (MinimumPreload - (1 - LoadFactor) * MaxAxial) / ResidualClamp, 1, 1,
                "Less clamp force remains than you asked for: raise the preload or use more bolts.");
        if (OwnTorque > 0)
            Add("Preload against the permissible one", "S_M", PermissiblePreload / AssemblyPreload, 1, 1,
                $"The tightening torque stresses the bolt beyond {N(YieldUtilisation * 100)} % of its yield strength: use {N(PermissibleTorque)} Nm at most.");
        Add("Yield of the bolt in service", "S_F", BoltYield / WorkingStress, 1, 1,
            "The bolt yields in service: use a higher strength class, more bolts, or a lower preload.");
        if (LoadCase != BoltCircleLoadCase.Static && StressAmplitude > 0)
            Add("Fatigue of the bolt", "S_D", FatigueLimit / StressAmplitude, 1, 1.2,
                "The alternating stress in the thread is too high: use more bolts, or slender bolts with a longer grip.");
        Add("Pressure under the head", "S_p1", LimitPressure1 / Pressure1, 1, 1,
            "The head presses into flange 1: use a washer, a flange head or a stronger material.");
        if (!Tapped)
            Add("Pressure under the nut", "S_p2", LimitPressure2 / Pressure2, 1, 1,
                "The nut presses into flange 2: use a washer, a flange nut or a stronger material.");
        else
            Add("Thread engagement", "S_m", Engagement / RequiredEngagement, 1, 1,
                $"The thread is not engaged deep enough in flange 2: {N(RequiredEngagement)} mm are needed.");
        Checks = list;
    }

    /// <summary>The torque that gives the permissible preload, Nm.</summary>
    public double PermissibleTorque => AssemblyPreload > 0 ? TighteningTorque * PermissiblePreload / AssemblyPreload : 0;

    public bool Passes => Checks.Count > 0 && Checks.All(c => c.Level == BoltCircleLevel.Ok);

    /// <summary>
    /// The smallest listed size of this strength class with which every check passes, tightened to its
    /// permissible preload, with a medium hole. Null when none fits on this circle.
    /// </summary>
    public string? SmallestSize()
    {
        foreach (var b in (BoltStandard == "socket" ? BoltService.SocketHeadBolts : BoltService.MetricBolts).OrderBy(b => b.d))
        {
            var trial = (BoltCircleEngine)MemberwiseClone();
            trial.BoltSize = b.Size;
            trial.HoleDiameter = BoltService.GetHoleClearance(b.Size);
            trial.HoleChamfer = trial.OwnTorque = trial.OwnBearingDiameter = 0;
            if (trial.HoleDiameter <= 0 || trial.Validate().Count > 0) continue;
            trial.Calculate();
            if (trial.Passes) return b.Size;
        }
        return null;
    }

    /// <summary>A coupling flange with torque, some transverse force and a bending moment.</summary>
    public static BoltCircleEngine Example() => new()
    {
        Torque = 1400, TransverseForce = 2000, AxialForce = 10000, BendingMoment = 600,
        LoadCase = BoltCircleLoadCase.Pulsating, Cycles = 2e6,
        BoltCount = 8, PitchCircle = 160, InterfaceInner = 100, InterfaceOuter = 200,
        Thickness1 = 20, Thickness2 = 20, BoltSize = "M12", StrengthClass = "8.8", BoltYield = 640,
        HoleDiameter = 13.5, ShankLength = 15
    };

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
