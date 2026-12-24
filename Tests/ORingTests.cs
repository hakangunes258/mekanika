using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

public class ORingTests
{
    /// <summary>Two cases that were also entered in a seal manufacturer's own calculator.</summary>
    private static ORingEngine Piston()
    {
        var e = new ORingEngine { RingInside = 44.04, RingSection = 3.53 };
        e.Bore.Nominal = 50; e.Shaft.Nominal = 50; e.Groove.Nominal = 44.6; e.Width.Nominal = 4.8;
        return e;
    }

    private static ORingEngine Rod()
    {
        var e = new ORingEngine { Arrangement = ORingArrangement.Rod, RingInside = 40.87, RingSection = 3.53 };
        e.Bore.Nominal = 40; e.Shaft.Nominal = 40; e.Groove.Nominal = 45.4; e.Groove.IsoClass = "H9"; e.Width.Nominal = 4.8;
        return e;
    }

    private static ORingEngine Face(ORingArrangement a = ORingArrangement.FaceInternal)
    {
        var e = new ORingEngine { Arrangement = a };
        e.Leading.Nominal = 100;
        Assert.Null(e.Suggest(3.53));
        return e;
    }

    private static ORingState Run(ORingEngine e)
    {
        Assert.Empty(e.Validate());
        e.Calculate();
        return e.States[0];
    }

    // ============ AGAINST A SECOND CALCULATOR ============

    [Fact]
    public void RodSealMatchesTheReference()
    {
        var s = Run(Rod());
        Assert.Equal(19.65, s.SqueezeMin * 100, 2);
        Assert.Equal(25.28, s.SqueezeMax * 100, 2);
        Assert.Equal(18.35, s.SqueezeEccentricMin * 100, 2);
        Assert.Equal(26.16, s.SqueezeEccentricMax * 100, 2);
        Assert.InRange(s.FillMin * 100, 68.26, 68.36);
        Assert.InRange(s.FillMax * 100, 84.05, 84.20);
        Assert.Equal(3.91, s.OutsideMin * 100, 2);
        Assert.Equal(6.49, s.OutsideMax * 100, 2);
        Assert.InRange(s.GapMin, 0.012, 0.0130);
        Assert.InRange(s.GapMax, 0.044, 0.045);
        Assert.Equal(0.089, s.GapEccentric, 3);
        Assert.Equal(0, s.ReductionMax);
    }

    [Fact]
    public void PistonSealMatchesTheReference()
    {
        var e = Piston();
        var s = Run(e);
        Assert.Equal(0.44, e.InsideTolerance);
        Assert.Equal(0.10, e.SectionTolerance);
        Assert.Equal(0.13, s.StretchMin * 100, 2);
        Assert.Equal(2.29, s.StretchMax * 100, 2);
        Assert.InRange(s.FillMin * 100, 66.19, 66.29);
        Assert.InRange(s.FillMax * 100, 81.55, 81.70);
        // It uses the fit for stretches above 3 % throughout; the handbook has a second one below
        // that, and near zero stretch the first does not go to zero. Hence up to half a per cent.
        Assert.InRange(s.SqueezeMin * 100, 18.27 - 0.1, 18.27 + 0.1);
        Assert.InRange(s.SqueezeMax * 100, 25.14, 25.64);
        Assert.InRange(s.SqueezeEccentricMin * 100, 16.94 - 0.1, 16.94 + 0.1);
        Assert.InRange(s.SqueezeEccentricMax * 100, 25.84, 26.34);
    }

    [Fact]
    public void ForceHasTheShapeOfTheReference()
    {
        // 328 to 617 N there, for the same ring in 70 Shore nitrile. Ours is a fifth lower at both
        // ends: the same equation with a softer modulus.
        var s = Run(Piston());
        Assert.InRange(s.ForceMin / 328, 0.78, 0.90);
        Assert.InRange(s.ForceMax / 617, 0.78, 0.90);
    }

    [Fact]
    public void WarmRingMatchesTheReference()
    {
        // 100 °C against 23 °C at 180e-6 there, ring only. 97 °C is the same step from 20 °C.
        var e = Piston();
        e.IncludeOperating = true; e.ColdTemperature = 20; e.HotTemperature = 97;
        e.RingExpansion = 180; e.OuterExpansion = e.InnerExpansion = 0;
        Run(e);
        var hot = e.States[2];
        Assert.Equal(44.21, hot.InsideMin, 0.01);
        Assert.Equal(45.09, hot.InsideMax, 0.01);
        Assert.InRange(hot.FillMin * 100, 68.99, 69.29);
        Assert.InRange(hot.FillMax * 100, 84.88, 85.18);
    }

    // ============ PUBLISHED VALUES ============

    [Theory]   // ISO 3601-1 Table 2
    [InlineData(1.78, 0.13)] [InlineData(10.82, 0.20)] [InlineData(25.12, 0.30)]
    [InlineData(41.00, 0.42)] [InlineData(50.52, 0.48)] [InlineData(63.22, 0.57)]
    public void ClassBFormulaGivesTheStandardsTable(double inside, double tolerance)
        => Assert.Equal(tolerance, ORingEngine.ClassBInside(inside));

    [Theory]   // published check values of Gent's relation
    [InlineData(70, 5.520)] [InlineData(80, 9.351)] [InlineData(90, 20.844)]
    public void ModulusMatchesThePublishedValues(double hardness, double modulus)
        => Assert.Equal(modulus, ORingEngine.Modulus(hardness), 0.001);

    [Fact]
    public void SqueezeForceMatchesAPublishedExample()
        => Assert.InRange(ORingEngine.SqueezeForce(53.53, 3.53, 0.20, 5.8), 394, 397);

    [Fact]
    public void ReductionIsContinuousAndNearConstantVolume()
    {
        Assert.Equal(ORingEngine.Reduction(0.03), ORingEngine.Reduction(0.0300001), 2e-3);
        Assert.Equal(0, ORingEngine.Reduction(-0.02));
        for (double x = 0.05; x <= 0.25; x += 0.01)
            Assert.InRange(ORingEngine.Reduction(x), (1 - 1 / Math.Sqrt(1 + x)) * 0.9, (1 - 1 / Math.Sqrt(1 + x)) * 1.6);
        for (double x = 0.001; x < 0.25; x += 0.001)
            Assert.True(ORingEngine.Reduction(x + 0.001) >= ORingEngine.Reduction(x));
    }

    [Fact]
    public void ExtrusionCurvesFallAndInvert()
    {
        foreach (int h in new[] { 70, 80, 90 })
        {
            for (double g = 0; g < 0.75; g += 0.01)
            {
                double p = ORingEngine.ExtrusionPressure(h, g);
                Assert.True(ORingEngine.ExtrusionPressure(h, g + 0.01) < p);
                Assert.Equal(g, ORingEngine.ExtrusionGap(h, p), 6);
            }
            Assert.Equal(0, ORingEngine.ExtrusionPressure(h, 1));
        }
        for (double g = 0; g <= 0.75; g += 0.05)
            Assert.True(ORingEngine.ExtrusionPressure(70, g) < ORingEngine.ExtrusionPressure(80, g)
                     && ORingEngine.ExtrusionPressure(80, g) < ORingEngine.ExtrusionPressure(90, g));
        // The chart's own axis labels: 207, 414 and 690 bar with no clearance.
        Assert.Equal(20.7, ORingEngine.ExtrusionPressure(70, 0), 6);
        Assert.Equal(69.0, ORingEngine.ExtrusionPressure(90, 0), 6);
    }

    [Fact]
    public void SizeListIsCompleteAndRising()
    {
        Assert.Equal(346, ORingSizes.All.Count);
        Assert.Equal(346, ORingSizes.All.Select(r => r.Dash).Distinct().Count());
        foreach (var series in ORingSizes.All.GroupBy(r => r.Section))
        {
            var d = series.Select(r => r.Inside).ToList();
            Assert.Equal(d.OrderBy(x => x), d);
            Assert.All(series, r => Assert.InRange(r.InsideTolerance / r.Inside, 0.004, 0.11));
        }
        var ring = ORingSizes.Find("224")!;
        Assert.Equal((44.04, 0.38, 3.53, 0.10), (ring.Inside, ring.InsideTolerance, ring.Section, ring.SectionTolerance));
    }

    // ============ BRUTE FORCE ============

    [Theory]
    [InlineData(ORingArrangement.Piston)]
    [InlineData(ORingArrangement.Rod)]
    public void NoCombinationOfPartsLeavesTheWindow(ORingArrangement arrangement)
    {
        var e = arrangement == ORingArrangement.Piston ? Piston() : Rod();
        var s = Run(e);
        double lowest = 1, highest = 0, fillLow = 9, fillHigh = 0;
        for (int mask = 0; mask < 128; mask++)
        {
            double Pick(int bit, double a, double b) => (mask >> bit & 1) == 0 ? a : b;
            double bore = Pick(0, e.Bore.Min, e.Bore.Max), shaft = Pick(1, e.Shaft.Min, e.Shaft.Max), groove = Pick(2, e.Groove.Min, e.Groove.Max);
            double d1 = Pick(3, s.InsideMin, s.InsideMax), d2 = Pick(4, e.RingSection - e.SectionTolerance, e.RingSection + e.SectionTolerance);
            double width = Pick(5, e.Width.Min, e.Width.Max), side = Pick(6, -1, 1) * (bore - shaft) / 2, r = 0.3;
            bool piston = arrangement == ORingArrangement.Piston;
            double depth = (piston ? bore - groove : groove - shaft) / 2 + side;
            double ring = d2 * (1 - ORingEngine.Reduction((piston ? groove : shaft) / d1 - 1));
            lowest = Math.Min(lowest, 1 - depth / ring); highest = Math.Max(highest, 1 - depth / ring);
            double area = piston ? bore * bore - groove * groove : groove * groove - shaft * shaft;
            double volume = Math.PI / 4 * area * width - 2 * r * r * (1 - Math.PI / 4) * Math.PI * groove;
            double fill = Math.PI * Math.PI / 4 * d2 * d2 * (d1 + d2) / volume;
            fillLow = Math.Min(fillLow, fill); fillHigh = Math.Max(fillHigh, fill);
        }
        // On a piston the smallest groove gives the depth and the largest the stretch, which no one
        // part has: the window is a shade wider than reality, never narrower.
        Assert.InRange(lowest, s.SqueezeEccentricMin - 1e-9, s.SqueezeEccentricMin + 0.0015);
        Assert.InRange(highest, s.SqueezeEccentricMax - 0.0015, s.SqueezeEccentricMax + 1e-9);
        Assert.InRange(fillLow, s.FillMin, s.FillMin + 0.005);
        Assert.InRange(fillHigh, s.FillMax - 0.005, s.FillMax);
    }

    // ============ BEHAVIOUR ============

    [Fact]
    public void HeatFillsTheGlandAndColdRelaxesTheRing()
    {
        var e = Piston();
        e.IncludeOperating = true; e.ColdTemperature = -30; e.HotTemperature = 120;
        Run(e);
        var (room, cold, hot) = (e.States[0], e.States[1], e.States[2]);
        Assert.True(cold.SqueezeEccentricMin < room.SqueezeEccentricMin);
        Assert.True(hot.FillMax > room.FillMax && hot.SqueezeEccentricMax > room.SqueezeEccentricMax);
        double before = hot.FillMax;
        e.Swell = 10; e.Calculate();
        Assert.Equal(before * 1.10, e.States[2].FillMax, 9);
        // Swelling that has not happened yet does not help the cold ring.
        Assert.Equal(cold.SqueezeEccentricMin, e.States[1].SqueezeEccentricMin, 12);
        Assert.Equal(room.FillMax, e.States[0].FillMax, 12);
    }

    [Fact]
    public void EqualExpansionChangesNoRatio()
    {
        var e = Piston();
        e.IncludeOperating = true; e.HotTemperature = 200;
        e.RingExpansion = e.OuterExpansion = e.InnerExpansion = 50;
        Run(e);
        Assert.Equal(e.States[0].SqueezeMin, e.States[2].SqueezeMin, 9);
        Assert.Equal(e.States[0].StretchMax, e.States[2].StretchMax, 9);
    }

    [Fact]
    public void AlternatingArrangementsShareTheGeometry()
    {
        // The same groove, pressed from either side.
        var inside = Face();
        var outside = Face();
        outside.Arrangement = ORingArrangement.FaceExternal;
        var a = Run(inside); var b = Run(outside);
        Assert.Equal(a.SqueezeMin, b.SqueezeMin, 12);
        Assert.Equal(a.FillMax, b.FillMax, 12);
    }

    [Theory]
    [InlineData("leak", true)] [InlineData("full", true)] [InlineData("clash", true)] [InlineData("extrude", true)]
    [InlineData("loose", false)] [InlineData("stretch", false)] [InlineData("cold", false)] [InlineData("tight", false)] [InlineData("narrow", false)]
    public void EveryFailedCheckReachesTheFindings(string what, bool fails)
    {
        var e = Piston();
        string text = "";
        switch (what)
        {
            case "leak": e.Groove.Nominal = 43; text = "lose contact"; break;
            case "full": e.Width.Nominal = 3.8; text = "larger than the space"; break;
            case "clash": e.Shaft.IsoClass = "p6"; text = "do not go together"; break;
            case "extrude": e.Pressure = 15; text = "push the ring into the gap"; break;
            case "loose": e.Groove.Nominal = 43.9; text = "can fall to"; break;
            case "stretch": e.RingInside = 40.87; text = "can be stretched"; break;
            case "cold": e.IncludeOperating = true; e.ColdTemperature = -50; text = "stiffens"; break;
            case "tight": e.Groove.Nominal = 45.8; e.Width.Nominal = 7; text = "can reach"; break;
            case "narrow": e.Width.Nominal = 3.55; text = "narrower"; break;
        }
        Run(e);
        Assert.Contains(e.Findings, f => f.Fails == fails && f.Text.Contains(text));
        // and a row that is not green has its sentence
        Assert.True(e.Findings.Count >= e.Checks.Count(c => c.Level != ORingLevel.Ok));
    }

    [Fact]
    public void SiliconeStandsLessAndABackupRingEndsTheCheck()
    {
        var e = Piston();
        e.Pressure = 5;
        Run(e);
        double nitrile = e.PermissiblePressure;
        Assert.Equal(e.ExtrusionClearance, ORingEngine.ExtrusionGap(70, nitrile), 6);
        e.MaterialCode = "VMQ"; e.Calculate();
        Assert.True(e.PermissiblePressure < 0.6 * nitrile);
        e.Pressure = 60; e.BackupRing = true; e.Calculate();
        Assert.DoesNotContain(e.Findings, f => f.Text.Contains("back-up"));
    }

    public static IEnumerable<object[]> Suggestions()
    {
        foreach (var a in Enum.GetValues<ORingArrangement>())
            foreach (double section in ORingSizes.Sections)
                foreach (double d in new[] { 12.0, 20, 32, 50, 80, 125, 200, 320 })
                    if (d > 5 * section && (section > 2.6 || d < 130) && (section < 6.9 || d > 125) && (section < 5.3 || d > 25))
                        yield return new object[] { a, section, d };
    }

    [Theory]
    [MemberData(nameof(Suggestions))]
    public void SuggestionsAreNeverImpossible(ORingArrangement arrangement, double section, double diameter)
    {
        var e = new ORingEngine { Arrangement = arrangement };
        e.Leading.Nominal = diameter;
        Assert.Null(e.Suggest(section));
        var s = Run(e);
        Assert.DoesNotContain(e.Findings, f => f.Fails);
        var (lo, hi) = e.SqueezeRange;
        Assert.InRange(s.SqueezeEccentricMin, lo - 0.02, hi);
        Assert.InRange(s.SqueezeEccentricMax, lo, hi + 0.02);
        Assert.InRange(s.FillMax, 0.6, ORingEngine.MaxFill + 1e-9);
    }

    [Fact]
    public void ValidationRefusesWhatCannotBeCalculated()
    {
        Assert.NotEmpty(new ORingEngine().Validate());
        void Refused(Action<ORingEngine> change, string text)
        {
            var e = Piston(); change(e);
            Assert.Contains(e.Validate(), m => m.Contains(text));
        }
        Refused(e => e.Groove.Nominal = 50, "smaller than the piston");
        Refused(e => e.Width.Nominal = double.NaN, "groove width");
        Refused(e => e.RingTolerance = ORingTolerance.ClassA, "Class A only");
        Refused(e => e.Dash = "999", "from the list");
        Refused(e => e.Pressure = -1, "pressure");
        Refused(e => e.CornerRadius = 4, "wider than the groove");
        Refused(e => { e.Width.Upper = -0.1; e.Width.Lower = 0; }, "below the lower");
        Refused(e => { e.IncludeOperating = true; e.ColdTemperature = 90; }, "above the highest");
        Refused(e => { e.IncludeOperating = true; e.MaterialCode = "FFKM"; e.RingExpansion = 0; }, "FFKM");
        Assert.Empty(Piston().Validate());
    }

    [Theory]
    [InlineData(ORingArrangement.Piston)] [InlineData(ORingArrangement.Rod)]
    [InlineData(ORingArrangement.FaceInternal)] [InlineData(ORingArrangement.FaceExternal)]
    public void ALinkCarriesEveryInput(ORingArrangement arrangement)
    {
        foreach (bool own in new[] { false, true })
        {
            var e = new ORingEngine
            {
                Arrangement = arrangement, Dynamic = true, MaterialCode = "FKM", Hardness = 80, RingExpansion = 155,
                IncludeOperating = true, ColdTemperature = -5, HotTemperature = 140, Swell = 4, OuterExpansion = 23, InnerExpansion = 17, Pressure = 3.5, JointGap = 0.04
            };
            e.Leading.Nominal = 60;
            Assert.Null(e.Suggest(3.53));
            if (own) { e.Dash = ""; e.RingInside -= 0.3; e.RingTolerance = ORingTolerance.Own; e.OwnInsideTolerance = 0.3; e.OwnSectionTolerance = 0.07; e.BackupRing = true; e.Leading.IsoClass = ""; e.Leading.Upper = 0.03; e.Leading.Lower = -0.02; }
            e.Calculate();
            var back = ORingShare.Read(ORingShare.Write(e));
            back.Calculate();
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(e.States[i].SqueezeEccentricMin, back.States[i].SqueezeEccentricMin, 12);
                Assert.Equal(e.States[i].FillMax, back.States[i].FillMax, 12);
                Assert.Equal(e.States[i].ForceMax, back.States[i].ForceMax, 9);
            }
            Assert.Equal(e.PermissiblePressure, back.PermissiblePressure, 12);
            Assert.Equal(e.Findings.Select(f => f.Text), back.Findings.Select(f => f.Text));
        }
    }

    [Fact]
    public void TheExampleIsSound()
    {
        var e = ORingEngine.Example();
        Run(e);
        Assert.Empty(e.Findings);
    }
}
