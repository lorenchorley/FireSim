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

    /// <summary>
    /// What:  the daily KBDI increment and the interception of the first 5 mm of a rain spell.
    /// Why:   the soil would dry or wet at the wrong speed.
    /// ELI18: The dryness number goes up on hot days and down after rain.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiPass_RainSpell_LosesTheFirstFiveMillimetresOnce()
    {
        // Arrange
        DailyWeather[] days = [Day(3, 5), Day(4, 5), Day(2, 5)];

        // Act
        double[] k = Drought.KbdiPass(days, 1000, 100);
        double[] k2 = Drought.KbdiPass([.. days, Day(0, 5), Day(6, 5)], 1000, 100);

        // Assert
        Assert.AreEqual(1.945, Drought.KbdiIncrement(100, 30, 1000), 5e-4);
        Assert.AreEqual(2.888, Drought.KbdiIncrement(50, 30, 1000), 5e-4);
        Assert.AreEqual(2.9, Drought.KbdiIncrement(100, 30, 1400), 5e-3);
        Assert.AreEqual(0, Drought.KbdiIncrement(100, 9.9, 1000));
        Assert.AreEqual(0, Drought.KbdiIncrement(203.2, 40, 1000));
        Assert.AreEqual(100, k[0], 1e-9);
        Assert.AreEqual(98, k[1], 1e-9);
        Assert.AreEqual(96, k[2], 1e-9);
        Assert.AreEqual(95, k2[4], 1e-9);
    }

    /// <summary>
    /// What:  a year of recorded weather gives the KBDI and drought factor of the spec.
    /// Why:   the fire behaviour of a replayed day depends on these two numbers.
    /// ELI18: From one year of rain and heat, C# gets the known dryness.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    [DataRow("replay-gospers-2019-12-19-daily365.json", 750, 125.4, 10.0)]
    [DataRow("replay-grose-2019-12-19-daily365.json", 1100, 118.6, 9.88)]
    [DataRow("replay-kanangra-2019-12-17-daily365.json", 900, 76.1, 8.86)]
    [DataRow("replay-budawangs-2019-12-30-daily365.json", 1250, 118.9, 9.89)]
    [DataRow("replay-thredbo-2020-01-02-daily365.json", 1500, 63.9, 8.45)]
    [DataRow("replay-katoomba-2013-10-16-daily365.json", 1400, 74.9, 8.83)]
    [DataRow("replay-warrumbungles-2013-01-12-daily365.json", 750, 145.9, 10.0)]
    [DataRow("openmeteo-archive-katoomba-365d.json", 1400, 58.2, 8.23)]
    public void DroughtState_RecordedYear_GivesTheSpecValues(string file, double annualRain, double kbdi, double df)
    {
        // Arrange
        DailyWeather[] daily = ReadDaily(file);

        // Act
        DroughtState state = Drought.DroughtState(daily, annualRain);

        // Assert
        Assert.HasCount(365, daily);
        Assert.AreEqual(kbdi, state.Kbdi, 0.1);
        Assert.AreEqual(df, state.Df, 0.02);
        Assert.AreEqual(Drought.KbdiSeries(daily, annualRain)[^1], state.Kbdi);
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
        // Assert
        Assert.AreEqual(df, Drought.DroughtFactor(kbdi, OneEvent(daysAgo, mm)), 0.05);
    }

    /// <summary>
    /// What:  consecutive wet days are one event, light rain is none, and today's rain weighs more.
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
        double[] dry = new double[20];

        // Act
        double together = Drought.DroughtFactor(100, two);

        // Assert
        Assert.AreEqual(Drought.DroughtFactor(100, OneEvent(4, 40)), together, 1e-9);
        Assert.AreEqual(Drought.DroughtFactor(80, dry), Drought.DroughtFactor(80, OneEvent(1, 2)), 1e-9);
        Assert.IsLessThan(Drought.DroughtFactor(80, OneEvent(1, 10)), Drought.DroughtFactor(80, dry, 10));
        Assert.AreEqual(0.30581, Drought.DroughtXLimit(19.9999), 5e-5);
        Assert.AreEqual(0.30589, Drought.DroughtXLimit(20), 5e-5);
    }

    /// <summary>
    /// What:  the KBDI from a drought factor gives that factor back, and no history gives the defaults.
    /// Why:   a user's drought factor would start the fire with another dryness.
    /// ELI18: C# can go from the factor to the dryness number and back.
    /// </summary>
    [TestMethod]
    [TestCategory("Drought")]
    public void KbdiFromDf_NoRecentRain_InvertsTheDroughtFactor()
    {
        // Arrange
        double[] factors = [6.5, 7, 8, 8.5, 9, 9.5, 9.9];

        // Act
        var back = factors.Select(df =>
        {
            double k = Drought.KbdiFromDf(df);
            return Drought.DroughtFactorFromX(k, Math.Min(1, Drought.DroughtXLimit(k)));
        }).ToArray();
        DroughtState none = Drought.DroughtState(null);
        DailyWeather[] grose = ReadDaily("replay-grose-2019-12-19-daily365.json");
        DroughtState unknownRain = Drought.DroughtState(grose);

        // Assert
        for (int i = 0; i < factors.Length; i++) Assert.AreEqual(factors[i], back[i], 5e-4);
        Assert.AreEqual(0, Drought.KbdiFromDf(3));
        Assert.AreEqual(10, Drought.DroughtFactorNoble(150, 30, 5));
        Assert.IsLessThan(Drought.DroughtFactorNoble(50, 10, 40), Drought.DroughtFactorNoble(50, 1, 40));
        Assert.AreEqual(7, none.Df);
        Assert.AreEqual(60, none.Kbdi);
        Assert.HasCount(1, none.Warnings);
        Assert.AreEqual(1.25 * grose.Sum(d => d.Rain), unknownRain.AnnualRainfall, 5e-7);
        Assert.IsTrue(unknownRain.Warnings.Any(w => w.Contains("Annual rainfall")));
    }
}
