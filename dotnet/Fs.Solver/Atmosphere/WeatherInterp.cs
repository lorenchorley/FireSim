// src/atmosphere/weatherInterp.ts: the weather between two stamps.
namespace Fs.Solver.Atmosphere;

public static class WeatherInterp
{
    static double? LerpOpt(double? a, double? b, double f)
    {
        if (a is not double x || !double.IsFinite(x)) return b;
        if (b is not double y || !double.IsFinite(y)) return a;
        return Units.Lerp(x, y, f);
    }

    static (double Speed, double Dir) LerpWind(double sa, double da, double sb, double db, double f)
    {
        var (ua, va) = Units.WindToUV(sa, da);
        var (ub, vb) = Units.WindToUV(sb, db);
        return Units.UvToWind(Units.Lerp(ua, ub, f), Units.Lerp(va, vb, f));
    }

    /// <summary>Weather at fraction f in [0, 1] between stamps a and b.</summary>
    public static WeatherHour InterpolateHour(WeatherHour a, WeatherHour b, double f)
    {
        var (s10, d10) = LerpWind(a.WindSpeed10, a.WindDir10, b.WindSpeed10, b.WindDir10, f);
        var @out = new WeatherHour
        {
            Time = FsConv.Round(Units.Lerp(a.Time, b.Time, f)),
            Temperature = Units.Lerp(a.Temperature, b.Temperature, f),
            RelativeHumidity = Units.Lerp(a.RelativeHumidity, b.RelativeHumidity, f),
            WindSpeed10 = s10,
            WindDir10 = d10,
        };
        @out.DewPoint = LerpOpt(a.DewPoint, b.DewPoint, f);
        @out.WindGust10 = LerpOpt(a.WindGust10, b.WindGust10, f);
        @out.CloudCover = LerpOpt(a.CloudCover, b.CloudCover, f);
        @out.ShortwaveRadiation = LerpOpt(a.ShortwaveRadiation, b.ShortwaveRadiation, f);
        @out.BoundaryLayerHeight = LerpOpt(a.BoundaryLayerHeight, b.BoundaryLayerHeight, f);
        @out.Cape = LerpOpt(a.Cape, b.Cape, f);
        @out.SurfacePressure = LerpOpt(a.SurfacePressure, b.SurfacePressure, f);
        @out.Clearness = LerpOpt(a.Clearness, b.Clearness, f);
        if (a.WindProfile != null && b.WindProfile != null)
        {
            var prof = new List<WindAtHeight>();
            foreach (WindAtHeight pa in a.WindProfile)
            {
                WindAtHeight? pb = Array.Find(b.WindProfile, q => q.HeightAGL == pa.HeightAGL);
                if (pb == null) continue;
                var (s, d) = LerpWind(pa.Speed, pa.Dir, pb.Speed, pb.Dir, f);
                prof.Add(new WindAtHeight { HeightAGL = pa.HeightAGL, Speed = s, Dir = d });
            }
            if (prof.Count > 0) @out.WindProfile = [.. prof];
        }
        else if (a.WindProfile != null || b.WindProfile != null) @out.WindProfile = (f < 0.5 ? a.WindProfile : b.WindProfile) ?? [];
        if (a.PressureLevels != null && b.PressureLevels != null)
        {
            var lv = new List<PressureLevelData>();
            foreach (PressureLevelData la in a.PressureLevels)
            {
                PressureLevelData? lb = Array.Find(b.PressureLevels, q => q.HPa == la.HPa);
                if (lb == null) continue;
                var (s, d) = LerpWind(la.WindSpeed, la.WindDir, lb.WindSpeed, lb.WindDir, f);
                var l = new PressureLevelData
                {
                    HPa = la.HPa,
                    Height = Units.Lerp(la.Height, lb.Height, f),
                    Temperature = Units.Lerp(la.Temperature, lb.Temperature, f),
                    RelativeHumidity = Units.Lerp(la.RelativeHumidity, lb.RelativeHumidity, f),
                    WindSpeed = s,
                    WindDir = d,
                };
                l.DewPoint = LerpOpt(la.DewPoint, lb.DewPoint, f);
                lv.Add(l);
            }
            if (lv.Count > 0) @out.PressureLevels = [.. lv];
        }
        else if (a.PressureLevels != null || b.PressureLevels != null) @out.PressureLevels = (f < 0.5 ? a.PressureLevels : b.PressureLevels) ?? [];
        return @out;
    }
}
