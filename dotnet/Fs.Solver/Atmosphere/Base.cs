// src/atmosphere/base.ts: what the two atmospheres share (ambient stamps, surface heating, fire wind, diagnostics, checkpoints).
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public class AtmosphereOptions : AtmosGridOptions
{
    public double? Coupling { get; set; }
    public double? ScenarioStartMs { get; set; }
    public WindEdit[]? WindEdits { get; set; }
}

public sealed class FireWindContextExt : FireWindContext
{
    public double? Coupling { get; set; }
    public byte[]? HeadMask { get; set; }
    public float[]? HeadDirX { get; set; }
    public float[]? HeadDirY { get; set; }
}

public sealed class Stamp
{
    public required WeatherHour Hour { get; set; }
    public required BackgroundProfile Profile { get; set; }
    public BgWind? Bg { get; set; }
    public KappaTable? Kappa { get; set; }
    public float[]? FireBgU { get; set; }
    public float[]? FireBgV { get; set; }
    public float[]? FireKre { get; set; }
    public float[]? FireKim { get; set; }
}

public sealed class BaseCheckpointStamp
{
    public required WeatherHour Hour { get; set; }
    public double[]? Phi { get; set; }
}

public sealed class BaseCheckpoint
{
    public required BaseCheckpointStamp[] Seq { get; set; }
    public required double Time { get; set; }
    public required StableNightState Night { get; set; }
    public required double Kbdi { get; set; }
    public required double Cloud { get; set; }
    public required double SunElevation { get; set; }
    public required bool HeatingOn { get; set; }
    public required float[] QhFire { get; set; }
    public required double[] QhCol { get; set; }
    public required float[] SlopeS { get; set; }
    public required double QValley { get; set; }
    public required double HeatSinceSunrise { get; set; }
    public required bool LastSunUp { get; set; }
    public required double FirePowerW { get; set; }
    public required double BurningArea { get; set; }
    public required (double Z, double X, double Y) FireSrc { get; set; }
    public required float[] FireInfluence { get; set; }
    public required float[] SlopeFlow { get; set; }
    public required double URidgeMedian { get; set; }
    public required double Coupling { get; set; }
    public required double SimTime { get; set; }
    public required uint Rng { get; set; }
}

public abstract class AtmosBase : IAtmosphereLike
{
    public QualityTier Tier { get; }
    public AtmosGrid Grid { get; }
    protected readonly Terrain Terrain;
    protected readonly FuelMap Fuel;
    protected readonly TerrainFeatures Features;
    protected readonly TerrainDerived Derived;
    protected readonly WeatherSeries Series;
    protected readonly Rng Rng;
    protected readonly MassConsistentSolver Mc;
    protected List<ResolvedWindEdit> Edits;
    protected double Coupling;
    protected List<Stamp> Seq;
    protected int Seg;
    protected double Wgt;
    protected double Time;
    protected WeatherHour? HourNow;
    protected readonly int Nf;
    protected readonly float[] ZRef;
    protected readonly int[] StC;
    protected readonly float[] StW;
    protected readonly int[] St8O;
    protected readonly float[] St8W;
    protected StableNightState Night;
    protected double Kbdi;
    protected double Cloud;
    protected double SunElevation;
    protected bool HeatingOn;
    protected readonly float[] QhFire;
    protected readonly double[] QhCol;
    protected readonly float[] Albedo;
    protected readonly float[] CosSlope;
    protected readonly float[] DownX;
    protected readonly float[] DownY;
    protected readonly float[] SlopeS;
    protected readonly int[] ValleyCols;
    protected double QValley;
    protected double HeatSinceSunrise;
    protected bool LastSunUp;
    protected double FirePowerW;
    protected double BurningArea;
    protected double FireSrcZ;
    protected double FireSrcX;
    protected double FireSrcY;
    protected readonly float[] FireInfluence;
    protected readonly float[] SlopeFlow;
    protected double URidgeMedian;
    protected readonly Dictionary<double, int[]> CrestCache;
    protected readonly float[] ScratchA;
    protected readonly float[] ScratchB;
    protected readonly float[] ScratchR;
    protected readonly float[] AirTScratch;
    protected readonly float[] PRatio;
    protected readonly double[] LevelZ;
    protected double SimTime;
    public bool CHainesSurface;

    protected AtmosBase(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        => throw new NotImplementedException();

    public void SetWindEdits(WindEdit[] edits, double scenarioStartMs) => throw new NotImplementedException();
    public void SetNightState(StableNightState night) => throw new NotImplementedException();
    public void SetCoupling(double c) => throw new NotImplementedException();
    public virtual bool SpunUp => throw new NotImplementedException();
    public void SetAmbient(WeatherHour a, WeatherHour b) => throw new NotImplementedException();
    protected Stamp MakeStamp(WeatherHour h) => throw new NotImplementedException();
    public void SetTime(double t) => throw new NotImplementedException();
    protected void EnsureSolved(int i) => throw new NotImplementedException();
    protected void DeriveStamp(Stamp st) => throw new NotImplementedException();
    protected virtual void OnStampDerived(Stamp st) => throw new NotImplementedException();
    protected virtual void OnTimeChanged() => throw new NotImplementedException();
    protected Stamp StampA => throw new NotImplementedException();
    protected Stamp StampB => throw new NotImplementedException();
    public WeatherHour Ambient => throw new NotImplementedException();
    protected (int[] C, float[] W) VerticalStencil(double[] zAsl) => throw new NotImplementedException();
    protected (int[] C, float[] W) VerticalStencil(float[] zAsl) => throw new NotImplementedException();
    protected void SampleFire(float[] fu, float[] fv, float[] outU, float[] outV, int[]? o8 = null, float[]? w8 = null) => throw new NotImplementedException();
    protected void SampleFire1(float[] f, float[] @out, int[] o8, float[] w8) => throw new NotImplementedException();
    public void SetSurfaceHeating(InsolationResult sun, WeatherHour w, double kbdi, StableNightState night) => throw new NotImplementedException();
    protected void AccumulateHeating(double dt) => throw new NotImplementedException();
    protected virtual void OnHeatingChanged() => throw new NotImplementedException();
    protected void TemplateAirT(WeatherHour w, float[] @out) => throw new NotImplementedException();
    public void AirAt(GridSpec fireGrid, float[] outT, float[] outRho) => throw new NotImplementedException();
    protected virtual void AddAirAnomaly(float[] outT) => throw new NotImplementedException();
    protected void CheckFireGrid(GridSpec fg) => throw new NotImplementedException();
    protected void BlendBgFire(float[] outU, float[] outV) => throw new NotImplementedException();
    protected int[] CrestCells(double windFromDeg) => throw new NotImplementedException();
    protected abstract (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV);
    public void SurfaceWindForFire(GridSpec fireGrid, float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, float[] outRidge, FireWindContext ctx)
        => throw new NotImplementedException();
    protected void FireTotals(float[] heatKwM2) => throw new NotImplementedException();
    protected abstract void WindAt(double x, double y, double zAgl, float[] @out);
    public void SampleTurb(double x, double y, double zAGL, float[] @out) => throw new NotImplementedException();
    protected double SunNow() => throw new NotImplementedException();
    protected int ColumnAt(double x, double y) => throw new NotImplementedException();
    protected double GroundAt(double x, double y) => throw new NotImplementedException();
    protected abstract double ThetaAt(int c, double zAsl);
    protected PlumeResult? Plume() => throw new NotImplementedException();
    protected AtmosDiagnostics CommonDiagnostics(double maxUpdraft) => throw new NotImplementedException();
    protected double KappaNow(double z) => throw new NotImplementedException();
    protected BaseCheckpoint BaseCheckpoint() => throw new NotImplementedException();
    protected void BaseRestore(BaseCheckpoint c) => throw new NotImplementedException();
    public abstract void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare);
    public abstract void Step(double dt);
    public abstract double MaxStableDt();
    public abstract void Sample(double x, double y, double zAGL, float[] @out);
    public abstract AtmosphereView View();
    public abstract AtmosDiagnostics Diagnostics();
    public abstract object Checkpoint();
    public abstract void Restore(object c);
}
