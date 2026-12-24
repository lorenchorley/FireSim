// src/scenario/beltKit.test.ts: belt weather kit and manual entry (spec §11.5, D38, D39; §14 "psychrometer (9), kbdiFromDf").
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;
using Weather = Fs.Solver.Scenario.Weather;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class BeltKitTests
{
    private const double H = 3.6e6;
    private static readonly LatLon Loc = ScenarioKit.Katoomba;

    /// What:  the ISA pressure at sea level, 1000 m and 2000 m.
    /// Why:   a wrong standard pressure shifts every humidity of a belt-kit reading.
    /// ELI18: The air pressure at three heights must be the known values.
    [TestMethod]
    [DataRow(0, 1013.3, 0.5)]
    [DataRow(1000, 898.7, 0.05)]
    [DataRow(2000, 795.0, 0.05)]
    [TestCategory("Weather")]
    public void PressureIsa_AtAStandardHeight_IsTheStandardPressure(double z, double want, double delta)
    {
        // Arrange
        // Act
        double p = Physics.PressureIsa(z);

        // Assert
        Assert.AreEqual(want, p, delta);
    }

    /// What:  relative humidity from dry and wet bulb at the pressure of a height (the 9 vectors of D38).
    /// Why:   the psychrometer could drift and the reading would look plausible.
    /// ELI18: Two thermometers give a humidity. It must be the value of the table.
    [TestMethod]
    [DataRow(25, 15, 0, 32.6)]
    [DataRow(25, 15, 1000, 35.0)]
    [DataRow(25, 15, 2000, 37.2)]
    [DataRow(30, 18, 0, 29.6)]
    [DataRow(30, 18, 1000, 31.7)]
    [DataRow(30, 18, 2000, 33.7)]
    [DataRow(35, 19, 0, 19.9)]
    [DataRow(35, 19, 1000, 22.0)]
    [DataRow(35, 19, 2000, 24.0)]
    [TestCategory("Weather")]
    public void PsychrometerRh_ForATableReading_IsTheTableHumidity(double dry, double wet, double z, double want)
    {
        // Arrange
        double p = Physics.PressureIsa(z);

        // Act
        double rh = BeltKit.PsychrometerRh(dry, wet, p);

        // Assert
        Assert.AreEqual(want, rh, 0.05);
    }

    /// What:  a reading without a pressure uses the ISA pressure of its elevation.
    /// Why:   readings on a high ridge would be worked out at sea level pressure.
    /// ELI18: With no pressure typed, the app uses the pressure of the height.
    [TestMethod]
    [TestCategory("Weather")]
    public void BeltKitReading_WithoutAPressure_UsesTheElevationsStandardPressure()
    {
        // Arrange
        var input = new BeltKitInput { DryBulb = 25, WetBulb = 15, WindKmh = 10, WindDir = 300, Time = 0, Elevation = 1000 };

        // Act
        BeltKitReading r = BeltKit.BeltKitReading(input);

        // Assert
        Assert.AreEqual(35.0, r.RelativeHumidity, 0.05);
    }

    /// What:  a wet bulb warmer than the dry bulb.
    /// Why:   a swapped pair of thermometers would give a humidity above 100 %.
    /// ELI18: The wet thermometer cannot be warmer. The app must say so.
    [TestMethod]
    [TestCategory("Weather")]
    public void BeltKitReading_WithAWarmerWetBulb_Throws()
    {
        // Arrange
        var input = new BeltKitInput { DryBulb = 20, WetBulb = 22, WindKmh = 0, WindDir = 0, Time = 0 };

        // Act
        Action act = () => BeltKit.BeltKitReading(input);

        // Assert
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(act);
    }

    /// What:  the 10 m open wind from a hand-held 36 km/h for each exposure.
    /// Why:   a wrong ratio changes the spread rate of every manual run.
    /// ELI18: The wind near the hand is weaker than the wind above. The app corrects it.
    [TestMethod]
    [DataRow(BeltExposure.Open, 12.5)]
    [DataRow(BeltExposure.Woodland, 16.7)]
    [DataRow(BeltExposure.Forest, 24.0)]
    [TestCategory("Weather")]
    public void KitWindTo10m_ForAnExposure_UsesItsRatio(BeltExposure exposure, double want)
    {
        // Arrange
        // Act
        double u = BeltKit.KitWindTo10m(36, exposure);

        // Assert
        Assert.AreEqual(want, u, 1e-9);
    }

    /// What:  the drought factor that kbdiFromDf gives back.
    /// Why:   a manual run with only a drought factor would dry the fuel wrongly.
    /// ELI18: The app finds the soil dryness that gives the typed drought factor.
    [TestMethod]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(8.5)]
    [DataRow(9)]
    [DataRow(9.5)]
    [DataRow(9.9)]
    [DataRow(10)]
    [TestCategory("Weather")]
    public void KbdiFromDf_ForADroughtFactor_InvertsTheDroughtFactor(double df)
    {
        // Arrange
        double k = BeltKit.KbdiFromDf(df);

        // Act
        double back = Drought.DroughtFactorFromX(k, Math.Min(1, Drought.DroughtXLimit(k)));

        // Assert
        Assert.AreEqual(df, back, 5e-4);
    }

    /// What:  only a drought factor is given.
    /// Why:   the user would not know the soil dryness was made up from it.
    /// ELI18: The app works out the dryness and says that it did.
    [TestMethod]
    [TestCategory("Weather")]
    public void ManualDrought_WithOnlyADroughtFactor_InfersKbdiAndSaysSo()
    {
        // Arrange
        // Act
        var r = BeltKit.ManualDrought(8);

        // Assert
        Assert.AreEqual(BeltKit.KbdiFromDf(8), r.Kbdi, 1e-9);
        StringAssert.Contains(r.Warnings[0], "inferred");
    }

    /// What:  nothing is given.
    /// Why:   a run could start with no drought values and no notice.
    /// ELI18: The app uses normal dry values and says that it did.
    [TestMethod]
    [TestCategory("Weather")]
    public void ManualDrought_WithNothing_UsesTheDefaultsWithAWarning()
    {
        // Arrange
        // Act
        var r = BeltKit.ManualDrought();

        // Assert
        Assert.AreEqual("7|60|" + Messages.DroughtDefaults, $"{r.Df}|{r.Kbdi}|{string.Join(';', r.Warnings)}");
    }

    private static ManualReading Reading(double time, double t, double dir) => new() { Time = time, Temperature = t, RelativeHumidity = 30, WindSpeed10 = 5, WindDir10 = dir };

    /// What:  two readings, in the wrong order, held out to the window of the run.
    /// Why:   the run would fail or jump outside the typed hours.
    /// ELI18: Between two readings the values change in a straight line. Outside, they stay.
    [TestMethod]
    [TestCategory("Weather")]
    public void ManualSeriesFromReadings_TwoReadings_InterpolatesAndHoldsTheEnds()
    {
        // Arrange
        var o = new ManualSeriesOptions { Location = Loc, From = -24 * H, To = 10 * H, SourceElevation = 950, DroughtFactor = 9 };

        // Act
        var (series, warnings) = BeltKit.ManualSeriesFromReadings([Reading(2 * H, 30, 350), Reading(0, 20, 10)], o);

        // Assert
        CollectionAssert.AreEqual(new double[] { -24, 0, 2, 10 }, series.Hours.Select(h => h.Time / H).ToArray());
        Assert.AreEqual(25, Weather.WeatherAt(series, H).Temperature, 1e-9);
        Assert.AreEqual(4.92, Weather.WeatherAt(series, H).WindSpeed10, 5e-3);
        Assert.AreEqual(20, Weather.WeatherAt(series, -10 * H).Temperature);
        Assert.AreEqual(30, Weather.WeatherAt(series, 8 * H).Temperature);
        Assert.IsTrue(series.Hours.All(h => h.CloudCover == 0));
        CollectionAssert.Contains(warnings, Messages.ManualNoCloud);
        Assert.AreEqual(950, series.SourceElevation);
        Assert.IsNull(series.UpperAirSource);
        Assert.AreEqual(9, series.DroughtFactor);
        Assert.AreEqual(BeltKit.KbdiFromDf(9), series.Kbdi!.Value, 1e-9);
    }

    /// What:  one reading only.
    /// Why:   the app could invent a daily cycle from one value.
    /// ELI18: One reading stays the same for the whole run.
    [TestMethod]
    [TestCategory("Weather")]
    public void ManualSeriesFromReadings_OneReading_IsHeldForTheWholeRun()
    {
        // Arrange
        var o = new ManualSeriesOptions { Location = Loc, From = -24 * H, To = 6 * H, CloudCover = 20 };

        // Act
        var (series, _) = BeltKit.ManualSeriesFromReadings([Reading(0, 33, 300)], o);

        // Assert
        for (double t = -24 * H; t <= 6 * H; t += H)
        {
            WeatherHour w = Weather.WeatherAt(series, t);
            Assert.AreEqual("33|20", $"{w.Temperature}|{w.CloudCover}");
        }
    }

    /// What:  a series made by the Setup screen.
    /// Why:   unsorted stamps or a missing dew point would reach the solver.
    /// ELI18: The app sorts the typed series and fills what is missing.
    [TestMethod]
    [TestCategory("Weather")]
    public void NormaliseManualSeries_AUiSeries_IsSortedAndCompleted()
    {
        // Arrange
        WeatherHour Hour(double time) => new() { Time = time, Temperature = 32, RelativeHumidity = 15, WindSpeed10 = 8, WindDir10 = 315 };
        var ui = new WeatherSeries { Kind = WeatherSourceKind.BeltKit, Source = "Belt weather kit reading", Location = Loc, Timezone = "Australia/Sydney", Hours = [Hour(H), Hour(0)], DroughtFactor = 8 };

        // Act
        var (series, _) = BeltKit.NormaliseManualSeries(ui, -24 * H, 5 * H, 1000);

        // Assert
        Assert.AreEqual(WeatherSourceKind.BeltKit, series.Kind);
        CollectionAssert.AreEqual(new double[] { -24, 0, 1, 5 }, series.Hours.Select(h => h.Time / H).ToArray());
        Assert.AreEqual(Physics.DewPointC(32, 15), series.Hours[1].DewPoint!.Value, 1e-9);
        Assert.AreEqual(1000, series.SourceElevation);
        Assert.AreEqual(BeltKit.KbdiFromDf(8), series.Kbdi!.Value, 1e-9);
    }

    /// What:  belt-kit readings as a series.
    /// Why:   the hand readings could enter the run unconverted.
    /// ELI18: Each hand reading becomes a humidity and a wind at 10 m.
    [TestMethod]
    [TestCategory("Weather")]
    public void BeltKitSeries_AReading_IsConvertedByPsychrometerAndWindRatio()
    {
        // Arrange
        var input = new BeltKitInput { DryBulb = 25, WetBulb = 15, WindKmh = 20, WindDir = 300, Time = 0, Elevation = 1000 };

        // Act
        var (series, readings, _) = BeltKit.BeltKitSeries([input], new ManualSeriesOptions { Location = Loc, From = -H, To = 4 * H });

        // Assert
        Assert.AreEqual(35.0, readings[0].RelativeHumidity, 0.05);
        Assert.AreEqual(20 / 3.6 * 1.25, series.Hours[1].WindSpeed10, 1e-9);
        Assert.AreEqual(1000, series.SourceElevation);
        Assert.AreEqual(WeatherSourceKind.BeltKit, series.Kind);
    }

    /// What:  the weight of a reading's offset around its time.
    /// Why:   a reading would change the forecast for too long or not at all.
    /// ELI18: A reading counts fully at its time and fades out in three hours.
    [TestMethod]
    [DataRow(5, 1.0)]
    [DataRow(6.5, 0.5)]
    [DataRow(8, 0.0)]
    [DataRow(4.5, 0.5)]
    [DataRow(3, 0.0)]
    [TestCategory("Weather")]
    public void BeltOffsetWeight_AroundAReadingAtFiveHours_LeadsAndDecays(double hour, double want)
    {
        // Arrange
        // Act
        double w = BeltKit.BeltOffsetWeight(hour * H, 5 * H);

        // Assert
        Assert.AreEqual(want, w, 1e-9);
    }

    private static WeatherSeries Forecast(double t0, Func<int, WeatherHour> hour) =>
        new() { Kind = WeatherSourceKind.Forecast, Source = "fc", Location = Loc, Timezone = "Australia/Sydney", SourceElevation = 700, Hours = [.. Enumerable.Range(0, 13).Select(hour)] };

    private static WeatherSeries Flat() => Forecast(0, i => new WeatherHour { Time = i * H, Temperature = 30, RelativeHumidity = 20, DewPoint = Physics.DewPointC(30, 20), WindSpeed10 = 6, WindDir10 = 300 });

    /// What:  one reading applied to a flat forecast, and the wind edit made from it.
    /// Why:   the offset or the local wind could be lost.
    /// ELI18: The forecast moves to the reading near its time, and the wind changes near the place.
    [TestMethod]
    [TestCategory("Weather")]
    public void ApplyBeltKitToForecast_OneReading_OffsetsTheForecastAndAddsAWindEdit()
    {
        // Arrange
        WeatherSeries fc = Flat();
        BeltKitReading reading = BeltKit.BeltKitReading(new BeltKitInput { DryBulb = 28, WetBulb = 16, WindKmh = 20, WindDir = 250, Time = 4 * H, Elevation = 1000, Location = new LatLon { Lat = Loc.Lat + 0.009, Lon = Loc.Lon } });

        // Act
        var (series, edits, _) = BeltKit.ApplyBeltKitToForecast(fc, [reading], Loc, 2 * H, 900);

        // Assert
        double dT = 28 - (30 - 6.5 * 0.3);
        Assert.AreEqual(30 + dT, Weather.WeatherAt(series, 4 * H).Temperature, 1e-6);
        Assert.AreEqual(30 + dT * 0.5, Weather.WeatherAt(series, 5.5 * H).Temperature, 1e-6);
        Assert.AreEqual(30, Weather.WeatherAt(series, 7 * H).Temperature, 1e-6);
        Assert.AreEqual(30, Weather.WeatherAt(series, 2 * H).Temperature, 1e-6);
        double tdFc = Physics.DewPointC(30, 20) - 1.8 * 0.3;
        Assert.AreEqual(reading.DewPoint - tdFc + Physics.DewPointC(30, 20), Weather.WeatherAt(series, 4 * H).DewPoint!.Value, 1e-6);
        Assert.HasCount(1, edits);
        Assert.AreEqual("1000|7200|250", $"{edits[0].Radius}|{edits[0].Time}|{edits[0].Dir}");
        Assert.AreEqual(0, edits[0].X, 1e-6);
        Assert.AreEqual(1000, edits[0].Y, 5);
        Assert.HasCount(13, fc.Hours);
    }

    private static readonly double T0 = ScenarioKit.Utc(2026, 10, 15);
    private const double Relief = 450;

    private static WeatherSeries Rainy() => Forecast(T0, i => new WeatherHour
    {
        Time = T0 + i * H,
        Temperature = 24 + i * 0.3,
        RelativeHumidity = 40,
        DewPoint = Physics.DewPointC(24 + i * 0.3, 40),
        WindSpeed10 = 6,
        WindDir10 = 300,
        Precipitation = i % 3 == 0 ? 1.2 : 0.4,
        Clearness = 0.5 + 0.03 * i,
        BoundaryLayerHeight = 2000,
    });

    private static BeltKitReading First() => BeltKit.BeltKitReading(new BeltKitInput { DryBulb = 25.5, WetBulb = 17, WindKmh = 18, WindDir = 280, Time = T0 + 3.4 * H, Elevation = 1000 });

    /// What:  the adjusted forecast, lapsed with the moisture model's rate, at the reading's height and time.
    /// Why:   the moisture model would see another temperature than the one measured.
    /// ELI18: At the place and time of the reading, the run must have the measured values.
    [TestMethod]
    [TestCategory("Weather")]
    public void ApplyBeltKitToForecast_WithRelief_ReproducesTheReadingUnderTheMoistureLapseRate()
    {
        // Arrange
        WeatherSeries fc = Rainy();
        BeltKitReading reading = First();

        // Act
        var (series, _, _) = BeltKit.ApplyBeltKitToForecast(fc, [reading], Loc, T0, 950, Relief);

        // Assert
        WeatherHour w = Weather.WeatherAt(series, reading.Time);
        double gamma = Air.LapseRate(Solar.SolarPosition(reading.Time, Loc.Lat, Loc.Lon).Elevation, Relief, 2000);
        Assert.IsGreaterThan(6.5, gamma);
        Assert.AreEqual(gamma, BeltKit.BeltLapseRate(fc, Weather.WeatherAt(fc, reading.Time), reading.Time, Relief), 1e-12);
        const double dz = (1000 - 700) / 1000.0;
        Assert.AreEqual(reading.Temperature, w.Temperature - gamma * dz, 1e-6);
        Assert.AreEqual(reading.DewPoint, w.DewPoint!.Value - 1.8 * dz, 1e-6);
    }

    /// What:  no relief is known.
    /// Why:   a missing relief would change the rate without notice.
    /// ELI18: With no hills known, the app uses the standard cooling with height.
    [TestMethod]
    [TestCategory("Weather")]
    public void BeltLapseRate_WithoutRelief_IsTheStandardRate()
    {
        // Arrange
        WeatherSeries fc = Rainy();
        double t = First().Time;

        // Act
        double rate = BeltKit.BeltLapseRate(fc, Weather.WeatherAt(fc, t), t);

        // Assert
        Assert.AreEqual(6.5, rate);
    }

    /// What:  rain, clearness, wind and the order of stamps after the shape stamps are inserted.
    /// Why:   rain would be counted twice and the fuel would be wetter than forecast.
    /// ELI18: The extra time steps must not add rain or change the sky or the wind.
    [TestMethod]
    [TestCategory("Weather")]
    public void ApplyBeltKitToForecast_InsertedStamps_KeepRainClearnessAndWind()
    {
        // Arrange
        WeatherSeries fc = Rainy();

        // Act
        var (series, _, _) = BeltKit.ApplyBeltKitToForecast(fc, [First()], Loc, T0, 950, Relief);

        // Assert
        Assert.HasCount(fc.Hours.Length + 3, series.Hours);
        double a = fc.Hours[0].Time, b = fc.Hours[^1].Time;
        Assert.AreEqual(Weather.RainBetween(fc, a - H, b), Weather.RainBetween(series, a - H, b), 1e-9);
        for (int m = 0; m <= 12 * 60; m += 7)
        {
            double t = a + m * 60e3;
            Assert.AreEqual(Weather.WeatherAt(fc, t).Precipitation!.Value, Weather.WeatherAt(series, t).Precipitation!.Value, 1e-9);
            Assert.AreEqual(Weather.ClearnessAt(fc, t)!.Value, Weather.ClearnessAt(series, t)!.Value, 1e-9);
            Assert.AreEqual(Weather.WeatherAt(fc, t).WindSpeed10, Weather.WeatherAt(series, t).WindSpeed10, 1e-9);
        }
        for (int i = 1; i < series.Hours.Length; i++) Assert.IsGreaterThan(series.Hours[i - 1].Time, series.Hours[i].Time);
        foreach (WeatherHour h in series.Hours)
            Assert.IsTrue(h.RelativeHumidity > 0 && h.RelativeHumidity <= 100 && h.DewPoint!.Value <= h.Temperature + 1e-9);
    }

    /// What:  two readings in one forecast.
    /// Why:   the second offset could be added on top of the first.
    /// ELI18: The later reading must also be exact.
    [TestMethod]
    [TestCategory("Weather")]
    public void ApplyBeltKitToForecast_TwoReadings_ReproducesTheLaterOne()
    {
        // Arrange
        WeatherSeries fc = Rainy();
        BeltKitReading later = BeltKit.BeltKitReading(new BeltKitInput { DryBulb = 27, WetBulb = 17.5, WindKmh = 22, WindDir = 290, Time = T0 + 4.5 * H, Elevation = 1000 });

        // Act
        var (series, edits, _) = BeltKit.ApplyBeltKitToForecast(fc, [First(), later], Loc, T0, 950, Relief);

        // Assert
        double gamma = BeltKit.BeltLapseRate(fc, Weather.WeatherAt(fc, later.Time), later.Time, Relief);
        Assert.AreEqual(later.Temperature, Weather.WeatherAt(series, later.Time).Temperature - gamma * 0.3, 1e-6);
        CollectionAssert.AreEqual(new[] { "belt-kit-1", "belt-kit-2" }, edits.Select(e => e.Id).ToArray());
    }
}
