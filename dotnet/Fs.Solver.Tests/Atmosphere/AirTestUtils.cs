// The parts of src/atmosphere/testUtils.ts that the carried air tests use.
using System.Globalization;
using System.Text.Json;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;

static class AirTestUtils
{
    public static LatLon Origin => new() { Lat = -33.715, Lon = 150.285 };

    public static double Utc(int year, int month, int day, int hour) => new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public static Terrain Analytic(double extent, double cell, Func<double, double, double> f)
    {
        GridSpec grid = Core.Grid.MakeGridSpec(Origin, extent, cell);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)f(grid.X0 + i * cell, grid.Y0 + j * cell);
        return global::Fs.Solver.Terrain.Analysis.BuildTerrain(grid, z, "analytic test surface");
    }

    public static Terrain Flat(double extent = 6000, double cell = 30, double z0 = 700) => Analytic(extent, cell, (_, _) => z0);

    public static FuelMap Fuel(GridSpec g, double canopyHeight = 20, double cover = 0.5)
    {
        int n = g.Nx * g.Ny;
        float[] F(double v) => Enumerable.Repeat((float)v, n).ToArray();
        return new FuelMap
        {
            Grid = g, Type = Enumerable.Repeat((byte)FuelType.DryForestShrubby, n).ToArray(),
            SurfaceHazard = F(3), NearSurfaceHazard = F(3), NearSurfaceHeight = F(0.3), ElevatedHazard = F(2), ElevatedHeight = F(1.5), BarkHazard = F(2),
            SurfaceLoad = F(12), NearSurfaceLoad = F(5), ElevatedLoad = F(3), BarkLoad = F(1),
            CanopyHeight = F(canopyHeight), CanopyCover = F(cover), Curing = F(0), TimeSinceFire = F(double.NaN),
            LastFireKind = new byte[n], Sources = ["test double"],
        };
    }

    /// <summary>The TerrainFeatures double of the TypeScript tests.</summary>
    public static TerrainFeatures Features(Terrain t)
    {
        GridSpec g = t.Grid;
        int nx = g.Nx, ny = g.Ny, n = nx * ny;
        double h = g.CellSize;
        float[] z = t.Elevation;
        var valleyDrop = new float[n];
        var crestRise = new float[n];
        var crestDist = new float[n];
        var ridge = new byte[n];
        int Neighbour(int k, int dir)
        {
            int i = k % nx, j = (k - i) / nx, best = k;
            double bz = z[k];
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    if (di == 0 && dj == 0) continue;
                    int ii = i + di, jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                    int kk = jj * nx + ii;
                    double dz = ((double)z[kk] - z[k]) / Math.Sqrt(di * di + dj * dj);
                    if (dir < 0 ? z[kk] < bz && dz < 0 : z[kk] > bz && dz > 0)
                    {
                        best = kk;
                        bz = z[kk];
                    }
                }
            return best;
        }
        var down = new int[n];
        var up = new int[n];
        for (int k = 0; k < n; k++)
        {
            down[k] = Neighbour(k, -1);
            up[k] = Neighbour(k, 1);
        }
        for (int k = 0; k < n; k++)
        {
            int c = k;
            for (int s = 0; s < 400 && down[c] != c; s++) c = down[c];
            valleyDrop[k] = (float)((double)z[k] - z[c]);
            c = k;
            double d = 0;
            for (int s = 0; s < 400 && up[c] != c; s++)
            {
                int next = up[c];
                d += h * Math.Sqrt(Math.Pow(next % nx - c % nx, 2) + Math.Pow(next / nx - c / nx, 2));
                c = next;
            }
            crestRise[k] = (float)((double)z[c] - z[k]);
            crestDist[k] = (float)d;
            ridge[k] = (byte)(t.Landform[k] is 1 or 9 or 2 ? 1 : 0);
        }
        CrestInfo? Crest(int k, double windFrom)
        {
            int i0 = k % nx, j0 = (k - i0) / nx;
            double sx = Math.Sin(windFrom * (Math.PI / 180)), sy = Math.Cos(windFrom * (Math.PI / 180));
            double previous = z[k];
            for (double d = h; d <= 600; d += h)
            {
                int i = FsConv.ToInt32(FsConv.Round(i0 + sx * d / h)), j = FsConv.ToInt32(FsConv.Round(j0 + sy * d / h));
                if (i < 0 || j < 0 || i >= nx || j >= ny) return null;
                int kk = j * nx + i;
                int i2 = FsConv.ToInt32(FsConv.Round(i0 + sx * (d + h) / h)), j2 = FsConv.ToInt32(FsConv.Round(j0 + sy * (d + h) / h));
                double beyond = i2 >= 0 && j2 >= 0 && i2 < nx && j2 < ny ? z[j2 * nx + i2] : z[kk];
                if (ridge[kk] != 0 && z[kk] > z[k] && beyond <= z[kk] && z[kk] >= previous) return new CrestInfo { D = d, ZCrest = z[kk], Relief = (double)z[kk] - z[k], KCrest = kk };
                previous = z[kk];
            }
            return null;
        }
        return new TerrainFeatures
        {
            FlowAcc = new float[n], Drainage = new byte[n], Trench = new float[n], GullyAxis = Enumerable.Repeat(float.NaN, n).ToArray(),
            GullyBase = Enumerable.Repeat(-1, n).ToArray(), Saddle = new byte[n], Ridge = ridge, Cliff = new byte[n], NarrowValley = new byte[n],
            Slope30 = (float[])t.SlopeDeg.Clone(), ValleyDrop = valleyDrop, CrestRise = crestRise, CrestDist = crestDist, Crest = Crest,
        };
    }

    public static StableNightState Night(double dTheta = 0, double hInv = 150) => new()
    {
        DTheta = dTheta, DThetaAtSunrise = dTheta, TSunrise = null, DThetaMax = 5, HInv = hInv, Gate = 1, TBreak = null, Sn = Units.Clamp(dTheta / 3, 0, 1),
    };

    public static WeatherHour Hour(double time, double speed10, double dirFrom)
        => new() { Time = time, Temperature = 20, RelativeHumidity = 40, WindSpeed10 = speed10, WindDir10 = Units.WrapDeg(dirFrom), CloudCover = 0 };

    public static WeatherSeries Series(double sourceElevation, params WeatherHour[] hours) => new()
    {
        Kind = WeatherSourceKind.Fixture, Source = "test", Location = Origin, Timezone = "Australia/Sydney", Hours = hours, SourceElevation = sourceElevation,
    };

    public static FireWindContextExt Context(Terrain t)
    {
        int n = t.Grid.Nx * t.Grid.Ny;
        return new FireWindContextExt
        {
            Sep = new float[n], FrontDist = Enumerable.Repeat(float.PositiveInfinity, n).ToArray(), FirePowerW = 0, PlumeTopAGL = 1000, SlopeFlowOn = true, Time = 0,
        };
    }

    public sealed record Winds(float[] U, float[] V, float[] Bu, float[] Bv, float[] Iu, float[] Iv, float[] Ridge);

    public static Winds FireWinds(AtmosBase a, Terrain t, FireWindContext? ctx = null)
    {
        int n = t.Grid.Nx * t.Grid.Ny;
        var w = new Winds(new float[n], new float[n], new float[n], new float[n], new float[n], new float[n], new float[n]);
        a.SurfaceWindForFire(t.Grid, w.U, w.V, w.Bu, w.Bv, w.Iu, w.Iv, w.Ridge, ctx ?? Context(t));
        return w;
    }

    public static int CellAt(Terrain t, double x, double y)
    {
        GridSpec g = t.Grid;
        int i = FsConv.ToInt32(Units.Clamp(FsConv.Round((x - g.X0) / g.CellSize), 0, g.Nx - 1));
        int j = FsConv.ToInt32(Units.Clamp(FsConv.Round((y - g.Y0) / g.CellSize), 0, g.Ny - 1));
        return j * g.Nx + i;
    }

    public static DiagnosticWind Fast(Terrain t, WeatherSeries s, double extent = 6000, uint seed = 4, AtmosphereOptions? opts = null, FuelMap? fuel = null)
        => new(t, null, fuel ?? Fuel(t.Grid), Features(t), QualityTier.Fast, extent, s, new Rng(seed), opts);

    public static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    /// <summary>The hourly block of a recorded Open-Meteo answer (tests/fixtures/live).</summary>
    public static WeatherSeries OpenMeteoFixture(string file)
    {
        string path = Path.Combine(Samples.DotnetRoot, "..", "tests", "fixtures", "live", file);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement j = doc.RootElement, hourly = j.GetProperty("hourly"), units = j.GetProperty("hourly_units");
        double offset = j.GetProperty("utc_offset_seconds").GetDouble();
        double? Number(string key, int i)
        {
            if (!units.TryGetProperty(key, out JsonElement unit) || unit.GetString() == "undefined") return null;
            if (!hourly.TryGetProperty(key, out JsonElement a) || i >= a.GetArrayLength()) return null;
            return a[i].ValueKind == JsonValueKind.Number ? a[i].GetDouble() : null;
        }
        var hours = new List<WeatherHour>();
        int levelsMax = 0, index = 0;
        foreach (JsonElement time in hourly.GetProperty("time").EnumerateArray())
        {
            int i = index++;
            var at = DateTimeOffset.Parse(time.GetString() + ":00Z", CultureInfo.InvariantCulture);
            var profile = new List<WindAtHeight>();
            foreach (int z in (int[])[80, 100, 120, 180])
                if (Number($"wind_speed_{z}m", i) is double speed && Number($"wind_direction_{z}m", i) is double dir)
                    profile.Add(new WindAtHeight { HeightAGL = z, Speed = speed, Dir = dir });
            var levels = new List<PressureLevelData>();
            foreach (int p in (int[])[925, 850, 700, 500])
                if (Number($"temperature_{p}hPa", i) is double temp && Number($"geopotential_height_{p}hPa", i) is double height
                    && Number($"wind_speed_{p}hPa", i) is double ws && Number($"wind_direction_{p}hPa", i) is double wd)
                    levels.Add(new PressureLevelData { HPa = p, Height = height, Temperature = temp, RelativeHumidity = Number($"relative_humidity_{p}hPa", i) ?? 50, WindSpeed = ws, WindDir = wd });
            levelsMax = Math.Max(levelsMax, levels.Count);
            hours.Add(new WeatherHour
            {
                Time = at.ToUnixTimeMilliseconds() - offset * 1000,
                Temperature = Number("temperature_2m", i) ?? 15,
                RelativeHumidity = Number("relative_humidity_2m", i) ?? 50,
                DewPoint = Number("dew_point_2m", i),
                WindSpeed10 = Number("wind_speed_10m", i) ?? 0,
                WindDir10 = Number("wind_direction_10m", i) ?? 0,
                CloudCover = Number("cloud_cover", i),
                ShortwaveRadiation = Number("shortwave_radiation", i),
                BoundaryLayerHeight = Number("boundary_layer_height", i),
                SurfacePressure = Number("surface_pressure", i),
                WindProfile = profile.Count > 0 ? [.. profile] : null,
                PressureLevels = levels.Count > 0 ? [.. levels] : null,
            });
        }
        return new WeatherSeries
        {
            Kind = WeatherSourceKind.Fixture, Source = file, Timezone = "Australia/Sydney", Hours = [.. hours],
            Location = new LatLon { Lat = j.GetProperty("latitude").GetDouble(), Lon = j.GetProperty("longitude").GetDouble() },
            SourceElevation = j.GetProperty("elevation").GetDouble(),
            UpperAirSource = levelsMax >= 3 ? UpperAirSource.Model : UpperAirSource.Synthetic,
        };
    }
}
