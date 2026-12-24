// src/fuel/demo.ts: the fuel map of a bundled demo site, for tests and development tools.
using System.Globalization;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Scenario.Data;

public sealed class DemoFuelOptions
{
    public double? DroughtFactor { get; set; }
    public double? Kbdi { get; set; }
    public Action<FuelParams>? Params { get; set; }
    public bool NoCanopy { get; set; }
    public bool NoVegetation { get; set; }
    public CancellationToken Signal { get; set; }
}

public sealed class DemoFuel
{
    public required FuelMapExt Fuel { get; init; }
    public required HistoryRaster History { get; init; }
    public required byte[] ClassId { get; init; }
    public required byte[] MinorityWet { get; init; }
    public required List<VegetationRecord> Vegetation { get; init; }
    public required CanopyResult? Canopy { get; init; }
    public required List<string> Warnings { get; init; }
}

public static class FuelDemo
{
    public static async Task<DemoFuel> BuildDemoFuel(string siteId, Fs.Solver.Core.Terrain terrain, double t0, DemoFuelOptions? opts = null)
    {
        opts ??= new DemoFuelOptions();
        var grid = terrain.Grid;
        int n = grid.Nx * grid.Ny;
        var warnings = new List<string>();
        var vegetationTask = opts.NoVegetation ? null : DemoRasters.LoadDemoVegetationGeoJson(siteId, opts.Signal);
        var fireTask = DemoRasters.LoadDemoFireHistoryGeoJson(siteId, opts.Signal);
        var canopyTask = opts.NoCanopy ? null : Data.Canopy.LoadCanopy(grid, new CanopyOptions { DemoSiteId = siteId, Signal = opts.Signal });
        var vegJson = vegetationTask == null ? null : await vegetationTask.ConfigureAwait(false);
        var fireJson = await fireTask.ConfigureAwait(false);
        var canopy = canopyTask == null ? null : await canopyTask.ConfigureAwait(false);

        var vegetation = vegJson is { } v ? Svtm.ParseVegetation(v) : [];
        byte[] classId, minorityWet;
        if (vegetation.Count > 0)
        {
            var raster = Svtm.RasteriseVegetation(grid, vegetation, terrain);
            (classId, minorityWet) = (raster.ClassId, raster.MinorityWet);
        }
        else
        {
            classId = new byte[n];
            Array.Fill(classId, unchecked((byte)Catalogue.ClassInfer));
            minorityWet = new byte[n];
            warnings.Add("Vegetation inferred from terrain");
        }
        HistoryRaster history;
        if (fireJson is { } fire)
        {
            var parsed = Fs.Solver.Fuel.History.ParseFireHistoryWithMeta(fire, opts.Params);
            history = Fs.Solver.Fuel.History.RasteriseFireHistory(grid, parsed.Records, t0, new RasteriseHistoryOptions { Params = opts.Params, VerDate = parsed.VerDate });
        }
        else history = Fs.Solver.Fuel.History.EmptyHistory(grid);
        warnings.AddRange(history.Warnings);
        if (canopy == null && !opts.NoCanopy) warnings.Add("Canopy unavailable (type defaults)");
        // The TypeScript casts the FuelMap that buildFuelMap makes to FuelMapExt.
        var fuel = (FuelMapExt)FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain,
            Derived = Analysis.TerrainDerived(terrain),
            ClassId = classId,
            MinorityWet = minorityWet,
            History = history,
            Canopy = canopy == null ? null : new CanopyRaster { Height = canopy.Height, Cover = canopy.Cover, Valid = canopy.Valid },
            T0 = t0,
            DroughtFactor = opts.DroughtFactor ?? 7,
            Kbdi = opts.Kbdi ?? 60,
            Month = int.Parse(Physics.LocalDate(t0).AsSpan(5, 2), CultureInfo.InvariantCulture),
            Params = opts.Params,
        });
        return new DemoFuel { Fuel = fuel, History = history, ClassId = classId, MinorityWet = minorityWet, Vegetation = vegetation, Canopy = canopy, Warnings = warnings };
    }
}
