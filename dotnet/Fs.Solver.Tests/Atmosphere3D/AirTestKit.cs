// Helpers of the tests of the 3-D air: the port of src/atmosphere/testUtils.ts (synthetic and demo terrain, test doubles, weather).
using Fs.Kernel;
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Atmosphere3D;

// Inside the namespace, so that the name wins over the namespace Fs.Solver.Terrain.
using Terrain = Fs.Solver.Core.Terrain;

internal static class AirTestKit
{
    private static readonly LatLon Origin = new() { Lat = -33.715, Lon = 150.285 };

    private static string Repository => Path.GetDirectoryName(Samples.DotnetRoot)!;

    public static double UtcMs(int year, int month, int day, int hourUtc) => new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + hourUtc * 3.6e6;

    /// <summary>Terrain from an analytic surface z(x, y) on a square grid.</summary>
    public static Terrain Analytic(double extent, double cell, Func<double, double, double> f)
    {
        GridSpec grid = Grid.MakeGridSpec(Origin, extent, cell);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)f(grid.X0 + i * cell, grid.Y0 + j * cell);
        return Analysis.BuildTerrain(grid, z, "analytic test surface");
    }

    public static Terrain Flat(double extent, double cell, double z0) => Analytic(extent, cell, (_, _) => z0);

    /// <summary>Katoomba demo: the bundled 10 m LiDAR DTM cropped to <paramref name="extent"/>, block-averaged to the fire grid.</summary>
    public static (Terrain Terrain, TerrainHiRes HiRes) Katoomba(double extent = 6000, double cell = 30)
    {
        using JsonDocument meta = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Repository, "public", "demo", "katoomba", "dem5m.json")));
        JsonElement m = meta.RootElement;
        var centre = new LatLon { Lat = m.GetProperty("centre").GetProperty("lat").GetDouble(), Lon = m.GetProperty("centre").GetProperty("lon").GetDouble() };
        GridSpec src = Grid.MakeGridSpec(centre, m.GetProperty("extent").GetDouble(), m.GetProperty("cellSize").GetDouble());
        float[] dem = Elevations(Path.Combine(Repository, "public", "demo", "katoomba", "dem5m.png"), src.Nx, src.Ny);

        int nHi = (int)Math.Floor(extent / src.CellSize + 0.5);
        int off = (src.Nx - nHi) / 2;
        GridSpec hiGrid = Grid.MakeGridSpec(src.Origin, extent, src.CellSize);
        var hiZ = new float[nHi * nHi];
        for (int j = 0; j < nHi; j++)
            for (int i = 0; i < nHi; i++) hiZ[j * nHi + i] = dem[(j + off) * src.Nx + (i + off)];

        GridSpec fire = Grid.MakeGridSpec(src.Origin, extent, cell);
        var sum = new double[fire.Nx * fire.Ny];
        var count = new double[fire.Nx * fire.Ny];
        for (int j = 0; j < nHi; j++)
        {
            int fj = (int)Units.Clamp(Math.Floor((hiGrid.Y0 + j * hiGrid.CellSize - fire.Y0) / cell + 0.5), 0, fire.Ny - 1);
            for (int i = 0; i < nHi; i++)
            {
                int fi = (int)Units.Clamp(Math.Floor((hiGrid.X0 + i * hiGrid.CellSize - fire.X0) / cell + 0.5), 0, fire.Nx - 1);
                sum[fj * fire.Nx + fi] += hiZ[j * nHi + i];
                count[fj * fire.Nx + fi] += 1;
            }
        }
        var z = new float[fire.Nx * fire.Ny];
        for (int k = 0; k < z.Length; k++) z[k] = (float)(sum[k] / Math.Max(1, count[k]));
        return (Analysis.BuildTerrain(fire, z, "Katoomba LiDAR (test crop)"), new TerrainHiRes { Grid = hiGrid, Elevation = hiZ });
    }

    /// <summary>An 8-bit RGB PNG in the terrarium encoding, row 0 = north, as elevations with row 0 = south.</summary>
    private static float[] Elevations(string path, int nx, int ny)
    {
        byte[] png = File.ReadAllBytes(path);
        using var idat = new MemoryStream();
        for (int p = 8; p + 8 <= png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(p));
            if (png.AsSpan(p + 4, 4).SequenceEqual("IDAT"u8)) idat.Write(png, p + 8, length);
            p += 12 + length;
        }
        idat.Position = 0;
        using var raw = new ZLibStream(idat, CompressionMode.Decompress);
        int stride = nx * 3;
        var row = new byte[stride];
        var above = new byte[stride];
        var z = new float[nx * ny];
        for (int r = 0; r < ny; r++)
        {
            int filter = raw.ReadByte();
            raw.ReadExactly(row);
            for (int i = 0; i < stride; i++)
            {
                int a = i >= 3 ? row[i - 3] : 0;
                int b = above[i];
                int c = i >= 3 ? above[i - 3] : 0;
                int add = filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => 0,
                };
                row[i] = unchecked((byte)(row[i] + add));
            }
            int j = ny - 1 - r;
            for (int i = 0; i < nx; i++) z[j * nx + i] = (float)(row[3 * i] * 256 + row[3 * i + 1] + row[3 * i + 2] / 256.0 - 32768);
            (row, above) = (above, row);
        }
        return z;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>Fuel-map double: uniform fuel type and canopy.</summary>
    public static FuelMap FuelDouble(GridSpec g, FuelType type = FuelType.DryForestShrubby, double canopyHeight = 20, double cover = 0.5)
    {
        int n = g.Nx * g.Ny;
        float[] F(double v)
        {
            var a = new float[n];
            Array.Fill(a, (float)v);
            return a;
        }
        var types = new byte[n];
        Array.Fill(types, (byte)type);
        return new FuelMap
        {
            Grid = g, Type = types,
            SurfaceHazard = F(3), NearSurfaceHazard = F(3), NearSurfaceHeight = F(0.3), ElevatedHazard = F(2), ElevatedHeight = F(1.5), BarkHazard = F(2),
            SurfaceLoad = F(12), NearSurfaceLoad = F(5), ElevatedLoad = F(3), BarkLoad = F(1),
            CanopyHeight = F(canopyHeight), CanopyCover = F(cover), Curing = F(0), TimeSinceFire = F(double.NaN),
            LastFireKind = new byte[n], Sources = ["test double"],
        };
    }

    /// <summary>
    /// Minimal terrain features: valleyDrop / crestRise / crestDist from steepest-descent / ascent paths, ridge from the landform, crest() by
    /// marching toward windFrom. Enough for atmosphere tests.
    /// </summary>
    public static TerrainFeatures Features(Terrain t)
    {
        GridSpec g = t.Grid;
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        int n = nx * ny;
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
                    double dz = ((double)z[kk] - z[k]) / FsMath.Hypot(di, dj);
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
                d += h * FsMath.Hypot(next % nx - c % nx, next / nx - c / nx);
                c = next;
            }
            crestRise[k] = (float)((double)z[c] - z[k]);
            crestDist[k] = (float)d;
            ridge[k] = (byte)(t.Landform[k] is 1 or 9 or 2 ? 1 : 0);
        }

        var gullyAxis = new float[n];
        Array.Fill(gullyAxis, float.NaN);
        var gullyBase = new int[n];
        Array.Fill(gullyBase, -1);
        return new TerrainFeatures
        {
            FlowAcc = new float[n], Drainage = new byte[n], Trench = new float[n], GullyAxis = gullyAxis, GullyBase = gullyBase, Saddle = new byte[n],
            Ridge = ridge, Cliff = new byte[n], NarrowValley = new byte[n], Slope30 = (float[])t.SlopeDeg.Clone(),
            ValleyDrop = valleyDrop, CrestRise = crestRise, CrestDist = crestDist,
            Crest = (k, windFromDeg) =>
            {
                int i0 = k % nx, j0 = (k - i0) / nx;
                double sx = FsMath.Sin(windFromDeg * Units.Deg), sy = FsMath.Cos(windFromDeg * Units.Deg);
                double prevZ = z[k];
                for (double d = h; d <= 600; d += h)
                {
                    double i = Math.Floor(i0 + (sx * d) / h + 0.5), j = Math.Floor(j0 + (sy * d) / h + 0.5);
                    if (i < 0 || j < 0 || i >= nx || j >= ny) return null;
                    int kk = (int)(j * nx + i);
                    double i2 = Math.Floor(i0 + (sx * (d + h)) / h + 0.5), j2 = Math.Floor(j0 + (sy * (d + h)) / h + 0.5);
                    double beyond = i2 >= 0 && j2 >= 0 && i2 < nx && j2 < ny ? z[(int)(j2 * nx + i2)] : z[kk];
                    if (ridge[kk] != 0 && z[kk] > z[k] && beyond <= z[kk] && z[kk] >= prevZ)
                        return new CrestInfo { D = d, ZCrest = z[kk], Relief = (double)z[kk] - z[k], KCrest = kk };
                    prevZ = z[kk];
                }
                return null;
            },
        };
    }

    /// <summary>A calm night state (no cold pool) or one with Δθ.</summary>
    public static StableNightState Night(double dTheta = 0) => new()
    {
        DTheta = dTheta, DThetaAtSunrise = dTheta, TSunrise = null, DThetaMax = 5, HInv = 150, Gate = 1, TBreak = null, Sn = Units.Clamp(dTheta / 3, 0, 1),
    };

    /// <summary>A weather hour with a 10 m wind.</summary>
    public static WeatherHour Hour(double time, double speed10, double dirFrom, double temperature = 20, double relativeHumidity = 40,
        PressureLevelData[]? levels = null) => new()
    {
        Time = time, Temperature = temperature, RelativeHumidity = relativeHumidity, WindSpeed10 = speed10, WindDir10 = Units.WrapDeg(dirFrom),
        CloudCover = 0, PressureLevels = levels,
    };

    public static WeatherSeries Series(WeatherHour[] hours, double sourceElevation, UpperAirSource? upperAir = null) => new()
    {
        Kind = WeatherSourceKind.Fixture, Source = "test", Location = Origin, Timezone = "Australia/Sydney", Hours = hours,
        SourceElevation = sourceElevation, UpperAirSource = upperAir,
    };

    /// <summary>The hourly block of an Open-Meteo fixture of tests/fixtures/live as a series.</summary>
    public static WeatherSeries OpenMeteo(string file)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Repository, "tests", "fixtures", "live", file)));
        JsonElement j = doc.RootElement, h = j.GetProperty("hourly"), units = j.GetProperty("hourly_units");
        JsonElement times = h.GetProperty("time");
        double offset = j.GetProperty("utc_offset_seconds").GetDouble();

        double? Num(string key, int i)
        {
            if (!units.TryGetProperty(key, out JsonElement unit) || unit.GetString() == "undefined") return null;
            if (!h.TryGetProperty(key, out JsonElement a) || i >= a.GetArrayLength() || a[i].ValueKind != JsonValueKind.Number) return null;
            return a[i].GetDouble();
        }

        var hours = new WeatherHour[times.GetArrayLength()];
        int levelsMax = 0;
        for (int i = 0; i < hours.Length; i++)
        {
            double t = DateTimeOffset.ParseExact(times[i].GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
                .ToUnixTimeMilliseconds() - offset * 1000;
            var profile = new List<WindAtHeight>();
            foreach (int z in (int[])[80, 100, 120, 180])
                if (Num($"wind_speed_{z}m", i) is { } speed && Num($"wind_direction_{z}m", i) is { } dir)
                    profile.Add(new WindAtHeight { HeightAGL = z, Speed = speed, Dir = dir });
            var levels = new List<PressureLevelData>();
            foreach (int p in (int[])[925, 850, 700, 500])
                if (Num($"temperature_{p}hPa", i) is { } temp && Num($"geopotential_height_{p}hPa", i) is { } height &&
                    Num($"wind_speed_{p}hPa", i) is { } ws && Num($"wind_direction_{p}hPa", i) is { } wd)
                    levels.Add(new PressureLevelData
                    {
                        HPa = p, Height = height, Temperature = temp, RelativeHumidity = Num($"relative_humidity_{p}hPa", i) ?? 50, WindSpeed = ws, WindDir = wd,
                    });
            levelsMax = Math.Max(levelsMax, levels.Count);
            hours[i] = new WeatherHour
            {
                Time = t,
                Temperature = Num("temperature_2m", i) ?? 15,
                RelativeHumidity = Num("relative_humidity_2m", i) ?? 50,
                DewPoint = Num("dew_point_2m", i),
                WindSpeed10 = Num("wind_speed_10m", i) ?? 0,
                WindDir10 = Num("wind_direction_10m", i) ?? 0,
                CloudCover = Num("cloud_cover", i),
                ShortwaveRadiation = Num("shortwave_radiation", i),
                BoundaryLayerHeight = Num("boundary_layer_height", i),
                SurfacePressure = Num("surface_pressure", i),
                WindProfile = profile.Count > 0 ? [.. profile] : null,
                PressureLevels = levels.Count > 0 ? [.. levels] : null,
            };
        }
        return new WeatherSeries
        {
            Kind = WeatherSourceKind.Fixture,
            Source = file,
            Location = new LatLon { Lat = j.GetProperty("latitude").GetDouble(), Lon = j.GetProperty("longitude").GetDouble() },
            SourceElevation = j.GetProperty("elevation").GetDouble(),
            Timezone = "Australia/Sydney",
            Hours = hours,
            UpperAirSource = levelsMax >= 3 ? Core.UpperAirSource.Model : Core.UpperAirSource.Synthetic,
        };
    }

    /// <summary>A context without fire (no separation, no front).</summary>
    public static FireWindContextExt Context(Terrain t, bool slopeFlowOn = true, double firePowerW = 0, float[]? frontDist = null, float[]? sep = null)
    {
        int n = t.Grid.Nx * t.Grid.Ny;
        if (frontDist is null)
        {
            frontDist = new float[n];
            Array.Fill(frontDist, float.PositiveInfinity);
        }
        return new FireWindContextExt
        {
            Sep = sep ?? new float[n], FrontDist = frontDist, FirePowerW = firePowerW, PlumeTopAGL = 1000, SlopeFlowOn = slopeFlowOn, Time = 0,
        };
    }

    public sealed record Winds(float[] U, float[] V, float[] BgU, float[] BgV, float[] IndU, float[] IndV, float[] Ridge);

    /// <summary><c>SurfaceWindForFire</c> into fresh arrays.</summary>
    public static Winds FireWinds(AtmosBase a, Terrain t, FireWindContext? ctx = null)
    {
        int n = t.Grid.Nx * t.Grid.Ny;
        var w = new Winds(new float[n], new float[n], new float[n], new float[n], new float[n], new float[n], new float[n]);
        a.SurfaceWindForFire(t.Grid, w.U, w.V, w.BgU, w.BgV, w.IndU, w.IndV, w.Ridge, ctx ?? Context(t));
        return w;
    }

    /// <summary>Steps the model for <paramref name="seconds"/> with its own stable Δt. Returns the step count.</summary>
    public static int RunFor(AtmosBase a, double seconds)
    {
        double t = 0;
        int steps = 0;
        while (t < seconds - 1e-9)
        {
            double dt = Math.Min(a.MaxStableDt(), seconds - t);
            a.Step(dt);
            t += dt;
            steps++;
        }
        return steps;
    }

    /// <summary>The fire-grid cell nearest to a local point.</summary>
    public static int CellAt(Terrain t, double x, double y)
    {
        GridSpec g = t.Grid;
        int i = (int)Units.Clamp(Math.Floor((x - g.X0) / g.CellSize + 0.5), 0, g.Nx - 1);
        int j = (int)Units.Clamp(Math.Floor((y - g.Y0) / g.CellSize + 0.5), 0, g.Ny - 1);
        return j * g.Nx + i;
    }

    /// <summary>Starts the prognostic state without a step (the TypeScript tests call it too).</summary>
    public static void Initialise(Atmosphere.Atmosphere a) => typeof(Atmosphere.Atmosphere).GetMethod("InitialiseState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(a, null);

    public static float[] Heights(Atmosphere.Atmosphere a) => (float[])typeof(Atmosphere.Atmosphere).GetField("zAslC", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(a)!;
}
