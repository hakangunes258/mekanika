using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// ISO 286-1:2010. The anchors are the standard's own worked examples (4.3.2.4, 4.3.2.5,
/// 4.3.3 and Annex B), which give finished limit deviations and fits to the micrometre; the
/// sweeps check identities that must hold for every class at every size, which is what
/// catches a transcription slip a handful of spot values would miss.
/// </summary>
public class Iso286Tests
{
    private static Iso286.Limits Resolve(string code, double size)
    {
        Assert.True(Iso286.TryResolve(code, size, out var l, out var error), $"{code} at {size}: {error}");
        return l;
    }

    // ---- The standard's own examples ------------------------------------------------------

    [Theory]
    [InlineData("F7", 90, +71, +36)]   // 4.3.2.4 Example 1: EI from Table 2, ES = EI + IT
    [InlineData("f7", 90, -36, -71)]   // 4.3.2.4 Example 2: es from Table 4, ei = es - IT
    [InlineData("P9", 28, -22, -74)]   // 4.3.2.4 Example 3: above IT7, so no delta
    [InlineData("K7", 20, +6, -15)]    // 4.3.2.5 Example 1: ES = -2 + delta(8)
    [InlineData("U6", 40, -55, -71)]   // 4.3.2.5 Example 2: ES = -60 + delta(5)
    [InlineData("M6", 60, -5, -24)]    // 4.3.3: the ISO 286-2 lookup it quotes
    [InlineData("H8", 36, +39, 0)]     // Annex B.2, Example 1
    [InlineData("f7", 36, -25, -50)]
    [InlineData("H7", 36, +25, 0)]     // Annex B.2, Examples 2 and 3
    [InlineData("n6", 36, +33, +17)]
    [InlineData("s6", 36, +59, +43)]
    [InlineData("H8", 40, +39, 0)]     // Annex B.4.2
    [InlineData("f7", 40, -25, -50)]
    public void Reproduces_the_worked_examples(string code, double size, double upper, double lower)
    {
        var l = Resolve(code, size);
        Assert.Equal(upper, l.Upper);
        Assert.Equal(lower, l.Lower);
    }

    [Theory]
    [InlineData("H8", "f7", 36, FitType.Clearance, 25, 89, 64)]       // Annex B.2 Ex 1, B.3
    [InlineData("H7", "n6", 36, FitType.Transition, -33, 8, 41)]      // Annex B.2 Ex 2, B.3
    [InlineData("H7", "s6", 36, FitType.Interference, -59, -18, 41)]  // Annex B.2 Ex 3, B.3
    [InlineData("H8", "f7", 40, FitType.Clearance, 25, 89, 64)]       // Annex B.4.2 c)
    public void Reproduces_the_annex_B_fits(string hole, string shaft, double size,
                                            FitType type, double lowerDiff, double upperDiff, double span)
    {
        var e = new LimitsFitsEngine { NominalSize = size, HoleClass = hole, ShaftClass = shaft };
        e.Calculate();
        Assert.Empty(e.Errors);
        Assert.Equal(type, e.Type);
        Assert.Equal(lowerDiff, e.LowerDifference);
        Assert.Equal(upperDiff, e.UpperDifference);
        Assert.Equal(span, e.Span);
    }

    [Fact]
    public void Annex_B_names_the_quantities_by_fit_type()
    {
        var t = new LimitsFitsEngine { NominalSize = 36, HoleClass = "H7", ShaftClass = "n6" };
        t.Calculate();
        Assert.Equal(8, t.MaximumClearance);       // "a clearance of 0,008 mm
        Assert.Equal(33, t.MaximumInterference);   //  and an interference of 0,033 mm"
        Assert.Null(t.MinimumClearance);
        Assert.Null(t.MinimumInterference);

        var i = new LimitsFitsEngine { NominalSize = 36, HoleClass = "H7", ShaftClass = "s6" };
        i.Calculate();
        Assert.Equal(59, i.MaximumInterference);
        Assert.Equal(18, i.MinimumInterference);
        Assert.Null(i.MaximumClearance);
    }

    // ---- Table 1 ---------------------------------------------------------------------------

    [Theory]
    [InlineData("01", 2, 0.3)]
    [InlineData("7", 30, 21)]        // 30 is "up to and including 30"
    [InlineData("7", 30.001, 25)]    // and 30.001 is the next range
    [InlineData("9", 25, 52)]        // 4.3.2.2 example
    [InlineData("12", 25, 210)]      // printed 0,21 mm
    [InlineData("18", 3150, 33000)]  // last cell of the table, printed 33 mm
    [InlineData("1", 2800, 26)]
    public void Standard_tolerance_values(string grade, double size, double expected)
        => Assert.Equal(expected, Iso286.GetStandardTolerance(grade, size));

    [Fact]
    public void IT01_and_IT0_stop_at_500_mm()
    {
        Assert.Equal(4, Iso286.GetStandardTolerance("01", 500));
        Assert.Null(Iso286.GetStandardTolerance("01", 500.1));
        Assert.Null(Iso286.GetStandardTolerance("0", 600));
        Assert.False(Iso286.TryResolve("h01", 600, out _, out var error));
        Assert.Contains("500 mm", error);
    }

    [Fact]
    public void IT_grows_with_grade_and_with_size()
    {
        double[] sizes = { 2, 5, 8, 15, 25, 40, 65, 100, 150, 200, 280, 350, 450, 600, 700, 900, 1100, 1400, 1800, 2200, 3000 };
        foreach (var size in sizes)
        {
            double previous = 0;
            foreach (var g in Iso286.Grades)
            {
                var it = Iso286.GetStandardTolerance(g, size);
                if (it is null) continue;
                Assert.True(it > previous, $"IT{g} at {size} mm is not larger than the grade below");
                previous = it.Value;
            }
        }
        foreach (var g in Iso286.Grades)
        {
            double previous = 0;
            foreach (var size in sizes)
            {
                var it = Iso286.GetStandardTolerance(g, size);
                if (it is null) continue;
                Assert.True(it >= previous, $"IT{g} falls between sizes at {size} mm");
                previous = it.Value;
            }
        }
    }

    // ---- Sweeps: every class, every range ----------------------------------------------------

    /// <summary>One size inside each of the 41 ranges of Tables 2 to 5, plus both edges of a few.</summary>
    public static readonly double[] Sizes =
    {
        2, 5, 8, 12, 16, 20, 27, 35, 45, 60, 70, 90, 110, 130, 150, 170, 190, 210, 240, 260, 300,
        330, 380, 420, 480, 530, 600, 680, 750, 850, 950, 1050, 1200, 1300, 1500, 1700, 1900,
        2100, 2400, 2600, 3000, 3, 3.0001, 500, 500.0001, 3150
    };

    [Fact]
    public void Upper_minus_lower_is_always_the_standard_tolerance()
    {
        int resolved = 0;
        foreach (var size in Sizes)
            foreach (var id in Iso286.ShaftIdentifiers.Concat(Iso286.HoleIdentifiers))
                foreach (var g in Iso286.Grades)
                {
                    if (!Iso286.TryResolve(id + g, size, out var l, out _)) continue;
                    Assert.Equal(l.StandardTolerance, l.Upper - l.Lower, 9);
                    resolved++;
                }
        Assert.True(resolved > 30000, $"only {resolved} classes resolved");
    }

    [Fact]
    public void Holes_A_to_H_mirror_shafts_a_to_h()
    {
        string[] ids = { "a", "b", "c", "cd", "d", "e", "ef", "f", "fg", "g", "h" };
        foreach (var size in Sizes)
            foreach (var id in ids)
            {
                bool shaft = Iso286.TryResolve(id + "9", size, out var s, out _);
                bool hole = Iso286.TryResolve(id.ToUpperInvariant() + "9", size, out var h, out _);
                Assert.Equal(shaft, hole);
                if (shaft) Assert.Equal(-s.FundamentalDeviation!.Value, h.FundamentalDeviation!.Value);
            }
    }

    [Fact]
    public void Holes_P_to_ZC_above_IT7_mirror_shafts_p_to_zc()
    {
        string[] ids = { "p", "r", "s", "t", "u", "v", "x", "y", "z", "za", "zb", "zc" };
        foreach (var size in Sizes)
            foreach (var id in ids)
            {
                bool shaft = Iso286.TryResolve(id + "8", size, out var s, out _);
                bool hole = Iso286.TryResolve(id.ToUpperInvariant() + "8", size, out var h, out _);
                Assert.Equal(shaft, hole);
                if (shaft) Assert.Equal(-s.FundamentalDeviation!.Value, h.FundamentalDeviation!.Value);
            }
    }

    // ---- Delta (4.3.2.5) -------------------------------------------------------------------

    [Fact]
    public void Delta_applies_to_K_M_N_up_to_IT8_and_P_to_ZC_up_to_IT7()
    {
        Assert.Equal(8, Resolve("K7", 20).Delta);
        Assert.Equal(12, Resolve("N8", 20).Delta);
        Assert.Equal(0, Resolve("N9", 20).Delta);
        Assert.Equal(8, Resolve("P7", 20).Delta);
        Assert.Equal(0, Resolve("P8", 20).Delta);
    }

    [Fact]
    public void Delta_is_zero_below_IT3_up_to_3_mm_and_above_500_mm()
    {
        Assert.Equal(-2, Resolve("K2", 20).Upper);   // only relevant for IT3 to IT7/IT8 (4.1)
        Assert.Equal(0, Resolve("K7", 2).Delta);     // the table is 0 up to 3 mm
        Assert.Equal(-26, Resolve("M7", 600).Upper); // and stops at 500 mm
        Assert.Equal(-44, Resolve("N7", 600).Upper);
    }

    // ---- The two places the printed tables are not simply read ------------------------------

    [Fact]
    public void M6_above_250_up_to_315_is_the_footnote_b_special_case()
    {
        var special = Resolve("M6", 300);
        Assert.Equal(-9, special.Upper);
        Assert.NotNull(special.Note);
        Assert.Equal(0, special.Delta);   // ES is the footnote's value, not printed + delta
        // The footnote says "instead of -11". The delta rule gives exactly that here,
        // -20 (M, 280-315) + delta(IT6, 250-315) = -20 + 9, which is a check on both tables.
        Assert.Equal(9.0, Iso286.Delta(6, 300));
        Assert.Equal(-20 + 9, Resolve("M7", 300).Upper - Iso286.Delta(7, 300) + Iso286.Delta(6, 300));
    }

    [Fact]
    public void M6_outside_250_to_315_follows_the_delta_rule()
    {
        Assert.Equal(-17 + 9, Resolve("M6", 250).Upper);    // above 225 up to 250: -17 + delta 9
        Assert.Equal(-21 + 11, Resolve("M6", 316).Upper);   // above 315 up to 355: -21 + delta 11
        Assert.Null(Resolve("M6", 250).Note);
    }

    [Fact]
    public void Ef_above_18_up_to_30_is_minus_28_not_the_printed_minus_25()
    {
        // Table 4 prints -25, Table 2 prints EF +28, and ef = round(sqrt(e*f)) = round(28.3).
        Assert.Equal(-28, Resolve("ef7", 20).Upper);
        Assert.Equal(-28, Resolve("ef7", 30).Upper);
        Assert.Equal(+28, Resolve("EF7", 20).Lower);
        Assert.NotNull(Resolve("ef7", 20).Note);
        Assert.Equal(-23, Resolve("ef7", 18).Upper);
        Assert.Equal(-35, Resolve("ef7", 30.5).Upper);
    }

    // ---- Classes the standard does not define ----------------------------------------------

    [Theory]
    [InlineData("K9", 50)]     // K above IT8: only up to 3 mm
    [InlineData("N9", 600)]    // N above IT8: not above 500 mm
    [InlineData("t6", 20)]     // t starts above 24 mm
    [InlineData("v6", 12)]     // v starts above 14 mm
    [InlineData("y6", 16)]     // y starts above 18 mm
    [InlineData("u6", 3200)]   // beyond the standard
    [InlineData("x6", 600)]    // v to zc stop at 500 mm
    [InlineData("cd8", 60)]    // cd, ef, fg stop at 50 mm
    [InlineData("a11", 600)]   // a to c stop at 500 mm
    [InlineData("a11", 1)]     // a and b: not up to 1 mm
    [InlineData("B11", 0.5)]
    [InlineData("N9", 1)]      // N above IT8: not up to 1 mm
    [InlineData("j9", 20)]     // j: grades 5 to 8 only
    [InlineData("J5", 20)]     // J: grades 6 to 8 only
    [InlineData("j8", 20)]     // j8 is printed only up to 3 mm
    public void Refuses_classes_the_standard_does_not_define(string code, double size)
        => Assert.False(Iso286.TryResolve(code, size, out _, out _));

    [Fact]
    public void Defined_edge_cells_resolve()
    {
        Assert.Equal(-6, Resolve("j8", 2).Lower);
        Assert.Equal(0, Resolve("K9", 2).Upper);
        Assert.Equal(+41, Resolve("t6", 25).Lower);
        Assert.Equal(+3200, Resolve("u6", 3150).Lower);   // last cell of Table 5
        Assert.Equal(-3200, Resolve("U8", 3150).Upper);
    }

    // ---- Parsing ---------------------------------------------------------------------------

    [Theory]
    [InlineData("zc8", "zc", "8")]
    [InlineData("js11", "js", "11")]
    [InlineData("ZC10", "ZC", "10")]
    [InlineData("h01", "h", "01")]
    [InlineData("H0", "H", "0")]
    [InlineData(" g6 ", "g", "6")]
    public void Parses_tolerance_classes(string code, string id, string grade)
    {
        Assert.True(Iso286.TryParse(code, out var c));
        Assert.Equal(id, c.Identifier);
        Assert.Equal(grade, c.Grade);
    }

    [Theory]
    [InlineData("")]
    [InlineData("H")]
    [InlineData("H19")]
    [InlineData("Q7")]
    [InlineData("i7")]
    [InlineData("H 7")]
    [InlineData("7H")]
    public void Rejects_what_is_not_a_tolerance_class(string code)
        => Assert.False(Iso286.TryParse(code, out _));

    // ---- The API the interference fit and the gear pair call ---------------------------------

    [Fact]
    public void Legacy_lookup_keeps_its_js_rounding()
    {
        // IT7 above 18 up to 30 is 21 um. ISO 286-1 defines +/-10.5; the legacy method has
        // always returned +/-10, and the gear pair's centre distance relies on it.
        Assert.Equal(10.5, Resolve("js7", 20).Upper);
        Assert.Equal((10.0, -10.0), Iso286.TryGetDeviations("js7", 20));
        Assert.Equal(19.5, Resolve("js8", 40).Upper);                     // IT8 = 39
        Assert.Equal((19.0, -19.0), Iso286.TryGetDeviations("js8", 40));
        Assert.Equal((8.0, -8.0), Iso286.TryGetDeviations("js6", 40));    // IT6 = 16, even: no difference
    }

    [Fact]
    public void Legacy_lookup_matches_the_full_tables_everywhere_else()
    {
        foreach (var size in Sizes)
            foreach (var code in new[] { "H7", "H8", "p6", "s6", "u6", "h6", "n6", "r6", "t6" })
            {
                bool ok = Iso286.TryResolve(code, size, out var l, out _);
                var legacy = Iso286.TryGetDeviations(code, size);
                Assert.Equal(ok, legacy != null);
                if (ok) Assert.Equal((l.Upper, l.Lower), legacy!.Value);
            }
    }

    // ---- Preferable fits --------------------------------------------------------------------

    [Fact]
    public void Preferable_fits_flag_first_choices_from_figures_12_and_13()
    {
        var e = new LimitsFitsEngine { NominalSize = 25, HoleClass = "H7", ShaftClass = "g6" };
        e.Calculate();
        Assert.True(e.Preferable!.FirstChoice);
        Assert.Equal("Hole-basis", e.FitSystem);

        e = new LimitsFitsEngine { NominalSize = 25, HoleClass = "H10", ShaftClass = "d9" };
        e.Calculate();
        Assert.False(e.Preferable!.FirstChoice);   // framed d9, but H10 is not a first choice

        e = new LimitsFitsEngine { NominalSize = 25, HoleClass = "G7", ShaftClass = "h6" };
        e.Calculate();
        Assert.True(e.Preferable!.FirstChoice);
        Assert.Equal("Shaft-basis", e.FitSystem);

        e = new LimitsFitsEngine { NominalSize = 25, HoleClass = "F7", ShaftClass = "g6" };
        e.Calculate();
        Assert.Null(e.Preferable);

        // Every class Figures 12 and 13 name must resolve at a common size.
        foreach (var f in LimitsFitsEngine.PreferableFits)
        {
            Assert.True(Iso286.TryResolve(f.Hole, 50, out _, out var eh), eh);
            Assert.True(Iso286.TryResolve(f.Shaft, 50, out _, out var es), es);
        }
    }

    [Fact]
    public void Span_is_the_sum_of_the_two_tolerances()
    {
        int fits = 0;
        foreach (var f in LimitsFitsEngine.PreferableFits)
            foreach (var size in new double[] { 5, 36, 120, 400 })
            {
                var e = new LimitsFitsEngine { NominalSize = size, HoleClass = f.Hole, ShaftClass = f.Shaft };
                e.Calculate();
                if (!e.HasFit) continue;   // t, T are not defined up to 24 mm
                Assert.Equal(e.Hole!.StandardTolerance + e.Shaft!.StandardTolerance, e.Span, 9);
                fits++;
            }
        Assert.True(fits > 200);
    }

    [Fact]
    public void One_part_alone_is_a_lookup_without_a_fit()
    {
        var e = new LimitsFitsEngine { NominalSize = 25, HoleClass = "", ShaftClass = "h9" };
        e.Calculate();
        Assert.Empty(e.Errors);
        Assert.False(e.HasFit);
        Assert.Equal(-52, e.Shaft!.Lower);
    }

    [Fact]
    public void An_undefined_class_is_reported_not_zeroed()
    {
        var e = new LimitsFitsEngine { NominalSize = 50, HoleClass = "K9", ShaftClass = "h9" };
        e.Calculate();
        Assert.Single(e.Errors);
        Assert.StartsWith("Hole:", e.Errors[0]);
        Assert.False(e.HasFit);
    }
}
