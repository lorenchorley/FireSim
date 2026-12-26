// src/scenario/presets.test.ts: weather presets (spec §11.3, D46): chips on the canonical date, the diurnal shape, the change, the
// upper air and the series. Not carried: the C-Haines figures (the plume model is not in the C# solver yet) and the screens' chips.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Weather = Fs.Solver.Scenario.Weather;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class PresetsTests
{
    private const double Lon = 150.285;
    private const double H = 3.6e6;

    private static PresetSite Site() => new() { Location = new LatLon { Lat = -33.715, Lon = Lon }, SourceElevation = 745 };

    private static double At(string date, double lmst) => Time.LmstToUtc(date, lmst, Lon);

    private static WeatherSeries Canonical(string id, double hours = 8)
    {
        WeatherPreset p = Presets.WeatherPresets[id];
        return p.Build(p.CanonicalStart(Lon, 2026), hours, Site());
    }

    /// What:  the daily temperature shape at its anchors.
    /// Why:   every preset's temperatures would move.
    /// ELI18: The day is coldest at six and hottest at three.
    [TestMethod]
    [DataRow(6, 0)]
    [DataRow(15, 1)]
    [TestCategory("Weather")]
    public void PresetDiurnal_AtAnAnchorHour_IsItsValue(double hour, double want)
    {
        // Arrange
        // Act
        double d = Presets.PresetDiurnal(hour);

        // Assert
        Assert.AreEqual(want, d, 1e-12);
    }

    /// What:  the shape rises by day and falls by night, with no jump at the joins.
    /// Why:   a jump would shake the fuel moisture.
    /// ELI18: The temperature changes smoothly.
    [TestMethod]
    [TestCategory("Weather")]
    public void PresetDiurnal_OverADay_IsContinuousAndMonotoneOnEachSide()
    {
        // Arrange
        // Act
        double at21 = Presets.PresetDiurnal(21);

        // Assert
        Assert.AreEqual(1, Presets.PresetDiurnal(15 + 1e-9), 5e-7);
        Assert.AreEqual(0, Presets.PresetDiurnal(6 - 1e-9), 5e-7);
        Assert.AreEqual(0.5 + 0.5 * Math.Cos(Math.PI * 6 / 15), at21, 1e-12);
        for (double h = 6; h < 15; h += 0.5) Assert.IsGreaterThan(Presets.PresetDiurnal(h), Presets.PresetDiurnal(h + 0.5));
        for (double h = 15; h < 29.5; h += 0.5) Assert.IsLessThan(Presets.PresetDiurnal(h), Presets.PresetDiurnal(h + 0.5));
    }

    /// What:  the blend of the wind change around its time.
    /// Why:   the change would be a step, or last too long.
    /// ELI18: The wind turns over half an hour.
    [TestMethod]
    [TestCategory("Weather")]
    public void ChangeBlend_AroundTheChange_RunsFromZeroToOne()
    {
        // Arrange
        const double tc = 1e12;
        int t10 = 0, t90 = 0;

        // Act
        for (int s = -1800; s <= 1800; s++)
        {
            double f = Presets.ChangeBlend(tc + s * 1000, tc);
            if (t10 == 0 && f >= 0.1) t10 = s;
            if (t90 == 0 && f >= 0.9) t90 = s;
        }

        // Assert
        Assert.AreEqual(0, Presets.ChangeBlend(tc - 30 * 60e3, tc));
        Assert.AreEqual(1, Presets.ChangeBlend(tc + 30 * 60e3, tc));
        Assert.AreEqual(0.5, Presets.ChangeBlend(tc, tc), 1e-12);
        double minutes = (t90 - t10) / 60.0;
        Assert.IsTrue(minutes > 30 && minutes < 33.5);
    }

    /// What:  the rating of each preset at its chip hour.
    /// Why:   the chip on the card would promise another danger than the run has.
    /// ELI18: Each made weather day must have the danger its card says.
    [TestMethod]
    [DataRow("hot-nw-sw-change", "2026-12-20", 14.5, 35.9, 10.96, 62.6, 75, RatingName.Extreme)]
    [DataRow("calm-night-katabatic", "2026-03-15", 21, 18.5, 1.83, double.NaN, 6, RatingName.NoRating)]
    [DataRow("mild-spring-hr", "2026-10-15", 15, 20, 4.5, 6.0, 16, RatingName.Moderate)]
    [DataRow("catastrophic-black-summer", "2026-12-30", 15, 42, 15, 147, 109, RatingName.Catastrophic)]
    [TestCategory("Weather")]
    public void Build_APresetAtItsChipHour_HasTheChipRating(string id, string date, double lmst, double t, double u, double ffdi, int fbi, RatingName rating)
    {
        // Arrange
        WeatherPreset p = Presets.WeatherPresets[id];
        double start = p.CanonicalStart(Lon, 2026);

        // Act
        WeatherSeries s = p.Build(start, 8, Site());
        WeatherHour w = Weather.WeatherAt(s, At(date, lmst));
        AfdrsFbiResult r = Fbi.AfdrsFbi(FuelType.DryForestShrubby, w, Lon, s.DroughtFactor!.Value, s.Kbdi!.Value);

        // Assert
        Assert.AreEqual(p.Canonical.StartLmst, Physics.LmstHour(start, Lon), 5e-7);
        Assert.AreEqual(t, w.Temperature, 0.05);
        Assert.AreEqual(u, w.WindSpeed10, 5e-3);
        Assert.AreEqual((p.Df, p.Kbdi), (s.DroughtFactor.Value, s.Kbdi.Value));
        if (!double.IsNaN(ffdi)) Assert.AreEqual(ffdi, Mcarthur.Ffdi(w.Temperature, w.RelativeHumidity, 3.6 * w.WindSpeed10, s.DroughtFactor.Value), ffdi > 100 ? 0.5 : 0.05);
        Assert.AreEqual((double)fbi, r.Fbi);
        Assert.AreEqual(Fs.Solver.Wire<RatingName>.Name(rating), r.Rating);
        Assert.AreEqual(fbi, p.Chip.Fbi);
    }

    /// What:  the upper air at the site height 0 of the table.
    /// Why:   the plume would start in the wrong air mass.
    /// ELI18: At sea level the air above is the air of the table.
    [TestMethod]
    [TestCategory("Weather")]
    public void PresetUpperAir_AtZeroHeight_IsTheTableAirMassWithScaledWinds()
    {
        // Arrange
        WeatherPreset hot = Presets.WeatherPresets["hot-nw-sw-change"];

        // Act
        PressureLevelData[] lv = Presets.PresetUpperAir(hot, 0, 11, 310);

        // Assert
        Assert.AreEqual((22.0, 8.0, -12.0), (lv[0].Temperature, lv[1].Temperature, lv[2].Temperature));
        Assert.AreEqual(1.3 * 11, lv[0].WindSpeed, 1e-9);
        Assert.AreEqual(1.6 * 11, lv[1].WindSpeed, 1e-9);
        Assert.AreEqual(2.0 * 11, lv[2].WindSpeed, 1e-9);
        Assert.IsTrue(lv.All(l => l.WindDir == 310));
        Assert.AreEqual(Physics.RhFromTd(22, -6), lv[0].RelativeHumidity, 1e-9);
        Assert.AreEqual((15.0, 20.0), (lv[1].RelativeHumidity, lv[2].RelativeHumidity));
    }

    /// What:  the lapse above the site for every preset and site height.
    /// Why:   unstable made air would blow up the atmosphere model.
    /// ELI18: The air above never cools too fast with height.
    [TestMethod]
    [DataRow("hot-nw-sw-change")]
    [DataRow("calm-night-katabatic")]
    [DataRow("mild-spring-hr")]
    [DataRow("catastrophic-black-summer")]
    [TestCategory("Weather")]
    public void PresetUpperAir_AtAnySiteHeight_IsNeverSuperadiabatic(string id)
    {
        // Arrange
        WeatherPreset p = Presets.WeatherPresets[id];

        // Act
        var all = new[] { 0, 400, 800, 1200, 1400 }.Select(zs => (Zs: zs, Lv: Presets.PresetUpperAir(p, zs, p.Wind.Day, p.Wind.Dir))).ToList();

        // Assert
        foreach (var (zs, lv) in all)
        {
            PressureLevelData l850 = lv.First(l => l.HPa == 850), l700 = lv.First(l => l.HPa == 700), l500 = lv.First(l => l.HPa == 500);
            Assert.IsLessThanOrEqualTo(9.8 + 1e-9, (p.TMax - l850.Temperature) / ((1500 - zs) / 1000.0));
            Assert.AreEqual(p.Upper.T850 - p.Upper.T700, l850.Temperature - l700.Temperature, 1e-9);
            Assert.AreEqual(20, l700.Temperature - l500.Temperature, 1e-9);
            Assert.IsTrue(lv.All(l => l.DewPoint <= l.Temperature + 1e-9 && l.RelativeHumidity > 0 && l.RelativeHumidity <= 100));
        }
        CollectionAssert.AreEqual(new double[] { 700, 500 }, Presets.PresetUpperAir(p, 1600, p.Wind.Day, p.Wind.Dir).Select(l => (double)l.HPa).ToArray());
    }

    /// What:  stamps, limits, spin-up and fixed values of a preset series.
    /// Why:   the solver would get unsorted or impossible weather.
    /// ELI18: The made weather is in order, starts days before and makes sense.
    [TestMethod]
    [DataRow("hot-nw-sw-change")]
    [DataRow("calm-night-katabatic")]
    [DataRow("mild-spring-hr")]
    [DataRow("catastrophic-black-summer")]
    [TestCategory("Weather")]
    public void Build_APreset_IsAConsistentSeriesWithSpinUp(string id)
    {
        // Arrange
        WeatherPreset p = Presets.WeatherPresets[id];
        double start = p.CanonicalStart(Lon, 2026);

        // Act
        WeatherSeries s = p.Build(start, 6, Site());

        // Assert
        Assert.AreEqual((WeatherSourceKind.Preset, (double?)745, (UpperAirSource?)UpperAirSource.Preset), (s.Kind, s.SourceElevation, s.UpperAirSource));
        Assert.IsLessThanOrEqualTo(start - 72 * H, s.Hours[0].Time);
        Assert.IsGreaterThanOrEqualTo(start + 6 * H, s.Hours[^1].Time);
        for (int i = 1; i < s.Hours.Length; i++) Assert.IsGreaterThan(s.Hours[i - 1].Time, s.Hours[i].Time);
        Assert.IsTrue(s.Hours.All(h => h.RelativeHumidity <= 100 && h.DewPoint <= h.Temperature + 1e-9 && h.WindGust10 >= h.WindSpeed10
            && h.CloudCover == p.Cloud && h.Precipitation == 0 && h.ShortwaveRadiation == null && h.PressureLevels!.Length == 3));
        CollectionAssert.AreEqual(new double[20], s.RainLast20);
        Assert.AreEqual(id == "calm-night-katabatic" ? "6|150" : "|", $"{s.NightTemplate?.DThetaMax}|{s.NightTemplate?.HInv}");
    }

    /// What:  the south-west change of the hot preset.
    /// Why:   the most dangerous moment of the drill would be wrong.
    /// ELI18: The wind turns from north-west to south-west and it gets cooler.
    [TestMethod]
    [TestCategory("Weather")]
    public void Build_TheHotPreset_HasTheTenMinuteChange()
    {
        // Arrange
        double tc = At("2026-12-20", 15);

        // Act
        WeatherSeries s = Canonical("hot-nw-sw-change");

        // Assert
        WeatherHour[] win = [.. s.Hours.Where(h => h.Time >= tc - H - 1 && h.Time <= tc + 2 * H + 1)];
        Assert.HasCount(19, win);
        for (int i = 1; i < win.Length; i++) Assert.AreEqual(600_000, win[i].Time - win[i - 1].Time);
        Assert.IsLessThan(1e-6, Math.Abs(Units.AngleDiffDeg(Weather.WeatherAt(s, tc - 31 * 60e3).WindDir10, 310)));
        WeatherHour w40 = Weather.WeatherAt(s, tc + 40 * 60e3);
        Assert.IsLessThan(0.5, Math.Abs(Units.AngleDiffDeg(w40.WindDir10, 230)));
        Assert.AreEqual(12, w40.WindSpeed10, 0.05);
        Assert.AreEqual(1.8, w40.WindGust10!.Value / w40.WindSpeed10, 5e-3);
        WeatherHour w2 = Weather.WeatherAt(s, tc + 2 * H);
        Assert.AreEqual(9, w2.WindSpeed10, 5e-7);
        Assert.AreEqual(10, w2.DewPoint!.Value, 5e-7);
        Assert.AreEqual(22 + 14 * Presets.PresetDiurnal(17) - 8, w2.Temperature, 5e-7);
        Assert.IsTrue(win.All(h => Units.AngleDiffDeg(h.WindDir10, 270) <= 40 + 1e-6));
    }

    /// What:  a preset started on another date.
    /// Why:   the made weather would depend on the calendar.
    /// ELI18: The same made day gives the same values on any date.
    [TestMethod]
    [TestCategory("Weather")]
    public void Build_APresetOnAnotherDate_KeepsItsWeather()
    {
        // Arrange
        WeatherPreset p = Presets.WeatherPresets["mild-spring-hr"];

        // Act
        WeatherHour a = Weather.WeatherAt(p.Build(p.CanonicalStart(Lon, 2026), 6, Site()), At("2026-10-15", 13));
        WeatherHour b = Weather.WeatherAt(p.Build(Time.LmstToUtc("2026-09-01", 10, Lon), 6, Site()), At("2026-09-01", 13));

        // Assert
        Assert.AreEqual(a.Temperature, b.Temperature, 5e-10);
        Assert.AreEqual(a.WindSpeed10, b.WindSpeed10, 5e-10);
    }
}
