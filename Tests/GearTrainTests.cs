using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The strength of one mesh is tested with the gear pair. These tests look at what a train of three adds: the shared
/// idler, the resonance of three masses, the reversed bending, the forces on the shafts and the room between the outer
/// gears.
/// </summary>
public class GearTrainTests
{
    private static GearTrainEngine Run(Action<GearTrainEngine>? change = null)
    {
        var e = GearTrainEngine.Example();
        change?.Invoke(e);
        Assert.Empty(e.Validate());
        e.Calculate();
        return e;
    }

    private static GearMaterial Material(string label) => GearMaterial.ByLabel(label)!;

    [Fact]
    public void TheExampleHoldsWithoutRemarks()
    {
        var e = Run();
        Assert.Empty(e.Failures);
        Assert.Empty(e.Findings);
        Assert.Empty(e.Remarks);
    }

    [Fact]
    public void ANewEngineIsRefused() => Assert.NotEmpty(new GearTrainEngine().Validate());

    [Fact]
    public void EachMeshIsTheGearPairWithTheSameTeeth()
    {
        var e = Run();
        var pair = new GearPairEngine
        {
            Power = 15, Speed1 = 1450, ApplicationFactor = 1.25, RequiredServiceLife = 20000, NormalModule = 3, CenterDistance = 90,
            NumberOfTeeth1 = 23, NumberOfTeeth2 = 37, FaceWidth1 = 32, FaceWidth2 = 30, ProfileShiftCoeff1 = 0.2, RootRadiusCoeff = 0.38,
            QualityGrade1 = 7, QualityGrade2 = 7, AllowanceMode = ToothThicknessAllowanceMode.Din3967, TrainResonanceSpeeds = e.ResonanceSpeeds
        };
        pair.Calculate();
        Assert.Equal(pair.RootSafetyFactor1, e.RootSafety[0, 0], 9);
        Assert.Equal(pair.RootSafetyFactor2 * e.ReversalFactor, e.RootSafety[0, 1], 9);
        Assert.Equal(pair.FlankSafetyFactor2, e.FlankSafety[0, 1], 9);
        Assert.Equal(pair.ProfileShiftCoeff2, e.Gears[1].ProfileShift, 9);
    }

    [Fact]
    public void TheIdlerIsTheSameGearInBothMeshes()
    {
        var e = Run(t => { t.HelixAngle = 12; t.CentreDistance12 = 93; t.CentreDistance23 = 124; });
        var (a, b) = (e.Meshes[0], e.Meshes[1]);                        // the idler is the larger gear first, then the smaller
        Assert.Equal(a.ProfileShiftCoeff2, b.ProfileShiftCoeff1, 9);
        Assert.Equal(a.TipDiameter2, b.TipDiameter1, 9);
        Assert.Equal(a.RootDiameter2, b.RootDiameter1, 9);
        Assert.Equal(a.Asne2, b.Asne1, 9);
        Assert.Equal(a.Speed2, b.Speed1, 9);
        Assert.Equal(a.TangentialForce, b.TangentialForce, 6);
    }

    [Fact]
    public void TheIdlerDoesNotChangeTheRatio()
    {
        var e = Run();
        Assert.Equal(43.0 / 23, e.TotalRatio, 12);
        Assert.Equal(1450 * 23.0 / 43, e.Gears[2].Speed, 9);
        Assert.Equal(e.Gears[0].Torque * e.TotalRatio, e.Gears[2].Torque, 9);
        var other = Run(t => { t.Gears[1].Teeth = 41; t.CentreDistance12 = 96; t.CentreDistance23 = 126; });
        Assert.Equal(e.Gears[2].Speed, other.Gears[2].Speed, 9);
    }

    /// <summary>Turned round, with gear 3 driving at the speed it had, every tooth carries the same.</summary>
    [Fact]
    public void ATrainCarriesTheSameBothWays()
    {
        var e = Run();
        var back = Run(t =>
        {
            (t.Gears[0].Teeth, t.Gears[2].Teeth) = (43, 23);
            (t.CentreDistance12, t.CentreDistance23) = (120, 90);
            t.ProfileShift1 = e.Gears[2].ProfileShift;
            t.Speed1 = e.Gears[2].Speed;
        });
        Assert.Equal(e.RootSafety[0, 0], back.RootSafety[1, 1], 6);
        Assert.Equal(e.RootSafety[0, 1], back.RootSafety[1, 0], 6);
        Assert.Equal(e.RootSafety[1, 1], back.RootSafety[0, 0], 6);
        Assert.Equal(e.FlankSafety[1, 0], back.FlankSafety[0, 1], 6);
        Assert.Equal(e.Gears[1].ShaftForce, back.Gears[1].ShaftForce, 6);
    }

    // ============ RESONANCE, ISO 6336-1 6.4.7.5 ============

    [Fact]
    public void ResonanceSolvesTheChainOfThreeMasses()
    {
        double c1 = 20, c2 = 17, m1 = 0.011, m2 = 0.031, m3 = 0.043;
        foreach (var n in GearTrainEngine.Resonance(23, c1, c2, m1, m2, m3))
        {
            var w = Math.Pow(n * Math.PI * 23 / 30000, 2);              // of the matrix of the chain
            double a = c1 - w * m1, b = c1 + c2 - w * m2, c = c2 - w * m3;
            Assert.Equal(0, (a * (b * c - c2 * c2) - c1 * c1 * c) / (c1 * c1 * c1), 9);
        }
    }

    [Fact]
    public void WithoutTheThirdGearTheResonanceIsThatOfAPair()
    {
        var n = GearTrainEngine.Resonance(23, 20, 1e-9, 0.011, 0.031, 0.043);
        Assert.Equal(30000 / (Math.PI * 23) * Math.Sqrt(20 * (1 / 0.011 + 1 / 0.031)), n[1], 3);
    }

    [Fact]
    public void TheHigherDynamicFactorCounts()
    {
        var e = Run();
        Assert.Equal(2, e.ResonanceSpeeds.Length);
        foreach (var mesh in e.Meshes)
        {
            var used = mesh.DynamicFactor;
            foreach (var n in mesh.TrainResonanceSpeeds!.ToList())
            {
                mesh.TrainResonanceSpeeds = new[] { n };
                mesh.Calculate();
                Assert.True(mesh.DynamicFactor <= used + 1e-12);
            }
        }
    }

    // ============ REVERSED BENDING ============

    [Fact]
    public void MeanStressFactorFollowsAnnexB()
    {
        Assert.Equal(1, GearTrainEngine.MeanStressFactor(0.4, 0), 12);                       // pulsating: nothing lost
        Assert.Equal(1 / (1 + 1.2 * 0.7 / 1.3), GearTrainEngine.MeanStressFactor(0.3, -1.2), 12);
        Assert.Equal(0.5, GearTrainEngine.MeanStressRatio(GearMaterialType.CaseHardened, 2), 12);
    }

    [Fact]
    public void OnlyTheIdlerLosesStrength()
    {
        var e = Run();
        Assert.Equal(0.7, e.ReversalFactor, 12);                        // case hardened: ISO 6336-5 is the lower one
        Assert.Equal(e.Meshes[0].PermissibleRootStress1, e.RootLimit(0, 0), 9);
        Assert.Equal(0.7 * e.Meshes[0].PermissibleRootStress2, e.RootLimit(0, 1), 9);
        Assert.Equal(0.7 * e.Meshes[1].PermissibleRootStress1, e.RootLimit(1, 0), 9);

        var soft = Run(t => { foreach (var g in t.Gears) g.Material = Material("42CrMo4 - Quenched & Tempered"); });
        Assert.InRange(soft.ReversalFactor, 0.607, 0.62);               // Annex B is the lower one, close to R = -1.2
    }

    [Fact]
    public void AnOwnFactorReplacesTheReversal() => Assert.Equal(0.8, Run(t => t.OwnReversalFactor = 0.8).ReversalFactor);

    // ============ FORCES ON THE SHAFTS ============

    [Theory]
    [InlineData(0, true, HelixHand.Right)]
    [InlineData(75, false, HelixHand.Right)]
    [InlineData(-40, true, HelixHand.Left)]
    public void TheShaftForcesAreInBalance(double bend, bool clockwise, HelixHand hand)
    {
        var e = Run(t => { t.Bend = bend; t.Clockwise = clockwise; t.HelixHand1 = hand; t.HelixAngle = 15; t.CentreDistance12 = 94; t.CentreDistance23 = 125; });
        Assert.Equal(0, e.Gears.Sum(g => g.ForceX), 6);
        Assert.Equal(0, e.Gears.Sum(g => g.ForceY), 6);
        Assert.Equal(0, e.Gears.Sum(g => g.AxialForce), 6);
        Assert.Equal(0, e.Gears[1].AxialForce, 6);

        // Moments about the centre of gear 2: the shafts of 1 and 3 against the torques of 1 and 3.
        double x3 = 125 * Math.Cos(bend * Math.PI / 180), y3 = 125 * Math.Sin(bend * Math.PI / 180);
        double turn = clockwise ? -1 : 1;
        double forces = -(-94 * e.Gears[0].ForceY + x3 * e.Gears[2].ForceY - y3 * e.Gears[2].ForceX) / 1000;   // of the bearings, Nm
        double torques = turn * (e.Gears[0].Torque - e.Gears[2].Torque);
        Assert.Equal(0, forces + torques, 6);
    }

    [Fact]
    public void InARowTheIdlerCarriesTwiceTheTangentialForce()
    {
        // Same centre distance factor on both sides, so the radial forces cancel.
        var e = Run(t => { t.Bend = 0; t.CentreDistance12 = 90; t.CentreDistance23 = 120; t.ProfileShift1 = 0; });
        Assert.Equal(0, e.Gears[1].ForceX, 6);
        Assert.Equal(2 * e.Meshes[0].WorkingTangentialForce, Math.Abs(e.Gears[1].ForceY), 6);
        // Clockwise gear 1 comes down on its right side and presses the idler down.
        Assert.True(e.Gears[1].ForceY < 0);
        Assert.True(Run(t => { t.Bend = 0; t.Clockwise = false; }).Gears[1].ForceY > 0);
    }

    [Fact]
    public void BendingTheRowTowardsTheForceRelievesOrLoadsTheIdler()
    {
        double At(double bend) => Run(t => { t.Bend = bend; t.Gears[1].Teeth = 60; t.CentreDistance12 = 124.5; t.CentreDistance23 = 154.5; }).Gears[1].ShaftForce;
        Assert.True(At(60) < At(0) != At(-60) < At(0));
        var e = Run(t => { t.Bend = 90; });
        double ft = e.Meshes[0].WorkingTangentialForce, fr = e.Meshes[0].WorkingRadialForce;
        // From gear 1 the idler gets (fr, -ft). It turns anticlockwise, so its top pushes gear 3 to the left and up,
        // and gets (ft, -fr) back.
        Assert.Equal(fr + ft, e.Gears[1].ForceX, 6);
        Assert.Equal(-ft - fr, e.Gears[1].ForceY, 6);
    }

    /// <summary>The axial force from the tooth itself: a point on a right-hand tooth goes round as it goes along.</summary>
    [Fact]
    public void TheAxialForceIsNormalToTheTooth()
    {
        var e = Run(t => { t.Clockwise = false; t.HelixAngle = 15; t.CentreDistance12 = 94; t.CentreDistance23 = 125; t.Bend = 0; });
        // Along the tooth of a right-hand gear: (tangential, axial) = (sin b, cos b). Gear 1 drives anticlockwise, so its
        // tooth is pushed back: tangential -F_t. No friction: nothing along the tooth.
        double b = 15 * Math.PI / 180, ft = e.Meshes[0].TangentialForce;
        Assert.Equal(0, -ft * Math.Sin(b) + e.Gears[0].AxialForce * Math.Cos(b), 6);
        Assert.Equal(-e.Gears[0].AxialForce, e.Gears[2].AxialForce, 6);
        // In a row both axial forces tilt the idler the same way, on the two working radii.
        Assert.Equal(Math.Abs(e.Gears[0].AxialForce) * (e.Meshes[0].WorkingPitchDiameter2 + e.Meshes[1].WorkingPitchDiameter1) / 2000, e.Gears[1].TiltingMoment, 6);
    }

    // ============ ARRANGEMENT ============

    [Fact]
    public void GearsOneAndThreeMustNotTouch()
    {
        var e = Run(t => t.Bend = 0);
        Assert.Equal(210, e.OuterCentreDistance, 9);
        Assert.Equal(210 - (e.Gears[0].TipDiameter + e.Gears[2].TipDiameter) / 2, e.Gap, 9);

        var folded = Run(t => t.Bend = 130);
        Assert.True(folded.Gap < 0);
        Assert.Contains(folded.Failures, f => f.StartsWith("Gears 1 and 3 run into each other"));
        Assert.True(folded.MeshWorks);                                  // the teeth are as good as before
        Assert.Empty(folded.Findings);
    }

    [Fact]
    public void AMeshThatFoulsIsAFailureAndHidesItsSafety()
    {
        var e = Run(t => { t.Gears[0].Teeth = 8; t.ProfileShift1 = -0.5; t.CentreDistance12 = 67.5; });
        Assert.NotEmpty(e.Failures);
        Assert.False(e.MeshWorks);
        Assert.Empty(e.Findings);
        Assert.Equal(0, e.LargestPower);
    }

    [Fact]
    public void AnImpossibleCentreDistanceIsRefused()
    {
        var e = GearTrainEngine.Example();
        e.CentreDistance12 = 80;
        Assert.Contains(e.Validate(), m => m.StartsWith("Gears 1 and 2 cannot mesh"));
        e.CentreDistance12 = 130;
        Assert.Contains(e.Validate(), m => m.StartsWith("The centre distance of gears 1 and 2"));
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
        var e = Run();
        var limit = Run(t => t.Power = e.LargestPower);
        Assert.Equal(1, limit.Checks.Min(c => c.Value / c.Required), 2);
        Assert.Equal(15, e.Power);
        Assert.Equal(15 * 9550.0 / 1450, e.Meshes[0].Torque1, 6);       // the search leaves the run of the entered power behind
    }

    [Theory]
    [InlineData(1.2, 1)]
    [InlineData(2, 1.3)]
    public void MoreLoadIsNeverSafer(double power, double factor)
    {
        var e = Run();
        var more = Run(t => { t.Power *= power; t.ApplicationFactor *= factor; });
        for (var i = 0; i < e.Checks.Count; i++) Assert.True(more.Checks[i].Value < e.Checks[i].Value);
    }

    [Fact]
    public void UndercutIsRemarked()
    {
        var e = Run(t => { t.Gears[0].Teeth = 15; t.CentreDistance12 = 78; t.ProfileShift1 = 0; });
        Assert.Contains(e.Remarks, r => r.StartsWith("Gear 1 is undercut"));
    }
}
