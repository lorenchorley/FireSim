// src/sim/testing/scenarios.ts, the synthetic scenario: analytic terrain, uniform fuel, constant weather.
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.SimRuns;

internal static class Scenarios
{
    public static Ignition PointIgnition(string id, double x, double y, double time = 0, double radius = 45) =>
        new() { Id = id, Kind = IgnitionKind.Point, Points = [(x, y)], Time = time, Radius = radius, Origin = IgnitionOrigin.Observed };

    public static ScenarioData Synthetic(Ignition[]? ignitions = null, double extent = 3000, double snapshotInterval = 60, bool embers = true, double seed = 7,
        double slopeDeg = 15, double windKmh = 20, double windFromDeg = 270, double duration = 4 * 3600, TierRequest tier = TierRequest.Fast)
    {
        var origin = new LatLon { Lat = -33.715, Lon = 150.285 };
        GridSpec grid = Grid.MakeGridSpec(origin, extent, 30);
        double tan = FsMath.Tan((slopeDeg * Math.PI) / 180);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)(500 + Math.Max(0, grid.X0 + i * 30) * tan);
        // Date.UTC(2025, 11, 20, 2)
        double start = (new DateTime(2025, 12, 20, 2, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMilliseconds;
        var hours = new List<WeatherHour>();
        for (int h = -72; h <= 24; h++)
        {
            hours.Add(new WeatherHour
            {
                Time = start + h * 3.6e6, Temperature = 32, RelativeHumidity = 20, WindSpeed10 = windKmh / 3.6, WindDir10 = windFromDeg, CloudCover = 0, Precipitation = 0,
            });
        }
        SimOptions options = SimOptions.Default();
        options.Seed = seed;
        options.MaxEmbers = 1000;
        options.Tier = tier;
        options.SnapshotInterval = snapshotInterval;
        options.Embers = embers;
        return new ScenarioData
        {
            Id = "synthetic",
            Name = "Synthetic slope",
            Origin = origin,
            Extent = extent,
            Terrain = Analysis.BuildTerrain(grid, z, "synthetic"),
            Fuel = UniformFuel(grid, FuelType.DryForestShrubby),
            Weather = new WeatherSeries
            {
                Kind = WeatherSourceKind.Manual, Source = "synthetic", Location = origin, SourceElevation = 500, Timezone = "Australia/Sydney",
                Hours = [.. hours], Kbdi = 100, DroughtFactor = 9,
            },
            StartTime = start,
            Duration = duration,
            Ignitions = ignitions ?? [],
            Edits = [],
            Options = options,
        };
    }

    /// <summary>src/fire/spread/testing.ts uniformFuel.</summary>
    static FuelMap UniformFuel(GridSpec grid, FuelType type)
    {
        int n = grid.Nx * grid.Ny;
        float[] Nan()
        {
            var a = new float[n];
            Array.Fill(a, float.NaN);
            return a;
        }
        var t = new byte[n];
        Array.Fill(t, (byte)type);
        return new FuelMap
        {
            Grid = grid, Type = t, SurfaceHazard = Nan(), NearSurfaceHazard = Nan(), NearSurfaceHeight = Nan(), ElevatedHazard = Nan(), ElevatedHeight = Nan(),
            BarkHazard = Nan(), SurfaceLoad = Nan(), NearSurfaceLoad = Nan(), ElevatedLoad = Nan(), BarkLoad = Nan(), CanopyHeight = Nan(), CanopyCover = Nan(),
            Curing = Nan(), TimeSinceFire = Nan(), LastFireKind = new byte[n], Sources = ["test"],
        };
    }
}
