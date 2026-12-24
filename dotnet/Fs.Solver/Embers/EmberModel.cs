// src/embers/EmberModel.ts: emission, flight, landing and ignition of embers (one class, one lane).
namespace Fs.Solver.Embers;

using Terrain = Fs.Solver.Core.Terrain;

public delegate void TurbFn(double x, double y, double zAGL, float[] @out);
public delegate LandingInfo LandingFn(double x, double y);
public delegate void IgniteFn(double x, double y, double travel, SpotProvenance prov);

public enum EmberLoft
{
    [Wire("auto")] Auto,
    [Wire("briggs")] Briggs,
    [Wire("plume")] Plume,
    [Wire("none")] None,
}

public sealed class EmberModelOptions
{
    public required int MaxEmbers { get; set; }
    public required QualityTier Tier { get; set; }
    public Action<EmberParams>? Params { get; set; }
    public double? AtmosCellSize { get; set; }
    public double? AtmosDz1 { get; set; }
    public EmberLoft? Loft { get; set; }
    public Func<int, EmberCellFuel>? CellFuel { get; set; }
    public Action<EmberLandingEvent>? OnLanding { get; set; }
}

public sealed class EmberEnvironment
{
    public WeatherHour? Weather { get; set; }
    public float[]? URidge { get; set; }
    public float[]? Relief { get; set; }
    public float[]? Sep { get; set; }
    public Func<int, double, CrestInfo?>? Crest { get; set; }
    public double? NSquared { get; set; }
    public double? PlumeTopAGL { get; set; }
    public double? ModelTopAGL { get; set; }
    public bool? MountainPhenomena { get; set; }
    public double? AirDensity { get; set; }
    public double? TemperatureC { get; set; }
    public double? AmbientMoisture { get; set; }
    public double? AmbientFuelTempC { get; set; }
}

public enum LandingOutcome
{
    [Wire("discarded")] Discarded,
    [Wire("shortRange")] ShortRange,
    [Wire("attempt")] Attempt,
}

public sealed class EmberLandingEvent
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required int Cell { get; set; }
    public required EmberClass EmberClass { get; set; }
    public required double Weight { get; set; }
    public required double P { get; set; }
    public required double PSpot { get; set; }
    public required double Travel { get; set; }
    public required double FlightTime { get; set; }
    public required double MaxHeightAGL { get; set; }
    /// <summary>'flaming', 'glowing' or 'reflamed'.</summary>
    public required LandingState State { get; set; }
    public required LandingOutcome Outcome { get; set; }
    public required bool Scheduled { get; set; }
    public required bool Holdover { get; set; }
    public required double Moisture { get; set; }
    public required int SourceCell { get; set; }
    public required bool LeeEddy { get; set; }
    public required double RidgeDrop { get; set; }
    public required SourceClass SourceClass { get; set; }
}

/// <summary><c>EmberStatsExt extends EmberStats</c>.</summary>
public sealed class EmberStatsExt
{
    public required EmberStats Base { get; set; }
    public required double ExitShare10min { get; set; }
    public required double EmissionRate { get; set; }
    public required double[] ClassWeights { get; set; }
    public required double[] ClassPopulation { get; set; }
    public required double PlumeTopAGL { get; set; }
    public required double FirePowerW { get; set; }
    public required int Holdovers { get; set; }
    public required int PendingIgnitions { get; set; }
    public required int BurntOutInFlight { get; set; }
    public required int Dropped { get; set; }
    public required double[] EmittedBrands { get; set; }
    public required double ParticleSteps { get; set; }
}

public sealed class EmberInjection
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Z { get; set; }
    public required EmberClass EmberClass { get; set; }
    public required double Vt0 { get; set; }
    public required double TauB { get; set; }
    public double? TauF { get; set; }
    public double? Weight { get; set; }
    public double? Time { get; set; }
    public int? SourceCell { get; set; }
}

public sealed partial class EmberModel
{
    public EmberParams Params { get; }
    public QualityTier Tier { get; }

    public EmberModel(Terrain terrain, FuelMap fuel, EmberModelOptions opts, Rng rng) => throw new NotImplementedException();

    public void SetEnvironment(EmberEnvironment env) => throw new NotImplementedException();
    public void SetMaxEmbers(int n) => throw new NotImplementedException();
    public void Emit(FireField fire, FuelMap fuel, int[] burning, double dt, double time, FireAux aux) => throw new NotImplementedException();
    public void Step(double dt, WindFn wind, TurbFn turb, LandingFn landing, IgniteFn onIgnite) => throw new NotImplementedException();
    public EmberParticles Particles() => throw new NotImplementedException();
    public EmberStatsExt Stats() => throw new NotImplementedException();
    public (float[] Landing, float[] Ignitions) Overlays() => throw new NotImplementedException();
    public float[] PeekLanding() => throw new NotImplementedException();
    public bool InjectParticle(EmberInjection p) => throw new NotImplementedException();
    public double Clock => throw new NotImplementedException();
    public object Checkpoint() => throw new NotImplementedException();
    public void Restore(object c) => throw new NotImplementedException();
}
