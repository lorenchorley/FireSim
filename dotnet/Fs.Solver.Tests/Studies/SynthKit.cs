// The parts of src/sim/validation (harness.ts, propertyKit.ts, randomCases.ts) that the checks of the start of fires need:
// whole runs on a made-up ground with constant weather, and seeded random ground.
using Fs.Explain;
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.FireSpread;

namespace Fs.Solver.Tests.Studies;

internal sealed record Synth
{
    public double Extent { get; init; } = 3000;
    public double Cell { get; init; } = 30;
    public Func<double, double, double> Elevation { get; init; } = (_, _) => 500;
    public FuelType Fuel { get; init; } = FuelType.DryForestShrubby;
    public Action<FuelMap>? ChangeFuel { get; init; }
    public double TemperatureC { get; init; } = 32;
    public double Rh { get; init; } = 20;
    public double WindKmh { get; init; } = 20;
    public double WindFromDeg { get; init; } = 270;
    public double Duration { get; init; } = 4 * 3600;
    public double SourceElevation { get; init; } = 500;
    public Ignition[] Ignitions { get; init; } = [];
    public Action<SimOptions>? Options { get; init; }
    /// <summary>Constant dead fuel moisture (%).</summary>
    public double? MoisturePct { get; init; }
    public bool Heating { get; init; } = true;
    public Action<SpreadParams>? Spread { get; init; }
    public Action<SimSnapshot>? OnSnapshot { get; init; }

    /// <summary>The run, ready to advance.</summary>
    public Simulation Start()
    {
        ScenarioData s = Scenario();
        var hooks = new SimulationTestHooks { SurfaceHeating = Heating ? null : false };
        if (MoisturePct is double m) hooks.Moisture = (field, _, _) => Array.Fill(field, (float)m);
        var sim = new Simulation(s, new SimulationOptions { Tier = TierRequest.Fast, TestHooks = hooks, ExplainFactory = InsightEngine.Create, Spread = Spread, Hooks = new SimulationHooks { Snapshot = OnSnapshot ?? (_ => { }) } });
        sim.SpinUp();
        return sim;
    }

    public ScenarioData Scenario()
    {
        var origin = new LatLon { Lat = -33.715, Lon = 150.285 };
        GridSpec grid = Grid.MakeGridSpec(origin, Extent, Cell);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)Elevation(grid.X0 + i * Cell, grid.Y0 + j * Cell);
        FuelMap fuel = SpreadKit.UniformFuel(grid, Fuel);
        ChangeFuel?.Invoke(fuel);
        double start = (new DateTime(2025, 12, 20, 2, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMilliseconds;
        var hours = new List<WeatherHour>();
        for (int h = -72; h <= (int)Math.Ceiling(Duration / 3600) + 6; h++)
            hours.Add(new WeatherHour { Time = start + h * 3.6e6, Temperature = TemperatureC, RelativeHumidity = Rh, WindSpeed10 = WindKmh / 3.6, WindDir10 = WindFromDeg, CloudCover = 0, Precipitation = 0 });
        SimOptions options = SimOptions.Default();
        options.Seed = 7;
        options.Embers = false;
        options.MaxEmbers = 2000;
        options.Tier = TierRequest.Fast;
        Options?.Invoke(options);
        return new ScenarioData
        {
            Id = "synthetic-validation", Name = "Synthetic validation", Origin = origin, Extent = Extent, Terrain = Analysis.BuildTerrain(grid, z, "synthetic"), Fuel = fuel,
            Weather = new WeatherSeries
            {
                Kind = WeatherSourceKind.Manual, Source = "synthetic", Location = origin, SourceElevation = SourceElevation, Timezone = "Australia/Sydney", Hours = [.. hours],
                Kbdi = 100, DroughtFactor = 10,
            },
            StartTime = start, Duration = Duration, Ignitions = Ignitions, Edits = [], Options = options,
        };
    }

    public static Ignition Point(double x, double y, double radius = 15) =>
        new() { Id = "p", Kind = IgnitionKind.Point, Points = [(x, y)], Time = 0, Radius = radius, Origin = IgnitionOrigin.Observed };

    public static Ignition Line(params (double X, double Y)[] pts) =>
        new() { Id = "l", Kind = IgnitionKind.Line, Points = pts, Time = 0, Origin = IgnitionOrigin.Observed };
}

/// <summary>Measures on a map of arrival times.</summary>
internal static class Arrivals
{
    /// <summary>Value at (x, y) between the four cells around it; NaN when one of them has not burnt.</summary>
    public static double At(GridSpec g, float[] f, double x, double y)
    {
        double fi = (x - g.X0) / g.CellSize, fj = (y - g.Y0) / g.CellSize;
        int i = (int)Math.Floor(fi), j = (int)Math.Floor(fj);
        if (i < 0 || j < 0 || i >= g.Nx - 1 || j >= g.Ny - 1) return double.NaN;
        double a = fi - i, b = fj - j;
        int k = j * g.Nx + i;
        double v = (1 - a) * (1 - b) * f[k] + a * (1 - b) * f[k + 1] + (1 - a) * b * f[k + g.Nx] + a * b * f[k + g.Nx + 1];
        return double.IsFinite(v) ? v : double.NaN;
    }

    /// <summary>Speed (m/s) towards the compass direction, from <paramref name="d0"/> to <paramref name="d1"/> m: the least-squares slope of distance against time.</summary>
    public static double Speed(GridSpec g, float[] f, double x0, double y0, double az, double d0, double d1)
    {
        double ux = Math.Sin(az * SpreadKit.Deg), uy = Math.Cos(az * SpreadKit.Deg);
        var p = new List<(double D, double T)>();
        for (double d = d0; d <= d1 + 1e-9; d += g.CellSize / 2)
        {
            double t = At(g, f, x0 + d * ux, y0 + d * uy);
            if (double.IsFinite(t)) p.Add((d, t));
        }
        if (p.Count < 3) return double.NaN;
        double mt = p.Average(q => q.T), md = p.Average(q => q.D);
        return p.Sum(q => (q.T - mt) * (q.D - md)) / p.Sum(q => (q.T - mt) * (q.T - mt));
    }

    /// <summary>How far (m) towards the compass direction the farthest cell burnt at time t is.</summary>
    public static double Reach(GridSpec g, float[] f, double t, double x0, double y0, double az)
    {
        double ux = Math.Sin(az * SpreadKit.Deg), uy = Math.Cos(az * SpreadKit.Deg), d = double.NegativeInfinity;
        for (int k = 0; k < f.Length; k++)
            if (f[k] <= t) d = Math.Max(d, (g.X0 + k % g.Nx * g.CellSize - x0) * ux + (g.Y0 + k / g.Nx * g.CellSize - y0) * uy);
        return d;
    }

    /// <summary>Distance (m) from (x0, y0) to the front at time t towards the compass direction, between the cells.</summary>
    public static double Radius(GridSpec g, float[] f, double t, double x0, double y0, double az)
    {
        double ux = Math.Sin(az * SpreadKit.Deg), uy = Math.Cos(az * SpreadKit.Deg), step = g.CellSize / 10, d = 0;
        while (At(g, f, x0 + (d + step) * ux, y0 + (d + step) * uy) <= t) d += step;
        return d;
    }
}

/// <summary>The seeded cases of randomCases.ts, with the same draws from the same seeds.</summary>
internal sealed record DrawnCase(Func<double, double, double> Elevation, double WindKmh, double WindFromDeg, double X, double Y)
{
    public static DrawnCase Draw(double seed, double extent)
    {
        var r = new Rng(seed * 2654435761 + 17);
        double tilt = FsMath.Tan(12 * SpreadKit.Deg) * r.Next();
        double dir = r.Range(0, 2 * Math.PI);
        int n = 2 + r.Int(4);
        var hills = new (double X, double Y, double Sx, double Sy, double H)[n];
        for (int i = 0; i < n; i++) hills[i] = (r.Range(-0.4, 0.4) * extent, r.Range(-0.4, 0.4) * extent, r.Range(150, 500), r.Range(150, 500), r.Range(-0.6, 1) * 150);
        double gx = tilt * FsMath.Cos(dir), gy = tilt * FsMath.Sin(dir);
        double Z(double x, double y)
        {
            double z = 500 + gx * x + gy * y;
            foreach (var k in hills)
            {
                double a = (x - k.X) / k.Sx, b = (y - k.Y) / k.Sy;
                z += k.H * FsMath.Exp(-0.5 * (a * a + b * b));
            }
            return z;
        }
        var q = new Rng(seed * 40503 + 99);
        return new DrawnCase(Z, FsConv.Round(q.Range(10, 40)), FsConv.Round(q.Range(0, 360)), FsConv.Round(q.Range(-300, 300)), FsConv.Round(q.Range(-300, 300)));
    }

    /// <summary>The case turned anticlockwise by quarter turns about the middle.</summary>
    public DrawnCase Turned(int quarters)
    {
        double x0 = X, y0 = Y;
        for (int i = 0; i < quarters; i++) (x0, y0) = (-y0, x0);
        return this with
        {
            Elevation = (x, y) =>
            {
                for (int i = 0; i < quarters; i++) (x, y) = (y, -x);
                return Elevation(x, y);
            },
            WindFromDeg = ((WindFromDeg - 90 * quarters) % 360 + 360) % 360, X = x0, Y = y0,
        };
    }
}
