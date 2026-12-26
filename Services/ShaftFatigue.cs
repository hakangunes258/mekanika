namespace MechanicalCalculatorWeb.Services;

public enum ShaftSurface { Ground, Machined, HotRolled, Forged }

/// <summary>
/// The strength side of the shaft calculator, after Shigley's Mechanical Engineering Design:
/// the Marin endurance limit, the notch factors, and the distortion energy fatigue criteria.
///
/// Every constant here was read off a published source, not recalled (Dec 2026):
///   - surface factor: Table 6-2 of the 11th edition. The 8th to 10th editions carry an older
///     fit (machined 4.51 / -0.265), which gives a few per cent more endurance;
///   - size factor, reliability factors, criteria: Chapters 6 and 7;
///   - Neuber constant: Eqs. 6-35a and b (kpsi and inch; converted, see <see cref="NeuberRoot"/>);
///   - transverse hole: fits to Table A-16, see <see cref="TransverseHole"/>;
///   - shoulder fillet: Pilkey, Formulas for Stress, Strain, and Structural Matrices, the
///     equation form of Peterson's charts.
/// The scheme is used whole. DIN 743 splits the same influences differently, so a factor from
/// one does not belong in the other.
/// </summary>
public static class ShaftFatigue
{
    /// <summary>The range of tensile strength the notch sensitivity fits were made for, MPa.</summary>
    public const double NeuberMinSut = 340, NeuberMaxSut = 1700;

    /// <summary>Largest diameter the size factor equation covers, mm.</summary>
    public const double SizeFactorMaxDiameter = 254;

    /// <summary>Largest h/r of the fillet equations.</summary>
    public const double FilletMaxRatio = 20;

    /// <summary>Largest h/r for which the torsion equation itself is stated.</summary>
    public const double FilletTorsionMaxRatio = 4;

    // ============ ENDURANCE LIMIT ============

    /// <summary>Rotating-beam endurance limit of steel: 0.5 Sut, no more than 700 MPa.</summary>
    public static double SpecimenEnduranceLimit(double sut) => sut <= 1400 ? 0.5 * sut : 700;

    /// <summary>Surface factor k_a = a * Sut^b, Sut in MPa, never above 1.</summary>
    public static double SurfaceFactor(ShaftSurface surface, double sut)
    {
        var (a, b) = surface switch
        {
            ShaftSurface.Ground => (1.38, -0.067),
            ShaftSurface.HotRolled => (38.6, -0.650),
            ShaftSurface.Forged => (54.9, -0.758),
            _ => (3.04, -0.217)
        };
        return Math.Min(1, a * Math.Pow(sut, b));
    }

    /// <summary>
    /// Size factor for rotating bending and torsion, d in mm. The equation passes 1 at the
    /// 7.62 mm of the test specimen and is held there below it.
    /// </summary>
    public static double SizeFactor(double d)
        => Math.Min(1, d <= 51 ? 1.24 * Math.Pow(d, -0.107) : 1.51 * Math.Pow(d, -0.157));

    /// <summary>Reliability in per cent and its factor k_e, for 8 % standard deviation of the endurance limit.</summary>
    public static readonly (double Percent, double Factor)[] Reliabilities =
    {
        (50, 1.000), (90, 0.897), (95, 0.868), (99, 0.814), (99.9, 0.753), (99.99, 0.702)
    };

    public static double ReliabilityFactor(double percent)
        => Reliabilities.OrderBy(r => Math.Abs(r.Percent - percent)).First().Factor;

    // ============ NOTCHES ============

    /// <summary>
    /// Square root of the Neuber constant in sqrt(mm). The published fit takes Sut in kpsi and
    /// returns sqrt(in). Outside its range the nearer end is used.
    /// </summary>
    public static double NeuberRoot(double sutMpa, bool torsion)
    {
        double s = Math.Clamp(sutMpa, NeuberMinSut, NeuberMaxSut) / 6.894757;
        double root = torsion
            ? 0.190 - 2.51e-3 * s + 1.35e-5 * s * s - 2.67e-8 * s * s * s
            : 0.246 - 3.08e-3 * s + 1.51e-5 * s * s - 2.67e-8 * s * s * s;
        return Math.Max(0, root) * Math.Sqrt(25.4);
    }

    /// <summary>Notch sensitivity q = 1 / (1 + sqrt(a)/sqrt(r)). Without a radius q = 1, so K_f = K_t.</summary>
    public static double NotchSensitivity(double sutMpa, double radius, bool torsion)
        => radius > 0 ? 1 / (1 + NeuberRoot(sutMpa, torsion) / Math.Sqrt(radius)) : 1;

    public static double FatigueNotchFactor(double kt, double q) => 1 + q * (kt - 1);

    /// <summary>
    /// Theoretical stress concentration factors of a shoulder fillet, on the nominal stress of
    /// the smaller diameter d. K_t = C1 + C2 (2h/D) + C3 (2h/D)^2 + C4 (2h/D)^3, h = (D - d)/2.
    ///
    /// Two limits. The bending and axial equations run to h/r = 20; a higher step over the same
    /// fillet adds almost nothing, so h is capped there and the page says so. The torsion
    /// equation is stated to h/r = 4 and is used on to 20: at r/d = 0.02, D/d = 1.5 that gives
    /// 2.39 where Shigley's Table 7-1 reads 2.2, which errs on the safe side.
    /// </summary>
    public static (double Bending, double Torsion, double Axial) ShoulderFillet(double largeD, double d, double r)
    {
        if (r <= 0 || largeD <= d) return (1, 1, 1);
        double h = Math.Min((largeD - d) / 2, FilletMaxRatio * r);
        double t = h / r, s = Math.Sqrt(t), x = 2 * h / (d + 2 * h);

        double Poly(double c1, double c2, double c3, double c4) => Math.Max(1, c1 + c2 * x + c3 * x * x + c4 * x * x * x);

        double bending = t <= 2
            ? Poly(0.947 + 1.206 * s - 0.131 * t, 0.022 - 3.405 * s + 0.915 * t, 0.869 + 1.777 * s - 0.555 * t, -0.810 + 0.422 * s - 0.260 * t)
            : Poly(1.232 + 0.832 * s - 0.008 * t, -3.813 + 0.968 * s - 0.260 * t, 7.423 - 4.868 * s + 0.869 * t, -3.839 + 3.070 * s - 0.600 * t);
        double axial = t <= 2
            ? Poly(0.926 + 1.157 * s - 0.099 * t, 0.012 - 3.036 * s + 0.961 * t, -0.302 + 3.977 * s - 1.744 * t, 0.365 - 2.098 * s + 0.878 * t)
            : Poly(1.200 + 0.860 * s - 0.022 * t, -1.805 - 0.346 * s - 0.038 * t, 2.198 - 0.486 * s + 0.165 * t, -0.593 - 0.028 * s - 0.106 * t);
        double torsion = Poly(0.905 + 0.783 * s - 0.075 * t, -0.437 - 1.969 * s + 0.553 * t, 1.557 + 1.073 * s - 0.578 * t, -1.061 + 0.171 * s + 0.086 * t);
        return (bending, torsion, axial);
    }

    /// <summary>Largest hole over shaft diameter, and bore over shaft diameter, of the transverse hole fits.</summary>
    public const double HoleMaxRatio = 0.3, HoleMaxBoreRatio = 0.9;

    /// <summary>
    /// A round hole drilled right across a shaft or tube: K_t and K_ts on the nominal stress of the
    /// section with the hole in it, and the share of the full section modulus that is left for each.
    /// a = hole / D, m = bore / D.
    ///
    /// Own fits to Shigley's Table A-16 (after Peterson), a from 0.05 to 0.3 and m from 0 to 0.9. Against
    /// the table K / share comes out at -1 to +4 % in bending and -5 to +12 % in torsion. A smaller hole is
    /// run down to the values of a hole in a wide plate, 3 and 2.
    ///
    /// K_ts is the largest SHEAR stress at the hole, as in the table. See <see cref="HoleEdgeInTorsion"/>.
    /// </summary>
    public static (double Kt, double Kts, double BendingShare, double TorsionShare) TransverseHole(double a, double m)
    {
        double x = Math.Clamp(a, 0.05, HoleMaxRatio), m2 = m * m, m3 = m2 * m;
        double kt = 2.597 - 3.344 * x + 3.846 * x * x + m2 * (0.319 - 1.675 * x + 10.143 * x * x);
        double bending = 0.943 - 1.16 * x - 0.669 * x * x + m2 * (0.078 - 0.7 * x + 2.736 * x * x);
        double kts = 1.86 - 0.11 * m - 0.73 * m2 + 0.92 * m3 + x * (-1.95 - 1.05 * m + 11.63 * m2 - 10.61 * m3)
                     + x * x * (2.74 - 16.37 * m + 51.65 * m2 - 29.09 * m3);
        double torsion = 0.99 - 0.1 * m + 0.22 * m2 - 0.11 * m3 + x * (-0.74 + 1.81 * m - 9.38 * m2 + 8.33 * m3)
                         + x * x * (-0.29 - 9.07 * m + 29.73 * m2 - 21.64 * m3);
        double small = Math.Min(1, Math.Max(0, a) / 0.05);
        double Down(double atEnd, double v) => atEnd + (v - atEnd) * small;
        return (Down(3, kt), Down(2, kts), Down(1, bending), Down(1, torsion));
    }

    /// <summary>
    /// The edge of a hole is free, so torsion makes a plain tension of twice the shear stress there, not a
    /// shear. As sqrt(3) K_ts tau would count it 13 % too low, K_ts is raised by 2 / sqrt(3).
    /// </summary>
    public static readonly double HoleEdgeInTorsion = 2 / Math.Sqrt(3);

    // ============ CRITERIA (alternating and midrange von Mises stress) ============

    public const double Unlimited = double.PositiveInfinity;

    public static double Goodman(double sa, double sm, double se, double sut) => Invert(sa / se + sm / sut);
    public static double Soderberg(double sa, double sm, double se, double sy) => Invert(sa / se + sm / sy);
    public static double AsmeElliptic(double sa, double sm, double se, double sy)
        => Invert(Math.Sqrt(sa / se * (sa / se) + sm / sy * (sm / sy)));

    /// <summary>n (sa/Se) + (n sm/Sut)^2 = 1, solved for n in the form that has no division by sm.</summary>
    public static double Gerber(double sa, double sm, double se, double sut)
    {
        double a = sa / se, m = sm / sut;
        return Invert((a + Math.Sqrt(a * a + 4 * m * m)) / 2);
    }

    private static double Invert(double utilisation) => utilisation > 0 ? 1 / utilisation : Unlimited;
}
