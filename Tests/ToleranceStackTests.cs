using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// Anchors for the tolerance stack-up. No reference report exists for it, so what is checked is
/// what must hold for any input: the statistical model meets the worst case at one end and the
/// plain root sum of squares at the other, a two-part stack is an ISO 286 fit, an assembly of
/// one material scales as a whole - and a simulation that draws parts one by one agrees with
/// the closed form.
/// </summary>
public class ToleranceStackTests
{
    private static ToleranceStackEngine Run(ToleranceStackEngine e)
    {
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static StackContributor C(double nominal, double t, int dir = 1, double factor = 1,
        StackDistribution d = StackDistribution.NormalCp100, double alpha = 11.5)
        => new() { Nominal = nominal, SymmetricTolerance = t, Direction = dir, Factor = factor, Distribution = d, Alpha = alpha };

    private static ToleranceStackEngine Mixed(double meanShift = 0) => new()
    {
        MeanShiftPercent = meanShift,
        Contributors =
        {
            C(60, 0.10), C(20, 0.05, -1, 1, StackDistribution.Uniform), C(15, 0.08, -1, 1, StackDistribution.Triangular),
            C(24, 0.06, -1, 0.5, StackDistribution.NormalCp133), C(12.5, 0.04, -1, 1, StackDistribution.Uniform)
        }
    };

    // ---------------- the two ends of the model ----------------

    [Fact]
    public void WorstCaseIsTheArithmeticSum()
    {
        var s = Run(Mixed()).States.Single();
        // 60 - 20 - 15 - 24/2 - 12.5 = 0.5 and 0.10 + 0.05 + 0.08 + 0.03 + 0.04 = 0.30
        Assert.Equal(0.5, s.Mean, 12);
        Assert.Equal(0.2, s.WorstMin, 12);
        Assert.Equal(0.8, s.WorstMax, 12);
    }

    [Fact]
    public void WithoutMeanShiftItIsThePlainRootSumOfSquares()
    {
        var e = Run(new ToleranceStackEngine { Contributors = { C(10, 0.3), C(5, 0.4, -1), C(3, 1.2, -1) } });
        // 0.3, 0.4, 1.2 -> 1.3 (a 3-4-5 and a 5-12-13 triangle)
        Assert.Equal(2 + 1.3, e.States[0].StatMax, 12);
        Assert.Equal(2 - 1.3, e.States[0].StatMin, 12);
    }

    [Fact]
    public void FullMeanShiftIsTheWorstCaseWhateverTheDistribution()
    {
        var s = Run(Mixed(100)).States.Single();
        Assert.Equal(s.WorstMin, s.StatMin, 12);
        Assert.Equal(s.WorstMax, s.StatMax, 12);
    }

    [Fact]
    public void TheStatisticalRangeGrowsWithTheMeanShiftAndNeverPassesTheWorstCase()
    {
        double previous = 0;
        for (int m = 0; m <= 100; m += 5)
        {
            var s = Run(Mixed(m)).States.Single();
            Assert.True(s.StatMax - s.StatMin >= previous - 1e-12);
            Assert.True(s.StatMax <= s.WorstMax + 1e-12 && s.StatMin >= s.WorstMin - 1e-12);
            previous = s.StatMax - s.StatMin;
        }
    }

    [Fact]
    public void ThreeSigmaOfUniformPartsIsHeldAtTheWorstCase()
    {
        var e = Run(new ToleranceStackEngine
        {
            Contributors = { C(10, 0.1, 1, 1, StackDistribution.Uniform), C(9, 0.1, -1, 1, StackDistribution.Uniform) }
        });
        Assert.Equal(1.2, e.States[0].StatMax, 12);
        Assert.Contains(e.Notes, n => n.Contains("held at the worst case"));
    }

    // ---------------- an independent route to the same numbers ----------------

    /// <summary>
    /// Draws the parts one at a time and measures the assemblies. Nothing here shares code with
    /// the engine: the sigma divisors and the normal approximation are both on trial.
    /// </summary>
    [Fact]
    public void ASimulationOfTheSamePartsAgrees()
    {
        var e = Mixed();
        e.RequiredMin = 0.38;
        e.RequiredMax = 0.65;
        Run(e);

        var rng = new Random(20261222);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        double Uniform(double t) => (2 * rng.NextDouble() - 1) * t;

        const int n = 1_000_000;
        double sum = 0, squares = 0;
        int outside = 0;
        for (int i = 0; i < n; i++)
        {
            double g = 60 + 0.10 / 3 * Normal()
                     - (20 + Uniform(0.05))
                     - (15 + (Uniform(0.08) + Uniform(0.08)) / 2)
                     - (24 + 0.06 / 4 * Normal()) / 2
                     - (12.5 + Uniform(0.04));
            sum += g; squares += (g - 0.5) * (g - 0.5);
            if (g < 0.38 || g > 0.65) outside++;
        }

        var s = e.States[0];
        Assert.InRange(sum / n, s.Mean - 3e-4, s.Mean + 3e-4);
        Assert.InRange(Math.Sqrt(squares / n) / s.StdDev, 0.995, 1.005);
        // The closing dimension is only approximately normal; at this level that is worth a few per cent.
        Assert.InRange((double)outside / n / s.RejectRate!.Value, 0.90, 1.10);
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(-1, 0.158655254)]
    [InlineData(-3, 1.349898e-3)]
    [InlineData(-4, 3.167124e-5)]
    [InlineData(-6, 9.865876e-10)]
    [InlineData(2, 0.977249868)]
    public void TheNormalDistributionFunctionMatchesItsTable(double z, double p)
        => Assert.InRange(ToleranceStackEngine.NormalCdf(z) / p, 1 - 1e-6, 1 + 1e-6);

    [Fact]
    public void OnePlainPartIsRejectedAtThePublishedRate()
    {
        // Limits at ±3 sigma: 0.27 % outside, the figure every SPC table prints.
        var e = Run(new ToleranceStackEngine { RequiredMin = 0.7, RequiredMax = 1.3, Contributors = { C(10, 0.3), C(9, 0, -1) } });
        Assert.Equal(0.0027, e.MaxRejectRate!.Value, 5);
    }

    [Fact]
    public void BoundedPartsInsideTheRequirementAreNeverRejected()
    {
        var e = Run(new ToleranceStackEngine
        {
            RequiredMin = 0.5, RequiredMax = 1.5,
            Contributors = { C(10, 0.1, 1, 1, StackDistribution.Uniform), C(9, 0.1, -1, 1, StackDistribution.Triangular) }
        });
        Assert.Equal(0, e.MaxRejectRate);
        Assert.Equal(StackVerdict.WorstCaseMet, e.Verdict);
    }

    // ---------------- consistency with the other modules ----------------

    [Fact]
    public void AHoleAndAShaftReproduceTheIso286Fit()
    {
        // ISO 286-1 Annex B.2: 36 H8/f7 has a clearance of 25 to 89 um.
        var e = Run(new ToleranceStackEngine
        {
            Contributors =
            {
                new() { Nominal = 36, ToleranceType = StackToleranceType.Iso286, IsoClass = "H8" },
                new() { Nominal = 36, ToleranceType = StackToleranceType.Iso286, IsoClass = "f7", Direction = -1 }
            }
        });
        Assert.Equal(0.025, e.States[0].WorstMin, 12);
        Assert.Equal(0.089, e.States[0].WorstMax, 12);
    }

    [Theory]
    [InlineData("f", 0.5, 0.05)]
    [InlineData("f", 2000, 0.5)]
    [InlineData("m", 6, 0.1)]
    [InlineData("m", 6.001, 0.2)]
    [InlineData("m", 35, 0.3)]      // the standard's own example in A.2
    [InlineData("m", 4000, 2)]
    [InlineData("c", 3, 0.2)]
    [InlineData("c", 5, 0.3)]       // 0.2 in a secondary source; the standard prints 0.3
    [InlineData("c", 1000, 2)]
    [InlineData("v", 5, 0.5)]
    [InlineData("v", 120, 1.5)]
    public void GeneralTolerancesReadTheRightCell(string code, double size, double expected)
    {
        Assert.True(Iso2768.TryGet(code, size, out var t, out _));
        Assert.Equal(expected, t);
    }

    [Theory]
    [InlineData("f", 2500)]
    [InlineData("v", 2)]
    [InlineData("m", 0.4)]
    [InlineData("m", 4001)]
    [InlineData("x", 10)]
    [InlineData("m", double.NaN)]
    public void GeneralTolerancesRefuseAnEmptyCell(string code, double size)
    {
        Assert.False(Iso2768.TryGet(code, size, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void GeneralTolerancesNeverTightenWithSizeOrClass()
    {
        foreach (var size in new[] { 1.0, 5, 20, 100, 300, 800, 1500, 3000 })
        {
            double previous = 0;
            foreach (var (code, _) in Iso2768.Classes)
                if (Iso2768.TryGet(code, size, out var t, out _)) { Assert.True(t > previous); previous = t; }
        }
        foreach (var (code, _) in Iso2768.Classes)
        {
            double previous = 0;
            foreach (var size in new[] { 1.0, 5, 20, 100, 300, 800, 1500, 3000 })
                if (Iso2768.TryGet(code, size, out var t, out _)) { Assert.True(t >= previous); previous = t; }
        }
    }

    // ---------------- temperature ----------------

    [Fact]
    public void OneMaterialAtOneTemperatureScalesTheWholeAssembly()
    {
        var e = Mixed();
        e.IncludeTemperature = true;
        e.HotTemperature = 120;
        Run(e);
        double g = 1 + 11.5e-6 * 100;
        var hot = e.States.Single(s => s.Name == "Hot");
        Assert.Equal(0.5 * g, hot.Mean, 12);
        Assert.Equal(0.8 * g, hot.WorstMax, 12);
    }

    [Fact]
    public void AssemblyAt20DegreesIsTheReferenceCalculation()
    {
        var cold = Mixed(20);
        var reference = Run(Mixed(20)).States.Single();
        cold.IncludeTemperature = true;
        Run(cold);
        Assert.Equal(reference.WorstMin, cold.States[0].WorstMin, 14);
        Assert.Equal(reference.StatMax, cold.States[0].StatMax, 14);
        Assert.Equal(0, cold.States[0].ThermalShift, 14);
    }

    [Fact]
    public void TheMovementsOfTheContributorsAddUpToTheShiftOfTheState()
    {
        var e = Run(ToleranceStackEngine.Example());
        Assert.Equal(e.States[1].ThermalShift, e.Contributors.Sum(c => c.ColdMovement), 12);
        Assert.Equal(e.States[2].ThermalShift, e.Contributors.Sum(c => c.HotMovement), 12);
    }

    [Fact]
    public void APartsOwnTemperatureReplacesTheAssemblysInThatStateOnly()
    {
        var e = new ToleranceStackEngine
        {
            IncludeTemperature = true, HotTemperature = 80,
            Contributors = { C(100, 0.05), C(99, 0.05, -1) }
        };
        e.Contributors[1].HotTemperature = 120;
        Run(e);
        // 100 * 11.5e-6 * 60 - 99 * 11.5e-6 * 100
        Assert.Equal(0.069 - 0.11385, e.States[2].ThermalShift, 12);
        Assert.Equal(1 * 11.5e-6 * -40, e.States[1].ThermalShift, 12);
        Assert.True(e.States[2].HasOwnTemperatures);
        Assert.False(e.States[1].HasOwnTemperatures);
    }

    // ---------------- verdict and advice ----------------

    [Fact]
    public void TheVerdictIsTakenOverAllStates()
    {
        // At 20 °C the worst case fits; the aluminium housing opens the gap when hot.
        var e = new ToleranceStackEngine
        {
            RequiredMin = 0.3, RequiredMax = 0.7, IncludeTemperature = true, HotTemperature = 100,
            Contributors = { C(200.5, 0.08, alpha: 23), C(200, 0.08, -1) }
        };
        Run(e);
        Assert.Equal(StackVerdict.WorstCaseMet, e.States[0].Verdict);
        Assert.Equal(StackVerdict.NotMet, e.Verdict);
    }

    [Fact]
    public void ApplyingTheNominalCorrectionCentresTheWindow()
    {
        var e = Mixed();
        e.RequiredMin = 0; e.RequiredMax = 0.7;
        Run(e);
        Assert.Equal(StackVerdict.StatisticalOnly, e.Verdict);
        e.Contributors[0].Nominal += e.NominalCorrection!.Value;
        Run(e);
        Assert.Equal(0, e.NominalCorrection!.Value, 12);
        Assert.Equal(StackVerdict.WorstCaseMet, e.Verdict);
    }

    [Fact]
    public void ReversingEveryDirectionMirrorsTheResult()
    {
        var a = Run(Mixed(30)).States[0];
        var mirrored = Mixed(30);
        mirrored.Contributors.ForEach(c => c.Direction = -c.Direction);
        var b = Run(mirrored).States[0];
        Assert.Equal(a.WorstMin, -b.WorstMax, 12);
        Assert.Equal(a.StatMax, -b.StatMin, 12);
    }

    [Fact]
    public void SharesAddUpToOne()
    {
        var e = Run(Mixed());
        Assert.Equal(1, e.Contributors.Sum(c => c.WorstCaseShare), 12);
        Assert.Equal(1, e.Contributors.Sum(c => c.VarianceShare), 12);
    }

    [Fact]
    public void ALimitThatPrintsTheSameIsMet()
    {
        var e = Mixed();
        e.RequiredMax = 0.7999;   // worst case is 0.8000; both print 0.800
        Run(e);
        Assert.Equal(StackVerdict.WorstCaseMet, e.Verdict);
    }

    // ---------------- validation ----------------

    [Fact]
    public void AnEmptyRowIsNamedRatherThanIgnored()
    {
        var e = Mixed();
        e.Contributors.Add(new StackContributor());
        Assert.Contains(e.Validate(), m => m.Contains("A6") && m.Contains("empty"));
    }

    [Fact]
    public void AZeroNominalWithAToleranceIsAContributor()
    {
        var e = Mixed();
        e.Contributors.Add(C(0, 0.02));   // a runout
        Assert.Empty(e.Validate());
    }

    [Fact]
    public void ImpossibleInputsAreRefused()
    {
        void Refused(Action<ToleranceStackEngine> change)
        {
            var e = Mixed();
            change(e);
            Assert.NotEmpty(e.Validate());
        }
        Refused(e => e.Contributors.RemoveRange(1, 4));
        Refused(e => e.Contributors[0].Nominal = -5);
        Refused(e => e.Contributors[0].Nominal = double.NaN);
        Refused(e => e.Contributors[0].Nominal = 1e308);
        Refused(e => e.Contributors[0].Factor = 0);
        Refused(e => e.Contributors[0].SymmetricTolerance = -0.1);
        Refused(e => { e.Contributors[0].ToleranceType = StackToleranceType.Limits; e.Contributors[0].LowerDeviation = 0.1; });
        Refused(e => { e.Contributors[0].ToleranceType = StackToleranceType.Iso286; e.Contributors[0].IsoClass = "H77"; });
        Refused(e => { e.RequiredMin = 1; e.RequiredMax = 1; });
        Refused(e => e.MeanShiftPercent = 101);
        Refused(e => { e.IncludeTemperature = true; e.ColdTemperature = 90; });
        Refused(e => { e.IncludeTemperature = true; e.Contributors[2].HotTemperature = double.PositiveInfinity; });
    }

    [Fact]
    public void ARunWithoutAnyToleranceStaysFinite()
    {
        var e = Run(new ToleranceStackEngine { RequiredMin = 0, Contributors = { C(10, 0), C(9, 0, -1) } });
        Assert.Equal(1, e.States[0].StatMax);
        Assert.Null(e.MaxRejectRate);
        Assert.All(e.Contributors, c => Assert.Equal(0, c.VarianceShare));
    }

    // ---------------- the share link ----------------

    [Fact]
    public void ASharedLinkRestoresEveryInput()
    {
        var e = ToleranceStackEngine.Example();
        e.MeanShiftPercent = 15;
        e.RequiredMin = 0;                              // zero is a requirement, not "none"
        e.Contributors[0].ColdTemperature = 0;
        e.Contributors[1].Name = "Ring; 50% = \"odd\" ~|";
        e.Contributors[2].Factor = 0.5;
        e.Contributors[3].Distribution = StackDistribution.Uniform;
        e.Contributors[4].MaterialName = "";
        e.Contributors[4].Alpha = 110;

        var state = CalculationState.Deserialize(ToleranceStackShare.Write(e).Serialize())!;
        var r = ToleranceStackShare.Read(state);

        Assert.Equal(ToleranceStackShare.Write(e).Serialize(), ToleranceStackShare.Write(r).Serialize());
        Assert.Equal(0, r.RequiredMin);
        Assert.Equal(0, r.Contributors[0].ColdTemperature);
        Assert.Null(r.Contributors[0].HotTemperature);

        Run(e); Run(r);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(e.States[i].WorstMin, r.States[i].WorstMin);
            Assert.Equal(e.States[i].StatMax, r.States[i].StatMax);
        }
    }

    /// <summary>A writer that forgot a field would pass the round trip above; this one looks at each property.</summary>
    [Fact]
    public void EveryContributorInputIsCarried()
    {
        var c = new StackContributor
        {
            Name = "x", Direction = -1, Nominal = 7, Factor = 0.5, MaterialName = "", Alpha = 99,
            Distribution = StackDistribution.Triangular, ColdTemperature = -5, HotTemperature = 55
        };
        foreach (var type in Enum.GetValues<StackToleranceType>())
        {
            c.ToleranceType = type;
            c.SymmetricTolerance = 0.11; c.UpperDeviation = 0.2; c.LowerDeviation = 0.1; c.IsoClass = "H7"; c.GeneralClass = "c";
            var e = new ToleranceStackEngine { Contributors = { c } };
            var r = ToleranceStackShare.Read(ToleranceStackShare.Write(e)).Contributors.Single();
            ToleranceStackEngine.Resolve(c, out _);
            ToleranceStackEngine.Resolve(r, out _);
            Assert.Equal((c.Name, c.Direction, c.Nominal, c.Factor, c.Alpha, c.Distribution, c.ColdTemperature, c.HotTemperature, c.Upper, c.Lower),
                         (r.Name, r.Direction, r.Nominal, r.Factor, r.Alpha, r.Distribution, r.ColdTemperature, r.HotTemperature, r.Upper, r.Lower));
        }
    }

    [Fact]
    public void ALinkWithAnUnknownMaterialKeepsItsCoefficient()
    {
        var e = ToleranceStackEngine.Example();
        e.Contributors[0].MaterialName = "Somebody's own alloy";
        e.Contributors[0].Alpha = 19.3;
        var r = ToleranceStackShare.Read(ToleranceStackShare.Write(e));
        Assert.Equal("", r.Contributors[0].MaterialName);
        Assert.Equal(19.3, r.Contributors[0].Alpha);
    }

    // ---------------- the worked example ----------------

    /// <summary>
    /// The numbers wwwroot/content/tolerance-stack-up.html prints, worked by hand:
    /// mean 0.4 + 0.06 + 0.0435 + 0.06; half tolerances 0.05, 0.06, 0.0435, 0.06, 0.1.
    /// </summary>
    [Fact]
    public void TheWorkedExample()
    {
        var e = Run(ToleranceStackEngine.Example());
        Assert.All(e.Contributors, c => Assert.Equal(MaterialService.GetMaterial(c.MaterialName)!.ThermalExpansion, c.Alpha));

        var assembly = e.States[0];
        Assert.Equal(0.4, assembly.Nominal, 9);
        Assert.Equal(0.5635, assembly.Mean, 9);
        Assert.Equal(0.25, assembly.WorstMin, 9);
        Assert.Equal(0.877, assembly.WorstMax, 9);
        double rss = Math.Sqrt(0.05 * 0.05 + 2 * 0.06 * 0.06 + 0.0435 * 0.0435 + 0.1 * 0.1);
        Assert.Equal(0.5635 + rss, assembly.StatMax, 9);
        Assert.Equal(StackVerdict.StatisticalOnly, e.Verdict);
    }
}
