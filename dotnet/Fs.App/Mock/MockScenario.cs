// Demo scenario builder ("?mock=1", and until the real builder is wired in). From src/ui/mockScenario.ts.
// Differences until lane D1 lands: the ground is the synthetic escarpment (no bundled elevation), no canopy raster,
// no data-set inventory. Fuel and weather are made up, as in the TypeScript.
namespace Fs.App.Mock;

public sealed class MockScenarioBuilder(IClock clock) : IScenarioBuilder
{
    /// <summary>Waits between the progress steps; 0 in tests.</summary>
    public double Pace { get; init; } = 1;

    public async Task<ScenarioData> BuildScenario(ScenarioRequest request, Action<BuildProgress> onProgress, CancellationToken cancel = default)
    {
        List<string> warnings = ["Mock mode: fuel, weather and fire behaviour are synthetic (for testing the interface)."];
        void Report(string step, double fraction, string message) => onProgress(new BuildProgress(step, fraction, message, [.. warnings]));
        Task Sleep(int ms) => Task.Delay((int)(ms * Pace), cancel);
        var options = request.Options ?? SimOptions.Default();

        Report("terrain", 0.02, "Loading elevation…");
        var grid = Grids.MakeGridSpec(request.Centre, request.Extent, options.FireCellSize);
        Report("terrain", 0.2, "Deriving slope, aspect and landforms…");
        await Sleep(30);
        var terrain = MockTerrain.Build(grid, MockTerrain.Elevation(grid));

        Report("canopy", 0.35, "Loading canopy height…");
        warnings.Add("Canopy height unavailable — estimated from terrain.");
        await Sleep(120);
        Report("vegetation", 0.5, "Mapping vegetation…");
        await Sleep(150);
        Report("fireHistory", 0.6, "Reading fire history…");
        await Sleep(150);
        if (!request.Online && request.DemoSiteId is null) warnings.Add("Fire history unavailable offline — assuming 10 years since fire.");

        Report("weather", 0.7, "Getting weather…");
        var (series, start) = MockWeather.Of(request, clock.UtcNow.ToUnixTimeMilliseconds());
        if (!request.Online && request.Weather is WeatherMode.Now or WeatherMode.Forecast or WeatherMode.Past)
            warnings.Add("Offline: using stored/synthetic weather. Enter belt weather kit readings for local conditions.");
        await Sleep(150);
        Report("drought", 0.78, "Working out the drought factor…");
        await Sleep(60);

        Report("fuel", 0.84, "Building fuel model…");
        var alpine = request.DemoSiteId == "thredbo" || terrain.MaxElevation > 1600;
        var fuel = FabricateFuel(terrain, options.Seed, alpine);
        await Sleep(120);
        Report("places", 0.92, "Roads, homes and place names…");
        await Sleep(60);

        var scenario = new ScenarioData
        {
            Id = ScenarioId(request.DemoSiteId, clock.UtcNow.ToUnixTimeMilliseconds()),
            Name = request.Name ?? "My location",
            Origin = request.Centre,
            Extent = request.Extent,
            Terrain = terrain,
            Fuel = fuel,
            Weather = series,
            StartTime = start,
            Duration = request.Duration,
            Ignitions = [],
            Edits = [],
            Options = options,
        };
        Report("done", 1, "Model ready");
        return scenario;
    }

    /// <summary>A bundled site's id leads; any other place is "mock" and a time stamp (base 36).</summary>
    public static string ScenarioId(string? demoSiteId, long nowMs)
    {
        var stamp = "";
        var v = nowMs;
        do
        {
            stamp = "0123456789abcdefghijklmnopqrstuvwxyz"[(int)(v % 36)] + stamp;
            v /= 36;
        }
        while (v > 0);
        return $"{(demoSiteId is null ? "" : demoSiteId + "-")}mock-{stamp}";
    }

    private sealed record FuelDefaults(float S, float Ns, float Nsh, float El, float Elh, float Bark, float[] Loads, float Canopy, float Cover);

    private static readonly Dictionary<FuelType, FuelDefaults> Defaults = new()
    {
        [FuelType.DryForestShrubby] = new(3, 2.5f, 0.3f, 3, 2, 3, [12, 4, 5, 2], 22, 0.55f),
        [FuelType.DryForestGrassy] = new(2.5f, 3, 0.4f, 1.5f, 1.2f, 2, [9, 5, 2, 1.5f], 20, 0.45f),
        [FuelType.WetForest] = new(3.5f, 2, 0.4f, 2, 3, 2, [16, 3, 3, 2], 35, 0.75f),
        [FuelType.Rainforest] = new(1.5f, 1, 0.3f, 1, 2, 0.5f, [6, 1, 1, 0.3f], 30, 0.9f),
        [FuelType.Heath] = new(2, 3, 0.6f, 3.5f, 1.6f, 0, [6, 6, 8, 0], 3, 0.1f),
        [FuelType.Grassland] = new(0.5f, 3, 0.4f, 0, 0, 0, [1, 4.5f, 0, 0], 0, 0),
        [FuelType.GrassyWoodland] = new(1.5f, 3, 0.4f, 1, 1, 1.5f, [5, 4, 1, 1], 15, 0.25f),
        [FuelType.AlpineHeathGrass] = new(1, 3, 0.4f, 2, 0.8f, 0, [3, 5, 3, 0], 1, 0.05f),
        [FuelType.SnowGumWoodland] = new(2, 2.5f, 0.4f, 2, 1.2f, 1, [8, 4, 3, 1], 10, 0.35f),
    };

    private static FuelMap FabricateFuel(Terrain terrain, double seed, bool alpine)
    {
        var g = terrain.Grid;
        var n = g.Nx * g.Ny;
        var rng = new Rng(seed);
        float[] Zero() => new float[n];
        var curing = Zero();
        Array.Fill(curing, 80);
        var timeSinceFire = Zero();
        Array.Fill(timeSinceFire, float.NaN);
        var f = new FuelMap
        {
            Grid = g, Type = new byte[n], SurfaceHazard = Zero(), NearSurfaceHazard = Zero(), NearSurfaceHeight = Zero(),
            ElevatedHazard = Zero(), ElevatedHeight = Zero(), BarkHazard = Zero(), SurfaceLoad = Zero(), NearSurfaceLoad = Zero(),
            ElevatedLoad = Zero(), BarkLoad = Zero(), CanopyHeight = Zero(), CanopyCover = Zero(), Curing = curing,
            TimeSinceFire = timeSinceFire, LastFireKind = new byte[n],
            Sources = ["Mock fuel map (synthetic, from landform and canopy height)"],
        };

        // Fire-history patches: recent hazard-reduction burns (kind 2) and older wildfires (kind 1).
        var patches = new List<(double X, double Y, double R, double Years, byte Kind)>();
        var half = g.Nx * g.CellSize / 2;
        for (var p = 0; p < 7; p++)
        {
            var burn = p < 3;
            var x = rng.Range(-half, half);
            var y = rng.Range(-half, half);
            var r = rng.Range(500, 1600);
            var years = burn ? rng.Range(1, 4) : rng.Range(6, 25);
            patches.Add((x, y, r, years, (byte)(burn ? 2 : 1)));
        }

        for (var j = 0; j < g.Ny; j++)
        {
            for (var i = 0; i < g.Nx; i++)
            {
                var k = j * g.Nx + i;
                var z = terrain.Elevation[k];
                var slope = terrain.SlopeDeg[k];
                var lf = (Landform)terrain.Landform[k];
                var tpi = terrain.Tpi[k];
                var cov = Math.Min(0.8, Math.Max(0, 0.5 - tpi / 80.0));
                const double ch = 18;
                FuelType t;
                if (slope > 55 || lf == Landform.Cliff) t = FuelType.NonFuel;
                else if (alpine && z > 1750) t = FuelType.AlpineHeathGrass;
                else if (alpine && z > 1450) t = FuelType.SnowGumWoodland;
                else if (tpi < -25 && cov > 0.5) t = ch > 28 ? FuelType.Rainforest : FuelType.WetForest;
                else if (lf is Landform.Gully or Landform.ValleyFloor && cov > 0.45) t = FuelType.WetForest;
                else if (cov < 0.08 && slope < 6) t = FuelType.Grassland;
                else if (cov < 0.2 && lf is Landform.Ridge or Landform.Peak or Landform.UpperSlope or Landform.Flat) t = FuelType.Heath;
                else if (cov < 0.25) t = FuelType.GrassyWoodland;
                else t = lf == Landform.ValleyFloor ? FuelType.DryForestGrassy : FuelType.DryForestShrubby;
                f.Type[k] = (byte)t;
                var d = Defaults.GetValueOrDefault(t);
                if (d is not null)
                {
                    (f.SurfaceHazard[k], f.NearSurfaceHazard[k], f.NearSurfaceHeight[k]) = (d.S, d.Ns, d.Nsh);
                    (f.ElevatedHazard[k], f.ElevatedHeight[k], f.BarkHazard[k]) = (d.El, d.Elh, d.Bark);
                    (f.SurfaceLoad[k], f.NearSurfaceLoad[k], f.ElevatedLoad[k], f.BarkLoad[k]) = (d.Loads[0], d.Loads[1], d.Loads[2], d.Loads[3]);
                }

                f.CanopyHeight[k] = d?.Canopy ?? 0;
                f.CanopyCover[k] = d?.Cover ?? 0;
                var x = g.X0 + i * g.CellSize;
                var y = g.Y0 + j * g.CellSize;
                foreach (var p in patches)
                {
                    if (Math.Pow(x - p.X, 2) + Math.Pow(y - p.Y, 2) < p.R * p.R && !(f.TimeSinceFire[k] < p.Years))
                    {
                        f.TimeSinceFire[k] = (float)p.Years;
                        f.LastFireKind[k] = p.Kind;
                    }
                }

                double tsf = f.TimeSinceFire[k];
                if (double.IsFinite(tsf) && d is not null)
                {
                    var acc = 1 - Math.Exp(-tsf / 5);
                    f.SurfaceHazard[k] = (float)(d.S * (0.3 + 0.7 * acc));
                    f.SurfaceLoad[k] = (float)(d.Loads[0] * acc);
                    f.ElevatedHazard[k] = (float)(d.El * (0.2 + 0.8 * acc));
                    f.ElevatedLoad[k] = (float)(d.Loads[2] * acc);
                }
            }
        }

        return f;
    }
}
