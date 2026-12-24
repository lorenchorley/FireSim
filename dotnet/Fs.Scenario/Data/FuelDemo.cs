// src/fuel/demo.ts: the fuel map of a bundled demo site, for tests and development tools.
using Fs.Solver.Fuel;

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
    public static Task<DemoFuel> BuildDemoFuel(string siteId, Terrain terrain, double t0, DemoFuelOptions? opts = null) => throw new NotImplementedException();
}
