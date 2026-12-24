// src/fuel/moisture/drought.ts with the expected values of drought.test.ts and the same daily-weather fixtures
// (tests/fixtures/live).
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class DroughtTests
{
    private static DailyWeather[] ReadDaily(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Samples.DotnetRoot, "..", "tests", "fixtures", "live", file)));
        JsonElement d = doc.RootElement.GetProperty("daily");
        return [.. d.GetProperty("time").EnumerateArray().Select((t, i) => new DailyWeather
        {
            Date = t.GetString()!,
            Rain = d.GetProperty("precipitation_sum")[i].GetDouble(),
            TMax = d.GetProperty("temperature_2m_max")[i].GetDouble(),
            TMin = d.GetProperty("temperature_2m_min")[i].GetDouble(),
        })];
    }

    private static double[] OneEvent(int daysAgo, double mm)
    {
        var r = new double[20];
        r[20 - daysAgo] = mm;
        return r;
    }

    private static DailyWeather Day(double rain, double tMax) => new() { Date = "d", Rain = rain, TMax = tMax };

    public static IEnumerable<object[]> RecordedYears =>
    [
        ["replay-gospers-2019-12-19-daily365.json", 750.0, 125.4, 10.0],
        ["replay-grose-2019-12-19-daily365.json", 1100.0, 118.6, 9.88],
        ["replay-kanangra-2019-12-17-daily365.json", 900.0, 76.1, 8.86],
        ["replay-budawangs-2019-12-30-daily365.json", 1250.0, 118.9, 9.89],
        ["replay-thredbo-2020-01-02-daily365.json", 1500.0, 63.9, 8.45],
        ["replay-katoomba-2013-10-16-daily365.json", 1400.0, 74.9, 8.83],
        ["replay-warrumbungles-2013-01-12-daily365.json", 750.0, 145.9, 10.0],
        ["openmeteo-archive-katoomba-365d.json", 1400.0, 58.2, 8.23],
    ];

    /// <summary>
    /// What:  the daily increment of the KBDI has its reference values.
    /// Why:   the soil would dry at the wrong speed.
    /// ELI18: The dryness number goes up on hot days by the known amount.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DataRow(100, 30, 1000, 1.945, 5e-4)]
    [DataRow(50, 30, 1000, 2.888, 5e-4)]
    [DataRow(100, 30, 1400, 2.9, 5e-3)]
    public void KbdiIncrement_HotDay_MatchesTheReferenceValue(double kbdi, double tMax, double annualRain, double expected, double tolerance)
    {
        // Arrange
        double yesterday = kbdi;

        // Act
        double increment = Drought.KbdiIncrement(yesterday, tMax, annualRain);

        // Assert
        Assert.AreEqual(expected, increment, tolerance);
    }

    /// <summary>
    /// What:  a day below 10 degrees adds nothing.
    /// Why:   winter would dry the soil.
    /// ELI18: A cold day does not make the soil drier.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiIncrement_BelowTenDegrees_IsZero()
    {
        // Arrange
        const double tMax = 9.9;

        // Act
        double increment = Drought.KbdiIncrement(100, tMax, 1000);

        // Assert
        Assert.AreEqual(0, increment);
    }

    /// <summary>
    /// What:  at the largest deficit nothing is added.
    /// Why:   the KBDI would go above its scale.
    /// ELI18: A soil that is fully dry does not get drier.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiIncrement_AtTheLargestDeficit_IsZero()
    {
        // Arrange
        const double kbdi = 203.2;

        // Act
        double increment = Drought.KbdiIncrement(kbdi, 40, 1000);

        // Assert
        Assert.AreEqual(0, increment);
    }

    /// <summary>
    /// What:  a rain spell loses its first 5 mm one time only.
    /// Why:   the canopy would catch rain again each day, and the soil would stay dry.
    /// ELI18: The leaves keep the first rain of some wet days, not of each day.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiPass_RainSpell_LosesTheFirstFiveMillimetresOnce()
    {
        // Arrange
        DailyWeather[] days = [Day(3, 5), Day(4, 5), Day(2, 5)];

        // Act
        double[] k = Drought.KbdiPass(days, 1000, 100);

        // Assert
        Assert.AreEqual(100, k[0], 1e-9);
        Assert.AreEqual(98, k[1], 1e-9);
        Assert.AreEqual(96, k[2], 1e-9);
    }

    /// <summary>
    /// What:  after a dry day, a new rain spell loses its own first 5 mm.
    /// Why:   all rain after the first spell would reach the soil.
    /// ELI18: After a dry day the leaves can keep rain again.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiPass_RainAfterADryDay_LosesFiveMillimetresAgain()
    {
        // Arrange
        DailyWeather[] days = [Day(3, 5), Day(4, 5), Day(2, 5), Day(0, 5), Day(6, 5)];

        // Act
        double[] k = Drought.KbdiPass(days, 1000, 100);

        // Assert
        Assert.AreEqual(95, k[4], 1e-9);
    }

    /// <summary>
    /// What:  a year of recorded weather gives the KBDI of the spec.
    /// Why:   the fire behaviour of a replayed day depends on this number.
    /// ELI18: From one year of rain and heat, C# gets the known soil dryness.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DynamicData(nameof(RecordedYears))]
    public void DroughtState_RecordedYear_GivesTheSpecKbdi(string file, double annualRain, double kbdi, double df)
    {
        // Arrange
        DailyWeather[] daily = ReadDaily(file);
        Assert.HasCount(365, daily);

        // Act
        DroughtState state = Drought.DroughtState(daily, annualRain);

        // Assert
        Assert.AreEqual(kbdi, state.Kbdi, 0.1);
    }

    /// <summary>
    /// What:  a year of recorded weather gives the drought factor of the spec.
    /// Why:   the fire behaviour of a replayed day depends on this number.
    /// ELI18: From one year of rain and heat, C# gets the known fuel dryness.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DynamicData(nameof(RecordedYears))]
    public void DroughtState_RecordedYear_GivesTheSpecDroughtFactor(string file, double annualRain, double kbdi, double df)
    {
        // Arrange
        DailyWeather[] daily = ReadDaily(file);

        // Act
        DroughtState state = Drought.DroughtState(daily, annualRain);

        // Assert
        Assert.AreEqual(df, state.Df, 0.02);
    }

    /// <summary>
    /// What:  the KBDI series of a year ends at the KBDI of the state.
    /// Why:   the chart of the dryness would disagree with the number that the fire uses.
    /// ELI18: The last day of the list is the dryness of today.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DynamicData(nameof(RecordedYears))]
    public void KbdiSeries_RecordedYear_EndsAtTheStateKbdi(string file, double annualRain, double kbdi, double df)
    {
        // Arrange
        DailyWeather[] daily = ReadDaily(file);
        DroughtState state = Drought.DroughtState(daily, annualRain);

        // Act
        var series = Drought.KbdiSeries(daily, annualRain);

        // Assert
        Assert.AreEqual(state.Kbdi, series[^1]);
    }

    /// <summary>
    /// What:  the drought factor after one rain event of P mm, N days ago.
    /// Why:   recent rain would be forgotten or counted wrongly.
    /// ELI18: Rain some days ago makes the fuel less dry.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DataRow(0, 1, 20, 0.8)]
    [DataRow(0, 3, 20, 3.5)]
    [DataRow(50, 7, 20, 7.9)]
    [DataRow(100, 7, 20, 9.1)]
    [DataRow(150, 14, 20, 10.0)]
    [DataRow(100, 3, 50, 2.6)]
    [DataRow(150, 10, 50, 8.4)]
    public void DroughtFactor_OneRainEvent_MatchesTheTable(double kbdi, int daysAgo, double mm, double df)
    {
        // Arrange
        double[] rain = OneEvent(daysAgo, mm);

        // Act
        double factor = Drought.DroughtFactor(kbdi, rain);

        // Assert
        Assert.AreEqual(df, factor, 0.05);
    }

    /// <summary>
    /// What:  wet days in a row count as one rain event.
    /// Why:   two days of one storm would count as two storms.
    /// ELI18: Rain on days in a row is one rain event.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtFactor_WetDaysInARow_CountAsOneEvent()
    {
        // Arrange
        var two = new double[20];
        two[15] = 10;
        two[16] = 30;

        // Act
        double together = Drought.DroughtFactor(100, two);

        // Assert
        Assert.AreEqual(Drought.DroughtFactor(100, OneEvent(4, 40)), together, 1e-9);
    }

    /// <summary>
    /// What:  2 mm of rain changes nothing.
    /// Why:   a drizzle would reset the drought factor.
    /// ELI18: Very light rain does not count.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtFactor_TwoMillimetres_IsAsDry()
    {
        // Arrange
        double[] drizzle = OneEvent(1, 2);

        // Act
        double factor = Drought.DroughtFactor(80, drizzle);

        // Assert
        Assert.AreEqual(Drought.DroughtFactor(80, new double[20]), factor, 1e-9);
    }

    /// <summary>
    /// What:  today's rain lowers the factor more than the same rain of yesterday.
    /// Why:   a shower now would leave the fuel as dry as after a day of drying.
    /// ELI18: Rain today counts more than rain yesterday.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtFactor_RainToday_LowersMoreThanRainYesterday()
    {
        // Arrange
        double yesterday = Drought.DroughtFactor(80, OneEvent(1, 10));

        // Act
        double today = Drought.DroughtFactor(80, new double[20], 10);

        // Assert
        Assert.IsLessThan(yesterday, today);
    }

    /// <summary>
    /// What:  the limit of x has its reference values on both sides of 20 KBDI.
    /// Why:   the drought factor of a wet soil would jump.
    /// ELI18: The upper limit has no step at the value 20.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DataRow(19.9999, 0.30581)]
    [DataRow(20, 0.30589)]
    public void DroughtXLimit_AroundTwenty_MatchesTheReferenceValue(double kbdi, double expected)
    {
        // Arrange
        double dryness = kbdi;

        // Act
        double limit = Drought.DroughtXLimit(dryness);

        // Assert
        Assert.AreEqual(expected, limit, 5e-5);
    }

    /// <summary>
    /// What:  the KBDI from a drought factor gives that factor back.
    /// Why:   a user's drought factor would start the fire with another dryness.
    /// ELI18: C# can go from the factor to the dryness number and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DataRow(6.5)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(8.5)]
    [DataRow(9)]
    [DataRow(9.5)]
    [DataRow(9.9)]
    public void KbdiFromDf_NoRecentRain_InvertsTheDroughtFactor(double df)
    {
        // Arrange
        double k = Drought.KbdiFromDf(df);

        // Act
        double back = Drought.DroughtFactorFromX(k, Math.Min(1, Drought.DroughtXLimit(k)));

        // Assert
        Assert.AreEqual(df, back, 5e-4);
    }

    /// <summary>
    /// What:  a very low drought factor gives a KBDI of 0.
    /// Why:   the KBDI would go below its scale.
    /// ELI18: The dryness number is never less than zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiFromDf_VeryLowFactor_IsZero()
    {
        // Arrange
        const double df = 3;

        // Act
        double k = Drought.KbdiFromDf(df);

        // Assert
        Assert.AreEqual(0, k);
    }

    /// <summary>
    /// What:  the drought factor of Noble stops at 10.
    /// Why:   the fire danger would go above its scale.
    /// ELI18: The factor is never more than ten.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtFactorNoble_VeryDry_IsCappedAtTen()
    {
        // Arrange
        const double kbdi = 150;

        // Act
        double factor = Drought.DroughtFactorNoble(kbdi, 30, 5);

        // Assert
        Assert.AreEqual(10, factor);
    }

    /// <summary>
    /// What:  newer rain lowers the drought factor of Noble more than older rain.
    /// Why:   the age of the rain would have no effect.
    /// ELI18: Rain of yesterday counts more than rain of ten days ago.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtFactorNoble_NewerRain_GivesALowerFactor()
    {
        // Arrange
        double old = Drought.DroughtFactorNoble(50, 10, 40);

        // Act
        double recent = Drought.DroughtFactorNoble(50, 1, 40);

        // Assert
        Assert.IsLessThan(old, recent);
    }

    /// <summary>
    /// What:  with no history the state has a drought factor of 7 and a KBDI of 60.
    /// Why:   a site without weather history would start with no dryness.
    /// ELI18: Without past weather, C# uses the standard values.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtState_NoHistory_GivesTheDefaults()
    {
        // Arrange
        const double df = 7, kbdi = 60;

        // Act
        DroughtState none = Drought.DroughtState(null);

        // Assert
        Assert.AreEqual((df, kbdi), (none.Df, none.Kbdi));
    }

    /// <summary>
    /// What:  with no history the state carries one warning.
    /// Why:   the user would not know that the dryness is an assumption.
    /// ELI18: C# says that it uses standard values.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtState_NoHistory_WarnsOnce()
    {
        // Arrange
        DailyWeather[]? history = null;

        // Act
        DroughtState none = Drought.DroughtState(history);

        // Assert
        Assert.HasCount(1, none.Warnings);
    }

    /// <summary>
    /// What:  without the annual rainfall, it comes from the rain of the days given.
    /// Why:   a site would get the drying speed of another climate.
    /// ELI18: C# estimates the rain of one year from the days that it has.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtState_UnknownAnnualRain_EstimatesItFromTheDays()
    {
        // Arrange
        DailyWeather[] grose = ReadDaily("replay-grose-2019-12-19-daily365.json");

        // Act
        DroughtState state = Drought.DroughtState(grose);

        // Assert
        Assert.AreEqual(1.25 * grose.Sum(d => d.Rain), state.AnnualRainfall, 5e-7);
    }

    /// <summary>
    /// What:  without the annual rainfall, the state warns about it.
    /// Why:   the user would not know that the value is an estimate.
    /// ELI18: C# says that the rain of one year is a guess.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void DroughtState_UnknownAnnualRain_WarnsAboutIt()
    {
        // Arrange
        DailyWeather[] grose = ReadDaily("replay-grose-2019-12-19-daily365.json");

        // Act
        DroughtState state = Drought.DroughtState(grose);

        // Assert
        Assert.IsTrue(state.Warnings.Any(w => w.Contains("Annual rainfall")));
    }
}
