// The vectors of src/fire/spread/math.test.ts, sections 7.2 to 8.10 (the attribution vectors are in A6).
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.A5;

[TestClass]
public sealed class SpreadMathTests
{
    static readonly double D = Math.Sqrt(0.5);

    static EllipseSpeedsOut Speeds(double rHyb, double gain, double build, double rw, double r0, double thetaE, double side, double lb, double cap = double.PositiveInfinity) =>
        SpreadMath.EllipseSpeeds(rHyb, gain, build, rw, r0, thetaE, side, lb, cap, SpreadMath.CreateEllipseSpeedsOut());

    static double Offset(EllipseSpeedsOut e, double psi) => SpreadMath.OffsetEllipseSpeed(e.RH, e.RB, e.RF, Math.Cos(psi));

    /// <summary>What:  the corrected CFL time bound at spec speeds, cell sizes and viscosities.
    /// Why:   a time step over the bound makes the front unstable.
    /// ELI18: The computer must not jump more than a cell in one step.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void CflBoundDt_SpecInputs_SpecSeconds()
    {
        // Arrange

        // Act
        double[] got =
        [
            SpreadMath.CflBoundDt(1, D, D, 20), SpreadMath.CflBoundDt(1, 1, 0, 20), SpreadMath.CflBoundDt(3, D, D, 20), SpreadMath.CflBoundDt(1, D, D, 30),
            SpreadMath.CflBoundDt(6, D, D, 30), SpreadMath.CflBoundDt(1, D, D, 20, 0), SpreadMath.CflBoundDt(1, D, D, 20, 0.1), SpreadMath.CflBoundDt(1, D, D, 20, 0.4),
        ];
        string[] printed = ["8.13", "10.0", "2.71", "12.19", "2.03", "12.73", "9.92", "5.97"];

        // Assert
        for (int i = 0; i < got.Length; i++) Vector.Check(got[i], printed[i], 0, $"bound {i}");
        Assert.AreEqual(double.PositiveInfinity, SpreadMath.CflBoundDt(0, D, D, 20));
    }

    /// <summary>What:  the hybrid head for five wind directions on a 20 degree slope.
    /// Why:   wind and slope would combine in a wrong direction.
    /// ELI18: The wind pushes the fire one way, the hill another way. This finds the result.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(90d, "90.0", "6724.0")]
    [DataRow(45d, "46.8", "3224.6")]
    [DataRow(0d, "2.7", "1682.8")]
    [DataRow(270d, "270", "960.6")]
    public void HybridHeadDeg_SlopeAndWind_SpecHeadAndRate(double windTo, string e, string rHyb)
    {
        // Arrange

        // Act
        HybridOut o = SpreadMath.HybridHeadDeg(26, 1681, 20, 90, windTo);

        // Assert
        Vector.Check(o.E, e);
        Vector.Check(o.RHyb, rHyb);
    }

    /// <summary>What:  the head with calm air on a slope, and with calm air on flat ground.
    /// Why:   calm weather would give a NaN direction or a head of zero.
    /// ELI18: With no wind, the fire goes uphill. On flat ground it makes a circle.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void HybridHeadDeg_Calm_UpslopeOrNeutral()
    {
        // Arrange

        // Act
        HybridOut slope = SpreadMath.HybridHeadDeg(26, 26, 20, 90, null);
        HybridOut flat = SpreadMath.HybridHeadDeg(20, 20, 0, double.NaN, null);

        // Assert
        Vector.Check(slope.E, "90");
        Vector.Check(slope.RHyb, "104.0");
        Assert.AreEqual(20, flat.RHyb, 1e-9);
        Assert.AreEqual(0, flat.ThetaE);
    }

    /// <summary>What:  head, back and flank speeds on a calm 30 degree plane, and the speed at 45 and 135 degrees.
    /// Why:   the back and the flanks of a fire on a slope would be wrong.
    /// ELI18: Downhill, the fire is slow. Uphill, it is fast.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EllipseSpeeds_CalmThirtyDegrees_SpecSpeeds()
    {
        // Arrange
        HybridOut h = SpreadMath.HybridHeadDeg(26, 26, 30, 0, null);

        // Act
        EllipseSpeedsOut e = Speeds(h.RHyb, 1, 1, 26, 26, h.ThetaE, 0, 1);

        // Assert
        Vector.Check(e.RH / 26, "8.0");
        Vector.Check(e.RB / 26, "0.533");
        Vector.Check(e.RF / 26, "1.0");
        Vector.Check(Offset(e, Math.PI / 4) / 26, "5.739");
        Vector.Check(Offset(e, 3 * Math.PI / 4) / 26, "0.459");
    }

    /// <summary>What:  the support function of the offset ellipse, upslope wind case and flat case.
    /// Why:   the front normal speed uses this function at every band cell.
    /// ELI18: The speed at an angle from the head.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void OffsetEllipseSpeed_WindyAndFlat_SpecSpeeds()
    {
        // Arrange
        string[] windy = ["6724.0", "4759.8", "222.5", "17.1", "16.8"];
        string[] flat = ["1.0", "0.7518", "0.2679", "0.0955", "0.0718"];

        // Act
        EllipseSpeedsOut w = Speeds(6724, 1, 1, 1681, 26, 20, 0, 3.843);
        EllipseSpeedsOut f = Speeds(1, 1, 1, 1, 0.01, 0, 0, 2);

        // Assert
        Vector.Check(w.RB, "16.84");
        Vector.Check(w.RF, "222.5");
        for (int q = 0; q < 5; q++)
        {
            Vector.Check(Offset(w, q * Math.PI / 4), windy[q], 0, $"windy {q}");
            Vector.Check(Offset(f, q * Math.PI / 4), flat[q], 0, $"flat {q}");
        }
    }

    /// <summary>What:  the forest speed cap and the shrink of a young fire by the build-up fraction.
    /// Why:   a forest fire would pass the 15 km/h cap, or a new fire would start at full speed.
    /// ELI18: There is a maximum speed. A new fire starts small.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EllipseSpeeds_CapAndBuild_HeadLimited()
    {
        // Arrange

        // Act
        EllipseSpeedsOut capped = Speeds(40000, 1, 1, 10000, 30, 0, 0, 3, 15000);
        EllipseSpeedsOut young = Speeds(1000, 1, 0.5, 1000, 20, 0, 0, 3);

        // Assert
        Assert.AreEqual(15000, capped.RH);
        Assert.IsTrue(capped.Capped);
        Assert.AreEqual(2, young.LbB, 1e-12);
        Assert.AreEqual(500, young.RH, 1e-9);
    }

    /// <summary>What:  the breach probability of a fire break for five intensities and widths.
    /// Why:   fire breaks would hold too often or never.
    /// ELI18: A strong fire can jump a road. This gives the chance.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(2000d, 3d, false, "0.291")]
    [DataRow(2000d, 5d, false, "0.054")]
    [DataRow(5000d, 10d, true, "0.345")]
    [DataRow(5000d, 3d, true, "0.883")]
    [DataRow(10000d, 3d, true, "0.979")]
    public void BreachProbability_SpecBreaks_SpecChance(double intensity, double width, bool trees, string printed)
    {
        // Arrange

        // Act
        double p = SpreadMath.BreachProbability(intensity, width, trees);

        // Assert
        Vector.Check(p, printed);
    }

    /// <summary>What:  the attachment score and the steady gain of the amplifier at seven slopes.
    /// Why:   the eruptive acceleration would start on the wrong slopes.
    /// ELI18: In a steep gully, a fire can suddenly go faster.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(15d, 0d, "0.004", "1.000")]
    [DataRow(20d, 0.5, "0.104", "1.016")]
    [DataRow(22d, 1d, "0.500", "1.375")]
    [DataRow(25d, 1d, "0.881", "2.164")]
    [DataRow(28d, 1d, "0.982", "2.447")]
    [DataRow(30d, 0.2, "0.398", "1.238")]
    [DataRow(35d, 1d, "1.000", "2.499")]
    public void AttachmentScoreAndGain_SpecSlopes_SpecValues(double theta, double trench, string a, string g)
    {
        // Arrange

        // Act
        double score = SpreadMath.AttachmentScore(theta, trench, 1);
        double gain = SpreadMath.AmplifierGain(score, score, 0);

        // Assert
        Vector.Check(score, a);
        Vector.Check(gain, g);
    }

    /// <summary>What:  the wind alignment weight and the exponential relaxation of the engagement.
    /// Why:   the amplifier would react at once, or a cross wind would not weaken it.
    /// ELI18: The extra speed grows slowly and needs the right wind.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void AlignmentAndRelaxation_SpecInputs_SpecValues()
    {
        // Arrange

        // Act
        double[] weights =
        [
            SpreadMath.AlignmentWeight(90, 5), SpreadMath.AlignmentWeight(45, 30), SpreadMath.AlignmentWeight(150, 30), SpreadMath.AlignmentWeight(90, 30),
        ];

        // Assert
        Assert.AreEqual(1, weights[0]);
        Assert.AreEqual(1, weights[1]);
        Assert.AreEqual(0.5, weights[2]);
        Assert.AreEqual(0.75, weights[3], 1e-12);
        Assert.AreEqual(1, SpreadMath.AmplifierGain(1, 1, 1));
        Assert.AreEqual(1 - Math.Exp(-1), SpreadMath.RelaxEngagement(0, 1, 180), 1e-12);
        Assert.AreEqual(0.3, SpreadMath.RelaxEngagement(0.3, 1, 0));
    }

    /// <summary>What:  the gully steering turns the head toward the gully axis, only in a gully and within 90 degrees.
    /// Why:   fires in gullies would not follow the gully.
    /// ELI18: A gully guides the fire.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void GullySteer_HeadUpSideWall_TurnsHalfWay()
    {
        // Arrange
        HybridOut o = SpreadMath.HybridHeadDeg(26, 26, 30, 90, null);
        double t = Math.Tan(30 * Math.PI / 180);

        // Act
        double w = SpreadMath.GullySteer(o, 0.8, 30, 22.5);
        double turned = o.E;
        SpreadMath.FinishHybrid(26, t, 0, o);

        // Assert
        Assert.AreEqual(0.5, w, 1e-12);
        Assert.AreEqual(60, turned, 1e-9);
        Assert.AreEqual(Math.Atan(t * Math.Cos(30 * Math.PI / 180)) * (180 / Math.PI), o.ThetaE, 1e-6);
        Assert.AreEqual(0, SpreadMath.GullySteer(o, 0.4, 30, 25));
        Assert.AreEqual(0, SpreadMath.GullySteer(o, 0.8, 250, 25));
    }

    /// <summary>What:  the build-up fraction with time and the origin time of a line ignition.
    /// Why:   a new fire would reach full speed at the wrong time.
    /// ELI18: A fire needs some minutes to get its full speed.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void BuildFraction_SpecAges_SpecFractions()
    {
        // Arrange
        double[] minutes = [1, 6, 10, 20, 26];
        string[] printed = ["0.109", "0.498", "0.683", "0.900", "0.950"];

        // Act
        double[] got = [.. minutes.Select(m => SpreadMath.BuildFraction(m * 60))];

        // Assert
        for (int q = 0; q < got.Length; q++) Vector.Check(got[q], printed[q]);
        Assert.AreEqual(0.1, SpreadMath.BuildFraction(0));
        Assert.AreEqual(1 - Math.Exp(-2.3), SpreadMath.BuildFraction(600, true), 1e-9);
        Assert.AreEqual(0.5, SpreadMath.BuildFraction(0 - SpreadMath.LineIgnitionOrigin(0, 250)), 1e-9);
        Assert.AreEqual(0.9, SpreadMath.BuildFraction(0 - SpreadMath.LineIgnitionOrigin(0, 2000)), 1e-9);
        Assert.AreEqual(100, SpreadMath.LineIgnitionOrigin(100, 0));
    }

    /// <summary>What:  the VLS score and the lee separation weight at spec inputs.
    /// Why:   lateral spread on lee slopes would start in the wrong places.
    /// ELI18: Behind a ridge, a fire can move sideways.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void VlsScoreAndLeeSeparation_SpecInputs_SpecValues()
    {
        // Arrange
        const double WindTo = 90;

        // Act
        double lee90 = SpreadMath.LeeAlignment(90, WindTo);

        // Assert
        Vector.Check(SpreadMath.VlsScore(25, lee90, 30 / 3.6, 1, 6), "0.784");
        Vector.Check(SpreadMath.VlsScore(22, SpreadMath.LeeAlignment(120, WindTo), 30 / 3.6, 1, 6), "0.315");
        Vector.Check(SpreadMath.VlsScore(30, lee90, 5, 1, 6), "0.500");
        Vector.Check(SpreadMath.VlsScore(30, lee90, 40 / 3.6, 1, 10), "0.500");
        Assert.AreEqual(0, SpreadMath.VlsScore(30, 1, 10, 0, 6));
        Assert.AreEqual(0, SpreadMath.VlsScore(30, 1, 2.5, 1, 6));
        Assert.AreEqual(0, SpreadMath.VlsScore(30, SpreadMath.LeeAlignment(double.NaN, WindTo), 10, 1, 6));
        Assert.AreEqual(0, SpreadMath.VlsScore(30, 1, double.NaN, 1, 6));
        Vector.Check(SpreadMath.LeeSeparation(20, 1, 6, true), "0.370");
        Vector.Check(SpreadMath.LeeSeparation(25, 1, 6, true), "0.741");
        Vector.Check(SpreadMath.LeeSeparation(25, 1, 5.56, true), "0.506");
        Vector.Check(SpreadMath.LeeSeparation(18, Math.Cos(20 * Math.PI / 180), 4, true), "0.000");
        Vector.Check(SpreadMath.LeeSeparation(30, Math.Cos(45 * Math.PI / 180), 8, true), "0.598");
        Assert.AreEqual(0, SpreadMath.LeeSeparation(30, 1, 8, false));
    }

    /// <summary>What:  the mean and the pulses of the VLS lateral rate over one period.
    /// Why:   the sideways spread would have the wrong speed.
    /// ELI18: The sideways speed goes up and down.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void VlsLateralRate_OnePeriod_SpecMeanAndPeaks()
    {
        // Arrange
        static double Mean(double vls)
        {
            double s = 0;
            for (int q = 0; q < 720; q++) s += SpreadMath.VlsLateralRate(vls, q / 720.0 * 750, 750);
            return s / 720 * 3.6;
        }

        // Act
        double a = Mean(0.5 + 0.5 * (2.0 / 3));
        double b = Mean(1);

        // Assert
        Vector.Check(a, "2.0");
        Vector.Check(b, "2.8");
        Vector.Check(SpreadMath.VlsLateralRate(1, 750.0 / 4, 750) * 3.6, "5.04");
        Vector.Check(SpreadMath.VlsLateralRate(1, 3 * 750.0 / 4, 750) * 3.6, "0.56");
    }

    /// <summary>What:  the geometric junction factor at five angles and the boost that uses it.
    /// Why:   two merging fire lines would not accelerate, or too much.
    /// ELI18: When two fire lines meet in a V, the point runs fast.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Junction_SpecAngles_SpecFactors()
    {
        // Arrange
        double[] angles = [10, 20, 30, 40, 60];
        string[] printed = ["11.47", "5.76", "3.86", "2.92", "2.00"];

        // Act
        double[] got = [.. angles.Select(SpreadMath.JunctionGeometric)];

        // Assert
        for (int q = 0; q < got.Length; q++) Vector.Check(got[q], printed[q]);
        Vector.Check(SpreadMath.JunctionBoost(10), "3.5");
        Vector.Check(SpreadMath.JunctionBoost(60), "1.5");
        Assert.AreEqual(3.5, SpreadMath.JunctionBoost(0), 1e-12);
    }

    /// <summary>What:  the Byram convective number at spec inputs, in calm air and without intensity.
    /// Why:   the plume-driven fire test would fire at the wrong time.
    /// ELI18: This number says if the smoke column is stronger than the wind.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void ByramConvectiveNumber_SpecInputs_SpecValues()
    {
        // Arrange

        // Act
        double calm = SpreadMath.ByramConvectiveNumber(10000, 0, 1, 1.1, 30);

        // Assert
        Vector.Check(SpreadMath.ByramConvectiveNumber(20000, 5, 0.5, 1.1, 300 - 273.15), "13.0");
        Vector.Check(SpreadMath.ByramConvectiveNumber(10000, 5, 0, 1.15, 305 - 273.15), "4.45");
        Vector.Check(SpreadMath.ByramConvectiveNumber(10000, 3, 0, 1.15, 305 - 273.15), "20.6");
        Vector.Check(SpreadMath.ByramConvectiveNumber(1000, 3, 0, 1.1, 303 - 273.15), "2.17");
        Assert.IsTrue(double.IsFinite(calm) && calm > 0 && calm <= 100);
        Assert.AreEqual(0, SpreadMath.ByramConvectiveNumber(0, 5, 0, 1.1, 30));
    }

    /// <summary>What:  a cross-slope wind gives a head between the wind and the upslope, not much faster than on flat ground.
    /// Why:   the fire would turn the wrong way on a side slope.
    /// ELI18: Wind along a hill: the fire goes a bit uphill.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void HybridHeadDeg_CrossSlopeWind_HeadBetweenAndBounded()
    {
        // Arrange

        // Act
        HybridOut o = SpreadMath.HybridHeadDeg(26, 1681, 20, 90, 0);

        // Assert
        Assert.IsGreaterThan(0, o.E);
        Assert.IsLessThan(90, o.E);
        Assert.IsLessThanOrEqualTo(1.2 * 1681, o.RHyb);
    }

    /// <summary>What:  the support function of the offset ellipse is convex, and a weak downslope wind keeps the head upslope.
    /// Why:   the front would develop false corners, or back down a steep slope too slowly.
    /// ELI18: The speed shape has no dent.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EllipseSpeeds_DownslopeWindAndConvexity_SpecValues()
    {
        // Arrange
        HybridOut h = SpreadMath.HybridHeadDeg(26, 100, 30, 0, 180);
        EllipseSpeedsOut round = Speeds(8, 1, 1, 1, 1, 30, 0, 1);
        const double Delta = 1e-3;

        // Act
        EllipseSpeedsOut e = Speeds(h.RHyb, 1, 1, 100, 26, h.ThetaE, 0, 1);
        var dents = new List<double>();
        for (double p = 0; p < 2 * Math.PI; p += 0.05)
        {
            double second = (Offset(round, p + Delta) - 2 * Offset(round, p) + Offset(round, p - Delta)) / (Delta * Delta);
            if (Offset(round, p) + second <= -1e-6) dents.Add(p);
        }

        // Assert
        Vector.Check(h.E, "0", 0.01);
        Vector.Check(e.RH, "134");
        Vector.Check(e.RB, "53.3");
        Assert.IsGreaterThanOrEqualTo(26 * Common.SlopeFactor(-30), e.RB);
        Assert.IsEmpty(dents);
    }
}
