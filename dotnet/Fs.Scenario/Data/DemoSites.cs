// src/data/demoSites.ts: the bundled demonstration sites of the NSW ranges.
namespace Fs.Scenario.Data;

public sealed class DemoSite
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Region { get; init; }
    public required LatLon Centre { get; init; }
    public required string Teaching { get; init; }
}

public static class DemoSites
{
    /// <summary>DEMO_EXTENT_M: side (m) of the bundled terrain of a site.</summary>
    public const double DemoExtentM = 9000;
    /// <summary>DEMO_TILE_ZOOM.</summary>
    public const int DemoTileZoom = 13;
    /// <summary>DEMO_SITES.</summary>
    public static IReadOnlyList<DemoSite> All => throw new NotImplementedException();
}
