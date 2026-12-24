// What a run gives back to the screens. From the "simulation state and outputs" part of src/core/types.ts and src/core/simTypes.ts.
using System.Text.Json.Serialization;

namespace Fs.App.Contracts;

public enum BurnState : byte { Unburnt, Burning, BurntOut, NonFlammable }

public enum SpreadDriver : byte { None, Wind, Slope, WindAndSlope, Fuel, DryFuel, Spotting, LateralVorticity, Eruptive, FireInducedWind, Backing, Junction }

public sealed class FireField
{
    public required GridSpec Grid { get; init; }
    public required float[] ArrivalTime { get; init; }
    public required byte[] BurnState { get; init; }
    public required float[] Ros { get; init; }
    public required float[] Intensity { get; init; }
    public required float[] FlameHeight { get; init; }
    public required float[] SpreadDir { get; init; }
    public required byte[] Driver { get; init; }
    public required byte[] Phase { get; init; }
}

public sealed record EmberParticles(int Count, float[] Data);

public sealed record SpotFire(int Id, double X, double Y, double Time, double Distance, double Travel);

public sealed class AtmosphereView
{
    public required GridSpec Grid { get; init; }
    public int Nz { get; init; }
    public required float[] Levels { get; init; }
    public required float[] TerrainHeight { get; init; }
    public string? Layout { get; init; }
    public string? Kind { get; init; }
    public double? TopM { get; init; }
    public double? BaseM { get; init; }
    public double? Time { get; init; }
    public required float[] SurfaceU { get; init; }
    public required float[] SurfaceV { get; init; }
    public required float[] U { get; init; }
    public required float[] V { get; init; }
    public required float[] W { get; init; }
    public required float[] ThetaAnomaly { get; init; }
    public required float[] Smoke { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<InsightSeverity>))]
public enum InsightSeverity
{
    [JsonStringEnumMemberName("info")] Info,
    [JsonStringEnumMemberName("watch")] Watch,
    [JsonStringEnumMemberName("danger")] Danger,
}

public sealed record InsightFactor(string Label, string Value, string? Effect = null);

/// <summary>Kind is one of the InsightKind words of the TypeScript, such as "wind-change".</summary>
public sealed record Insight
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public InsightSeverity Severity { get; init; }
    public double Time { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public string? Safety { get; init; }
    public IReadOnlyList<InsightFactor> Factors { get; init; } = [];
    public string? Source { get; init; }
    public string? Confidence { get; init; }
    public string? Key { get; init; }
}

public sealed record SimStats
{
    public double Time { get; init; }
    public double BurntAreaHa { get; init; }
    public int BurningCells { get; init; }
    public double PerimeterKm { get; init; }
    public double MaxRos { get; init; }
    public double MaxIntensity { get; init; }
    public double HeadDir { get; init; }
    public double HeadRos { get; init; }
    public int ActiveEmbers { get; init; }
    public int SpotFires { get; init; }
    public int EmbersLeftDomain { get; init; }
    public double ConvectiveNumber { get; init; }
    public required WeatherHour Weather { get; init; }
    public double DeadFuelMoistureMean { get; init; }
    public double Ffdi { get; init; }
    public string FireDangerRating { get; init; } = "";
    public double MsPerSimMinute { get; init; }
}

public sealed record SimSnapshot
{
    public double Time { get; init; }
    public required FireField Fire { get; init; }
    public required float[] Moisture { get; init; }
    public AtmosphereView? Atmosphere { get; init; }
    public required EmberParticles Embers { get; init; }
    public IReadOnlyList<SpotFire> SpotFires { get; init; } = [];
    public required SimStats Stats { get; init; }
    public IReadOnlyList<Insight> Insights { get; init; } = [];
    public EngineInfo? Engine { get; init; }
}

public sealed record EngineAtmosphereInfo(string Kind, int Nx, int Ny, int Nz, double DxM, double DzFirstM, double TopM, double Stretch, double? CurrentStepS, double? MeanStepMs, bool SpunUp, string UpperAir, bool ViewDecimated);

public sealed record EngineFireInfo(int Nx, int Ny, double CellM, double? CurrentSubStepS, double MaxSpreadRate, double ForestHeadCapMs, double[] ValidSlopeDeg);

public sealed record EngineEmberInfo(bool On, int Active, int Max, double? StepS, double SubStepMinS, double SubStepMaxS, IReadOnlyList<string> Classes);

public sealed record EngineCadenceInfo(double DisplayStepS, double SolverMaxStepS, double SolverBoundS, double SolverFloorS, double MoistureUpdateS, double DetectorsS, double CheckpointS, int CheckpointRing, double WeatherStampS, string WeatherInterpolation);

public sealed record EngineRunInfo(double Seed, bool Deterministic, double? SimSecondsPerWallSecond, int Steps, double? MeanStepMs, int Checkpoints, double CheckpointBytes, double SpinUpS);

public sealed record EngineModelInfo(IReadOnlyList<string> Spread, double Coupling, bool MountainPhenomena, bool EmbersOn, bool Pyrogenic, string HeathModel);

/// <summary>What the engine says about itself (the "Simulation debug statistics" screen).</summary>
public sealed record EngineInfo
{
    public bool Mock { get; init; }
    public QualityTier Tier { get; init; }
    public string TierRequested { get; init; } = "auto";
    public string TierCause { get; init; } = "";
    public string TierReason { get; init; } = "";
    public required EngineAtmosphereInfo Atmosphere { get; init; }
    public required EngineFireInfo Fire { get; init; }
    public required EngineEmberInfo Embers { get; init; }
    public required EngineCadenceInfo Cadence { get; init; }
    public required EngineRunInfo Run { get; init; }
    public required EngineModelInfo Models { get; init; }
}

public sealed record CellExplanation
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Elevation { get; init; }
    public double SlopeDeg { get; init; }
    public double AspectDeg { get; init; }
    public Landform Landform { get; init; }
    public FuelType FuelType { get; init; }
    public string FuelSummary { get; init; } = "";
    public double DeadFuelMoisture { get; init; }
    public double TimeSinceFire { get; init; }
    public double WindSpeed10 { get; init; }
    public double WindDir10 { get; init; }
    public double ArrivalTime { get; init; }
    public double Ros { get; init; }
    public double Intensity { get; init; }
    public double FlameHeight { get; init; }
    public SpreadDriver Driver { get; init; }
    public required SpreadFactors Factors { get; init; }
    public IReadOnlyList<string> Narrative { get; init; } = [];
}

public sealed record SpreadFactors(double Base, double Wind, double Moisture, double Fuel, double Slope, double Terrain);
