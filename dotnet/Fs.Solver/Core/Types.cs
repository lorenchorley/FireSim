// src/core/types.ts: the shared data types of the solver. TypeScript `?:` and `| null` fields are nullable here.
namespace Fs.Solver.Core;

public enum Landform { Flat = 0, Ridge = 1, Spur = 2, UpperSlope = 3, MidSlope = 4, LowerSlope = 5, Gully = 6, ValleyFloor = 7, Saddle = 8, Peak = 9, Cliff = 10 }

public sealed class Terrain
{
    public required GridSpec Grid { get; set; }
    public required float[] Elevation { get; set; }
    public required float[] SlopeDeg { get; set; }
    public required float[] AspectDeg { get; set; }
    public required float[] Dzdx { get; set; }
    public required float[] Dzdy { get; set; }
    public required float[] Tpi { get; set; }
    public required float[] Curvature { get; set; }
    /// <summary><see cref="Core.Landform"/> values.</summary>
    public required byte[] Landform { get; set; }
    public required double MinElevation { get; set; }
    public required double MaxElevation { get; set; }
    public required string Source { get; set; }
    public float[]? SlopeP90Deg { get; set; }
    public float[]? CliffFraction { get; set; }
    public float[]? RockFraction { get; set; }
    public Terrain Copy() => (Terrain)MemberwiseClone();
}

public sealed class WindAtHeight
{
    public required double HeightAGL { get; set; }
    public required double Speed { get; set; }
    public required double Dir { get; set; }
    public WindAtHeight Copy() => (WindAtHeight)MemberwiseClone();
}

public sealed class PressureLevelData
{
    public required double HPa { get; set; }
    public required double Height { get; set; }
    public required double Temperature { get; set; }
    public required double RelativeHumidity { get; set; }
    public double? DewPoint { get; set; }
    public required double WindSpeed { get; set; }
    public required double WindDir { get; set; }
    public PressureLevelData Copy() => (PressureLevelData)MemberwiseClone();
}

public sealed class WeatherHour
{
    public required double Time { get; set; }
    public required double Temperature { get; set; }
    public required double RelativeHumidity { get; set; }
    public double? DewPoint { get; set; }
    public required double WindSpeed10 { get; set; }
    public required double WindDir10 { get; set; }
    public double? WindGust10 { get; set; }
    public WindAtHeight[]? WindProfile { get; set; }
    public PressureLevelData[]? PressureLevels { get; set; }
    public double? CloudCover { get; set; }
    public double? ShortwaveRadiation { get; set; }
    public double? Precipitation { get; set; }
    public double? BoundaryLayerHeight { get; set; }
    public double? Cape { get; set; }
    public double? SurfacePressure { get; set; }
    public double? DirectRadiation { get; set; }
    public double? DiffuseRadiation { get; set; }
    public double? Clearness { get; set; }
    public double? Vpd { get; set; }
    public WeatherHour Copy() => (WeatherHour)MemberwiseClone();
}

public sealed class DailyWeather
{
    public required string Date { get; set; }
    public required double Rain { get; set; }
    public required double TMax { get; set; }
    public double? TMin { get; set; }
    public DailyWeather Copy() => (DailyWeather)MemberwiseClone();
}

public enum WeatherSourceKind
{
    [Wire("forecast")] Forecast,
    [Wire("observed")] Observed,
    [Wire("historical")] Historical,
    [Wire("manual")] Manual,
    [Wire("preset")] Preset,
    [Wire("belt-kit")] BeltKit,
    [Wire("fixture")] Fixture,
}

public enum UpperAirSource
{
    [Wire("model")] Model,
    [Wire("preset")] Preset,
    [Wire("synthetic")] Synthetic,
    /// <summary>Diagnostics and engine info only; a <see cref="WeatherSeries"/> never holds it.</summary>
    [Wire("none")] None,
}

public sealed class NightTemplate
{
    public required double DThetaMax { get; set; }
    public required double HInv { get; set; }
}

public sealed class WeatherSeries
{
    public required WeatherSourceKind Kind { get; set; }
    public required string Source { get; set; }
    public required LatLon Location { get; set; }
    public double? SourceElevation { get; set; }
    public required string Timezone { get; set; }
    public required WeatherHour[] Hours { get; set; }
    public DailyWeather[]? Daily { get; set; }
    public double? Kbdi { get; set; }
    public double? DroughtFactor { get; set; }
    public double? AnnualRainfall { get; set; }
    [WirePlain] public double[]? RainLast20 { get; set; }
    public UpperAirSource? UpperAirSource { get; set; }
    public NightTemplate? NightTemplate { get; set; }
    public string[]? Warnings { get; set; }
    public WeatherSeries Copy() => (WeatherSeries)MemberwiseClone();
}

public enum FuelType
{
    NonFuel = 0, Water = 1, Grassland = 2, GrassyWoodland = 3, DryForestShrubby = 4, DryForestGrassy = 5, WetForest = 6,
    Rainforest = 7, Heath = 8, AlpineHeathGrass = 9, SnowGumWoodland = 10, PinePlantation = 11, Urban = 12,
}

public static class FuelTypes
{
    /// <summary>FUEL_TYPE_COUNT.</summary>
    public const int Count = 13;
}

public enum FuelFamily
{
    [Wire("vesta2")] Vesta2,
    [Wire("grass")] Grass,
    [Wire("heath")] Heath,
    [Wire("pine")] Pine,
    [Wire("none")] None,
}

public enum MoistureFamily
{
    [Wire("forest")] Forest,
    [Wire("wetForest")] WetForest,
    [Wire("heath")] Heath,
    [Wire("grass")] Grass,
    [Wire("pine")] Pine,
    [Wire("none")] None,
}

public sealed class LayerParams
{
    public required double Load { get; set; }
    public required double K { get; set; }
    public LayerParams Copy() => (LayerParams)MemberwiseClone();
}

public enum BarkClass
{
    [Wire("none")] None,
    [Wire("smooth")] Smooth,
    [Wire("stringy")] Stringy,
    [Wire("ribbon")] Ribbon,
    [Wire("mixed")] Mixed,
}

public enum GrassState
{
    [Wire("natural")] Natural,
    [Wire("grazed")] Grazed,
    [Wire("eatenOut")] EatenOut,
}

public sealed class FhsMax
{
    public required double Surface { get; set; }
    public required double NearSurface { get; set; }
    public required double Elevated { get; set; }
}

public sealed class TfiRange
{
    public required double MinSfaz { get; set; }
    public required double MinLmz { get; set; }
    public required double Max { get; set; }
}

public class FuelTypeInfo
{
    public required FuelType Id { get; set; }
    public required string Name { get; set; }
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required string AfdrsType { get; set; }
    public required LayerParams Surface { get; set; }
    public required LayerParams NearSurface { get; set; }
    public required LayerParams Elevated { get; set; }
    public required LayerParams Bark { get; set; }
    public required LayerParams Canopy { get; set; }
    public required FhsMax FhsMax { get; set; }
    public required double NearSurfaceHeight { get; set; }
    public required double ElevatedHeight { get; set; }
    public required double CanopyHeight { get; set; }
    public required double CanopyCover { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public double? GrassWaf { get; set; }
    public GrassState? GrassStateDefault { get; set; }
    public required bool WetSubmodel { get; set; }
    public required bool Spotting { get; set; }
    public required BarkClass BarkClass { get; set; }
    /// <summary>The TypeScript <c>tfi</c> object; null when <c>tfi</c> is absent or 'avoid' (see <see cref="TfiAvoid"/>).</summary>
    public TfiRange? Tfi { get; set; }
    /// <summary>The TypeScript <c>tfi === 'avoid'</c>.</summary>
    public bool TfiAvoid { get; set; }
    public required double FlameResidence { get; set; }
    public required double Receptivity { get; set; }
    public required double MoistureRefCanopy { get; set; }
    public required string Colour { get; set; }
    public FuelTypeInfo Copy() => (FuelTypeInfo)MemberwiseClone();
}

/// <summary><c>Partial&lt;Omit&lt;FuelTypeInfo, 'id'&gt;&gt;</c>: a null field is not overridden.</summary>
public sealed class FuelTypeOverrides
{
    public string? Name { get; set; }
    public FuelFamily? Family { get; set; }
    public MoistureFamily? MoistureFamily { get; set; }
    public string? AfdrsType { get; set; }
    public LayerParams? Surface { get; set; }
    public LayerParams? NearSurface { get; set; }
    public LayerParams? Elevated { get; set; }
    public LayerParams? Bark { get; set; }
    public LayerParams? Canopy { get; set; }
    public FhsMax? FhsMax { get; set; }
    public double? NearSurfaceHeight { get; set; }
    public double? ElevatedHeight { get; set; }
    public double? CanopyHeight { get; set; }
    public double? CanopyCover { get; set; }
    public double? Lai { get; set; }
    public double? Wrf { get; set; }
    public double? GrassWaf { get; set; }
    public GrassState? GrassStateDefault { get; set; }
    public bool? WetSubmodel { get; set; }
    public bool? Spotting { get; set; }
    public BarkClass? BarkClass { get; set; }
    public TfiRange? Tfi { get; set; }
    public bool? TfiAvoid { get; set; }
    public double? FlameResidence { get; set; }
    public double? Receptivity { get; set; }
    public double? MoistureRefCanopy { get; set; }
    public string? Colour { get; set; }
}

public sealed class MoistureOffsetIfKbdiBelow
{
    public required double Pp { get; set; }
    public required double Kbdi { get; set; }
}

public sealed class FuelClassInfo
{
    public required int Id { get; set; }
    public required string Name { get; set; }
    public required FuelType FuelType { get; set; }
    public double? Lut { get; set; }
    public required FuelTypeOverrides Overrides { get; set; }
    public double? CuringOffset { get; set; }
    public MoistureOffsetIfKbdiBelow? MoistureOffsetIfKbdiBelow { get; set; }
    public GrassState? GrassState { get; set; }
}

public sealed class CellFuelParams
{
    public required FuelType Type { get; set; }
    public required int FuelClass { get; set; }
    public required FuelFamily Family { get; set; }
    public required MoistureFamily MoistureFamily { get; set; }
    public required double SurfaceLoad { get; set; }
    public required double NearSurfaceLoad { get; set; }
    public required double ElevatedLoad { get; set; }
    public required double BarkLoad { get; set; }
    public required double CanopyLoad { get; set; }
    public required double FhsS { get; set; }
    public required double FhsNs { get; set; }
    public required double FhsEl { get; set; }
    public required double BarkHazard { get; set; }
    public required double HNs { get; set; }
    public required double HEl { get; set; }
    public required double HO { get; set; }
    public required double HOEff { get; set; }
    public required double Cover { get; set; }
    public bool? CoverFromChm { get; set; }
    public required double Lai { get; set; }
    public required double Wrf { get; set; }
    public required GrassState GrassState { get; set; }
    public required double GrassWaf { get; set; }
    public required double Curing { get; set; }
    public required bool UnderWoodland { get; set; }
    public required bool WetSubmodel { get; set; }
    public required bool Spotting { get; set; }
    public required BarkClass BarkClass { get; set; }
    public required double TauF { get; set; }
    public required double Receptivity { get; set; }
    public required double CRef { get; set; }
    public required double FaBlendW { get; set; }
    public required double MoistureOffset { get; set; }
    public required int Flags { get; set; }
    public required double TimeSinceFire { get; set; }
    public CellFuelParams Copy() => (CellFuelParams)MemberwiseClone();
}

[Flags]
public enum FuelFlag
{
    WetSubmodel = 1, PostFire = 2, Stringybark = 4, RibbonBark = 8, WetGullyMinority = 16, NoFireRecord = 32,
    UserEdited = 64, InferredVegetation = 128, UnderWoodland = 256, Cliff = 512, Road = 1024, HeavyFuel = 2048,
}

public sealed class FuelHistoryCompact
{
    public required uint[] RecStart { get; set; }
    public required uint[] RecIndex { get; set; }
    public required double[] Tb { get; set; }
    public required byte[] Kind { get; set; }
}

public enum FireHistoryKind { Unknown = 0, Wildfire = 1, PrescribedBurn = 2 }

public class FuelMap
{
    public required GridSpec Grid { get; set; }
    /// <summary><see cref="FuelType"/> values.</summary>
    public required byte[] Type { get; set; }
    public required float[] SurfaceHazard { get; set; }
    public required float[] NearSurfaceHazard { get; set; }
    public required float[] NearSurfaceHeight { get; set; }
    public required float[] ElevatedHazard { get; set; }
    public required float[] ElevatedHeight { get; set; }
    public required float[] BarkHazard { get; set; }
    public required float[] SurfaceLoad { get; set; }
    public required float[] NearSurfaceLoad { get; set; }
    public required float[] ElevatedLoad { get; set; }
    public required float[] BarkLoad { get; set; }
    public required float[] CanopyHeight { get; set; }
    public required float[] CanopyCover { get; set; }
    public required float[] Curing { get; set; }
    public required float[] TimeSinceFire { get; set; }
    public required byte[] LastFireKind { get; set; }
    public required string[] Sources { get; set; }
    public byte[]? FuelClass { get; set; }
    public float[]? Wrf { get; set; }
    public float[]? CanopyLoad { get; set; }
    public float[]? CanopyHeightEff { get; set; }
    public ushort[]? Flags { get; set; }
    public float[]? MoistureOffset { get; set; }
    public byte[]? FireCount30 { get; set; }
    public byte[]? FireCountTfi { get; set; }
    public float[]? BreakWidth { get; set; }
    public FuelMap Copy() => (FuelMap)MemberwiseClone();
}

public sealed class FireHistoryRecord
{
    public required FireHistoryKind Kind { get; set; }
    public required string Label { get; set; }
    public required double StartTime { get; set; }
    public required (double X, double Y)[][] Rings { get; set; }
    public double? EndTime { get; set; }
    public double? Season { get; set; }
    public string? Name { get; set; }
    public double? AreaHa { get; set; }
    public bool? DatesKnown { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public sealed class Incident
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public required string AlertLevel { get; set; }
    public required string Status { get; set; }
    public double? SizeHa { get; set; }
    public required double Updated { get; set; }
    public required LatLon Location { get; set; }
    public (double X, double Y)[][]? Rings { get; set; }
    public string? Description { get; set; }
}

public sealed class VegetationRecord
{
    public required string Formation { get; set; }
    public string? ClassName { get; set; }
    public FuelType? FuelType { get; set; }
    public double? PctId { get; set; }
    public int? FuelClass { get; set; }
    public required (double X, double Y)[][] Rings { get; set; }
}

public sealed class FireBehaviourInput
{
    public required FuelType FuelType { get; set; }
    public required double SurfaceHazard { get; set; }
    public required double NearSurfaceHazard { get; set; }
    public required double NearSurfaceHeight { get; set; }
    public required double ElevatedHazard { get; set; }
    public required double ElevatedHeight { get; set; }
    public required double BarkHazard { get; set; }
    public required double FineFuelLoad { get; set; }
    public required double DeadFuelMoisture { get; set; }
    public required double WindSpeed10 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Curing { get; set; }
    public required double Temperature { get; set; }
    public required double RelativeHumidity { get; set; }
    public required double CanopyCover { get; set; }
    public required double CanopyHeight { get; set; }
    public double? Wrf { get; set; }
    public double? Kbdi { get; set; }
    public bool? WetForest { get; set; }
    public int? FuelClass { get; set; }
    public double? SurfaceLoad { get; set; }
    public double? NearSurfaceLoad { get; set; }
    public double? ElevatedLoad { get; set; }
    public double? BarkLoad { get; set; }
    public double? CanopyLoad { get; set; }
    public double? FuelAvailability { get; set; }
    public double? SlopeDeg { get; set; }
    public GrassState? GrassState { get; set; }
    public bool? UnderWoodland { get; set; }
    public double? CanopyHeightEff { get; set; }
    public FireBehaviourInput Copy() => (FireBehaviourInput)MemberwiseClone();
}

public sealed class SpreadFactors
{
    public required double Base { get; set; }
    public required double Wind { get; set; }
    public required double Moisture { get; set; }
    public required double Fuel { get; set; }
    public required double Slope { get; set; }
    public required double Terrain { get; set; }
    public double? Build { get; set; }
    public double? FireWindShare { get; set; }
    public double? Direction { get; set; }
    public SpreadFactors Copy() => (SpreadFactors)MemberwiseClone();
}

public sealed class FireBehaviourOutput
{
    public required double RosHead { get; set; }
    public required double RosBack { get; set; }
    public required double RosFlank { get; set; }
    public required double LengthBreadth { get; set; }
    public required double FuelConsumed { get; set; }
    public required double Intensity { get; set; }
    public required double FlameHeight { get; set; }
    public required double Phase { get; set; }
    public required double SpottingDistance { get; set; }
    public required SpreadFactors Factors { get; set; }
    public required string Model { get; set; }
    public double? Ros0 { get; set; }
    public double? P2 { get; set; }
    public double? P3 { get; set; }
    public double? MoistureFactor { get; set; }
    public double? FuelAvailability { get; set; }
    public double? Fbi { get; set; }
    public string? Rating { get; set; }
    public bool? Validated { get; set; }
    public FireBehaviourOutput Copy() => (FireBehaviourOutput)MemberwiseClone();
}

public enum IgnitionKind
{
    [Wire("point")] Point,
    [Wire("line")] Line,
    [Wire("area")] Area,
}

public enum IgnitionOrigin
{
    [Wire("observed")] Observed,
    [Wire("spot")] Spot,
    [Wire("backburn")] Backburn,
}

public sealed class Ignition
{
    public required string Id { get; set; }
    public required IgnitionKind Kind { get; set; }
    public required (double X, double Y)[] Points { get; set; }
    public required double Time { get; set; }
    public double? Radius { get; set; }
    public required IgnitionOrigin Origin { get; set; }
    public Ignition Copy() => (Ignition)MemberwiseClone();
}

/// <summary>Union on <c>kind</c>: 'circle' | 'polygon'.</summary>
public abstract class BrushShape
{
    public sealed class Circle : BrushShape
    {
        public required double X { get; set; }
        public required double Y { get; set; }
        public required double Radius { get; set; }
    }

    public sealed class Polygon : BrushShape
    {
        public required (double X, double Y)[] Points { get; set; }
    }
}

/// <summary>Union on <c>kind</c>: <see cref="FuelEdit"/> 'fuel' | <see cref="WindEdit"/> 'wind' | <see cref="WindDirectionEdit"/> 'windDirection'.</summary>
public abstract class ScenarioEdit
{
    public required string Id { get; set; }
    public ScenarioEdit Copy() => (ScenarioEdit)MemberwiseClone();
}

public sealed class FuelEdit : ScenarioEdit
{
    public required BrushShape Shape { get; set; }
    public double? SurfaceHazardDelta { get; set; }
    public double? NearSurfaceHazardDelta { get; set; }
    public double? ElevatedHazardDelta { get; set; }
    public double? BarkHazardDelta { get; set; }
    public double? ElevatedHeight { get; set; }
    public FuelType? SetType { get; set; }
    public double? SetTimeSinceFire { get; set; }
    public double? MoistureDelta { get; set; }
}

public sealed class WindEdit : ScenarioEdit
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Radius { get; set; }
    public required double Speed { get; set; }
    public required double Dir { get; set; }
    public required double Time { get; set; }
}

public sealed class WindDirectionEdit : ScenarioEdit
{
    public required double Dir { get; set; }
    public required double Time { get; set; }
    public double? MadeAt { get; set; }
}

public enum DesktopDetailLevel
{
    [Wire("finer")] Finer,
    [Wire("finest")] Finest,
}

public enum QualityTier
{
    [Wire("fast")] Fast,
    [Wire("standard")] Standard,
    [Wire("high")] High,
}

/// <summary><c>'auto' | QualityTier</c>.</summary>
public enum TierRequest
{
    [Wire("auto")] Auto,
    [Wire("fast")] Fast,
    [Wire("standard")] Standard,
    [Wire("high")] High,
}

public sealed class SimOptions
{
    public required double Seed { get; set; }
    public required double FireCellSize { get; set; }
    public required double AtmosCellSize { get; set; }
    public required int AtmosLevels { get; set; }
    public required double AtmosTop { get; set; }
    public required double Coupling { get; set; }
    public required bool Embers { get; set; }
    public required int MaxEmbers { get; set; }
    public required bool MountainPhenomena { get; set; }
    public required double SnapshotInterval { get; set; }
    public double? MaxStepS { get; set; }
    public TierRequest? Tier { get; set; }
    public double? AtmosDz1 { get; set; }
    public DesktopDetailLevel? DesktopDetail { get; set; }
    public SimOptions Copy() => (SimOptions)MemberwiseClone();

    /// <summary>DEFAULT_SIM_OPTIONS (a new object at each call).</summary>
    public static SimOptions Default() => new()
    {
        Seed = 1, FireCellSize = 30, AtmosCellSize = 200, AtmosLevels = 20, AtmosTop = 3000, AtmosDz1 = 30, Tier = TierRequest.Auto,
        Coupling = 1, Embers = true, MaxEmbers = 4000, MountainPhenomena = true, SnapshotInterval = 60, MaxStepS = 0,
    };
}

public sealed class TerrainHiRes
{
    public required GridSpec Grid { get; set; }
    public required float[] Elevation { get; set; }
}

public sealed class ScenarioData
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required LatLon Origin { get; set; }
    public required double Extent { get; set; }
    public required Terrain Terrain { get; set; }
    public required FuelMap Fuel { get; set; }
    public required WeatherSeries Weather { get; set; }
    public required double StartTime { get; set; }
    public required double Duration { get; set; }
    public required Ignition[] Ignitions { get; set; }
    public required ScenarioEdit[] Edits { get; set; }
    public required SimOptions Options { get; set; }
    public TerrainHiRes? TerrainHiRes { get; set; }
    public FuelHistoryCompact? FuelHistory { get; set; }
    public FireHistoryRecord[]? ActiveFires { get; set; }
    public ContextLayers? Context { get; set; }
    public DatasetRecord[]? Datasets { get; set; }
    public DatasetSummary? DatasetSummary { get; set; }
    public ScenarioData Copy() => (ScenarioData)MemberwiseClone();
}

public enum BurnState { Unburnt = 0, Burning = 1, BurntOut = 2, NonFlammable = 3 }

public enum SpreadDriver
{
    None = 0, Wind = 1, Slope = 2, WindAndSlope = 3, Fuel = 4, DryFuel = 5, Spotting = 6, LateralVorticity = 7, Eruptive = 8,
    FireInducedWind = 9, Backing = 10, Junction = 11,
}

public sealed class FireField
{
    public required GridSpec Grid { get; set; }
    public required float[] ArrivalTime { get; set; }
    public required byte[] BurnState { get; set; }
    public required float[] Ros { get; set; }
    public required float[] Intensity { get; set; }
    public required float[] FlameHeight { get; set; }
    public required float[] SpreadDir { get; set; }
    public required byte[] Driver { get; set; }
    public required byte[] Phase { get; set; }
    public FireField Copy() => (FireField)MemberwiseClone();
}

public sealed class EmberParticles
{
    public required int Count { get; set; }
    public required float[] Data { get; set; }
}

public enum EmberClass
{
    [Wire("flake")] Flake,
    [Wire("ribbon")] Ribbon,
    [Wire("leaf")] Leaf,
    [Wire("twig")] Twig,
    [Wire("heavy")] Heavy,
}

public sealed class SpotFire
{
    public required int Id { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Time { get; set; }
    public required double Distance { get; set; }
    public required double Travel { get; set; }
    public EmberClass? EmberClass { get; set; }
    public double? MaxHeightAGL { get; set; }
    public double? FlightTime { get; set; }
    public double? LandingMoisture { get; set; }
    public double? PIgnite { get; set; }
    public double? SourceX { get; set; }
    public double? SourceY { get; set; }
    public bool? LeeEddy { get; set; }
    public double? RidgeDrop { get; set; }
    public SpotFire Copy() => (SpotFire)MemberwiseClone();
}

public enum AirLayout
{
    [Wire("flat")] Flat,
    [Wire("terrain-following")] TerrainFollowing,
}

public enum AtmosphereViewKind
{
    [Wire("prognostic")] Prognostic,
    [Wire("diagnosed")] Diagnosed,
}

public sealed class AtmosphereView
{
    public required GridSpec Grid { get; set; }
    public required int Nz { get; set; }
    public required float[] Levels { get; set; }
    public required float[] TerrainHeight { get; set; }
    public AirLayout? Layout { get; set; }
    public AtmosphereViewKind? Kind { get; set; }
    public double? TopM { get; set; }
    public double? BaseM { get; set; }
    public double? Time { get; set; }
    public required float[] SurfaceU { get; set; }
    public required float[] SurfaceV { get; set; }
    public required float[] U { get; set; }
    public required float[] V { get; set; }
    public required float[] W { get; set; }
    public required float[] ThetaAnomaly { get; set; }
    public required float[] Smoke { get; set; }
    public AtmosphereView Copy() => (AtmosphereView)MemberwiseClone();
}

public enum InsightSeverity
{
    [Wire("info")] Info,
    [Wire("watch")] Watch,
    [Wire("danger")] Danger,
}

public enum InsightKind
{
    [Wire("upslope-run")] UpslopeRun,
    [Wire("downslope-backing")] DownslopeBacking,
    [Wire("gully-chimney")] GullyChimney,
    [Wire("eruptive-slope")] EruptiveSlope,
    [Wire("ridge-crest")] RidgeCrest,
    [Wire("lee-slope-eddy")] LeeSlopeEddy,
    [Wire("vorticity-lateral-spread")] VorticityLateralSpread,
    [Wire("saddle-channelling")] SaddleChannelling,
    [Wire("valley-channelling")] ValleyChannelling,
    [Wire("ridge-speed-up")] RidgeSpeedUp,
    [Wire("spotting")] Spotting,
    [Wire("spot-fire")] SpotFire,
    [Wire("mass-spotting")] MassSpotting,
    [Wire("junction-zone")] JunctionZone,
    [Wire("wind-change")] WindChange,
    [Wire("dead-man-zone")] DeadManZone,
    [Wire("plume-dominated")] PlumeDominated,
    [Wire("pyroconvection-risk")] PyroconvectionRisk,
    [Wire("fire-induced-wind")] FireInducedWind,
    [Wire("anabatic-wind")] AnabaticWind,
    [Wire("katabatic-wind")] KatabaticWind,
    [Wire("thermal-belt")] ThermalBelt,
    [Wire("inversion-break")] InversionBreak,
    [Wire("aspect-dry-fuel")] AspectDryFuel,
    [Wire("moist-gully")] MoistGully,
    [Wire("heavy-fuel")] HeavyFuel,
    [Wire("recent-burn")] RecentBurn,
    [Wire("crown-fire")] CrownFire,
    [Wire("high-drought")] HighDrought,
    [Wire("night-slowdown")] NightSlowdown,
    [Wire("afternoon-peak")] AfternoonPeak,
    [Wire("fuel-break-breached")] FuelBreakBreached,
    [Wire("rolling-debris")] RollingDebris,
    [Wire("general")] General,
}

public enum InsightConfidence
{
    [Wire("physics")] Physics,
    [Wire("rule-of-thumb")] RuleOfThumb,
    [Wire("model-estimate")] ModelEstimate,
    [Wire("sub-grid")] SubGrid,
}

public sealed class InsightFactor
{
    public required string Label { get; set; }
    public required string Value { get; set; }
    public string? Effect { get; set; }
}

public sealed class Insight
{
    public required string Id { get; set; }
    public required InsightKind Kind { get; set; }
    public required InsightSeverity Severity { get; set; }
    public required double Time { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public string? Safety { get; set; }
    public required InsightFactor[] Factors { get; set; }
    public string? Source { get; set; }
    public InsightConfidence? Confidence { get; set; }
    public string[]? ShowLayers { get; set; }
    public string? Key { get; set; }
    public Insight Copy() => (Insight)MemberwiseClone();
}

public sealed class CellExplanation
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Elevation { get; set; }
    public required double SlopeDeg { get; set; }
    public required double AspectDeg { get; set; }
    public required Landform Landform { get; set; }
    public required FuelType FuelType { get; set; }
    public required string FuelSummary { get; set; }
    public required double DeadFuelMoisture { get; set; }
    public required double TimeSinceFire { get; set; }
    public required double WindSpeed10 { get; set; }
    public required double WindDir10 { get; set; }
    public required double ArrivalTime { get; set; }
    public required double Ros { get; set; }
    public required double Intensity { get; set; }
    public required double FlameHeight { get; set; }
    public required SpreadDriver Driver { get; set; }
    public required SpreadFactors Factors { get; set; }
    public required string[] Narrative { get; set; }
}

public sealed class SimStats
{
    public required double Time { get; set; }
    public required double BurntAreaHa { get; set; }
    public required int BurningCells { get; set; }
    public required double PerimeterKm { get; set; }
    public required double MaxRos { get; set; }
    public required double MaxIntensity { get; set; }
    public required double HeadDir { get; set; }
    public required double HeadRos { get; set; }
    public required int ActiveEmbers { get; set; }
    public required int SpotFires { get; set; }
    public required int EmbersLeftDomain { get; set; }
    public required double ConvectiveNumber { get; set; }
    public required WeatherHour Weather { get; set; }
    public required double DeadFuelMoistureMean { get; set; }
    public required double Ffdi { get; set; }
    public required string FireDangerRating { get; set; }
    public required double MsPerSimMinute { get; set; }
    public SimStats Copy() => (SimStats)MemberwiseClone();
}

public sealed class FireWindRaster
{
    public required GridSpec Grid { get; set; }
    public required short[] U { get; set; }
    public required short[] V { get; set; }
    public required int Block { get; set; }
    public required double Time { get; set; }
}

public sealed class SimSnapshot
{
    public required double Time { get; set; }
    public required FireField Fire { get; set; }
    public required float[] Moisture { get; set; }
    public AtmosphereView? Atmosphere { get; set; }
    public required EmberParticles Embers { get; set; }
    public required SpotFire[] SpotFires { get; set; }
    public required SimStats Stats { get; set; }
    public required Insight[] Insights { get; set; }
    /// <summary>Insertion order is kept, as in the TypeScript object (the codec writes it in this order).</summary>
    public OrderedDictionary<string, float[]>? Layers { get; set; }
    public FireWindRaster? FireWind { get; set; }
    public EngineInfo? Engine { get; set; }
    public SimSnapshot Copy() => (SimSnapshot)MemberwiseClone();
}
