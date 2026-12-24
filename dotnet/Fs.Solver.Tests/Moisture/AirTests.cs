// Air temperature over the terrain, carried over from src/fuel/moisture/air.test.ts.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class AirTests
{
    static AirForcing Forcing(double dTheta, double lapse = 6.5, double hInv = 150) =>
        new() { TS = 10, TdS = 5, ZS = 700, Lapse = lapse, DTheta = dTheta, HInv = hInv, DewLapse = 1.8 };

    /// <summary>
    /// What:  the lapse rate from the sun height, the relief and the mixed-layer depth.
    /// Why:   it sets how much colder the plateau is than the valley.
    /// ELI18: At night the temperature falls 6.5 degrees per kilometre. On a sunny day it falls more.
    /// </summary>
    [TestMethod]
    [DataRow(-10, 450, 1500.0, 6.5)]
    [DataRow(4.9, 450, 1500.0, 6.5)]
    [DataRow(30, 450, 1500.0, 9.8)]
    [DataRow(30, 450, null, 9.8)]
    [DataRow(10, 450, 1500.0, 6.5 + 3.3 * 0.5)]
    [DataRow(30, 450, 200.0, 6.5)]
    [DataRow(30, 450, 450.0, 6.5 + 3.3 * 0.5)]
    [TestCategory("Moisture")]
    public void LapseRate_SunAndMixedLayer_FollowsD43(double sun, double relief, double? blh, double expected)
    {
        // Arrange
        // Act
        double got = Air.LapseRate(sun, relief, blh);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  the temperature and dew point of a cell with no cold pool, above the weather point.
    /// Why:   without the height correction the whole map has the temperature of one point.
    /// ELI18: A place that is 300 metres higher than the weather point is colder.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void CellAir_NoColdPool_CorrectsForTheHeight()
    {
        // Arrange
        var air = new double[2];

        // Act
        Air.CellAir(Forcing(0), 1000, 500, air);

        // Assert
        Assert.AreEqual(10 - 6.5 * 0.3, air[0], 1e-9);
        Assert.AreEqual(5 - 1.8 * 0.3, air[1], 1e-9);
    }

    /// <summary>
    /// What:  on a calm clear night, the valley floor, the thermal belt and the ridge.
    /// Why:   the warm and dry belt half-way up is where a fire stays active at night.
    /// ELI18: At night the valley is cold and wet. The slope above it is the warmest and driest place.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void CellAir_StableNight_MakesTheBeltWarmerAndTheValleyMoister()
    {
        // Arrange
        var valley = new double[2];
        var belt = new double[2];
        var ridge = new double[2];

        // Act
        Air.CellAir(Forcing(5), 700, 0, valley);
        Air.CellAir(Forcing(5), 850, 150, belt);
        Air.CellAir(Forcing(5), 1100, 400, ridge);

        // Assert
        Assert.AreEqual(10 - 6.5 * 150 / 1000 - 5, valley[0], 1e-9);
        Assert.IsLessThanOrEqualTo(valley[0], valley[1]);
        Assert.AreEqual(5, belt[0] - valley[0], 1e-9);
        Assert.IsGreaterThan(ridge[0], belt[0]);
        Assert.IsGreaterThan(Physics.RhFromTd(belt[0], belt[1]) + 20, Physics.RhFromTd(valley[0], valley[1]));
    }

    /// <summary>
    /// What:  the cold-pool term with no night inversion, a weak one and a strong one.
    /// Why:   a jump between weak and strong pools would show as a step in the moisture.
    /// ELI18: With no cold air in the valley, the term is zero. It becomes larger little by little.
    /// </summary>
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0.3, -0.3 - 0.1 * 6.5 * 0.15)]
    [DataRow(3, -3 - 6.5 * 0.15)]
    [TestCategory("Moisture")]
    public void ColdPoolTerm_InversionStrength_FadesInTheShift(double dTheta, double expected)
    {
        // Arrange
        // Act
        double got = Air.ColdPoolTerm(Forcing(dTheta), 700, 0);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  which heights above the valley are in the thermal belt.
    /// Why:   the explanation says "thermal belt" from this test.
    /// ELI18: A place near the top of the cold air is in the warm belt.
    /// </summary>
    [TestMethod]
    [DataRow(150, true)]
    [DataRow(10, false)]
    [TestCategory("Moisture")]
    public void IsThermalBelt_HeightAboveValley_IsTrueNearTheInversionTop(double hav, bool expected)
    {
        // Arrange
        // Act
        bool got = Air.IsThermalBelt(hav, 150);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the cold-pool term over a sunrise, in steps of 600 s.
    /// Why:   a jump at sunrise would change the moisture and the fire in one step (D49).
    /// ELI18: When the sun rises, the cold air goes away slowly, not suddenly.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ColdPoolTerm_AcrossSunrise_ChangesLessThanHalfADegreePerStep()
    {
        // Arrange
        const double H = 3.6e6;
        const double sunrise = 500 * H;
        var state = Physics.InitialStableNight(new NightTemplate { DThetaMax = 6, HInv = 150 });
        state.DTheta = 5.9;
        double[] heights = [0, 30, 75, 120, 149];
        double[]? previous = null;
        double worst = 0;

        // Act
        for (double t = sunrise - 2 * H; t <= sunrise + 5 * H; t += 600000)
        {
            double since = (t - sunrise) / H;
            double sun = since * 12;
            Physics.StableNight(state, new StableNightInput { Time = t, SunElevation = sun, HoursSinceSunrise = since >= 0 ? since : since + 24, U10 = 1, CloudPct = 0, Rain24 = 0 }, 600);
            double lapse = Air.LapseRate(sun, 450, 1500);
            double[] terms = Array.ConvertAll(heights, h => Air.ColdPoolTerm(Forcing(state.DTheta, lapse, state.HInv), 700 + h, h));
            if (previous != null)
                for (int i = 0; i < terms.Length; i++) worst = Math.Max(worst, Math.Abs(terms[i] - previous[i]));
            previous = terms;
        }

        // Assert
        Assert.IsLessThan(0.5, worst);
    }

    /// <summary>
    /// What:  the cold-pool term when the night wind grows from 3 to 5 m/s.
    /// Why:   a jump at 4 m/s would change the moisture in one step (D49).
    /// ELI18: When the wind becomes stronger, the cold air goes away slowly, not suddenly.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ColdPoolTerm_WindAcross4MetresPerSecond_ChangesLessThanHalfADegreePerStep()
    {
        // Arrange
        var state = Physics.InitialStableNight(null);
        state.DTheta = 4.5;
        double[] heights = [0, 30, 75, 120, 149];
        double[]? previous = null;
        double worst = 0;

        // Act
        for (int i = 0; i <= 12; i++)
        {
            Physics.StableNight(state, new StableNightInput { Time = i * 600000, SunElevation = -20, HoursSinceSunrise = 16, U10 = 3 + 2.0 * i / 12, CloudPct = 0, Rain24 = 0 }, 600);
            double[] terms = Array.ConvertAll(heights, h => Air.ColdPoolTerm(Forcing(state.DTheta, hInv: state.HInv), 700 + h, h));
            if (previous != null)
                for (int j = 0; j < terms.Length; j++) worst = Math.Max(worst, Math.Abs(terms[j] - previous[j]));
            previous = terms;
        }

        // Assert
        Assert.IsLessThan(0.5, worst);
    }
}
