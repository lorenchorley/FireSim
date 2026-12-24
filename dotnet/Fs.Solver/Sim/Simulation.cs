// src/sim/simulation.ts: the coupled simulation (one class, one lane).
// Fs.Solver does not reference Fs.Explain: the insight engine comes in as an IExplainEngine (SimulationOptions.ExplainFactory).
using Fs.Solver.Embers;
using Fs.Solver.Terrain;

namespace Fs.Solver.Sim;

using Terrain = Fs.Solver.Core.Terrain;

/// <summary>What the simulation gives to the insight engine when it builds it.</summary>
public sealed class ExplainEngineArgs
{
    public required Terrain Terrain { get; set; }
    public required TerrainDerived Derived { get; set; }
    public required FuelMap Fuel { get; set; }
    public required TerrainFeatures Features { get; set; }
    public required double StartTime { get; set; }
    public required FuelType FbiFuelType { get; set; }
    public required Func<int, Fuel.Moisture.MoistureBreakdown> MoistureBreakdown { get; set; }
}

/// <summary>The part of explain/engine.ts (InsightEngine) that the simulation calls.</summary>
public interface IExplainEngine
{
    Insight[] ForecastInsights(WeatherSeries series, double start, double duration, double lonDeg);
    CellExplanation ExplainAt(double x, double y, SimStateView s);
    void RefreshFuel();
    Insight[] Update(SimStateView s);
    /// <summary>Overlay rasters for SimSnapshot.layers ('dmz').</summary>
    OrderedDictionary<string, float[]> Layers();
    object Checkpoint();
    void Restore(object c);
}

public sealed class SimulationHooks
{
    public Action<SimSnapshot>? Snapshot { get; set; }
    public Action<double>? Rewound { get; set; }
}

public sealed class SimulationTestHooks
{
    public Action<float[], float[], double>? Moisture { get; set; }
    public bool? SurfaceHeating { get; set; }
    public Action<EmberLandingEvent>? EmberLanding { get; set; }
}

public sealed class SimulationOptions
{
    public TierRequest? Tier { get; set; }
    public SimulationHooks? Hooks { get; set; }
    public Func<double>? Clock { get; set; }
    public bool? SkipSpinUp { get; set; }
    public bool? PerfStats { get; set; }
    public double? MinSnapshotWallMs { get; set; }
    public SimulationTestHooks? TestHooks { get; set; }
    /// <summary>Builds the insight engine. Not in the TypeScript, which imports the engine.</summary>
    public Func<ExplainEngineArgs, IExplainEngine>? ExplainFactory { get; set; }
}

public sealed class SimPerfAutoTune
{
    public required double StepMs { get; set; }
    public required double PredictedS { get; set; }
    public required double BudgetS { get; set; }
    public required QualityTier Chosen { get; set; }
    [WireNull] public double? WarmupMeanMs { get; set; }
}

public sealed class SimPerf
{
    public required int Steps { get; set; }
    public required double SimSeconds { get; set; }
    public required double WallMs { get; set; }
    public required OrderedDictionary<string, double> Modules { get; set; }
    public required OrderedDictionary<string, double> Init { get; set; }
    public required QualityTier Tier { get; set; }
    [WireNull] public SimPerfAutoTune? AutoTune { get; set; }
}

public enum SimMemoryPart
{
    [Wire("scenario")] Scenario,
    [Wire("fire")] Fire,
    [Wire("explain")] Explain,
    [Wire("moisture")] Moisture,
    [Wire("fuel")] Fuel,
    [Wire("atmosphere")] Atmosphere,
    [Wire("embers")] Embers,
    [Wire("checkpoints")] Checkpoints,
    [Wire("rasters")] Rasters,
}

public sealed class SimMemoryReport
{
    public required QualityTier Tier { get; set; }
    public required OrderedDictionary<SimMemoryPart, double> Parts { get; set; }
    public required double TotalBytes { get; set; }
    public required int Checkpoints { get; set; }
    public required double CheckpointBytes { get; set; }
}

public sealed class SimRuntimeOptions
{
    public required double Coupling { get; set; }
    public required bool Embers { get; set; }
    public required bool MountainPhenomena { get; set; }
    public required int MaxEmbers { get; set; }
}

public sealed class SimRngs
{
    public required Rng Embers { get; set; }
    public required Rng Fire { get; set; }
    public required Rng Explain { get; set; }
    public required Rng Atmosphere { get; set; }
}

public sealed partial class Simulation
{
    public ScenarioData Scenario => throw new NotImplementedException();
    public Terrain Terrain => throw new NotImplementedException();
    public TerrainDerived Derived => throw new NotImplementedException();
    public TerrainFeatures Features => throw new NotImplementedException();
    public FuelMap FuelBase => throw new NotImplementedException();
    public FuelMap Fuel => throw new NotImplementedException();
    public Insight[] ForecastInsights => throw new NotImplementedException();
    public double StartMs => throw new NotImplementedException();
    public double Duration => throw new NotImplementedException();
    public double Kbdi => throw new NotImplementedException();
    public double DroughtFactor => throw new NotImplementedException();
    public List<string> Warnings => throw new NotImplementedException();
    public SimRngs Rngs => throw new NotImplementedException();

    public Simulation(ScenarioData scenario, SimulationOptions? o = null) => throw new NotImplementedException();

    public double Time => throw new NotImplementedException();
    public QualityTier Tier => throw new NotImplementedException();
    public bool IsReady => throw new NotImplementedException();
    public SimRuntimeOptions Options => throw new NotImplementedException();
    public SpotFire[] SpotFires => throw new NotImplementedException();
    public double[] CheckpointTimes => throw new NotImplementedException();
    public double LogicalNow => throw new NotImplementedException();
    public bool SpinUp(double deadline = double.PositiveInfinity) => throw new NotImplementedException();
    public bool Advance(double until, double deadline = double.PositiveInfinity, Func<bool>? shouldStop = null) => throw new NotImplementedException();
    public void Ignite(Ignition ignition) => throw new NotImplementedException();
    public void Edit(ScenarioEdit edit, double time) => throw new NotImplementedException();
    public void RemoveEdit(string id) => throw new NotImplementedException();
    public bool RemoveIgnition(string id) => throw new NotImplementedException();
    public void SetOption(SimOptionKey key, SimOptionValue value) => throw new NotImplementedException();
    public double SnapshotInterval => throw new NotImplementedException();
    public void SetQuality(QualityTier tier) => throw new NotImplementedException();
    public double Rewind(double time) => throw new NotImplementedException();
    public CellExplanation Explain(double x, double y, double? time = null) => throw new NotImplementedException();
    public SimSnapshot Snapshot() => throw new NotImplementedException();
    public SimStats Stats() => throw new NotImplementedException();
    public SimPerf Perf() => throw new NotImplementedException();
    public void ResetPerf() => throw new NotImplementedException();
    public double CheckpointBytes() => throw new NotImplementedException();
    public SimMemoryReport MemoryReport() => throw new NotImplementedException();
    public SimStateView StateView() => throw new NotImplementedException();
    public bool EmitRunEnd() => throw new NotImplementedException();

    public static AtmosphereView DecimateView(AtmosphereView v) => throw new NotImplementedException();
}
