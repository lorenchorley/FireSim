// src/fire/spread/FireSpreadModel.ts: the fire spread model (one class, one lane).
namespace Fs.Solver.Fire.Spread;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class DebrisTrajectory
{
    public required float[] Path { get; set; }
    public required double T { get; set; }
}

public sealed class DebrisIgnition
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Time { get; set; }
    public required int SourceCell { get; set; }
    public required double Travel { get; set; }
    /// <summary>Always <see cref="Core.EmberClass.Heavy"/>.</summary>
    public required EmberClass EmberClass { get; set; }
}

public sealed class BreachEvent
{
    public required int Cell { get; set; }
    public required double Time { get; set; }
    public required double Probability { get; set; }
    public required bool Breached { get; set; }
}

public sealed class PendingDebris
{
    public required double Time { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required int Source { get; set; }
    public required double Travel { get; set; }
}

public sealed class OverCapCell
{
    public required int K { get; set; }
    public required double Intensity { get; set; }
    public required double FlameHeight { get; set; }
    public required double Nc { get; set; }
}

public sealed class VlsZonesCheckpoint
{
    public required int Count { get; set; }
    public required byte[] Active { get; set; }
    public required double[] TAct { get; set; }
    public required double[] Tp { get; set; }
    public required double[] Last { get; set; }
}

public sealed class FireSpreadScalars
{
    public required double FirstOrigin { get; set; }
    public required double LastMinuteT { get; set; }
    public required double FrontDistT { get; set; }
    public required double HeatT0 { get; set; }
    public required double HeatT1 { get; set; }
    public required double FirePower { get; set; }
    public required int HeadIndex { get; set; }
    public required bool LeftDomain { get; set; }
    public required bool MCacheSet { get; set; }
    public required bool MasksOn { get; set; }
    public required bool Prepared { get; set; }
}

public sealed class FireSpreadCheckpoint
{
    /// <summary>Always 1.</summary>
    public required int Version { get; set; }
    public required double T { get; set; }
    public required int Stamp { get; set; }
    public required int SubCount { get; set; }
    public required int[] Band { get; set; }
    public required PackedState Cells { get; set; }
    public required int[] Active { get; set; }
    public required int[] Front { get; set; }
    public required int[] BurnFront { get; set; }
    public required int[] JunList { get; set; }
    public required VlsZonesCheckpoint Zones { get; set; }
    public required int[] PendingIgn { get; set; }
    public required int[] PendingDrv { get; set; }
    public required PendingDebris[] PendingDebris { get; set; }
    public required DebrisPath[] Debris { get; set; }
    public required OverCapCell[] OverCap { get; set; }
    public required uint Rng { get; set; }
    public required FireSpreadScalars Scalars { get; set; }
}

public sealed partial class FireSpreadModel
{
    public FireField Field => throw new NotImplementedException();

    public FireSpreadModel(Terrain terrain, FuelMap fuel, TerrainFeatures features, SimOptions opts, Rng rng, Action<SpreadParams>? @params = null) => throw new NotImplementedException();

    public void RefreshFuel(int[]? cells = null) => throw new NotImplementedException();
    public double Time => throw new NotImplementedException();
    public void SetTime(double t) => throw new NotImplementedException();
    public void Ignite(Ignition ign) => throw new NotImplementedException();
    public bool IgniteAt(double x, double y, double time, SpreadDriver driver = SpreadDriver.Spotting) => throw new NotImplementedException();
    public void RefreshMoistureCache(SpreadEnvironment env) => throw new NotImplementedException();
    public void RefreshMasks(SpreadEnvironment env) => throw new NotImplementedException();
    public void Prepare(SpreadEnvironment env) => throw new NotImplementedException();
    public void Step(double dt, SpreadEnvironment env) => throw new NotImplementedException();
    public void StepFixed(double dtSub, SpreadEnvironment env) => throw new NotImplementedException();
    public void MinuteTasks(SpreadEnvironment env) => throw new NotImplementedException();
    public double MaxStableDt() => throw new NotImplementedException();
    public FireAux Aux() => throw new NotImplementedException();
    public (FireField Field, FireAux Aux) Shown() => throw new NotImplementedException();
    public double AgeAt(int k) => throw new NotImplementedException();
    public float[] HeatRelease() => throw new NotImplementedException();
    public float[] CrownShare() => throw new NotImplementedException();
    public int[] FrontCells() => throw new NotImplementedException();
    public double FuelConsumed(int k) => throw new NotImplementedException();
    public bool ValidatedAt(int k) => throw new NotImplementedException();
    public double FirePowerW() => throw new NotImplementedException();
    public int HeadCells(byte[] mask, float[] dirX, float[] dirY, double minDirection = 0.8) => throw new NotImplementedException();
    public DebrisIgnition[] TakeDebrisIgnitions() => throw new NotImplementedException();
    public BreachEvent[] TakeBreachEvents() => throw new NotImplementedException();
    public SpreadFactors FactorsAt(int k) => throw new NotImplementedException();
    public CellEvaluation EvaluateCell(int k, SpreadEnvironment env) => throw new NotImplementedException();
    public FireSpreadCheckpoint Checkpoint() => throw new NotImplementedException();
    public void Restore(object c) => throw new NotImplementedException();
}
