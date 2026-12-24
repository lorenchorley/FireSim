// src/explain/forecast.ts: forecast analysis of the weather series (spec §10.3). Pure functions of the series.
using System.Globalization;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Explain;

public sealed class WindChange
{
    /// <summary>unix ms of the change (first sample closer to the post-change direction).</summary>
    public required double Time { get; set; }
    /// <summary>Stamp hour of maximum |Δdir| (unix ms).</summary>
    public required double Hour { get; set; }
    public required double FromDir { get; set; }
    public required double ToDir { get; set; }
    /// <summary>|Δdir| (deg).</summary>
    public required double Shift { get; set; }
    public required double PreSpeed { get; set; }
    /// <summary>m/s</summary>
    public required double PostSpeed { get; set; }
    /// <summary>The id of the user's Wind direction change this stands for (null: a change of the forecast's own).</summary>
    public string? User { get; set; }
}

public sealed class AfternoonPeak
{
    public required string Date { get; set; }
    /// <summary>unix ms of the hour of minimum forest M_A.</summary>
    public required double Time { get; set; }
    public required double Ma { get; set; }
    public required double Lmst { get; set; }
}

public sealed class CHainesResult
{
    public required double Ch { get; set; }
    public required double Ca { get; set; }
    public required double Cb { get; set; }
    /// <summary>True when 850 hPa is below the grid-point surface and the 2 m values were used (spec §8.10).</summary>
    public required bool SurfaceSubstituted { get; set; }
}

public sealed class InversionForecast
{
    /// <summary>unix ms of the sunrise and the predicted break.</summary>
    public required double Sunrise { get; set; }
    public required double TBreak { get; set; }
    public required double DThetaAtSunrise { get; set; }
    public required bool Wet { get; set; }
}

public readonly record struct RidgeGeo(double Cross, bool LeeSteeper);

/// <summary>Terrain summary the engine passes for the mountain-wave forecast note.</summary>
public sealed class ForecastTerrain
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Relief { get; set; }
    public required bool LeeOfDivide { get; set; }
    /// <summary>Share of ridges facing a wind from the given azimuth and whether lee slopes are steeper.</summary>
    public Func<double, RidgeGeo>? RidgeGeometry { get; set; }
}

public sealed class ForecastAnalysis
{
    public required List<WindChange> Changes { get; set; }
    public required List<AfternoonPeak> Peaks { get; set; }
}

public static class Forecast
{
    const double H = 3.6e6;

    /// <summary>Circular-mean direction (unit vectors) and mean speed of the samples with time in [t0, t1].</summary>
    public static (double Dir, double Speed, int N) WindowWind(IReadOnlyList<WeatherHour> hours, double t0, double t1)
    {
        double sx = 0;
        double sy = 0;
        double sp = 0;
        int n = 0;
        foreach (WeatherHour h in hours)
        {
            if (h.Time < t0 || h.Time > t1) continue;
            double r = h.WindDir10 * Math.PI / 180;
            sx += FsMath.Sin(r);
            sy += FsMath.Cos(r);
            sp += h.WindSpeed10;
            n++;
        }
        if (n == 0) return (double.NaN, double.NaN, 0);
        double dir = sx * sx + sy * sy > 1e-9 * n * n ? Units.WrapDeg(FsMath.Atan2(sx, sy) * 180 / Math.PI) : double.NaN;
        return (dir, sp / n, n);
    }

    readonly record struct Raw(double H, double Shift, (double Dir, double Speed, int N) Pre, (double Dir, double Speed, int N) Post);

    /// <summary>
    /// Wind changes in [startMs, endMs] (spec §10.3): for each stamp hour h, the circular-mean direction and mean speed
    /// over [h − 1 h, h] vs [h + 1 h, h + 2 h]. Consecutive hours with |Δdir| ≥ 45° form a candidate; changes less than
    /// 2 h apart are merged. The change time is the first sample closer to the post-change direction.
    /// </summary>
    public static List<WindChange> DetectWindChanges(WeatherSeries series, double startMs, double endMs)
    {
        WeatherHour[] hours = series.Hours;
        var raw = new List<Raw>();
        foreach (WeatherHour hr in hours)
        {
            double h = hr.Time;
            if (h < startMs || h > endMs) continue;
            var pre = WindowWind(hours, h - H, h);
            var post = WindowWind(hours, h + H, h + 2 * H);
            if (!(pre.N > 0 && post.N > 0) || !double.IsFinite(pre.Dir) || !double.IsFinite(post.Dir)) continue;
            raw.Add(new Raw(h, Util.AngDist(post.Dir, pre.Dir), pre, post));
        }
        // Runs of consecutive hours with |Δdir| ≥ 45°; the peak of each run is the change hour.
        var peaks = new List<Raw>();
        int a = 0;
        while (a < raw.Count)
        {
            if (raw[a].Shift < Params.WindChange.MinShiftDeg)
            {
                a++;
                continue;
            }
            int b = a;
            while (b + 1 < raw.Count && raw[b + 1].Shift >= Params.WindChange.MinShiftDeg && raw[b + 1].H - raw[b].H <= 1.5 * H) b++;
            int best = a;
            for (int c = a; c <= b; c++)
            {
                if (raw[c].Shift > raw[best].Shift + 1e-6) best = c;
            }
            int last = best;
            while (last + 1 <= b && Math.Abs(raw[last + 1].Shift - raw[best].Shift) < 1e-6) last++;
            Raw pk = raw[(best + last) >> 1];
            if (pk.Post.Speed * 3.6 >= Params.WindChange.MinPostKmh) peaks.Add(pk);
            a = b + 1;
        }
        // Merge peaks < 2 h apart (keep the larger shift).
        var merged = new List<Raw>();
        foreach (Raw pk in peaks)
        {
            if (merged.Count > 0 && pk.H - merged[^1].H < Params.WindChange.MergeS * 1000)
            {
                if (pk.Shift > merged[^1].Shift + 1e-6) merged[^1] = pk;
            }
            else merged.Add(pk);
        }
        var result = new List<WindChange>();
        foreach (Raw pick in merged)
        {
            double tc = pick.H;
            foreach (WeatherHour hr in hours)
            {
                if (hr.Time < pick.H - H || hr.Time > pick.H + 2 * H) continue;
                if (Util.AngDist(hr.WindDir10, pick.Post.Dir) < Util.AngDist(hr.WindDir10, pick.Pre.Dir))
                {
                    tc = hr.Time;
                    break;
                }
            }
            result.Add(new WindChange { Time = tc, Hour = pick.H, FromDir = pick.Pre.Dir, ToDir = pick.Post.Dir, Shift = pick.Shift, PreSpeed = pick.Pre.Speed, PostSpeed = pick.Post.Speed });
        }
        return result;
    }

    /// <summary>Local calendar month 1–12 (spec §0.2 localDate).</summary>
    static int LocalMonth(double ms) => int.Parse(Physics.LocalDate(ms).AsSpan(5, 2), CultureInfo.InvariantCulture);

    /// <summary>AFDRS dry-forest M_A at the grid point for one hour (spec §5.3).</summary>
    public static double ForestMa(WeatherHour h, double lonDeg) =>
        Afdrs.AfdrsMoisture(MoistureFamily.Forest, h.Temperature, h.RelativeHumidity, Physics.LmstHour(h.Time, lonDeg), LocalMonth(h.Time), (h.CloudCover ?? 0) / 100, 0, 999);

    /// <summary>Per local day in [startMs, endMs]: the hour (10–19 LMST) of minimum AFDRS forest M_A (spec §10.3).</summary>
    public static List<AfternoonPeak> AfternoonPeaks(WeatherSeries series, double startMs, double endMs, double lonDeg)
    {
        var byDay = new OrderedDictionary<string, AfternoonPeak>(StringComparer.Ordinal);
        foreach (WeatherHour h in series.Hours)
        {
            if (h.Time < startMs - 12 * H || h.Time > endMs + 12 * H) continue;
            double l = Physics.LmstHour(h.Time, lonDeg);
            if (l < Params.Afternoon.SearchStart || l > Params.Afternoon.SearchEnd) continue;
            double ma = ForestMa(h, lonDeg);
            string date = Physics.LocalDate(h.Time);
            if (!byDay.TryGetValue(date, out var cur) || ma < cur.Ma - 1e-9) byDay[date] = new AfternoonPeak { Date = date, Time = h.Time, Ma = ma, Lmst = l };
        }
        var result = new List<AfternoonPeak>(byDay.Values);
        Js.Sort(result, (a, b) => Js.Cmp(a.Time - b.Time));
        return result;
    }

    /// <summary>Level of the given pressure (hPa) or null.</summary>
    static PressureLevelData? Level(WeatherHour h, double hPa)
    {
        foreach (PressureLevelData p in h.PressureLevels ?? [])
        {
            if (p.HPa == hPa) return p;
        }
        return null;
    }

    /// <summary>
    /// Continuous Haines index [V Mills &amp; McCaw 2010] (spec §8.10). When 850 hPa is below the surface, the 2 m values
    /// replace the 850 hPa ones and the result is flagged. Null without levels.
    /// </summary>
    public static CHainesResult? CHaines(WeatherHour h, double? surfaceElevation = null)
    {
        PressureLevelData? l850 = Level(h, 850);
        PressureLevelData? l700 = Level(h, 700);
        if (l850 == null || l700 == null) return null;
        double t850 = l850.Temperature;
        double td850 = l850.DewPoint ?? Physics.DewPointC(l850.Temperature, l850.RelativeHumidity);
        bool sub = false;
        if (surfaceElevation is { } z && double.IsFinite(l850.Height) && l850.Height < z)
        {
            t850 = h.Temperature;
            td850 = h.DewPoint ?? Physics.DewPointC(h.Temperature, h.RelativeHumidity);
            sub = true;
        }
        double ca = 0.5 * (t850 - l700.Temperature) - 2;
        double cb = Math.Min(30, t850 - td850) / 3 - 1;
        if (cb > 5) cb = 5 + (cb - 5) / 2;
        return new CHainesResult { Ch = ca + cb, Ca = ca, Cb = cb, SurfaceSubstituted = sub };
    }

    /// <summary>Rain (mm) in the 24 h ending at ms.</summary>
    public static double Rain24(WeatherSeries series, double ms)
    {
        double r = 0;
        foreach (WeatherHour h in series.Hours)
        {
            if (h.Time > ms - 24 * H && h.Time <= ms) r += h.Precipitation ?? 0;
        }
        return r;
    }

    /// <summary>Linear-in-time weather at ms (vector-mean wind), from the bracketing stamps; null for an empty series.</summary>
    public static WeatherHour? WeatherAtMs(WeatherSeries series, double ms)
    {
        WeatherHour[] hs = series.Hours;
        if (hs.Length == 0) return null;
        if (ms <= hs[0].Time) return hs[0];
        if (ms >= hs[^1].Time) return hs[^1];
        int lo = 0;
        int hi = hs.Length - 1;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (hs[m].Time <= ms) lo = m;
            else hi = m;
        }
        WeatherHour a = hs[lo];
        WeatherHour b = hs[hi];
        double span = b.Time - a.Time;
        double w = (ms - a.Time) / (span != 0 && !double.IsNaN(span) ? span : 1);
        var (ua, va) = Units.WindToUV(a.WindSpeed10, a.WindDir10);
        var (ub, vb) = Units.WindToUV(b.WindSpeed10, b.WindDir10);
        double u = ua + (ub - ua) * w;
        double v = va + (vb - va) * w;
        double sp = FsMath.Hypot(u, v);
        double dir = sp > 1e-9 ? Units.WrapDeg(FsMath.Atan2(-u, -v) * 180 / Math.PI) : a.WindDir10;
        return new WeatherHour
        {
            Time = ms,
            Temperature = a.Temperature + (b.Temperature - a.Temperature) * w,
            RelativeHumidity = a.RelativeHumidity + (b.RelativeHumidity - a.RelativeHumidity) * w,
            WindSpeed10 = sp,
            WindDir10 = dir,
            CloudCover = (a.CloudCover ?? 0) + ((b.CloudCover ?? 0) - (a.CloudCover ?? 0)) * w,
            Precipitation = b.Precipitation ?? 0,
            PressureLevels = a.PressureLevels != null ? (w < 0.5 ? a.PressureLevels : b.PressureLevels ?? a.PressureLevels) : null,
        };
    }

    /// <summary>
    /// Morning inversion expectation (spec §10.3, §5.2a): integrate <c>stableNight</c> over the series from
    /// startMs − 24 h in 30 min steps until the first sunrise after startMs.
    /// </summary>
    public static InversionForecast? PredictInversion(WeatherSeries series, double startMs, double lat, double lon)
    {
        StableNightState s = Physics.InitialStableNight(series.NightTemplate);
        double step = 30 * 60 * 1000;
        double? prevSunrise = null;
        for (double t = startMs - 24 * H; t <= startMs + 30 * H; t += step)
        {
            WeatherHour? w = WeatherAtMs(series, t);
            if (w == null) return null;
            double sun = Solar.SolarPosition(t, lat, lon).Elevation;
            SunTimes st = Solar.SunTimes(t, lat, lon);
            double hss = double.IsFinite(st.Sunrise) ? (t - st.Sunrise) / H : 0;
            Physics.StableNight(s, new StableNightInput { Time = t, SunElevation = sun, HoursSinceSunrise = hss, U10 = w.WindSpeed10, CloudPct = w.CloudCover ?? 0, Rain24 = Rain24(series, t) }, step / 1000);
            if (s.TSunrise is { } rise && rise != prevSunrise)
            {
                prevSunrise = rise;
                if (rise >= startMs - 2 * H && s.TBreak is { } tBreak)
                {
                    return new InversionForecast { Sunrise = rise, TBreak = tBreak, DThetaAtSunrise = s.DThetaAtSunrise, Wet = Rain24(series, rise) >= Params.Inversion.WetRain24Mm };
                }
            }
        }
        return null;
    }

    /// <summary>Foehn test on one hour (spec §10.2 general/foehn): 850 or 700 hPa wind from 250–320° at ≥ 15 m/s.</summary>
    public static (double Dir, double Speed)? FoehnAloft(WeatherHour h)
    {
        ReadOnlySpan<double> levels = [850, 700];
        foreach (double hp in levels)
        {
            PressureLevelData? l = Level(h, hp);
            if (l == null) continue;
            double d = Units.WrapDeg(l.WindDir);
            if (d >= Params.General.FoehnDirFrom && d <= Params.General.FoehnDirTo && l.WindSpeed >= Params.General.FoehnMinMs) return (d, l.WindSpeed);
        }
        return null;
    }

    /// <summary>Hill Froude number Fr_h = U/(N·H) from the 850/700 hPa levels and the relief H (spec §8.10), or NaN.</summary>
    public static double FroudeFromLevels(WeatherHour h, double relief)
    {
        PressureLevelData? a = Level(h, 850);
        PressureLevelData? b = Level(h, 700);
        if (a == null || b == null || !(relief > 0)) return double.NaN;
        double t1 = Physics.Theta(a.Temperature, 850);
        double t2 = Physics.Theta(b.Temperature, 700);
        double dz = b.Height - a.Height;
        if (!(dz > 0)) return double.NaN;
        double n2 = Physics.G / (0.5 * (t1 + t2)) * ((t2 - t1) / dz);
        if (!(n2 > 0)) return double.PositiveInfinity;
        return 0.5 * (a.WindSpeed + b.WindSpeed) / (Math.Sqrt(n2) * relief);
    }

    /// <summary>Changes and peaks over [start − 3 h, start + duration + 3 h] (cached by the engine per series).</summary>
    public static ForecastAnalysis AnalyseSeries(WeatherSeries series, double startMs, double durationS, double lonDeg)
    {
        double end = startMs + (durationS + Params.Forecast.ExtraHours * 3600) * 1000;
        return new ForecastAnalysis { Changes = DetectWindChanges(series, startMs - 3 * H, end), Peaks = AfternoonPeaks(series, startMs, end, lonDeg) };
    }

    internal static Insight ToInsight(string id, InsightKind kind, InsightSeverity severity, double time, double x, double y, string key, CardText t) => new()
    {
        Id = id,
        Kind = kind,
        Severity = severity,
        Time = time,
        X = x,
        Y = y,
        Key = key,
        Title = t.Title,
        Body = t.Body,
        Safety = t.Safety,
        Factors = t.Factors,
        Source = t.Source,
        Confidence = t.Confidence,
        ShowLayers = t.ShowLayers,
    };

    static Insight Mk(InsightKind kind, string key, InsightSeverity severity, Values values, double timeS, ForecastTerrain ft)
    {
        var c = new Candidate { Key = key, X = ft.X, Y = ft.Y, Score = 1, Severity = severity, Values = values };
        CardText t = Text.CardTexts[kind](c);
        return ToInsight("", kind, severity, Math.Max(0, timeS), ft.X, ft.Y, key, t);
    }

    /// <summary>
    /// Forecast insights (spec §10.3) over [start, start + duration + 3 h]. The time of each insight is the event time in
    /// seconds after the scenario start (≥ 0), so the UI can place it on the timeline.
    /// </summary>
    public static List<Insight> BuildForecastInsights(
        WeatherSeries series, double start, double duration, double lonDeg, ForecastTerrain ft,
        ForecastAnalysis? analysis = null, Func<WeatherHour, double>? afdrsFbi = null)
    {
        analysis ??= AnalyseSeries(series, start, duration, lonDeg);
        var result = new List<Insight>();
        double end = start + (duration + Params.Forecast.ExtraHours * 3600) * 1000;
        string tz = string.IsNullOrEmpty(series.Timezone) ? "Australia/Sydney" : series.Timezone;
        double Rel(double ms) => (ms - start) / 1000;
        double lat = series.Location.Lat;
        bool InWindow(WeatherHour h) => h.Time >= start && h.Time <= end;

        // Wind changes.
        foreach (WindChange c in analysis.Changes)
        {
            if (c.Time < start || c.Time > end) continue;
            result.Add(Mk(InsightKind.WindChange, "wind-change:domain", InsightSeverity.Danger, new Values
            {
                ["fromDir"] = c.FromDir,
                ["toDir"] = c.ToDir,
                ["shift"] = c.Shift,
                ["postSpeed"] = c.PostSpeed,
                ["clock"] = Text.Clock(c.Time, tz),
                ["inS"] = Rel(c.Time),
            }, Rel(c.Time), ft));
        }
        // Afternoon peaks.
        foreach (AfternoonPeak p in analysis.Peaks)
        {
            if (p.Time < start || p.Time > end) continue;
            result.Add(Mk(InsightKind.AfternoonPeak, "afternoon-peak:domain", InsightSeverity.Info,
                new Values { ["ma"] = p.Ma, ["clock"] = Text.Clock(p.Time, tz), ["lmst"] = p.Lmst }, Rel(p.Time), ft));
        }
        // High drought.
        double? df = series.DroughtFactor;
        double? kbdi = series.Kbdi;
        if (df >= Params.Drought.Df || kbdi >= Params.Drought.Kbdi)
        {
            result.Add(Mk(InsightKind.HighDrought, "high-drought:domain", InsightSeverity.Watch, new Values { ["df"] = df ?? double.NaN, ["kbdi"] = kbdi ?? double.NaN }, 0, ft));
        }
        // Pyroconvection risk and S13, from the hourly records.
        double dfF = df ?? Params.Forecast.DefaultDf;
        UpperAirSource? upper = series.UpperAirSource;
        bool profile = upper == UpperAirSource.Model || upper == UpperAirSource.Preset;
        (InsightSeverity Sev, double Ch, double Ffdi, double T)? best = null;
        double maxFfdi = 0;
        double maxFfdiT = start;
        WeatherHour? s13 = null;
        double s13Fbi = double.NaN;
        foreach (WeatherHour h in series.Hours)
        {
            if (!InWindow(h)) continue;
            double u10 = h.WindSpeed10 * 3.6;
            double f = Mcarthur.Ffdi(h.Temperature, h.RelativeHumidity, u10, dfF);
            if (f > maxFfdi)
            {
                maxFfdi = f;
                maxFfdiT = h.Time;
            }
            if (profile)
            {
                CHainesResult? c = CHaines(h, series.SourceElevation);
                if (c != null)
                {
                    InsightSeverity? sev = c.Ch >= Params.Pyro.DangerCH && f >= Params.Pyro.DangerFfdi ? InsightSeverity.Danger
                        : c.Ch >= Params.Pyro.WatchCH && f >= Params.Pyro.WatchFfdi ? InsightSeverity.Watch : null;
                    if (sev is { } sv && (best is not { } b0 || (sv == InsightSeverity.Danger && b0.Sev != InsightSeverity.Danger) || (sv == b0.Sev && c.Ch * f > b0.Ch * b0.Ffdi)))
                        best = (sv, c.Ch, f, h.Time);
                }
            }
            if (s13 == null)
            {
                double d = Units.WrapDeg(h.WindDir10);
                double fbi = afdrsFbi != null ? afdrsFbi(h) : double.NaN;
                bool weatherHot = d >= Params.Afternoon.S13DirFrom && d <= Params.Afternoon.S13DirTo && u10 >= Params.Afternoon.S13MinKmh
                    && h.RelativeHumidity <= Params.Afternoon.S13MaxRh && h.Temperature >= Params.Afternoon.S13MinT;
                if (weatherHot || fbi >= Params.Afternoon.S13Fbi)
                {
                    s13 = h;
                    s13Fbi = fbi;
                }
            }
        }
        if (best is { } bp)
        {
            result.Add(Mk(InsightKind.PyroconvectionRisk, "pyroconvection-risk:domain", bp.Sev, new Values { ["cHaines"] = bp.Ch, ["ffdi"] = bp.Ffdi }, Rel(bp.T), ft));
        }
        else if (!profile && maxFfdi >= Params.Pyro.WatchFfdi)
        {
            result.Add(Mk(InsightKind.PyroconvectionRisk, "pyroconvection-risk:domain", InsightSeverity.Info, new Values { ["variant"] = "synthetic", ["ffdi"] = maxFfdi }, Rel(maxFfdiT), ft));
        }
        if (s13 != null)
        {
            result.Add(Mk(InsightKind.AfternoonPeak, "afternoon-peak:domain", InsightSeverity.Watch, new Values
            {
                ["variant"] = "S13",
                ["dir"] = s13.WindDir10,
                ["u10"] = s13.WindSpeed10,
                ["t"] = s13.Temperature,
                ["rh"] = s13.RelativeHumidity,
                ["fbi"] = s13Fbi,
            }, Rel(s13.Time), ft));
        }
        // Morning inversion for night starts.
        double lon = lonDeg;
        double sunNow = Solar.SolarPosition(start, lat, lon).Elevation;
        InversionForecast? inv = PredictInversion(series, start, lat, lon);
        if (inv != null && inv.DThetaAtSunrise >= Params.Inversion.MinDTheta && inv.TBreak >= start && inv.TBreak <= end && (sunNow < 0 || start < inv.TBreak))
        {
            result.Add(Mk(InsightKind.InversionBreak, "inversion-break:domain", InsightSeverity.Watch,
                new Values { ["dTheta"] = inv.DThetaAtSunrise, ["clock"] = Text.Clock(inv.TBreak, tz), ["wet"] = inv.Wet ? 1 : 0 }, Rel(inv.TBreak), ft));
        }
        // P1 foehn and mountain-wave notes.
        if (ft.LeeOfDivide)
        {
            foreach (WeatherHour h in series.Hours)
            {
                if (!InWindow(h)) continue;
                if (FoehnAloft(h) is { } fa)
                {
                    result.Add(Mk(InsightKind.General, "general:foehn:domain", InsightSeverity.Info, new Values { ["sub"] = "foehn", ["dirAloft"] = fa.Dir, ["uAloft"] = fa.Speed }, Rel(h.Time), ft));
                    break;
                }
            }
        }
        if (ft.RidgeGeometry != null)
        {
            foreach (WeatherHour h in series.Hours)
            {
                if (!InWindow(h)) continue;
                RidgeGeo geo = ft.RidgeGeometry(h.WindDir10);
                if (geo.Cross < Params.General.MountainWaveCrossShare) continue;
                double fr = FroudeFromLevels(h, ft.Relief);
                bool waveFr = fr >= Params.General.MountainWaveFrLo && fr <= Params.General.MountainWaveFrHi && geo.LeeSteeper;
                // Night variant proxy (no per-cell state in a forecast): a calm clear surface layer (stable night) under a
                // ridge-level wind ≥ 10 m/s, taken from the 850 hPa level [H].
                double u850 = Level(h, 850)?.WindSpeed ?? double.NaN;
                bool calmSurface = h.WindSpeed10 < 4 && (h.CloudCover ?? 0) < 50;
                bool night = Solar.SolarPosition(h.Time, lat, lon).Elevation < 0 && calmSurface && u850 >= Params.General.MountainWaveURidge;
                if (waveFr || night)
                {
                    double synthetic = !profile ? 1 : 0;
                    result.Add(Mk(InsightKind.General, "general:mountain-wave:domain", InsightSeverity.Info,
                        new Values { ["sub"] = "mountain-wave", ["frH"] = fr, ["cross"] = geo.Cross, ["synthetic"] = synthetic }, Rel(h.Time), ft));
                    break;
                }
            }
        }
        for (int i = 0; i < result.Count; i++) result[i].Id = $"fc-{Js.Str(i)}-{result[i].Key}";
        return result;
    }

    /// <summary>Signed smallest difference, for detectors that need a direction of turn.</summary>
    public static double TurnDeg(double a, double b) => Units.AngleDiffDeg(a, b);
}
