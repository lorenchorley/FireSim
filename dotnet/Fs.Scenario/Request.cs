// src/scenario/request.ts: what the screens ask the scenario builder for.
namespace Fs.Scenario;

/// <summary>Union on <c>kind</c>: 'now' | 'forecast' | 'past' | 'preset' | 'replay' | 'manual'.</summary>
public abstract class WeatherMode
{
    public abstract string Kind { get; }

    /// <summary>Current conditions and the forecast from now.</summary>
    public sealed class Now : WeatherMode
    {
        public override string Kind => "now";
    }

    /// <summary>A future start time (unix ms), from the forecast.</summary>
    public sealed class Forecast : WeatherMode
    {
        public override string Kind => "forecast";
        public required double Start { get; set; }
    }

    /// <summary>A past date (historical forecast or archive).</summary>
    public sealed class Past : WeatherMode
    {
        public override string Kind => "past";
        public required double Start { get; set; }
    }

    public sealed class Preset : WeatherMode
    {
        public override string Kind => "preset";
        public required string PresetId { get; set; }
        public required double Start { get; set; }
    }

    /// <summary>A bundled fire day; <see cref="Start"/> defaults to the date at 10:00 LMST.</summary>
    public sealed class Replay : WeatherMode
    {
        public override string Kind => "replay";
        public required string ReplayId { get; set; }
        public double? Start { get; set; }
    }

    /// <summary>Readings the user entered.</summary>
    public sealed class Manual : WeatherMode
    {
        public override string Kind => "manual";
        public required WeatherSeries Series { get; set; }
        public double? Start { get; set; }
        public double? CloudCover { get; set; }
        public double? Kbdi { get; set; }
    }
}

/// <summary><c>Partial&lt;SimOptions&gt;</c>: a null field is not given.</summary>
public sealed class SimOptionsPatch
{
    public double? Seed { get; set; }
    public double? FireCellSize { get; set; }
    public double? AtmosCellSize { get; set; }
    public int? AtmosLevels { get; set; }
    public double? AtmosTop { get; set; }
    public double? Coupling { get; set; }
    public bool? Embers { get; set; }
    public int? MaxEmbers { get; set; }
    public bool? MountainPhenomena { get; set; }
    public double? SnapshotInterval { get; set; }
    public double? MaxStepS { get; set; }
    public TierRequest? Tier { get; set; }
    public double? AtmosDz1 { get; set; }
    public DesktopDetailLevel? DesktopDetail { get; set; }
}

public sealed class ScenarioRequest
{
    public string? Name { get; set; }
    public required LatLon Centre { get; set; }
    /// <summary>Side of the square area (m): 3000 to 12000.</summary>
    public required double Extent { get; set; }
    /// <summary>Use the bundled data of this demo site (works offline).</summary>
    public string? DemoSiteId { get; set; }
    public required WeatherMode Weather { get; set; }
    /// <summary>Simulated duration (s).</summary>
    public required double Duration { get; set; }
    public SimOptionsPatch? Options { get; set; }
    /// <summary>False: bundled data, area packs and stored copies only.</summary>
    public required bool Online { get; set; }
    public BeltKitInput[]? BeltKit { get; set; }
    /// <summary>Clock override (unix ms).</summary>
    public double? Now { get; set; }
    /// <summary>
    /// Fire can climb a cliff that trees cover (<see cref="Fs.Solver.Fire.CliffRule"/>). False, as in the TypeScript: no fire climbs it. Not in the
    /// TypeScript.
    /// </summary>
    public bool OpenWoodedWalls { get; set; }
}

public enum BuildStep
{
    [Wire("terrain")] Terrain,
    [Wire("canopy")] Canopy,
    [Wire("vegetation")] Vegetation,
    [Wire("fireHistory")] FireHistory,
    [Wire("weather")] Weather,
    [Wire("drought")] Drought,
    [Wire("fuel")] Fuel,
    [Wire("places")] Places,
    [Wire("done")] Done,
}

/// <summary>One data set as the request ledger counted it during a build (bytes).</summary>
public sealed class BuildDatasetProgress
{
    public required string Id { get; set; }
    public required int Requests { get; set; }
    public required int Failures { get; set; }
    public required double Bytes { get; set; }
    public required double NetworkBytes { get; set; }
    public required double NetworkUnmeasuredBytes { get; set; }
    public required double CacheBytes { get; set; }
    public required double PackBytes { get; set; }
    public required double BundledBytes { get; set; }
}

public sealed class BuildProgress
{
    public required BuildStep Step { get; set; }
    /// <summary>0 to 1.</summary>
    public required double Fraction { get; set; }
    public required string Message { get; set; }
    public required string[] Warnings { get; set; }
    public BuildDatasetProgress[]? Datasets { get; set; }
}
