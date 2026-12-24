// src/scenario/weather.ts: the weather of a series at any instant. Here because the simulation uses it.
namespace Fs.Solver.Scenario;

public static class Weather
{
    private const double H = 3.6e6;

    /// <summary>Index of the last stamp with time ≤ t (−1 before the first). Binary search.</summary>
    public static int StampIndex(IReadOnlyList<WeatherHour> hours, double t)
    {
        int lo = 0;
        int hi = hours.Count - 1;
        if (hi < 0 || t < hours[0].Time) return -1;
        if (t >= hours[hi].Time) return hi;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (hours[m].Time <= t) lo = m;
            else hi = m;
        }
        return lo;
    }

    private static double? Lin(double? a, double? b, double f) =>
        a is not double x || !double.IsFinite(x) ? b : b is not double y || !double.IsFinite(y) ? a : x + (y - x) * f;

    private static (double Speed, double Dir) WindMix(double sa, double da, double sb, double db, double f)
    {
        var (ua, va) = Units.WindToUV(sa, da);
        var (ub, vb) = Units.WindToUV(sb, db);
        var (s, d) = Units.UvToWind(ua + (ub - ua) * f, va + (vb - va) * f);
        return s < 1e-9 ? (0, f < 0.5 ? da : db) : (s, d);
    }

    private static WindAtHeight[]? ProfileMix(WindAtHeight[]? a, WindAtHeight[]? b, double f)
    {
        if (a == null || b == null) return f < 0.5 ? (a ?? b) : (b ?? a);
        var @out = new List<WindAtHeight>();
        foreach (WindAtHeight pa in a)
        {
            WindAtHeight? pb = Array.Find(b, q => q.HeightAGL == pa.HeightAGL);
            if (pb == null) continue;
            var (s, d) = WindMix(pa.Speed, pa.Dir, pb.Speed, pb.Dir, f);
            @out.Add(new WindAtHeight { HeightAGL = pa.HeightAGL, Speed = s, Dir = d });
        }
        return @out.Count > 0 ? [.. @out] : null;
    }

    private static PressureLevelData[]? LevelsMix(PressureLevelData[]? a, PressureLevelData[]? b, double f)
    {
        if (a == null || b == null) return f < 0.5 ? (a ?? b) : (b ?? a);
        var @out = new List<PressureLevelData>();
        foreach (PressureLevelData la in a)
        {
            PressureLevelData? lb = Array.Find(b, q => q.HPa == la.HPa);
            if (lb == null) continue;
            var (s, d) = WindMix(la.WindSpeed, la.WindDir, lb.WindSpeed, lb.WindDir, f);
            double T = la.Temperature + (lb.Temperature - la.Temperature) * f;
            double rh = la.RelativeHumidity + (lb.RelativeHumidity - la.RelativeHumidity) * f;
            double tdA = la.DewPoint ?? Physics.DewPointC(la.Temperature, la.RelativeHumidity);
            double tdB = lb.DewPoint ?? Physics.DewPointC(lb.Temperature, lb.RelativeHumidity);
            @out.Add(new PressureLevelData
            {
                HPa = la.HPa,
                Height = la.Height + (lb.Height - la.Height) * f,
                Temperature = T,
                RelativeHumidity = rh,
                DewPoint = tdA + (tdB - tdA) * f,
                WindSpeed = s,
                WindDir = d,
            });
        }
        return @out.Count > 0 ? [.. @out] : null;
    }

    /// <summary>Accumulation window (ms) of stamp j's precipitation: the hour, or the shorter interval since the previous stamp.</summary>
    private static double PrecipWindow(IReadOnlyList<WeatherHour> hs, int j) => j > 0 ? Math.Min(H, Math.Max(1, hs[j].Time - hs[j - 1].Time)) : H;

    /// <summary>Precipitation rate (mm/h) at t: piecewise constant over each stamp's accumulation window.</summary>
    private static double PrecipAt(IReadOnlyList<WeatherHour> hs, int i, double t)
    {
        // The first stamp at or after t.
        int j = i >= 0 && hs[i].Time == t ? i : i + 1;
        if (j >= hs.Count || hs[j].Precipitation is not double p) return 0;
        double win = PrecipWindow(hs, j);
        return hs[j].Time - t < win ? (p * H) / win : 0;
    }

    /// <summary>Clearness k_t at t from the mid-hour stamps (hour.time − 30 min); null when the series has none.</summary>
    public static double? ClearnessAt(WeatherSeries series, double t)
    {
        WeatherHour[] hs = series.Hours;
        double tm = t + 1.8e6;
        int i = StampIndex(hs, tm);
        double? Pick(int j) => j >= 0 && j < hs.Length && hs[j].Clearness is double v && double.IsFinite(v) ? v : null;
        if (i < 0) return Pick(0);
        double? a = Pick(i);
        double? b = i + 1 < hs.Length ? Pick(i + 1) : null;
        if (a is not double x || b is not double y) return a ?? b;
        double f = (tm - hs[i].Time) / (hs[i + 1].Time - hs[i].Time);
        return x + (y - x) * f;
    }

    /// <summary>Global horizontal irradiance at t (W/m²), or null when the series has no radiation.</summary>
    public static double? GhiAt(WeatherSeries series, double t)
    {
        if (ClearnessAt(series, t) is not double k) return null;
        return k * OpenMeteo.ClearSkyGhi(t, series.Location.Lat, series.Location.Lon, series.SourceElevation ?? 0);
    }

    /// <summary>Interpolated weather at t (unix ms) (spec §11.2). Always returns a fresh object.</summary>
    public static WeatherHour WeatherAt(WeatherSeries series, double t)
    {
        WeatherHour[] hs = series.Hours;
        if (hs.Length == 0) throw new InvalidOperationException("weatherAt: empty weather series");
        int i = StampIndex(hs, t);
        WeatherHour a, b;
        double f;
        if (i < 0)
        {
            a = b = hs[0];
            f = 0;
        }
        else if (i >= hs.Length - 1)
        {
            a = b = hs[^1];
            f = 0;
        }
        else
        {
            a = hs[i];
            b = hs[i + 1];
            f = (t - a.Time) / (b.Time - a.Time);
        }
        var (ws, wd) = WindMix(a.WindSpeed10, a.WindDir10, b.WindSpeed10, b.WindDir10, f);
        double tC = a.Temperature + (b.Temperature - a.Temperature) * f;
        double rh = a.RelativeHumidity + (b.RelativeHumidity - a.RelativeHumidity) * f;
        double tdA = a.DewPoint ?? Physics.DewPointC(a.Temperature, a.RelativeHumidity);
        double tdB = b.DewPoint ?? Physics.DewPointC(b.Temperature, b.RelativeHumidity);
        // Hourly means of the hour containing t (the stamp ending it).
        WeatherHour hm = f > 0 ? b : a;
        return new WeatherHour
        {
            Time = t,
            Temperature = tC,
            RelativeHumidity = rh,
            DewPoint = tdA + (tdB - tdA) * f,
            WindSpeed10 = ws,
            WindDir10 = wd,
            WindGust10 = Lin(a.WindGust10, b.WindGust10, f),
            CloudCover = Lin(a.CloudCover, b.CloudCover, f),
            BoundaryLayerHeight = Lin(a.BoundaryLayerHeight, b.BoundaryLayerHeight, f),
            Cape = Lin(a.Cape, b.Cape, f),
            SurfacePressure = Lin(a.SurfacePressure, b.SurfacePressure, f),
            Vpd = Lin(a.Vpd, b.Vpd, f),
            ShortwaveRadiation = hm.ShortwaveRadiation,
            DirectRadiation = hm.DirectRadiation,
            DiffuseRadiation = hm.DiffuseRadiation,
            Clearness = ClearnessAt(series, t),
            Precipitation = PrecipAt(hs, i, t),
            WindProfile = ProfileMix(a.WindProfile, b.WindProfile, f),
            PressureLevels = LevelsMix(a.PressureLevels, b.PressureLevels, f),
        };
    }

    /// <summary>
    /// A new stamp at t for insertion into the series that keeps its semantics. Returns the stamp and, when the
    /// following stamp shares its accumulation window, that stamp's reduced precipitation (applied by the caller).
    /// </summary>
    public static (WeatherHour Hour, int NextIndex, double? NextPrecipitation) InsertStamp(WeatherSeries series, double t)
    {
        WeatherHour[] hs = series.Hours;
        WeatherHour h = WeatherAt(series, t);
        h.Clearness = ClearnessAt(series, t - 1.8e6);
        int i = StampIndex(hs, t);
        int j = i + 1; // the stamp after t (t is not an existing stamp)
        WeatherHour? next = j < hs.Length ? hs[j] : null;
        h.Precipitation = null;
        if (next?.Precipitation is double p)
        {
            double winStart = next.Time - PrecipWindow(hs, j);
            double share = t > winStart ? (t - winStart) / (next.Time - winStart) : 0;
            double mine = p * share;
            h.Precipitation = mine;
            return (h, j, p - mine);
        }
        if (next == null && i >= 0 && hs[i].Precipitation != null) h.Precipitation = 0;
        return (h, j, null);
    }

    /// <summary>First and last stamp times of a series (NaN when empty).</summary>
    public static (double Start, double End) SeriesSpan(WeatherSeries series)
    {
        WeatherHour[] hs = series.Hours;
        return hs.Length > 0 ? (hs[0].Time, hs[^1].Time) : (double.NaN, double.NaN);
    }

    /// <summary>True when the series has stamps covering [from, to].</summary>
    public static bool SeriesCovers(WeatherSeries series, double from, double to)
    {
        var (start, end) = SeriesSpan(series);
        return start <= from && end >= to;
    }

    /// <summary>Keep only stamps inside [from, to] plus one stamp on each side.</summary>
    public static WeatherSeries TrimSeries(WeatherSeries series, double from, double to)
    {
        WeatherHour[] hs = series.Hours;
        int a = 0;
        while (a + 1 < hs.Length && hs[a + 1].Time <= from) a++;
        int b = hs.Length - 1;
        while (b - 1 >= 0 && hs[b - 1].Time >= to) b--;
        WeatherSeries @out = series.Copy();
        @out.Hours = a <= b ? hs[a..(b + 1)] : [];
        return @out;
    }

    /// <summary>Sum of precipitation (mm) in (from, to] from the stamps.</summary>
    public static double RainBetween(WeatherSeries series, double from, double to)
    {
        double s = 0;
        foreach (WeatherHour h in series.Hours)
            if (h.Time > from && h.Time <= to) s += h.Precipitation ?? 0;
        return s;
    }
}
