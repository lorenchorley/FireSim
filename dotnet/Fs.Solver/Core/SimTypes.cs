// src/core/simTypes.ts: the types the solver modules exchange, and the engine information of a snapshot.
using Fs.Solver.Terrain;

namespace Fs.Solver.Core;

public sealed class CrestInfo
{
    public required double D { get; set; }
    public required double ZCrest { get; set; }
    public required double Relief { get; set; }
    public required int KCrest { get; set; }
}

public class TerrainFeatures
{
    public required float[] FlowAcc { get; set; }
    public required byte[] Drainage { get; set; }
    public required float[] Trench { get; set; }
    public required float[] GullyAxis { get; set; }
    public required int[] GullyBase { get; set; }
    public required byte[] Saddle { get; set; }
    public required byte[] Ridge { get; set; }
    public required byte[] Cliff { get; set; }
    public float[]? Rock { get; set; }
    public byte[]? Chute { get; set; }
    public required byte[] NarrowValley { get; set; }
    public required float[] Slope30 { get; set; }
    public required float[] ValleyDrop { get; set; }
    public required float[] CrestRise { get; set; }
    public required float[] CrestDist { get; set; }
    /// <summary>The method <c>crest(k, windFromDeg)</c>.</summary>
    public required Func<int, double, CrestInfo?> Crest { get; set; }
}

public sealed class StableNightInput
{
    public required double Time { get; set; }
    public required double SunElevation { get; set; }
    public required double HoursSinceSunrise { get; set; }
    public required double U10 { get; set; }
    public required double CloudPct { get; set; }
    public required double Rain24 { get; set; }
    public double? BreakEta { get; set; }
}

public sealed class StableNightState
{
    public required double DTheta { get; set; }
    public required double DThetaAtSunrise { get; set; }
    [WireNull] public double? TSunrise { get; set; }
    public required double DThetaMax { get; set; }
    public required double HInv { get; set; }
    public required double Gate { get; set; }
    [WireNull] public double? TBreak { get; set; }
    public required double Sn { get; set; }
    public StableNightState Copy() => (StableNightState)MemberwiseClone();
}

public sealed class MoistureContext
{
    public required double Time { get; set; }
    public required double LmstHour { get; set; }
    public required int Month { get; set; }
    public required double SunElevation { get; set; }
    public required double CloudFrac { get; set; }
    public required float[] U10 { get; set; }
    public float[]? AirT { get; set; }
    public required byte[] Burnt { get; set; }
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public required StableNightState Night { get; set; }
}

public class FireWindContext
{
    public required float[] Sep { get; set; }
    public required float[] FrontDist { get; set; }
    public required double FirePowerW { get; set; }
    public required double PlumeTopAGL { get; set; }
    public required bool SlopeFlowOn { get; set; }
    public required double Time { get; set; }
}

public sealed class Inversion
{
    public required bool Present { get; set; }
    public required double DTheta { get; set; }
    public required double TopASL { get; set; }
    public required double MixedLayerTopAGL { get; set; }
    [WireNull] public double? BreakEta { get; set; }
}

public sealed class AtmosDiagnostics
{
    public required bool SpunUp { get; set; }
    public required bool Synthetic { get; set; }
    public required UpperAirSource UpperAirSource { get; set; }
    public required Inversion Inversion { get; set; }
    [WireNull] public double? CHaines { get; set; }
    [WireNull] public double? Pft { get; set; }
    public required double FrH { get; set; }
    public required double NSquared { get; set; }
    public required double PlumeTopASL { get; set; }
    public required double PlumeLclASL { get; set; }
    public required double FirePowerMW { get; set; }
    public required double MaxUpdraft { get; set; }
    public required double URidgeMedian { get; set; }
    public required float[] FireInfluence { get; set; }
    public required float[] HeatFlux { get; set; }
    public required float[] SlopeFlow { get; set; }
    public required double Kappa { get; set; }
}

/// <summary><c>AtmosphereLike</c>. A checkpoint is opaque (<c>unknown</c>).</summary>
public interface IAtmosphereLike
{
    void SetAmbient(WeatherHour a, WeatherHour b);
    void SetTime(double t);
    void SetSurfaceHeating(InsolationResult sun, WeatherHour w, double kbdi, StableNightState night);
    void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare);
    void Step(double dt);
    double MaxStableDt();
    void Sample(double x, double y, double zAGL, float[] @out);
    void SampleTurb(double x, double y, double zAGL, float[] @out);
    void SurfaceWindForFire(GridSpec fireGrid, float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, float[] outRidge, FireWindContext ctx);
    void AirAt(GridSpec fireGrid, float[] outT, float[] outRho);
    AtmosphereView View();
    AtmosDiagnostics Diagnostics();
    bool SpunUp { get; }
    object Checkpoint();
    void Restore(object c);
}

public sealed class SpreadEnvironment
{
    public required float[] WindU { get; set; }
    public required float[] WindV { get; set; }
    public required float[] WindBgU { get; set; }
    public required float[] WindBgV { get; set; }
    public required float[] FireIndU { get; set; }
    public required float[] FireIndV { get; set; }
    public required float[] URidge { get; set; }
    public required float[] Moisture { get; set; }
    public required float[] Availability { get; set; }
    public required float[] FuelTempC { get; set; }
    public required float[] AirT { get; set; }
    public required float[] AirRho { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required WeatherHour Weather { get; set; }
    public required double Time { get; set; }
    public required double SunElevation { get; set; }
    public required double LmstHour { get; set; }
    public required double CloudFrac { get; set; }
    public required bool MountainPhenomena { get; set; }
    public required bool PyrogenicOn { get; set; }
    public required double Coupling { get; set; }
}

public sealed class DebrisPath
{
    public required float[] Path { get; set; }
    public required double T { get; set; }
}

public sealed class FireAux
{
    public required float[] Vls { get; set; }
    public required byte[] VlsActive { get; set; }
    public required float[] Sep { get; set; }
    public required float[] Attach { get; set; }
    public required float[] Junction { get; set; }
    public required float[] Build { get; set; }
    public required float[] HeatFlux { get; set; }
    public required float[] FrontDist { get; set; }
    public required float[] Nc { get; set; }
    public required float[] Cfb { get; set; }
    public required float[] Direction { get; set; }
    public required List<DebrisPath> Debris { get; set; }
    public required int[] Front { get; set; }
    public required float[] FrontNormalX { get; set; }
    public required float[] FrontNormalY { get; set; }
    public required int HeadIndex { get; set; }
    public required bool LeftDomain { get; set; }
}

public sealed class CellEvaluation
{
    public required double Ros { get; set; }
    public required double RH { get; set; }
    public required double RB { get; set; }
    public required double RF { get; set; }
    public required double HeadDir { get; set; }
    public required double Lb { get; set; }
    public required double Intensity { get; set; }
    public required double FlameHeight { get; set; }
    public required double Phase { get; set; }
    public required SpreadFactors Factors { get; set; }
    public required SpreadDriver Driver { get; set; }
    public required bool Validated { get; set; }
}

public sealed class LandingInfo
{
    public required double Moisture { get; set; }
    public required FuelType FuelType { get; set; }
    public required bool Burnable { get; set; }
    public required bool Burnt { get; set; }
    public required double FuelTempC { get; set; }
    public required double SurfaceHazard { get; set; }
    public required double NearSurfaceHazard { get; set; }
    public required FuelFamily Family { get; set; }
    public required double Curing { get; set; }
    public required double BedWindMs { get; set; }
    public required double DistToFront { get; set; }
    public required double FrontDirX { get; set; }
    public required double FrontDirY { get; set; }
    public required double RosLocal { get; set; }
    public LandingInfo Copy() => (LandingInfo)MemberwiseClone();
}

public enum LandingState
{
    [Wire("flaming")] Flaming,
    [Wire("glowing")] Glowing,
    [Wire("reflamed")] Reflamed,
    [Wire("holdover")] Holdover,
}

public enum SourceClass
{
    [Wire("ridge")] Ridge,
    [Wire("windward")] Windward,
    [Wire("leeward")] Leeward,
    [Wire("valley")] Valley,
}

public sealed class SpotProvenance
{
    public required int SourceCell { get; set; }
    public required EmberClass EmberClass { get; set; }
    public required double EmitTime { get; set; }
    public required double MaxHeightAGL { get; set; }
    public required double FlightTime { get; set; }
    public required double Distance { get; set; }
    public required (double U, double V) MeanWindAloft { get; set; }
    public required LandingState LandingState { get; set; }
    public required double LandingMoisture { get; set; }
    public required double PIgnite { get; set; }
    public required double LandingSlope { get; set; }
    public required double LandingAspect { get; set; }
    public required bool LeeEddy { get; set; }
    public required double RidgeDrop { get; set; }
    public required double ConvectiveNumber { get; set; }
    public required SourceClass SourceClass { get; set; }
}

public sealed class EmberStats
{
    public required int Active { get; set; }
    public required int LeftDomain { get; set; }
    public required double Landings10min { get; set; }
    public required int Ignitions10min { get; set; }
    public required double ShortRange10min { get; set; }
    public required double MaxIgnitableDistance10min { get; set; }
    public required float[] BeyondEdgeHistogram { get; set; }
    public required double IgnitionCapableShare { get; set; }
    public EmberStats Copy() => (EmberStats)MemberwiseClone();
}

public sealed class SimWindChange
{
    public required string Id { get; set; }
    public required double Time { get; set; }
    public required double FromDir { get; set; }
    public required double ToDir { get; set; }
    public required double PreSpeed { get; set; }
    public required double PostSpeed { get; set; }
}

public sealed class SimStateView
{
    public required double Time { get; set; }
    public required Terrain Terrain { get; set; }
    public required TerrainDerived Derived { get; set; }
    public required TerrainFeatures Features { get; set; }
    public required FuelMap Fuel { get; set; }
    public required FireField Fire { get; set; }
    public required FireAux Aux { get; set; }
    public required float[] Moisture { get; set; }
    public required float[] MoistureAfdrs { get; set; }
    public required float[] MoistureAnomaly { get; set; }
    public required float[] Availability { get; set; }
    public required float[] WindU { get; set; }
    public required float[] WindV { get; set; }
    public required float[] WindBgU { get; set; }
    public required float[] WindBgV { get; set; }
    public required float[] FireIndU { get; set; }
    public required float[] FireIndV { get; set; }
    public required float[] URidge { get; set; }
    public required float[] SurfaceHeatFlux { get; set; }
    public required float[] SlopeFlowS { get; set; }
    public required float[] AirT { get; set; }
    public required float[] AirRH { get; set; }
    public required WeatherHour Weather { get; set; }
    public required WeatherSeries Series { get; set; }
    public double? WindOverrideFromMs { get; set; }
    public IReadOnlyList<SimWindChange>? WindUserChanges { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required double SunElevation { get; set; }
    public required double LmstHour { get; set; }
    public required double CloudFrac { get; set; }
    public required StableNightState Night { get; set; }
    public required List<SpotFire> SpotFires { get; set; }
    public required EmberStats EmberStats { get; set; }
    public required AtmosDiagnostics AtmosDiag { get; set; }
    public AtmosphereView? Atmosphere { get; set; }
    public required QualityTier Tier { get; set; }
    public required double Coupling { get; set; }
    /// <summary>The method <c>factorsAt(k)</c>.</summary>
    public required Func<int, SpreadFactors> FactorsAt { get; set; }
    /// <summary>The method <c>evaluateCell(k)</c>.</summary>
    public required Func<int, CellEvaluation> EvaluateCell { get; set; }
    /// <summary>
    /// Not in the TypeScript. For a fire without a burning cell: the cell from which the edge can go on fastest, and that speed (m/s);
    /// −1 and 0 when the fire has stopped. Null: the head fire keeps its last speed, as in the TypeScript.
    /// </summary>
    public Func<(int Cell, double Ros)>? HeadOnceNothingBurns { get; set; }
}

public enum TierCause
{
    [Wire("requested")] Requested,
    [Wire("auto-tune")] AutoTune,
    [Wire("auto-pending")] AutoPending,
    [Wire("auto-default")] AutoDefault,
    [Wire("changed")] Changed,
}

public sealed class EngineAutoTune
{
    public required double StepMs { get; set; }
    public required double PredictedS { get; set; }
    public required double BudgetS { get; set; }
    public required QualityTier Chosen { get; set; }
    public required int Steps { get; set; }
    public int? WarmupSteps { get; set; }
    public double? WarmupMeanMs { get; set; }
}

public sealed class EngineInfo
{
    public bool? Mock { get; set; }
    public required QualityTier Tier { get; set; }
    public required TierRequest TierRequested { get; set; }
    public required TierCause TierCause { get; set; }
    public required string TierReason { get; set; }
    [WireNull] public EngineAutoTune? AutoTune { get; set; }
    [WireNull] public double? TierChangedAt { get; set; }
    public required EngineAtmosphereInfo Atmosphere { get; set; }
    public required EngineFireInfo Fire { get; set; }
    public required EngineEmberInfo Embers { get; set; }
    public required EngineCadenceInfo Cadence { get; set; }
    public required EngineRunInfo Run { get; set; }
    public required EngineModelsInfo Models { get; set; }
    public EngineMemoryInfo? Memory { get; set; }
    public EnginePerfInfo? Perf { get; set; }
}

public enum AtmosphereEngineKind
{
    [Wire("3d")] ThreeD,
    [Wire("diagnostic")] Diagnostic,
}

public sealed class EngineAtmosphereInfo
{
    public required AtmosphereEngineKind Kind { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required int Nz { get; set; }
    public required double DxM { get; set; }
    public required double DzFirstM { get; set; }
    public required double TopM { get; set; }
    public required double Stretch { get; set; }
    [WireNull] public double? CurrentStepS { get; set; }
    [WireNull] public double? MeanStepMs { get; set; }
    public required bool SpunUp { get; set; }
    public required UpperAirSource UpperAir { get; set; }
    public required bool ViewDecimated { get; set; }
}

public sealed class EngineFireInfo
{
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required double CellM { get; set; }
    [WireNull] public double? CurrentSubStepS { get; set; }
    public required double MaxSpreadRate { get; set; }
    public required double ForestHeadCapMs { get; set; }
    public required (double Min, double Max) ValidSlopeDeg { get; set; }
}

public sealed class EngineEmberInfo
{
    public required bool On { get; set; }
    public required int Active { get; set; }
    public required int Max { get; set; }
    [WireNull] public double? StepS { get; set; }
    public required double SubStepMinS { get; set; }
    public required double SubStepMaxS { get; set; }
    public required EmberClass[] Classes { get; set; }
}

public sealed class EngineCadenceInfo
{
    public required double DisplayStepS { get; set; }
    public required double SolverMaxStepS { get; set; }
    public required double SolverBoundS { get; set; }
    public required double SolverFloorS { get; set; }
    public required double MoistureUpdateS { get; set; }
    public required double DetectorsS { get; set; }
    public required double CheckpointS { get; set; }
    public required int CheckpointRing { get; set; }
    public required double WeatherStampS { get; set; }
    /// <summary>Always "linear".</summary>
    public required string WeatherInterpolation { get; set; }
}

public sealed class EngineRunInfo
{
    public required double Seed { get; set; }
    public required bool Deterministic { get; set; }
    [WireNull] public double? SimSecondsPerWallSecond { get; set; }
    public required int Steps { get; set; }
    [WireNull] public double? MeanStepMs { get; set; }
    public required int Checkpoints { get; set; }
    public required double CheckpointBytes { get; set; }
    public required double SpinUpS { get; set; }
}

public sealed class SpreadModelUse
{
    public required FuelFamily Family { get; set; }
    public required string Model { get; set; }
    public required int Cells { get; set; }
    public required double Share { get; set; }
}

public enum HeathModel
{
    [Wire("refit2024")] Refit2024,
    [Wire("v1")] V1,
}

public sealed class EngineModelsInfo
{
    public required SpreadModelUse[] Spread { get; set; }
    public required double Coupling { get; set; }
    public required bool MountainPhenomena { get; set; }
    public required bool EmbersOn { get; set; }
    public required bool Pyrogenic { get; set; }
    public required HeathModel HeathModel { get; set; }
}

public sealed class MemoryPart
{
    public required string Name { get; set; }
    public required double Bytes { get; set; }
}

public sealed class EngineMemoryInfo
{
    public required double MeasuredAt { get; set; }
    public required MemoryPart[] Parts { get; set; }
    public required double TotalBytes { get; set; }
}

public enum PerfModuleId
{
    [Wire("air")] Air,
    [Wire("fire")] Fire,
    [Wire("coupling")] Coupling,
    [Wire("embers")] Embers,
    [Wire("moisture")] Moisture,
    [Wire("detectors")] Detectors,
    [Wire("picture")] Picture,
    [Wire("checkpoints")] Checkpoints,
    [Wire("other")] Other,
}

public sealed class PerfModuleShare
{
    public required PerfModuleId Id { get; set; }
    [WireNull] public double? Ms { get; set; }
    [WireNull] public double? Share { get; set; }
    [WireNull] public double? Share10 { get; set; }
}

public sealed class PerfSpeed
{
    [WireNull] public double? S10 { get; set; }
    [WireNull] public double? S60 { get; set; }
    [WireNull] public double? Mean { get; set; }
    [WireNull] public double? Best10 { get; set; }
    [WireNull] public double? Worst10 { get; set; }
}

public sealed class PerfStep
{
    [WireNull] public double? NowS { get; set; }
    [WireNull] public double? MinS { get; set; }
    [WireNull] public double? MeanS { get; set; }
    [WireNull] public double? MaxS { get; set; }
    [WireNull] public double? MedianMs { get; set; }
    [WireNull] public double? P95Ms { get; set; }
    [WireNull] public double? MaxMs { get; set; }
    public required int Over100 { get; set; }
    public required int Over250 { get; set; }
}

public sealed class PerfLimitedBy
{
    public required double CflH { get; set; }
    public required double CflV { get; set; }
    public required double Cap { get; set; }
    public required double User { get; set; }
}

public sealed class PerfStepQuality
{
    [WireNull] public PerfLimitedBy? LimitedBy { get; set; }
    [WireNull] public double? MaxWindH { get; set; }
    [WireNull] public double? MaxWindV { get; set; }
    [WireNull] public double? ProjectionCorrections { get; set; }
    [WireNull] public double? SpinUpWallS { get; set; }
    [WireNull] public double? FireSubSteps { get; set; }
    [WireNull] public double? BurningCells { get; set; }
}

public enum PerfEventKind
{
    [Wire("tier")] Tier,
    [Wire("long-steps")] LongSteps,
    [Wire("rewind")] Rewind,
    [Wire("restore")] Restore,
}

public sealed class PerfEvent
{
    public required int Seq { get; set; }
    public required PerfEventKind Kind { get; set; }
    public required double SimS { get; set; }
    public required double WallMs { get; set; }
    public required string Text { get; set; }
}

public sealed class PerfDuty
{
    [WireNull] public double? S10 { get; set; }
    [WireNull] public double? S60 { get; set; }
}

public sealed class PerfEmbers
{
    public required int Spawned { get; set; }
    public required int Landed { get; set; }
}

public sealed class PerfReruns
{
    public required int Rewinds { get; set; }
    public required double RecomputedS { get; set; }
    public required int TierSwitches { get; set; }
    public required int Restores { get; set; }
}

public sealed class EnginePerfInfo
{
    public required PerfSpeed Speed { get; set; }
    public required double?[] History { get; set; }
    public required PerfStep Step { get; set; }
    public required PerfDuty Duty { get; set; }
    public required PerfModuleShare[] Modules { get; set; }
    public required PerfStepQuality Quality { get; set; }
    [WireNull] public PerfEmbers? Embers { get; set; }
    public required PerfReruns Reruns { get; set; }
    public required PerfEvent[] Events { get; set; }
}
