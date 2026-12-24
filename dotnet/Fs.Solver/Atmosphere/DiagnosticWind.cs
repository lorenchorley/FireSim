// src/atmosphere/diagnosticWind.ts: the fast tier, a mass-consistent wind without 3-D dynamics.
namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class DiagnosticWind : AtmosBase
{
    public DiagnosticWind(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        : base(terrain, hiRes, fuel, features, tier, extent, series, rng, opts) => throw new NotImplementedException();

    public override bool SpunUp => throw new NotImplementedException();
    protected override (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV)
        => throw new NotImplementedException();
    public override void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare) => throw new NotImplementedException();
    public override void Step(double dt) => throw new NotImplementedException();
    public override double MaxStableDt() => throw new NotImplementedException();
    protected override void WindAt(double x, double y, double zAgl, float[] @out) => throw new NotImplementedException();
    public override void Sample(double x, double y, double zAGL, float[] @out) => throw new NotImplementedException();
    public override AtmosphereView View() => throw new NotImplementedException();
    protected override double ThetaAt(int c, double zAsl) => throw new NotImplementedException();
    public override AtmosDiagnostics Diagnostics() => throw new NotImplementedException();
    public override object Checkpoint() => throw new NotImplementedException();
    public override void Restore(object c) => throw new NotImplementedException();
}
