// src/scenario/presets.ts: the designed weather presets.
using System.Globalization;
using Fs.Solver.Scenario;

namespace Fs.Scenario;

public enum RatingName
{
    [Wire("No rating")] NoRating,
    [Wire("Moderate")] Moderate,
    [Wire("High")] High,
    [Wire("Extreme")] Extreme,
    [Wire("Catastrophic")] Catastrophic,
}

/// <summary>Where a preset is run.</summary>
public sealed class PresetSite
{
    public required LatLon Location { get; set; }
    public required double SourceElevation { get; set; }
    public string? Timezone { get; set; }
    public double? AnnualRainfall { get; set; }
}

public sealed class PresetChange
{
    public required double Lmst { get; init; }
    public required double Dir { get; init; }
    public required double Speed { get; init; }
    public double? HoldH { get; init; }
    public double? Settle { get; init; }
    public double? Gust { get; init; }
    public required double DT { get; init; }
    public required double TdPost { get; init; }
}

public sealed class PresetCanonical
{
    public required int Month { get; init; }
    public required int Day { get; init; }
    public required double StartLmst { get; init; }
}

public sealed class PresetWind
{
    public required double Dir { get; init; }
    public required double Day { get; init; }
    public required double Night { get; init; }
    public required double Gust { get; init; }
}

public sealed class PresetUpper
{
    public required double T850 { get; init; }
    public required double T700 { get; init; }
    public required double Td850 { get; init; }
    public required double Rh700 { get; init; }
    public required double Rh500 { get; init; }
}

public sealed class PresetChip
{
    public required double Lmst { get; init; }
    public double? Ffdi { get; init; }
    public required double Fbi { get; init; }
    public required RatingName Rating { get; init; }
}

public class WeatherPresetDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required PresetCanonical Canonical { get; init; }
    public required double TMin { get; init; }
    public required double TMax { get; init; }
    public required double Td { get; init; }
    public required PresetWind Wind { get; init; }
    public PresetChange? Change { get; init; }
    public required double Cloud { get; init; }
    public required double Df { get; init; }
    public required double Kbdi { get; init; }
    public required PresetUpper Upper { get; init; }
    public required PresetChip Chip { get; init; }
    public NightTemplate? NightTemplate { get; init; }
}

public sealed class WeatherPreset : WeatherPresetDef
{
    /// <summary>Canonical start (unix ms) in a year at a longitude.</summary>
    public double CanonicalStart(double lonDeg, int year)
    {
        string date = string.Create(CultureInfo.InvariantCulture, $"{year}-{Canonical.Month:00}-{Canonical.Day:00}");
        return Time.LmstToUtc(date, Canonical.StartLmst, lonDeg);
    }

    /// <summary>The series from the spin-up before <paramref name="start"/> to <paramref name="hours"/> after it.</summary>
    public WeatherSeries Build(double start, double hours, PresetSite site)
    {
        const double H = 3.6e6;
        double lon = site.Location.Lon;
        double zs = site.SourceElevation;
        double tc = Change != null ? Time.LmstMidnight(start, lon) + Change.Lmst * H : double.NaN;
        double from = start - ScenarioParams.PresetSpinupHours * H;
        double to = start + Math.Max(1, hours) * H + H;
        var @out = new List<WeatherHour>();
        foreach (double t in Presets.StampTimes(from, to, tc))
        {
            PresetState s = Presets.PresetStateAt(this, t, lon, tc);
            double temperature = s.Temperature;
            double td = Math.Min(s.DewPoint, temperature);
            @out.Add(new WeatherHour
            {
                Time = t,
                Temperature = temperature,
                RelativeHumidity = Physics.RhFromTd(temperature, td),
                DewPoint = td,
                WindSpeed10 = s.WindSpeed10,
                WindDir10 = s.WindDir10,
                WindGust10 = s.Gust,
                CloudCover = Cloud,
                Precipitation = 0,
                PressureLevels = Presets.PresetUpperAir(this, zs, s.DayWind, s.WindDir10),
            });
        }
        var series = new WeatherSeries
        {
            Kind = WeatherSourceKind.Preset,
            Source = $"Preset: {Name} (designed weather, FireSim)",
            Location = site.Location.Copy(),
            SourceElevation = zs,
            Timezone = site.Timezone ?? ScenarioParams.Timezone,
            Hours = [.. @out],
            DroughtFactor = Df,
            Kbdi = Kbdi,
            RainLast20 = new double[20],
            UpperAirSource = Fs.Solver.Core.UpperAirSource.Preset,
        };
        if (site.AnnualRainfall is { } rain) series.AnnualRainfall = rain;
        if (NightTemplate != null) series.NightTemplate = new NightTemplate { DThetaMax = NightTemplate.DThetaMax, HInv = NightTemplate.HInv };
        return series;
    }
}

/// <summary>Surface state of a preset at an instant.</summary>
public sealed class PresetState
{
    public required double Temperature { get; init; }
    public required double DewPoint { get; init; }
    public required double WindSpeed10 { get; init; }
    public required double WindDir10 { get; init; }
    public required double Gust { get; init; }
    public required double DayWind { get; init; }
    public required double F { get; init; }
}

public static class Presets
{
    const double H = 3.6e6;
    const double Min = 60_000;

    /// <summary>Diurnal shape D(h) in [0, 1] of the LMST hour: 0 at 06:00, 1 at 15:00.</summary>
    public static double PresetDiurnal(double h)
    {
        double hh = (h % 24 + 24) % 24;
        if (hh >= 6 && hh <= 15) return 0.5 - 0.5 * FsMath.Cos(Math.PI * (hh - 6) / 9);
        return 0.5 + 0.5 * FsMath.Cos(Math.PI * (((hh - 15) % 24 + 24) % 24) / 15);
    }

    /// <summary>Change blend f(t) in [0, 1].</summary>
    public static double ChangeBlend(double t, double tc)
    {
        double tau = ScenarioParams.PresetChangeTauMin * Min;
        double w = ScenarioParams.PresetChangeHalfWidthMin * Min;
        double d = t - tc;
        if (d <= -w) return 0;
        if (d >= w) return 1;
        double l0 = Physics.Logistic(-w / tau);
        double l1 = Physics.Logistic(w / tau);
        return (Physics.Logistic(d / tau) - l0) / (l1 - l0);
    }

    static readonly WeatherPreset[] Defs =
    [
        new()
        {
            Id = "hot-nw-sw-change",
            Name = "Hot NW wind ahead of a SW change",
            Description = "36 °C, 12 % RH, NW 35–45 km/h; a gusty south-westerly change arrives mid-afternoon (15:00).",
            Canonical = new() { Month = 12, Day = 20, StartLmst = 11 },
            TMin = 22,
            TMax = 36,
            Td = 2,
            Wind = new() { Dir = 310, Day = 11, Night = 6, Gust = 1.5 },
            Change = new() { Lmst = 15, Dir = 230, Speed = 12, HoldH = 1, Settle = 9, Gust = 1.8, DT = 8, TdPost = 10 },
            Cloud = 10,
            Df = 9,
            Kbdi = 120,
            Upper = new() { T850 = 22, T700 = 8, Td850 = -6, Rh700 = 15, Rh500 = 20 },
            Chip = new() { Lmst = 14.5, Ffdi = 62.6, Fbi = 75, Rating = RatingName.Extreme },
        },
        new()
        {
            Id = "calm-night-katabatic",
            Name = "Calm night – katabatic drainage",
            Description = "Clear, still night: cold air drains down slopes and valleys, a thermal belt forms mid-slope.",
            Canonical = new() { Month = 3, Day = 15, StartLmst = 19 },
            TMin = 8,
            TMax = 24,
            Td = 6,
            Wind = new() { Dir = 270, Day = 2, Night = 1.5, Gust = 1.3 },
            Cloud = 0,
            Df = 7,
            Kbdi = 60,
            Upper = new() { T850 = 16, T700 = 6, Td850 = 4, Rh700 = 40, Rh500 = 40 },
            Chip = new() { Lmst = 21, Fbi = 6, Rating = RatingName.NoRating },
            NightTemplate = new() { DThetaMax = 6, HInv = 150 },
        },
        new()
        {
            Id = "mild-spring-hr",
            Name = "Mild spring hazard-reduction day",
            Description = "20 °C, 45 % RH, light SE breeze: typical prescribed-burn weather.",
            Canonical = new() { Month = 10, Day = 15, StartLmst = 10 },
            TMin = 8,
            TMax = 20,
            Td = 7.7,
            Wind = new() { Dir = 130, Day = 4.5, Night = 1.5, Gust = 1.4 },
            Cloud = 20,
            Df = 8,
            Kbdi = 60,
            Upper = new() { T850 = 10, T700 = 0, Td850 = 2, Rh700 = 45, Rh500 = 40 },
            Chip = new() { Lmst = 15, Ffdi = 6.0, Fbi = 16, Rating = RatingName.Moderate },
        },
        new()
        {
            Id = "catastrophic-black-summer",
            Name = "Catastrophic Black-Summer-like day",
            Description = "42 °C, 6 % RH, NW 50–60 km/h in long drought (DF 10): mass spotting, pyroconvection and a late SW change.",
            Canonical = new() { Month = 12, Day = 30, StartLmst = 10 },
            TMin = 28,
            TMax = 42,
            Td = -3,
            Wind = new() { Dir = 315, Day = 15, Night = 10, Gust = 1.6 },
            Change = new() { Lmst = 18, Dir = 225, Speed = 13, DT = 10, TdPost = 8 },
            Cloud = 5,
            Df = 10,
            Kbdi = 170,
            Upper = new() { T850 = 28, T700 = 12, Td850 = -10, Rh700 = 10, Rh500 = 15 },
            Chip = new() { Lmst = 15, Ffdi = 147, Fbi = 109, Rating = RatingName.Catastrophic },
        },
    ];

    /// <summary>WEATHER_PRESETS, by id.</summary>
    public static readonly IReadOnlyDictionary<string, WeatherPreset> WeatherPresets = Defs.ToDictionary(d => d.Id, StringComparer.Ordinal);

    /// <summary>PRESET_IDS, in display order.</summary>
    public static readonly IReadOnlyList<string> PresetIds = [.. Defs.Select(d => d.Id)];

    public static bool IsPresetId(string id) => WeatherPresets.ContainsKey(id);

    /// <summary>A preset's surface weather at t (tc: the change instant, or NaN).</summary>
    public static PresetState PresetStateAt(WeatherPresetDef p, double t, double lonDeg, double tc)
    {
        double D = PresetDiurnal(Physics.LmstHour(t, lonDeg));
        double temperature = p.TMin + (p.TMax - p.TMin) * D;
        double td = p.Td;
        double uPre = p.Wind.Night + (p.Wind.Day - p.Wind.Night) * D;
        double speed = uPre;
        double dir = p.Wind.Dir;
        double gustF = p.Wind.Gust;
        double dayWind = p.Wind.Day;
        double f = 0;
        PresetChange? c = p.Change;
        if (c != null && double.IsFinite(tc))
        {
            f = ChangeBlend(t, tc);
            double dt = t - tc;
            double hold = (c.HoldH ?? double.PositiveInfinity) * H;
            double uPost = c.Settle is { } settle && double.IsFinite(hold) ? c.Speed + (settle - c.Speed) * Units.Smoothstep(hold, hold + 0.5 * H, dt) : c.Speed;
            speed = (1 - f) * uPre + f * uPost;
            dir = Units.WrapDeg(p.Wind.Dir + f * Units.AngleDiffDeg(c.Dir, p.Wind.Dir));
            gustF = (1 - f) * p.Wind.Gust + f * (c.Gust ?? p.Wind.Gust);
            dayWind = (1 - f) * p.Wind.Day + f * c.Speed;
            double r = Units.Smoothstep(0, 2 * H, dt);
            temperature -= c.DT * r;
            td = p.Td + (c.TdPost - p.Td) * r;
        }
        return new PresetState { Temperature = temperature, DewPoint = td, WindSpeed10 = speed, WindDir10 = dir, Gust = gustF * speed, DayWind = dayWind, F = f };
    }

    /// <summary>Preset upper air at the reference elevation zs: 850 hPa is dropped when zs is 1500 m or more.</summary>
    public static PressureLevelData[] PresetUpperAir(WeatherPresetDef p, double zs, double dayWind, double dirFrom)
    {
        PresetLevel l850 = ScenarioParams.PresetLevels[0], l700 = ScenarioParams.PresetLevels[1], l500 = ScenarioParams.PresetLevels[2];
        double g = ScenarioParams.DryAdiabaticKPerKm;
        double t850 = Math.Max(p.Upper.T850, p.TMax - g * (l850.Height / 1000 - zs / 1000));
        double t700 = t850 - (p.Upper.T850 - p.Upper.T700);
        if (zs >= l850.Height) t700 = Math.Max(p.Upper.T700, p.TMax - g * (l700.Height / 1000 - zs / 1000));
        double t500 = t700 - ScenarioParams.PresetT500Drop;
        var @out = new List<PressureLevelData>();
        if (zs < l850.Height)
        {
            double td850 = Math.Min(p.Upper.Td850, t850);
            @out.Add(new PressureLevelData { HPa = l850.HPa, Height = l850.Height, Temperature = t850, RelativeHumidity = Physics.RhFromTd(t850, td850), DewPoint = td850, WindSpeed = l850.WindFactor * dayWind, WindDir = dirFrom });
        }
        @out.Add(new PressureLevelData { HPa = l700.HPa, Height = l700.Height, Temperature = t700, RelativeHumidity = p.Upper.Rh700, DewPoint = Physics.DewPointC(t700, p.Upper.Rh700), WindSpeed = l700.WindFactor * dayWind, WindDir = dirFrom });
        @out.Add(new PressureLevelData { HPa = l500.HPa, Height = l500.Height, Temperature = t500, RelativeHumidity = p.Upper.Rh500, DewPoint = Physics.DewPointC(t500, p.Upper.Rh500), WindSpeed = l500.WindFactor * dayWind, WindDir = dirFrom });
        return [.. @out];
    }

    /// <summary>Stamp times: hourly (whole UTC hours) and every 10 min around the change.</summary>
    internal static List<double> StampTimes(double from, double to, double tc)
    {
        var @out = new List<double>();
        double w0 = tc - ScenarioParams.PresetChangeWindowBeforeH * H;
        double w1 = tc + ScenarioParams.PresetChangeWindowAfterH * H;
        bool InWindow(double t) => double.IsFinite(tc) && t >= w0 && t <= w1;
        for (double t = Math.Floor(from / H) * H; t <= Math.Ceiling(to / H) * H; t += H)
            if (!InWindow(t)) @out.Add(t);
        if (double.IsFinite(tc))
        {
            double step = ScenarioParams.PresetChangeStampMin * Min;
            for (double t = w0; t <= w1 + 1; t += step)
                if (t >= from - H && t <= to + H) @out.Add(t);
        }
        @out.Sort();
        return @out;
    }
}
