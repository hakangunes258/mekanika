using MechanicalCalculatorWeb.Services;
using Xunit;
using static MechanicalCalculatorWeb.Services.PlanetaryMember;

namespace Mekanika.Tests;

/// <summary>
/// The strength of a mesh is tested with the gear pair, the reversed bending with the three-gear train. These tests look
/// at what a planetary gear adds: speeds and torques, the share of each planet, the load cycles, the resonance of sun
/// and planets, and whether the planets can be assembled.
/// </summary>
public class PlanetaryGearTests
{
    private static PlanetaryGearEngine Run(Action<PlanetaryGearEngine>? change = null)
    {
        var e = PlanetaryGearEngine.Example();
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    [Fact]
    public void TheExampleHoldsWithoutRemarks()
    {
        var e = Run();
        Assert.Empty(e.Failures);
        Assert.Empty(e.Findings);
        Assert.Empty(e.Remarks);
    }

    [Fact]
    public void ANewEngineIsRefused() => Assert.NotEmpty(new PlanetaryGearEngine().Validate());

    // ============ SPEEDS AND TORQUES ============

    /// <summary>The six ratios of every textbook, with k = z_r / z_s = 75/21.</summary>
    [Theory]
    [InlineData(Ring, Sun, 1 + 75.0 / 21)]
    [InlineData(Ring, Carrier, 1 / (1 + 75.0 / 21))]
    [InlineData(Sun, Ring, 1 + 21.0 / 75)]
    [InlineData(Sun, Carrier, 1 / (1 + 21.0 / 75))]
    [InlineData(Carrier, Sun, -75.0 / 21)]
    [InlineData(Carrier, Ring, -21.0 / 75)]
    public void TheRatiosAreThoseOfTheTextbook(PlanetaryMember standing, PlanetaryMember driving, double ratio)
    {
        var e = Run(g => (g.Fixed, g.Driving) = (standing, driving));
        Assert.Equal(ratio, e.Ratio, 9);
        Assert.Equal(0, e.Speed(standing), 12);
        Assert.Equal(1500, e.Speed(driving), 9);

        // Rolling without slipping: at both pitch points planet and gear move together (reference radii 21, 27, 75).
        double wc = e.Speed(Carrier), wp = wc - (e.Speed(Sun) - wc) * 21 / 27;
        Assert.Equal(21 * e.Speed(Sun), 48 * wc - 27 * wp, 6);
        Assert.Equal(75 * e.Speed(Ring), 48 * wc + 27 * wp, 6);
        Assert.Equal(Math.Abs(wp - wc), e.PlanetPinSpeed, 6);
    }

    [Theory]
    [InlineData(Ring, Sun)]
    [InlineData(Ring, Carrier)]
    [InlineData(Sun, Ring)]
    [InlineData(Sun, Carrier)]
    [InlineData(Carrier, Sun)]
    [InlineData(Carrier, Ring)]
    public void TorquesAndPowersAreInBalance(PlanetaryMember standing, PlanetaryMember driving)
    {
        var e = Run(g => (g.Fixed, g.Driving) = (standing, driving));
        Assert.Equal(0, e.Torques.Sum(), 9);
        double In(PlanetaryMember m) => e.Torque(m) * e.Speed(m) * Math.PI / 30000;
        Assert.Equal(10, In(driving), 9);
        var lost = 10 + In(e.Driven);
        Assert.Equal(1 - e.Efficiency, lost / 10, 9);
        Assert.InRange(e.Efficiency, 0.95, 0.9999);
        // What is lost is the share of the power that rolls through the teeth, 2 % on the way from its source.
        Assert.InRange(lost / e.RollingPower, 0.0190, 0.0205);
        Assert.Equal(1, Run(g => (g.Fixed, g.Driving, g.BasicEfficiency) = (standing, driving, 1)).Efficiency, 12);
    }

    [Fact]
    public void WithTheRingStandingTheEfficiencyIsTheKnownFormula()
        => Assert.Equal((1 + 75.0 / 21 * 0.98) / (1 + 75.0 / 21), Run().Efficiency, 12);

    // ============ LOAD ON THE TEETH ============

    [Fact]
    public void EachMeshIsTheGearPairWithOnePlanetsShare()
    {
        var e = Run();
        double relative = 1500 - 1500 / (1 + 75.0 / 21), torque = 30000 / Math.PI * 10 / 1500 / 3;
        var pair = new GearPairEngine
        {
            Power = torque * relative * Math.PI / 30000, Speed1 = relative * 21 / 27, ApplicationFactor = 1.25 * 1.2, RequiredServiceLife = 20000,
            NormalModule = 2, CenterDistance = 48.9, NumberOfTeeth1 = 27, NumberOfTeeth2 = 75, FaceWidth1 = 30, FaceWidth2 = 32, InternalGear = true,
            RingOuterDiameter = 175, ProfileShiftCoeff1 = e.Gears[1].ProfileShift, RootRadiusCoeff = 0.38, QualityGrade1 = 7, QualityGrade2 = 7,
            AllowanceMode = ToothThicknessAllowanceMode.Din3967, TrainResonanceSpeeds = e.Meshes[1].TrainResonanceSpeeds, ContactsPerTurn2 = 3,
            Material2 = GearMaterial.ByLabel("42CrMo4 - Quenched & Tempered")!
        };
        pair.Calculate();
        Assert.Equal(pair.RootSafetyFactor1 * e.ReversalFactor, e.RootSafety[1, 0], 9);
        Assert.Equal(pair.RootSafetyFactor2, e.RootSafety[1, 1], 9);
        Assert.Equal(pair.FlankSafetyFactor2, e.FlankSafety[1, 1], 9);
        Assert.Equal(pair.ProfileShiftCoeff2, e.Gears[2].ProfileShift, 9);
        Assert.InRange(e.Meshes[0].TangentialForce / (2000 * torque / 42), 0.9999, 1.0001);        // the pair engine rounds 30000/π to 9550
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void ThePlanetIsTheSameGearInBothMeshes(double helix)
    {
        var e = Run(g => { g.HelixAngle = helix; if (helix > 0) g.CentreDistance = 50; });
        var (a, b) = (e.Meshes[0], e.Meshes[1]);                        // with the sun it is the larger gear, with the ring the smaller
        Assert.Equal(a.ProfileShiftCoeff2, b.ProfileShiftCoeff1, 9);
        Assert.Equal(a.TipDiameter2, b.TipDiameter1, 9);
        Assert.Equal(a.RootDiameter2, b.RootDiameter1, 9);
        Assert.Equal(a.Speed2, b.Speed1, 9);
        Assert.Equal(a.TangentialForce, b.TangentialForce, 6);
        Assert.Equal(a.AxialForce, b.AxialForce, 6);
        Assert.NotEqual(a.HelixHand1, b.HelixHand1);
    }

    [Theory]
    [InlineData(24, 24, 72, 48.9)]
    [InlineData(30, 21, 72, 51.8)]
    public void APlanetSmallerThanTheSunIsHandledTheOtherWayRound(int sun, int planet, int ring, double a)
    {
        var e = Run(g => { (g.Gears[0].Teeth, g.Gears[1].Teeth, g.Gears[2].Teeth, g.CentreDistance) = (sun, planet, ring, a); });
        Assert.Equal(e.Gears[0].ReferenceDiameter, 2.0 * sun, 9);
        Assert.Equal(e.Gears[1].ReferenceDiameter, 2.0 * planet, 9);
        Assert.Equal(3 * 60e-6 * 20000 * (1500 - e.Speed(Carrier)), e.Gears[0].LoadCycles, 6);
        Assert.Equal(60e-6 * 20000 * e.PlanetPinSpeed, e.Gears[1].LoadCycles, 6);
        Assert.Equal(0.7, e.RootLimit(0, 1) / (planet < sun ? e.Meshes[0].PermissibleRootStress1 : e.Meshes[0].PermissibleRootStress2), 9);
    }

    /// <summary>Counted, not calculated: how often a planet passes a tooth of the sun and of the ring.</summary>
    [Fact]
    public void SunAndRingAreLoadedOncePerPlanet()
    {
        var e = Run(g => g.ServiceLife = 1);
        int sun = 0, ring = 0;
        const int steps = 2_000_000;
        double carrier = 0, own = 0;
        for (var i = 0; i < steps; i++)
        {
            double c = e.Speed(Carrier) * 60 / steps, s = e.Speed(Sun) * 60 / steps;
            sun += Passed(carrier - own, carrier + c - own - s);
            ring += Passed(carrier, carrier + c);
            (carrier, own) = (carrier + c, own + s);
        }
        Assert.InRange(e.Gears[0].LoadCycles * 1e6, sun - 3, sun + 3);
        Assert.InRange(e.Gears[2].LoadCycles * 1e6, ring - 3, ring + 3);

        static int Passed(double from, double to) => (int)Math.Abs(Math.Floor(3 * to) - Math.Floor(3 * from));
    }

    [Fact]
    public void ThePlanetsShareFollowsTheirNumber()
    {
        Assert.Equal(1.0, PlanetaryGearEngine.DefaultLoadSharing(1), 12);
        Assert.Equal(1.2, PlanetaryGearEngine.DefaultLoadSharing(3), 12);
        Assert.Equal(1.3, PlanetaryGearEngine.DefaultLoadSharing(4), 12);
        double At(int n) => Run(g => (g.Planets, g.Gears[2].Teeth, g.Gears[0].Teeth, g.Gears[1].Teeth, g.CentreDistance) = (n, 72, 24, 24, 48.9)).LargestPower;
        Assert.True(At(4) > At(3) && At(3) > At(2));
        Assert.True(Run(g => g.OwnLoadSharing = 2).LargestPower < Run().LargestPower);
    }

    // ============ RESONANCE, ISO 6336-1 6.4.7.4 ============

    /// <summary>
    /// The two speeds are the vibration of a sun with planets that hang on it by their teeth, and of a planet on the
    /// teeth of a ring that does not move. Both are solved here as they stand.
    /// </summary>
    [Fact]
    public void TheResonanceIsThatOfSunAndPlanets()
    {
        var e = Run();
        var d = e.Meshes[0].DynamicResult!;
        double Mass(double tip, double root, double b) => Math.PI / 8 * 7.85e-6 * Math.Pow((tip + root) / 2, 4) / (b * b);
        double sun = Mass(e.Gears[0].TipDiameter, e.Gears[0].RootDiameter, e.Meshes[0].BaseDiameter1), planet = Mass(e.Gears[1].TipDiameter, e.Gears[1].RootDiameter, e.Meshes[0].BaseDiameter2);
        double Speed(double w2) => 30000 / (Math.PI * 21) * Math.Sqrt(w2);
        // (3c − w² m_s)(c − w² m_p) = 3c²
        double c = d.cPrime, w2 = c * (1 / planet + 3 / sun);
        Assert.Equal(0, ((3 * c - w2 * sun) * (c - w2 * planet) - 3 * c * c) / (c * c), 9);
        Assert.InRange(e.ResonanceSpeeds[0] / Speed(w2), 0.999, 1.001);
        Assert.InRange(e.ResonanceSpeeds[1] / Speed(c / planet), 0.999, 1.001);
    }

    // ============ ARRANGEMENT ============

    [Fact]
    public void ThePlanetsMustFitBetweenTheTeeth()
    {
        Assert.False(Run(g => g.Planets = 5).CanBeSpacedEvenly);
        Assert.Contains(Run(g => g.Planets = 5).Failures, f => f.Contains("must be divisible by 5"));
        Assert.True(Run(g => g.Planets = 4).CanBeSpacedEvenly);
    }

    [Fact]
    public void ThePlanetsMustPassEachOther()
    {
        var e = Run();
        Assert.Equal(48.9 * Math.Sqrt(3) - e.Gears[1].TipDiameter, e.PlanetGap, 9);
        var six = Run(g => g.Planets = 6);
        Assert.True(six.PlanetGap < 0);
        Assert.Contains(six.Failures, f => f.StartsWith("The planets run into each other"));
        Assert.True(six.MeshWorks);
    }

    [Fact]
    public void WithoutProfileShiftTheRingRunsIntoTheRootOfThePlanets()
    {
        var e = Run(g => (g.CentreDistance, g.SunProfileShift) = (48, 0));
        Assert.Contains(e.Failures, f => f.StartsWith("The tips of the ring"));
        Assert.Empty(e.Findings);
        Assert.Equal(0, e.LargestPower);
    }

    [Fact]
    public void ImpossibleInputsAreRefused()
    {
        List<string> With(Action<PlanetaryGearEngine> c) { var e = PlanetaryGearEngine.Example(); c(e); return e.Validate(); }
        Assert.Contains(With(e => e.Driving = Ring), m => m.Contains("stand still and drive"));
        Assert.Contains(With(e => e.Gears[2].Teeth = 60), m => m.StartsWith("The centre distance does not suit") || m.StartsWith("Planets and ring cannot mesh"));
        Assert.Contains(With(e => e.CentreDistance = 44), m => m.StartsWith("Sun and planets cannot mesh"));
        Assert.Contains(With(e => e.RingOutsideDiameter = 150), m => m.StartsWith("The outside diameter of the ring"));
        Assert.Contains(With(e => e.Gears[2].Teeth = 28), m => m.StartsWith("The ring needs more teeth"));
    }

    // ============ PINS ============

    [Fact]
    public void ThePinsCarryTheTorqueOfTheCarrier()
    {
        var e = Run(g => (g.BasicEfficiency, g.OwnLoadSharing) = (1, 1));
        Assert.Equal(Math.Abs(e.Torque(Carrier)), 3 * e.PinForce * 48.9 / 1000, 9);
        Assert.Equal(2 * e.Meshes[0].WorkingTangentialForce, e.PinForce, 0);
        Assert.InRange(e.PinForce / (e.Meshes[0].WorkingTangentialForce + e.Meshes[1].WorkingTangentialForce), 0.999, 1.001);
        double kg = 7850 * Math.PI / 4 * 0.054 * 0.054 * 0.03, w = 1500 / (1 + 75.0 / 21) * Math.PI / 30;
        Assert.Equal(kg * w * w * 0.0489, e.CentrifugalForce, 6);
    }

    // ============ VERDICT ============

    [Fact]
    public void EveryFailedCheckReachesTheFindings()
    {
        var e = Run(t => t.Power = 150);
        Assert.All(e.Checks.Where(c => c.Value < c.Required), c => Assert.Contains(c, e.Findings));
        Assert.Contains(e.Findings, c => c.Level == GearTrainLevel.Fail);
    }

    [Fact]
    public void AtTheLargestPowerOneCheckIsJustMet()
    {
        var limit = Run(t => t.Power = Run().LargestPower);
        Assert.Equal(1, limit.Checks.Min(c => c.Value / c.Required), 2);
    }

    [Fact]
    public void AThinRingAndATurningRingAreRemarked()
    {
        Assert.Contains(Run(g => g.RingOutsideDiameter = 163).Remarks, r => r.StartsWith("The rim of the ring"));
        Assert.Contains(Run(g => (g.Fixed, g.Driving) = (Carrier, Sun)).Remarks, r => r.StartsWith("The ring turns"));
    }
}
