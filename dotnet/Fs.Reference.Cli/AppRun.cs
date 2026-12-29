using Fs.Explain;
using Fs.Reference.Coupled;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using Fs.Solver.Sim;
using Fs.Solver.Terrain;

namespace Fs.Reference.Cli;

/// <summary>How a new fire of the application gets to its full speed.</summary>
public enum SlowStart { Off, ByWidthAndFuel, Old }

/// <summary>What the application gives at one minute, in the words of <see cref="AreaAt"/>, and the area it shows itself (whole cells). The heat is the part that warms the air.</summary>
public sealed record AppMinute(double Time, double OwnHectares, double Most, double Upwind, double Side, double Downwind, double Without, double HeatMegawatt, double StrongestUpdraught);

/// <summary>The site, the weather and the first fire that the application gets. Without changes it is the case grass-flat.</summary>
public sealed record AppSetup
{
    public FuelType Fuel { get; init; } = FuelType.Grassland;
    public double Moisture { get; init; } = 8;

    /// <summary>10 m wind without the fire (m/s).</summary>
    public double Wind { get; init; } = 4;
    public double Minutes { get; init; } = 8;

    /// <summary>true: the drawn circle is made smaller by the margin that the application adds, so that the fire starts with 60 m. false: the circle is given as a user draws it.</summary>
    public bool ExactCircle { get; init; } = true;

    /// <summary>Margin that the application adds around what is lit, in fire cells.</summary>
    public double MarginCells { get; init; } = 0.75;

    /// <summary>Time of the last size that is read (s). The run goes on until the cells beside the front of that time have burnt.</summary>
    public double LastSize { get; init; } = 240;

    /// <summary>Side of the square site (m).</summary>
    public double Extent { get; init; } = 6000;

    /// <summary>false: nothing is ever lit, to know the wind that the air model gives by itself.</summary>
    public bool Lit { get; init; } = true;

    /// <summary>The wind that the fire makes is averaged between these times (s).</summary>
    public double WindFrom { get; init; } = 180;
    public double WindTo { get; init; } = 240;
}

/// <summary>
/// The case grass-flat in the application's own engine, through its public interface: the same flat ground, fuel, moisture, wind and first burning circle, whose middle is the
/// middle of the map. Off, because the reference has none of it: embers, heating of the ground by the sun, mountain effects.
/// </summary>
public sealed class AppRun
{
    public required ArrivalMap Map { get; init; }

    /// <summary>All cells beside the front of the last size have burnt; how long the run went on for that (s).</summary>
    public required bool Whole { get; init; }
    public required double Until { get; init; }
    public required IReadOnlyList<AppMinute> Minutes { get; init; }

    /// <summary>Head rate (m/s) at a 10 m wind of 4 m/s with the fuel that the application burns: it must be that of the reference.</summary>
    public required double HeadRate { get; init; }

    /// <summary>Heat of a square metre of this fuel (J/m²), as the reference reads it from the application's fuel.</summary>
    public required double HeatOfHead { get; init; }

    /// <summary>10 m wind that the fire makes, mean of the time that was asked for.</summary>
    public required WindMap Made { get; init; }

    /// <summary>All of the 10 m wind (m/s), mean of the same time, on the fire cells.</summary>
    public required double[] MeanU { get; init; }
    public required double[] MeanV { get; init; }
    public required GridSpec Grid { get; init; }
    public required AtmosDiagnostics Weather { get; init; }

    /// <summary>The air at each minute, with its time (s).</summary>
    public required IReadOnlyList<(double Time, AtmosphereView Air)> Air { get; init; }

    /// <summary>Area that burnt from the start (ha), whole cells.</summary>
    public required double AtStart { get; init; }
    public required double Moisture { get; init; }
    public required double Availability { get; init; }
    public required double Seconds { get; init; }

    public static AppRun Start(TierRequest tier, double cell, SlowStart start, bool coupled, AppSetup how)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        const double radius = 60; double extent = how.Extent, moisture = how.Moisture, wind = how.Wind;
        var origin = new LatLon { Lat = -33.7, Lon = 150.3 };
        GridSpec grid = Fs.Solver.Core.Grid.MakeGridSpec(origin, extent, cell); int n = grid.Nx * grid.Ny;
        float[] Nan() { var a = new float[n]; Array.Fill(a, float.NaN); return a; }
        var ground = new float[n]; Array.Fill(ground, 100f);
        var type = new byte[n]; Array.Fill(type, (byte)how.Fuel);
        var curing = new float[n]; Array.Fill(curing, 100f);
        var fuel = new FuelMap
        {
            Grid = grid, Type = type, SurfaceHazard = Nan(), NearSurfaceHazard = Nan(), NearSurfaceHeight = Nan(), ElevatedHazard = Nan(), ElevatedHeight = Nan(), BarkHazard = Nan(), SurfaceLoad = Nan(),
            NearSurfaceLoad = Nan(), ElevatedLoad = Nan(), BarkLoad = Nan(), CanopyHeight = Nan(), CanopyCover = Nan(), Curing = curing, TimeSinceFire = Nan(), LastFireKind = new byte[n], Sources = ["made up"],
        };
        double begin = (new DateTime(2025, 12, 20, 2, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMilliseconds;
        // 303 K at the ground, as in the reference
        WeatherHour[] hours = [.. Enumerable.Range(-72, 80).Select(h => new WeatherHour { Time = begin + h * 3.6e6, Temperature = 29.85, RelativeHumidity = 20, WindSpeed10 = wind, WindDir10 = 270, CloudCover = 0, Precipitation = 0 })];
        var options = SimOptions.Default();
        options.Embers = false; options.MountainPhenomena = false; options.Tier = tier; options.FireCellSize = cell; options.Coupling = coupled ? 1 : 0;
        double drawn = how.ExactCircle ? radius - how.MarginCells * cell : radius;
        var circle = Enumerable.Range(0, 72).Select(k => (drawn * Math.Cos(k * Math.PI / 36), drawn * Math.Sin(k * Math.PI / 36))).ToArray();
        var scenario = new ScenarioData
        {
            Id = "grass-flat", Name = "grass-flat", Origin = origin, Extent = extent, Terrain = Analysis.BuildTerrain(grid, ground, "made up"), Fuel = fuel,
            Weather = new WeatherSeries { Kind = WeatherSourceKind.Manual, Source = "made up", Location = origin, SourceElevation = 100, Timezone = "Australia/Sydney", Hours = hours, Kbdi = 100, DroughtFactor = 10 },
            StartTime = begin, Duration = 3600, Edits = [], Options = options,
            Ignitions = how.Lit ? [new Ignition { Id = "a", Kind = IgnitionKind.Area, Points = circle, Time = 0, Origin = IgnitionOrigin.Observed }] : [],
        };
        var shots = new List<(double, AtmosphereView)>();
        var sim = new Simulation(scenario, new SimulationOptions
        {
            Tier = tier, Threads = Math.Min(8, Environment.ProcessorCount), ExplainFactory = InsightEngine.Create, Hooks = new SimulationHooks { Snapshot = shot => { if (shot.Atmosphere is { } air) shots.Add((shot.Time, air)); } },
            TestHooks = new SimulationTestHooks { SurfaceHeating = false, Moisture = (field, _, _) => Array.Fill(field, (float)moisture) },
            Spread = p => { p.LevelSet.IgnitionRadiusCells = how.MarginCells; p.Build.ByWidthAndFuel = start == SlowStart.ByWidthAndFuel; if (start == SlowStart.Off) p.Build.MinBuild = 1; },
        });
        sim.SpinUp();
        var rows = new List<AppMinute>();
        double At(float[] f, double x, double y)
        {
            double p = (x - grid.X0) / cell, q = (y - grid.Y0) / cell; int i = (int)Math.Floor(p), j = (int)Math.Floor(q), k = j * grid.Nx + i; p -= i; q -= j;
            return (1 - q) * ((1 - p) * f[k] + p * f[k + 1]) + q * ((1 - p) * f[k + grid.Nx] + p * f[k + grid.Nx + 1]);
        }
        var mu = new double[n]; var mv = new double[n]; var tu = new double[n]; var tv = new double[n]; int samples = 0;
        for (int m = 1; m <= how.Minutes; m++)
        {
            for (int ten = 1; ten <= 6; ten++)
            {
                double t = 60 * (m - 1) + 10 * ten; sim.Advance(t);
                if (t <= how.WindFrom || t > how.WindTo) continue;
                var now = sim.StateView(); samples++;
                for (int k = 0; k < n; k++) { mu[k] += now.FireIndU[k]; mv[k] += now.FireIndV[k]; tu[k] += now.WindU[k]; tv[k] += now.WindV[k]; }
            }
            var s = sim.StateView();
            double Made(double x, double y) => -(At(s.FireIndU, x, y) * x + At(s.FireIndV, x, y) * y) / Math.Sqrt(x * x + y * y);
            double most = 0;
            for (int k = 0; k < n; k++) most = Math.Max(most, Math.Sqrt((double)s.FireIndU[k] * s.FireIndU[k] + (double)s.FireIndV[k] * s.FireIndV[k]));
            double without = coupled ? Math.Sqrt(Math.Pow(At(s.WindBgU, 0, 0), 2) + Math.Pow(At(s.WindBgV, 0, 0), 2)) : Math.Sqrt(Math.Pow(At(s.WindU, 0, 0), 2) + Math.Pow(At(s.WindV, 0, 0), 2));
            rows.Add(new(60 * m, s.Fire.ArrivalTime.Count(t => t <= 60 * m) * cell * cell / 10_000, most, Made(-400, 0), 0.5 * (Made(0, 400) + Made(0, -400)), Made(400, 0), without, s.AtmosDiag.FirePowerMW * AtmosParams.ChiC, s.AtmosDiag.MaxUpdraft));
        }
        var end = sim.StateView(); int middle = Fs.Solver.Core.Grid.CellAt(grid, 0, 0);
        var burnt = new Fuel(FuelMapExt.FuelParamsAt(sim.Fuel, middle), end.Moisture[middle], end.Availability[middle], end.DroughtFactor);
        for (int k = 0; k < n; k++) { mu[k] /= samples; mv[k] /= samples; tu[k] /= samples; tv[k] /= samples; }
        ArrivalMap Map() => new([.. sim.StateView().Fire.ArrivalTime.Select(t => (double)t)], grid.Nx, grid.Ny, cell, grid.X0, grid.Y0, radius);
        double until = 60 * how.Minutes; var map = Map();
        while (how.Lit && !map.Whole(how.LastSize) && until < 3600) { until += 300; sim.Advance(until); map = Map(); }
        return new()
        {
            Whole = map.Whole(how.LastSize), Until = until, Grid = grid, Weather = end.AtmosDiag, MeanU = tu, MeanV = tv, Air = shots,
            Made = new(mu, mv, grid.Nx, grid.Ny, cell, grid.X0, grid.Y0), AtStart = end.Fire.ArrivalTime.Count(t => t <= 0) * cell * cell / 10_000, HeatOfHead = FireModel.HeatOf(burnt, 0.2),
            Map = map, Minutes = rows, Moisture = end.Moisture[middle], Availability = end.Availability[middle],
            HeadRate = FireModel.SpeedOf(burnt, 4, 0, 0, 0, false).Along(1, 0), Seconds = clock.Elapsed.TotalSeconds,
        };
    }
}
