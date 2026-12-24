// The data the screens exchange with the engine. From src/core/types.ts (same names, PascalCase; the JSON names of a
// frame are the camelCase ones of the TypeScript). Lane K owns the solver's own types; these are the screens' view.
using System.Text.Json.Serialization;

namespace Fs.App.Contracts;

public enum Landform : byte { Flat, Ridge, Spur, UpperSlope, MidSlope, LowerSlope, Gully, ValleyFloor, Saddle, Peak, Cliff }

public sealed class Terrain
{
    public required GridSpec Grid { get; init; }
    public required float[] Elevation { get; init; }
    public required float[] SlopeDeg { get; init; }
    /// <summary>Downhill azimuth (degrees). NaN where flat.</summary>
    public required float[] AspectDeg { get; init; }
    public required float[] Dzdx { get; init; }
    public required float[] Dzdy { get; init; }
    public required float[] Tpi { get; init; }
    public required float[] Curvature { get; init; }
    public required byte[] Landform { get; init; }
    public double MinElevation { get; init; }
    public double MaxElevation { get; init; }
    public required string Source { get; init; }
    public float[]? SlopeP90Deg { get; init; }
    public float[]? CliffFraction { get; init; }
    public float[]? RockFraction { get; init; }
}

public sealed record WindAtHeight(double HeightAGL, double Speed, double Dir);

public sealed record PressureLevelData(double HPa, double Height, double Temperature, double RelativeHumidity, double WindSpeed, double WindDir, double? DewPoint = null);

public sealed record WeatherHour
{
    /// <summary>Unix ms (UTC).</summary>
    public double Time { get; init; }
    public double Temperature { get; init; }
    public double RelativeHumidity { get; init; }
    public double? DewPoint { get; init; }
    public double WindSpeed10 { get; init; }
    public double WindDir10 { get; init; }
    public double? WindGust10 { get; init; }
    public IReadOnlyList<WindAtHeight>? WindProfile { get; init; }
    public IReadOnlyList<PressureLevelData>? PressureLevels { get; init; }
    public double? CloudCover { get; init; }
    public double? ShortwaveRadiation { get; init; }
    public double? Precipitation { get; init; }
    public double? BoundaryLayerHeight { get; init; }
    public double? Cape { get; init; }
    public double? SurfacePressure { get; init; }
}

public sealed record DailyWeather(string Date, double Rain, double TMax, double? TMin = null);

[JsonConverter(typeof(JsonStringEnumConverter<WeatherSourceKind>))]
public enum WeatherSourceKind
{
    [JsonStringEnumMemberName("forecast")] Forecast,
    [JsonStringEnumMemberName("observed")] Observed,
    [JsonStringEnumMemberName("historical")] Historical,
    [JsonStringEnumMemberName("manual")] Manual,
    [JsonStringEnumMemberName("preset")] Preset,
    [JsonStringEnumMemberName("belt-kit")] BeltKit,
    [JsonStringEnumMemberName("fixture")] Fixture,
}

public sealed record WeatherSeries
{
    public WeatherSourceKind Kind { get; init; }
    public required string Source { get; init; }
    public required LatLon Location { get; init; }
    public double? SourceElevation { get; init; }
    public required string Timezone { get; init; }
    public required IReadOnlyList<WeatherHour> Hours { get; init; }
    public IReadOnlyList<DailyWeather>? Daily { get; init; }
    public double? Kbdi { get; init; }
    public double? DroughtFactor { get; init; }
    public IReadOnlyList<string>? Warnings { get; init; }
}

public enum FuelType : byte
{
    NonFuel, Water, Grassland, GrassyWoodland, DryForestShrubby, DryForestGrassy, WetForest, Rainforest, Heath,
    AlpineHeathGrass, SnowGumWoodland, PinePlantation, Urban,
}

public sealed class FuelMap
{
    public required GridSpec Grid { get; init; }
    public required byte[] Type { get; init; }
    public required float[] SurfaceHazard { get; init; }
    public required float[] NearSurfaceHazard { get; init; }
    public required float[] NearSurfaceHeight { get; init; }
    public required float[] ElevatedHazard { get; init; }
    public required float[] ElevatedHeight { get; init; }
    public required float[] BarkHazard { get; init; }
    public required float[] SurfaceLoad { get; init; }
    public required float[] NearSurfaceLoad { get; init; }
    public required float[] ElevatedLoad { get; init; }
    public required float[] BarkLoad { get; init; }
    public required float[] CanopyHeight { get; init; }
    public required float[] CanopyCover { get; init; }
    public required float[] Curing { get; init; }
    public required float[] TimeSinceFire { get; init; }
    public required byte[] LastFireKind { get; init; }
    public required IReadOnlyList<string> Sources { get; init; }
    public byte[]? FuelClass { get; init; }
    public float[]? Wrf { get; init; }
    public float[]? CanopyLoad { get; init; }
    public float[]? CanopyHeightEff { get; init; }
    public ushort[]? Flags { get; init; }
    public float[]? MoistureOffset { get; init; }
    public byte[]? FireCount30 { get; init; }
    public byte[]? FireCountTfi { get; init; }
    public float[]? BreakWidth { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<IgnitionKind>))]
public enum IgnitionKind
{
    [JsonStringEnumMemberName("point")] Point,
    [JsonStringEnumMemberName("line")] Line,
    [JsonStringEnumMemberName("area")] Area,
}

[JsonConverter(typeof(JsonStringEnumConverter<IgnitionOrigin>))]
public enum IgnitionOrigin
{
    [JsonStringEnumMemberName("observed")] Observed,
    [JsonStringEnumMemberName("spot")] Spot,
    [JsonStringEnumMemberName("backburn")] Backburn,
}

/// <summary>Points are [x, y] local metres; Time is seconds after scenario start.</summary>
public sealed record Ignition(string Id, IgnitionKind Kind, IReadOnlyList<double[]> Points, double Time, IgnitionOrigin Origin = IgnitionOrigin.Observed, double? Radius = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CircleShape), "circle")]
[JsonDerivedType(typeof(PolygonShape), "polygon")]
public abstract record BrushShape;

public sealed record CircleShape(double X, double Y, double Radius) : BrushShape;

public sealed record PolygonShape(IReadOnlyList<double[]> Points) : BrushShape;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(FuelEdit), "fuel")]
[JsonDerivedType(typeof(WindEdit), "wind")]
[JsonDerivedType(typeof(WindDirectionEdit), "windDirection")]
public abstract record ScenarioEdit
{
    public required string Id { get; init; }
}

public sealed record FuelEdit : ScenarioEdit
{
    public required BrushShape Shape { get; init; }
    public double? SurfaceHazardDelta { get; init; }
    public double? NearSurfaceHazardDelta { get; init; }
    public double? ElevatedHazardDelta { get; init; }
    public double? BarkHazardDelta { get; init; }
    public double? ElevatedHeight { get; init; }
    public FuelType? SetType { get; init; }
    public double? SetTimeSinceFire { get; init; }
    public double? MoistureDelta { get; init; }
}

public sealed record WindEdit : ScenarioEdit
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Radius { get; init; }
    public double Speed { get; init; }
    public double Dir { get; init; }
    public double Time { get; init; }
}

public sealed record WindDirectionEdit : ScenarioEdit
{
    public double Dir { get; init; }
    public double Time { get; init; }
    public double? MadeAt { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<QualityTier>))]
public enum QualityTier
{
    [JsonStringEnumMemberName("fast")] Fast,
    [JsonStringEnumMemberName("standard")] Standard,
    [JsonStringEnumMemberName("high")] High,
}

public sealed record SimOptions
{
    public double Seed { get; init; } = 1;
    public double FireCellSize { get; init; } = 30;
    public double AtmosCellSize { get; init; } = 200;
    public int AtmosLevels { get; init; } = 20;
    public double AtmosTop { get; init; } = 3000;
    public double AtmosDz1 { get; init; } = 30;
    /// <summary>null = "auto".</summary>
    public QualityTier? Tier { get; init; }
    public double Coupling { get; init; } = 1;
    public bool Embers { get; init; } = true;
    public int MaxEmbers { get; init; } = 4000;
    public bool MountainPhenomena { get; init; } = true;
    public double SnapshotInterval { get; init; } = 60;
    public double MaxStepS { get; init; }
}

public sealed record ScenarioData
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required LatLon Origin { get; init; }
    public double Extent { get; init; }
    public required Terrain Terrain { get; init; }
    public required FuelMap Fuel { get; init; }
    public required WeatherSeries Weather { get; init; }
    public double StartTime { get; init; }
    public double Duration { get; init; }
    public IReadOnlyList<Ignition> Ignitions { get; init; } = [];
    public IReadOnlyList<ScenarioEdit> Edits { get; init; } = [];
    public SimOptions Options { get; init; } = new();
    public ContextLayers? Context { get; init; }
}
