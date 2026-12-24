// Test helpers: src/fuel/moisture/testing.ts and the surfaces of src/terrain/testing/synthetic.ts.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.Moisture;

internal sealed record Preset(double TMin, double TMax, double Td, double UDay, double UNight, double Cloud, double Dir, Func<double, double>? Rain = null, double? Rh = null);

internal static class Kit
{
    public const double H = 3.6e6;
    public const double Lon = 150.3;
    public const double Lat = -33.7;

    public static double LmstMs(int y, int month, int day, double hour, double lon = Lon) =>
        new DateTimeOffset(y, month, day, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - lon / 15 * H + hour * H;

    public static float[] Surface(GridSpec g, Func<double, double, double> f)
    {
        var z = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
        {
            double y = g.Y0 + j * g.CellSize;
            for (int i = 0; i < g.Nx; i++) z[j * g.Nx + i] = (float)f(g.X0 + i * g.CellSize, y);
        }
        return z;
    }

    public static Func<GridSpec, float[]> Plane(double gx, double gy, double z0) => g => Surface(g, (x, y) => z0 + gx * x + gy * y);

    public static Func<GridSpec, float[]> Cone(double height, double radius, double z0) =>
        g => Surface(g, (x, y) => z0 + height * Math.Max(0, 1 - Math.Sqrt(x * x + y * y) / radius));

    public static Func<GridSpec, float[]> EwGorge(double depth, double halfWidth, double z0) => g => Surface(g, (_, y) => z0 - depth * Math.Exp(-y * y / (2 * halfWidth * halfWidth)));

    public static Func<GridSpec, float[]> RandomHills(uint seed, int count, double maxH) => g =>
    {
        uint s = seed != 0 ? seed : 1;
        double Rnd()
        {
            s = FsConv.ToUint32((double)unchecked((int)(s * 1664525u)) + 1013904223);
            return s / 4294967296.0;
        }
        double ext = g.Nx * g.CellSize;
        var bumps = new (double X, double Y, double Height, double R)[count];
        for (int i = 0; i < count; i++) bumps[i] = ((Rnd() - 0.5) * ext, (Rnd() - 0.5) * ext, (Rnd() * 2 - 0.6) * maxH, 150 + Rnd() * 700);
        return Surface(g, (x, y) =>
        {
            double z = 600;
            foreach (var b in bumps) z += b.Height * Math.Exp(-((x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y)) / (2 * b.R * b.R));
            return z;
        });
    };

    public static Core.Terrain MakeTerrain(double extent, double cell, Func<GridSpec, float[]> elevation)
    {
        GridSpec g = Grid.MakeGridSpec(new LatLon { Lat = Lat, Lon = Lon }, extent, cell);
        return Analysis.BuildTerrain(g, elevation(g), "synthetic");
    }

    public static FuelMap Fuel(Core.Terrain terrain, Func<int, FuelType> type, Func<int, double>? cover = null)
    {
        int n = terrain.Elevation.Length;
        float[] F() => new float[n];
        float[] Nans()
        {
            var a = new float[n];
            Array.Fill(a, float.NaN);
            return a;
        }
        var fuel = new FuelMap
        {
            Grid = terrain.Grid, Type = new byte[n], SurfaceHazard = F(), NearSurfaceHazard = F(), NearSurfaceHeight = F(), ElevatedHazard = F(), ElevatedHeight = F(),
            BarkHazard = F(), SurfaceLoad = F(), NearSurfaceLoad = F(), ElevatedLoad = F(), BarkLoad = F(), CanopyHeight = F(), CanopyCover = Nans(), Curing = F(),
            TimeSinceFire = Nans(), LastFireKind = new byte[n], Sources = ["test"], MoistureOffset = F(),
        };
        for (int k = 0; k < n; k++)
        {
            fuel.Type[k] = (byte)type(k);
            if (cover != null) fuel.CanopyCover[k] = (float)cover(k);
        }
        return fuel;
    }

    public static FuelMap Fuel(Core.Terrain terrain, FuelType type, double? cover = null) =>
        Fuel(terrain, _ => type, cover is { } c ? _ => c : null);

    public static WeatherSeries Diurnal(double startMs, int hours, Preset o, double lat = -33.715, double lon = Lon, double? sourceElevation = null, NightTemplate? night = null)
    {
        static double Es(double x) => 6.112 * Math.Exp(17.67 * x / (x + 243.5));
        var list = new WeatherHour[hours + 1];
        for (int i = 0; i <= hours; i++)
        {
            double t = startMs + i * H;
            double h = Physics.LmstHour(t, lon);
            double d = h >= 6 && h <= 15 ? 0.5 - 0.5 * Math.Cos(Math.PI * (h - 6) / 9) : 0.5 + 0.5 * Math.Cos(Math.PI * (((h - 15) % 24 + 24) % 24) / 15);
            double temperature = o.TMin + (o.TMax - o.TMin) * d;
            list[i] = new WeatherHour
            {
                Time = t, Temperature = temperature, RelativeHumidity = o.Rh ?? Math.Min(100, 100 * Es(o.Td) / Es(temperature)), DewPoint = o.Rh != null ? null : o.Td,
                WindSpeed10 = o.UNight + (o.UDay - o.UNight) * d, WindDir10 = o.Dir, CloudCover = o.Cloud, Precipitation = o.Rain != null ? o.Rain(t) : 0,
            };
        }
        return new WeatherSeries
        {
            Kind = WeatherSourceKind.Preset, Source = "test", Location = new LatLon { Lat = lat, Lon = lon }, Timezone = "Australia/Sydney", Hours = list,
            SourceElevation = sourceElevation, NightTemplate = night,
        };
    }

    public static int Month(double t, double lon) => DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Truncate(t + lon / 15 * H)).Month;

    public static void Run(MoistureModel model, Core.Terrain terrain, WeatherSeries series, StableNightState night, double from, double to, (double Kbdi, double Df) drought,
        double dtS = 600, byte[]? burnt = null)
    {
        int n = terrain.Elevation.Length;
        var u10 = new float[n];
        byte[] noBurn = burnt ?? new byte[n];
        LatLon location = series.Location;
        for (double t = from + dtS * 1000; t <= to + 1; t += dtS * 1000)
        {
            Night.IntegrateStableNight(night, series, t - dtS * 1000, t, Math.Min(600, dtS));
            WeatherHour w = Weather.SeriesWeatherAt(series, t);
            Array.Fill(u10, (float)w.WindSpeed10);
            SolarPosition sunPosition = Solar.SolarPosition(t, location.Lat, location.Lon);
            InsolationResult sun = Solar.Insolation(terrain, t, new InsolationOptions { CloudCover = w.CloudCover, Location = location });
            var ctx = new MoistureContext
            {
                Time = t, LmstHour = Physics.LmstHour(t, location.Lon), Month = Month(t, location.Lon), SunElevation = sunPosition.Elevation,
                CloudFrac = (w.CloudCover ?? 0) / 100, U10 = u10, Burnt = noBurn, Kbdi = drought.Kbdi, Df = drought.Df, Night = night,
            };
            model.Update(w, sun, dtS, ctx);
        }
    }

    public static (double Mean, int N) MeanWhere(float[] a, Func<int, bool> select)
    {
        double sum = 0;
        int n = 0;
        for (int k = 0; k < a.Length; k++)
        {
            if (!select(k)) continue;
            sum += a[k];
            n++;
        }
        return (n > 0 ? sum / n : double.NaN, n);
    }
}
