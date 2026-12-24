// src/atmosphere/atmosphere.ts: the prognostic 3-D atmosphere (standard and high tiers).
// Kernels to call: Fs.Kernel.Air (AirAdvect, AirOps, AirRelax through the solver), Fs.Kernel.Pyrogenic through PyrogenicPotential.
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

/// <summary><c>Atmosphere.state</c>.</summary>
public sealed class AtmosphereState
{
    public required float[] U { get; init; }
    public required float[] V { get; init; }
    public required float[] W { get; init; }
    public required float[] Theta { get; init; }
    public required float[] Smoke { get; init; }
    public required float[] Uc { get; init; }
    public required float[] Vc { get; init; }
    public required float[] Wc { get; init; }
}

public sealed partial class Atmosphere : AtmosBase
{
    public (int Iterations, double RelResidual) LastProjection;
    public bool TrackDivergence;

    public Atmosphere(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        : base(terrain, hiRes, fuel, features, tier, extent, series, rng, opts) => throw new NotImplementedException();

    public override bool SpunUp => throw new NotImplementedException();
    protected override void OnStampDerived(Stamp st) => throw new NotImplementedException();
    protected override void OnTimeChanged() => throw new NotImplementedException();
    protected override void OnHeatingChanged() => throw new NotImplementedException();
    public override void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare) => throw new NotImplementedException();
    public override double MaxStableDt() => throw new NotImplementedException();
    /// <summary>0, 1 or 2.</summary>
    public int StepLimit() => throw new NotImplementedException();
    public double MaxWindH => throw new NotImplementedException();
    public double MaxWindV => throw new NotImplementedException();
    public override void Step(double dt) => throw new NotImplementedException();
    protected override (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV)
        => throw new NotImplementedException();
    protected override void AddAirAnomaly(float[] outT) => throw new NotImplementedException();
    public override void Sample(double x, double y, double zAGL, float[] @out) => throw new NotImplementedException();
    protected override void WindAt(double x, double y, double zAgl, float[] @out) => throw new NotImplementedException();
    public override AtmosphereView View() => throw new NotImplementedException();
    protected override double ThetaAt(int c, double zAsl) => throw new NotImplementedException();
    public override AtmosDiagnostics Diagnostics() => throw new NotImplementedException();
    public double DivergenceMetric() => throw new NotImplementedException();
    public AtmosphereState State => throw new NotImplementedException();
    public override object Checkpoint() => throw new NotImplementedException();
    public override void Restore(object c) => throw new NotImplementedException();
}
