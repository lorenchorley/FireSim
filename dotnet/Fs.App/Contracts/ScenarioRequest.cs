// What the screens ask the scenario builder for. From src/scenario/request.ts; here until Fs.Scenario has these types.
namespace Fs.App.Contracts;

public abstract record WeatherMode
{
    public sealed record Now : WeatherMode;
    public sealed record Forecast(double Start) : WeatherMode;
    public sealed record Past(double Start) : WeatherMode;
    public sealed record Preset(string PresetId, double Start) : WeatherMode;
    public sealed record Replay(string ReplayId, double? Start = null) : WeatherMode;
    public sealed record Manual(WeatherSeries Series, double? Start = null, double? CloudCover = null, double? Kbdi = null) : WeatherMode;
}

public sealed record ScenarioRequest
{
    public string? Name { get; init; }
    public required LatLon Centre { get; init; }
    /// <summary>Square domain side (m): 3000 to 12000.</summary>
    public double Extent { get; init; }
    public string? DemoSiteId { get; init; }
    public required WeatherMode Weather { get; init; }
    /// <summary>Simulated duration (s).</summary>
    public double Duration { get; init; }
    public SimOptions? Options { get; init; }
    public bool Online { get; init; }
    public double? Now { get; init; }
    /// <summary>Belt-kit readings taken on the fire ground, converted by the builder.</summary>
    public IReadOnlyList<BeltKitInput>? BeltKit { get; init; }
}

public sealed record BeltKitInput(double DryBulb, double WetBulb, double WindKmh, double WindDir, double Time);

/// <summary>Step is one of: terrain, canopy, vegetation, fireHistory, weather, drought, fuel, places, done.</summary>
public sealed record BuildProgress(string Step, double Fraction, string Message, IReadOnlyList<string> Warnings, IReadOnlyList<BuildDatasetProgress>? Datasets = null);

public sealed record BuildDatasetProgress(string Id, int Requests, int Failures, double Bytes, double NetworkBytes, double NetworkUnmeasuredBytes, double CacheBytes, double PackBytes, double BundledBytes);
