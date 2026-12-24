// src/explain/forecast.test.ts: the analysis of the weather series (spec §10.3) on made-up series and on the bundled
// Open-Meteo replays, and the engine's forecast cards.
using System.Text.RegularExpressions;
using Fs.Explain.Tests.Testing;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class ForecastTests
{
    const double HR = 3.6e6;

    static double Utc(int y, int m, int d, int h) => new DateTimeOffset(y, m, d, h, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    static int UtcHour(double t) => DateTimeOffset.FromUnixTimeMilliseconds((long)t).Hour;

    static WeatherHour Mild(double t) => new() { Time = t, Temperature = 20, RelativeHumidity = 50, WindSpeed10 = 5, WindDir10 = 270, CloudCover = 20, Precipitation = 0 };

    static WeatherSeries Series(double t0, int n, Action<int, WeatherHour> change)
    {
        var hours = new WeatherHour[n];
        for (int i = 0; i < n; i++)
        {
            hours[i] = Mild(t0 + i * HR);
            change(i, hours[i]);
        }
        return new WeatherSeries { Kind = WeatherSourceKind.Fixture, Source = "test", Location = new LatLon { Lat = TestWorld.Origin.Lat, Lon = TestWorld.Origin.Lon }, Timezone = "Australia/Sydney", Hours = hours };
    }

    static PressureLevelData Level(double hPa, double height, double temperature, double speed, double dir, double rh = 20, double? dewPoint = null) =>
        new() { HPa = hPa, Height = height, Temperature = temperature, RelativeHumidity = rh, WindSpeed = speed, WindDir = dir, DewPoint = dewPoint };

    /// What:  the mean wind of a window and the wind between two hours, across north.
    /// Why:   a wind near north is averaged to south.
    /// ELI18: Two winds near north make a wind near north.
    [TestMethod]
    [TestCategory("Explain")]
    public void WindowWindAndWeatherAt_AcrossNorth_AreVectorMeans()
    {
        // Arrange
        WeatherSeries s = Series(0, 2, (i, h) => h.WindDir10 = i == 0 ? 350 : 10);

        // Act
        var window = Forecast.WindowWind(s.Hours, 0, HR);
        WeatherHour mid = Forecast.WeatherAtMs(s, HR / 2)!;

        // Assert
        Assert.IsTrue(Math.Min(window.Dir, 360 - window.Dir) < 1e-6);
        Assert.IsTrue(Math.Min(mid.WindDir10, 360 - mid.WindDir10) < 1e-6);
        Assert.AreEqual(4.924, mid.WindSpeed10, 5e-4);
    }

    static WeatherHour Haines(double t850, double t700, double td850) => new()
    {
        Time = 0,
        Temperature = 30,
        RelativeHumidity = 20,
        WindSpeed10 = 5,
        WindDir10 = 270,
        PressureLevels = [Level(850, 1500, t850, 10, 300, dewPoint: td850), Level(700, 3100, t700, 12, 300)],
    };

    /// What:  the C-Haines index at the vectors of spec §8.10.
    /// Why:   the fire-cloud risk is under-stated.
    /// ELI18: A number says how unstable the air is. The numbers come from the specification.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(20.0, 6.0, -5.0, 11.17, 5.0)]
    [DataRow(28.0, 12.0, -10.0, 13.0, 6.0)]
    [DataRow(15.0, 5.0, 10.0, 3.67, 3.0)]
    public void CHaines_SpecVectors_GivesTheIndex(double t850, double t700, double td, double ch, double ca)
    {
        // Arrange
        // Act
        CHainesResult r = Forecast.CHaines(Haines(t850, t700, td))!;

        // Assert
        Assert.AreEqual(ch, r.Ch, 5e-3);
        Assert.AreEqual(ca, r.Ca, 5e-7);
        Assert.IsFalse(r.SurfaceSubstituted);
    }

    /// What:  above ground that is higher than 850 hPa, the 2 m values are used and flagged; without levels, nothing.
    /// Why:   mountain places get an index from air that is under the ground.
    /// ELI18: In high country the program uses the air at the ground, and says so.
    [TestMethod]
    [TestCategory("Explain")]
    public void CHaines_LevelBelowTheSurfaceOrNoLevels_SubstitutesOrGivesNothing()
    {
        // Arrange
        WeatherHour h = Haines(20, 6, -5);
        h.DewPoint = 0;
        WeatherHour none = h.Copy();
        none.PressureLevels = [];

        // Act
        CHainesResult high = Forecast.CHaines(h, 1600)!;
        CHainesResult? without = Forecast.CHaines(none);

        // Assert
        Assert.IsTrue(high.SurfaceSubstituted);
        Assert.AreEqual(0.5 * (30 - 6) - 2, high.Ca, 5e-7);
        Assert.IsNull(without);
    }

    /// What:  the preset vector of spec §14 and the cap of the dew-point depression.
    /// Why:   the preset upper air gives another index.
    /// ELI18: A very dry upper air is limited.
    [TestMethod]
    [TestCategory("Explain")]
    public void CHaines_PresetVector_CapsTheDewPointDepression()
    {
        // Arrange
        // Act
        CHainesResult preset = Forecast.CHaines(Haines(29.1, 15.1, 29.1 - 24))!;
        CHainesResult dry = Forecast.CHaines(Haines(29.1, 15.1, -5))!;

        // Assert
        Assert.AreEqual(5.0, preset.Ca, 5e-7);
        Assert.AreEqual(7.0, dry.Cb, 5e-7);
        Assert.AreEqual(12.0, dry.Ch, 5e-7);
    }

    static readonly double T0 = Utc(2025, 12, 20, 0);

    /// What:  a sharp 90° change at 15:00 is one change, timed at the first sample after it.
    /// Why:   the wind-change warning comes late or not at all.
    /// ELI18: The wind turns once. The program finds the time and the turn.
    [TestMethod]
    [TestCategory("Explain")]
    public void DetectWindChanges_SharpChange_IsOneChangeWithItsTime()
    {
        // Arrange
        WeatherSeries s = Series(T0, 24, (i, h) =>
        {
            h.WindDir10 = i < 15 ? 315 : 225;
            h.WindSpeed10 = (i < 15 ? 30 : 35) / 3.6;
        });

        // Act
        List<WindChange> ch = Forecast.DetectWindChanges(s, T0, T0 + 24 * HR);

        // Assert
        Assert.AreEqual(1, ch.Count);
        Assert.AreEqual(T0 + 15 * HR, ch[0].Time);
        Assert.AreEqual(T0 + 14 * HR, ch[0].Hour);
        Assert.AreEqual(90, ch[0].Shift, 5e-7);
        Assert.AreEqual(315, ch[0].FromDir, 5e-7);
        Assert.AreEqual(225, ch[0].ToDir, 5e-7);
        Assert.AreEqual(35, ch[0].PostSpeed * 3.6, 5e-7);
    }

    /// What:  a weak wind after the turn, a small turn and a slow veer are no change.
    /// Why:   warnings for harmless turns teach the reader to ignore them.
    /// ELI18: A small or weak turn is not a wind change.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(225.0, 12.0)]
    [DataRow(275.0, 35.0)]
    public void DetectWindChanges_WeakOrSmallTurn_IsNone(double dirAfter, double kmhAfter)
    {
        // Arrange
        WeatherSeries s = Series(T0, 24, (i, h) =>
        {
            h.WindDir10 = i < 15 ? 315 : dirAfter;
            h.WindSpeed10 = (i < 15 ? 30 : kmhAfter) / 3.6;
        });

        // Act
        List<WindChange> ch = Forecast.DetectWindChanges(s, T0, T0 + 24 * HR);

        // Assert
        Assert.AreEqual(0, ch.Count);
    }

    /// What:  a steady slow veer is no change.
    /// Why:   the daily turning of the wind raises warnings.
    /// ELI18: A wind that turns slowly is not a wind change.
    [TestMethod]
    [TestCategory("Explain")]
    public void DetectWindChanges_SlowVeer_IsNone()
    {
        // Arrange
        WeatherSeries s = Series(T0, 24, (i, h) =>
        {
            h.WindDir10 = 200 + 8 * i;
            h.WindSpeed10 = 25 / 3.6;
        });

        // Act
        List<WindChange> ch = Forecast.DetectWindChanges(s, T0, T0 + 24 * HR);

        // Assert
        Assert.AreEqual(0, ch.Count);
    }

    /// What:  changes less than 2 h apart merge; changes 8 h apart stay separate.
    /// Why:   one fast veer gives several warnings, or two changes give one.
    /// ELI18: Turns close in time are one change.
    [TestMethod]
    [TestCategory("Explain")]
    public void DetectWindChanges_CloseAndDistantTurns_MergeOnlyTheCloseOnes()
    {
        // Arrange
        WeatherSeries fast = Series(T0, 24, (i, h) =>
        {
            h.WindDir10 = i < 10 ? 0 : i < 14 ? 30 * (i - 9) : 150;
            h.WindSpeed10 = 25 / 3.6;
        });
        WeatherSeries two = Series(T0, 30, (i, h) =>
        {
            h.WindDir10 = i < 6 ? 0 : i < 14 ? 90 : 200;
            h.WindSpeed10 = 25 / 3.6;
        });

        // Act
        List<WindChange> merged = Forecast.DetectWindChanges(fast, T0, T0 + 24 * HR);
        List<WindChange> separate = Forecast.DetectWindChanges(two, T0, T0 + 30 * HR);

        // Assert
        Assert.AreEqual(1, merged.Count);
        CollectionAssert.AreEqual(new double[] { 6, 14 }, separate.Select(c => (c.Time - T0) / HR).ToArray());
    }

    /// What:  the southerly change of the Warrumbungles fire of 13 January 2013, from the recorded weather.
    /// Why:   the change of a real disaster is missed.
    /// ELI18: On that evening the wind turned to the south. The program must find it.
    [TestMethod]
    [TestCategory("Explain")]
    public void DetectWindChanges_Warrumbungles2013_FindsTheEveningChange()
    {
        // Arrange
        WeatherSeries s = OpenMeteo.Read("replay-warrumbungles-2013-01-12.json");

        // Act
        List<WindChange> ch = Forecast.DetectWindChanges(s, s.Hours[0].Time, s.Hours[^1].Time);

        // Assert
        Assert.AreEqual(1, ch.Count);
        Assert.AreEqual(Utc(2013, 1, 13, 8), ch[0].Time);
        Assert.IsTrue(ch[0].FromDir > 280 && ch[0].ToDir > 180 && ch[0].ToDir < 240 && ch[0].PostSpeed * 3.6 > 25);
    }

    /// What:  the Gospers evening change is found; the weak Budawangs one is not.
    /// Why:   the threshold moves and real replays change.
    /// ELI18: A strong turn is found. A weak turn is not.
    [TestMethod]
    [TestCategory("Explain")]
    public void DetectWindChanges_GospersAndBudawangs_FindsOnlyTheStrongChange()
    {
        // Arrange
        WeatherSeries g = OpenMeteo.Read("replay-gospers-2019-12-19.json");
        WeatherSeries b = OpenMeteo.Read("replay-budawangs-2019-12-30.json");

        // Act
        List<WindChange> gospers = Forecast.DetectWindChanges(g, g.Hours[0].Time, g.Hours[0].Time + 24 * HR);
        List<WindChange> budawangs = Forecast.DetectWindChanges(b, b.Hours[0].Time, b.Hours[^1].Time);

        // Assert
        Assert.AreEqual(1, gospers.Count);
        Assert.IsTrue(gospers[0].Shift >= 45);
        Assert.AreEqual(0, budawangs.Count);
    }

    /// What:  one afternoon peak per local day, at the hour of the driest forest litter.
    /// Why:   the "worst time of the day" card gives the wrong hour.
    /// ELI18: Each day has one hottest, driest hour.
    [TestMethod]
    [TestCategory("Explain")]
    public void AfternoonPeaks_TwoDays_GiveOnePeakEach()
    {
        // Arrange
        double t0 = Utc(2025, 11, 1, 14);
        WeatherSeries s = Series(t0, 48, (_, h) =>
        {
            double d = Math.Cos((UtcHour(h.Time) - 4) / 24.0 * 2 * Math.PI);
            h.Temperature = 22 + 10 * d;
            h.RelativeHumidity = 45 - 25 * d;
        });

        // Act
        List<AfternoonPeak> p = Forecast.AfternoonPeaks(s, t0, t0 + 47 * HR, TestWorld.Origin.Lon);

        // Assert
        Assert.AreEqual(2, p.Count);
        foreach (AfternoonPeak x in p)
        {
            Assert.AreEqual(4, UtcHour(x.Time));
            Assert.AreEqual(14.02, x.Lmst, 0.05);
            Assert.AreEqual(Forecast.ForestMa(s.Hours.First(h => h.Time == x.Time), TestWorld.Origin.Lon), x.Ma, 5e-10);
        }
        Assert.AreNotEqual(p[0].Date, p[1].Date);
    }

    /// What:  the rain of the 24 h before a time.
    /// Why:   the inversion note says the ground is wet when it is not.
    /// ELI18: The program adds the rain of the last day.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(28, 2.0)]
    [DataRow(20, 4.0)]
    [DataRow(2, 0.0)]
    public void Rain24_HoursBefore_AreSummed(int hour, double expected)
    {
        // Arrange
        WeatherSeries s = Series(0, 30, (i, h) => h.Precipitation = i is 3 or 20 ? 2 : 0);

        // Act
        double rain = Forecast.Rain24(s, hour * HR);

        // Assert
        Assert.AreEqual(expected, rain);
    }

    /// What:  a calm clear night builds a cold pool of 3 K or more that breaks after sunrise.
    /// Why:   the morning change of the fire is not announced.
    /// ELI18: On a still night, cold air stays in the valleys until the sun breaks it.
    [TestMethod]
    [TestCategory("Explain")]
    public void PredictInversion_CalmClearNight_BuildsAPool()
    {
        // Arrange
        double start = Utc(2025, 10, 15, 11);
        WeatherSeries calm = Series(start - 30 * HR, 72, (_, h) => Calm(h));

        // Act
        InversionForecast inv = Forecast.PredictInversion(calm, start, TestWorld.Origin.Lat, TestWorld.Origin.Lon)!;

        // Assert
        Assert.IsTrue(inv.DThetaAtSunrise >= 3 && inv.TBreak > inv.Sunrise && inv.Sunrise > start && !inv.Wet);
    }

    static void Calm(WeatherHour h)
    {
        h.WindSpeed10 = 1;
        h.CloudCover = 0;
        h.Temperature = 12;
        h.RelativeHumidity = 70;
    }

    /// What:  a windy cloudy night builds no strong cold pool.
    /// Why:   every night is announced as an inversion.
    /// ELI18: Wind and cloud stop the cold pool.
    [TestMethod]
    [TestCategory("Explain")]
    public void PredictInversion_WindyCloudyNight_BuildsNoPool()
    {
        // Arrange
        double start = Utc(2025, 10, 15, 11);
        WeatherSeries windy = Series(start - 30 * HR, 72, (_, h) =>
        {
            h.WindSpeed10 = 9;
            h.CloudCover = 100;
        });

        // Act
        InversionForecast? w = Forecast.PredictInversion(windy, start, TestWorld.Origin.Lat, TestWorld.Origin.Lon);

        // Assert
        Assert.IsTrue(w == null || w.DThetaAtSunrise < 3);
    }

    static WeatherHour Aloft(params PressureLevelData[] levels) => new() { Time = 0, Temperature = 30, RelativeHumidity = 15, WindSpeed10 = 8, WindDir10 = 300, PressureLevels = levels };

    /// What:  the foehn wind aloft: 850 or 700 hPa from 250–320° at 15 m/s or more.
    /// Why:   the warning of a hot dry mountain wind is lost.
    /// ELI18: A strong west wind high up can come down hot and dry.
    [TestMethod]
    [TestCategory("Explain")]
    public void FoehnAloft_Levels_GivesTheStrongWesterly()
    {
        // Arrange
        // Act
        var strong = Forecast.FoehnAloft(Aloft(Level(850, 1500, 20, 18, 290)));
        var higher = Forecast.FoehnAloft(Aloft(Level(850, 1500, 20, 12, 290), Level(700, 3100, 8, 16, 320)));
        var south = Forecast.FoehnAloft(Aloft(Level(850, 1500, 20, 18, 200)));
        var weak = Forecast.FoehnAloft(Aloft(Level(850, 1500, 20, 14, 290)));

        // Assert
        Assert.AreEqual((290, 18), strong);
        Assert.AreEqual((320, 16), higher);
        Assert.IsNull(south);
        Assert.IsNull(weak);
    }

    /// What:  the Froude number from two levels, and infinity for unstable air.
    /// Why:   the mountain-wave note appears in the wrong air.
    /// ELI18: A number says if the wind can go over the mountain.
    [TestMethod]
    [TestCategory("Explain")]
    public void FroudeFromLevels_StableAndUnstable_FollowTheFormula()
    {
        // Arrange
        double t1 = 288.15 * Math.Pow(1000.0 / 850, 0.2857), t2 = 278.15 * Math.Pow(1000.0 / 700, 0.2857);
        double n = Math.Sqrt(9.81 / ((t1 + t2) / 2) * ((t2 - t1) / 1600));

        // Act
        double fr = Forecast.FroudeFromLevels(Aloft(Level(850, 1500, 15, 10, 270), Level(700, 3100, 5, 14, 270)), 600);
        double unstable = Forecast.FroudeFromLevels(Aloft(Level(850, 1500, 15, 10, 270), Level(700, 3100, -12, 14, 270)), 600);

        // Assert
        Assert.AreEqual(12 / (n * 600), fr, 0.05);
        Assert.AreEqual(double.PositiveInfinity, unstable);
    }

    /// <summary>Hot NW day with a SW change at 16:00 AEDT, preset upper air (C-Haines 13.5), DF 10.</summary>
    static WeatherSeries HotDay(double start)
    {
        WeatherSeries s = Series(start - 24 * HR, 60, (_, h) =>
        {
            int local = (UtcHour(h.Time) + 11) % 24;
            bool pre = h.Time < start + 6 * HR;
            double d = Math.Cos((local - 15) / 24.0 * 2 * Math.PI);
            h.Temperature = pre ? 30 + 10 * d : 26;
            h.RelativeHumidity = pre ? 20 - 12 * d : 45;
            h.WindDir10 = pre ? 315 : 225;
            h.WindSpeed10 = (pre ? 45 : 50) / 3.6;
            h.CloudCover = 5;
            h.PressureLevels = [Level(850, 1500, 29, 20, 300, 7, -10), Level(700, 3150, 12, 22, 290, 10)];
        });
        s.UpperAirSource = UpperAirSource.Preset;
        s.DroughtFactor = 10;
        s.Kbdi = 120;
        return s;
    }

    static InsightEngine Engine(TestWorld w) => new(w.Terrain, w.Derived, w.Fuel, w.Features);

    /// What:  the forecast cards of a hot day with a wind change.
    /// Why:   a dangerous day is shown with no warning.
    /// ELI18: On a very hot windy day, the program warns about each danger once.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_HotDayWithAChange_GivesEachWarning()
    {
        // Arrange
        double start = Utc(2025, 12, 19, 23);

        // Act
        Insight[] ins = Engine(new TestWorld()).ForecastInsights(HotDay(start), start, 8 * 3600, TestWorld.Origin.Lon);

        // Assert
        Insight[] By(string key) => ins.Where(i => i.Key == key).ToArray();
        Insight change = By("wind-change:domain").Single();
        Assert.AreEqual(InsightSeverity.Danger, change.Severity);
        Assert.AreEqual(6 * 3600, change.Time);
        StringAssert.Contains(change.Body, "4:00 pm");
        StringAssert.Contains(change.Body, "south-west");
        Assert.AreEqual(InsightSeverity.Watch, By("high-drought:domain")[0].Severity);
        Insight pyro = By("pyroconvection-risk:domain")[0];
        Assert.AreEqual(InsightSeverity.Danger, pyro.Severity);
        Assert.IsTrue(pyro.Factors.Any(f => f.Label == "C-Haines" && f.Value == "about 14"));
        Insight[] peaks = By("afternoon-peak:domain");
        Assert.IsTrue(peaks.Any(i => i.Severity == InsightSeverity.Info));
        Assert.IsTrue(peaks.Any(i => i.Severity == InsightSeverity.Watch && i.Title == "Hot, dry and windy"));
        Assert.AreEqual(1, By("general:foehn:domain").Length);
        Assert.AreEqual(ins.Length, ins.Select(i => i.Id).Distinct().Count());
        Assert.IsTrue(ins.All(i => i.Safety!.EndsWith(Text.Doctrine, StringComparison.Ordinal) && i.Time >= 0 && !Regex.IsMatch(i.Body, @"NaN|undefined|\?")));
    }

    /// What:  a mild day raises no warning beyond the afternoon peak and the inversion.
    /// Why:   a quiet day is full of warnings.
    /// ELI18: A mild day has no danger card.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_MildDay_RaisesNoDanger()
    {
        // Arrange
        double start = Utc(2025, 10, 15, 0);
        WeatherSeries mild = Series(start - 24 * HR, 60, (_, h) =>
        {
            h.WindSpeed10 = 3;
            h.WindDir10 = 200;
            h.Temperature = 18;
            h.RelativeHumidity = 60;
        });
        mild.DroughtFactor = 5;
        mild.Kbdi = 40;

        // Act
        Insight[] ins = Engine(new TestWorld()).ForecastInsights(mild, start, 6 * 3600, TestWorld.Origin.Lon);

        // Assert
        Assert.AreEqual(0, ins.Count(i => i.Kind is not (InsightKind.AfternoonPeak or InsightKind.InversionBreak)));
    }

    /// What:  with made-up upper air, the fire-cloud card says that the data is unavailable.
    /// Why:   a risk from made-up air is presented as measured.
    /// ELI18: With no real data, the program says so.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_SyntheticUpperAir_SaysThatItIsUnavailable()
    {
        // Arrange
        double start = Utc(2025, 12, 19, 23);
        WeatherSeries hot = HotDay(start);
        hot.UpperAirSource = UpperAirSource.Synthetic;

        // Act
        Insight[] p = Engine(new TestWorld()).ForecastInsights(hot, start, 8 * 3600, TestWorld.Origin.Lon).Where(i => i.Kind == InsightKind.PyroconvectionRisk).ToArray();

        // Assert
        Assert.AreEqual(1, p.Length);
        Assert.AreEqual(InsightSeverity.Info, p[0].Severity);
        StringAssert.Contains(p[0].Body, "Upper-air data unavailable for this date");
    }

    /// What:  on a calm clear night start, the inversion break of the next morning is announced.
    /// Why:   the sudden morning change comes with no warning.
    /// ELI18: The program says when the cold air will break.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_CalmNightStart_AnnouncesTheBreak()
    {
        // Arrange
        double start = Utc(2025, 10, 15, 11);
        WeatherSeries calm = Series(start - 30 * HR, 72, (_, h) =>
        {
            Calm(h);
            h.WindDir10 = 180;
        });

        // Act
        Insight[] inv = Engine(new TestWorld()).ForecastInsights(calm, start, 12 * 3600, TestWorld.Origin.Lon).Where(i => i.Kind == InsightKind.InversionBreak).ToArray();

        // Assert
        Assert.AreEqual(1, inv.Length);
        Assert.AreEqual(InsightSeverity.Watch, inv[0].Severity);
        Assert.IsTrue(inv[0].Time > 8 * 3600);
        StringAssert.Matches(inv[0].Body, new Regex(@"expected about \d+:\d\d am"));
    }

    /// What:  the replay of 13 January 2013 puts the wind-change card at 18:00 on the timeline.
    /// Why:   the card of a real change is missing or at the wrong time.
    /// ELI18: The card appears at the time of the real wind change.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_WarrumbunglesReplay_HasTheChangeAtSixInTheEvening()
    {
        // Arrange
        WeatherSeries s = OpenMeteo.Read("replay-warrumbungles-2013-01-12.json");

        // Act
        Insight[] wc = Engine(new TestWorld()).ForecastInsights(s, Utc(2013, 1, 13, 0), 10 * 3600, s.Location.Lon).Where(i => i.Kind == InsightKind.WindChange).ToArray();

        // Assert
        Assert.AreEqual(1, wc.Length);
        Assert.AreEqual(8 * 3600, wc[0].Time);
        StringAssert.Matches(wc[0].Body, new Regex("swinging from the north-west to the (south|south-west)"));
    }

    /// What:  the forecast cards of a recorded forecast with model upper air.
    /// Why:   real data gives a card with a wrong severity or no safety line.
    /// ELI18: With real forecast data, each card is complete.
    [TestMethod]
    [TestCategory("Explain")]
    public void ForecastInsights_KatoombaForecast_GivesCompleteCards()
    {
        // Arrange
        WeatherSeries s = OpenMeteo.Read("openmeteo-forecast-katoomba.json");

        // Act
        Insight[] ins = Engine(new TestWorld()).ForecastInsights(s, s.Hours[24].Time, 5 * 24 * 3600, s.Location.Lon);

        // Assert
        Assert.AreEqual(UpperAirSource.Model, s.UpperAirSource);
        Assert.IsTrue(ins.All(i => i.Safety!.EndsWith(Text.Doctrine, StringComparison.Ordinal)));
        Assert.IsTrue(ins.Where(i => i.Kind == InsightKind.PyroconvectionRisk).All(i => i.Severity is InsightSeverity.Watch or InsightSeverity.Danger));
    }
}
