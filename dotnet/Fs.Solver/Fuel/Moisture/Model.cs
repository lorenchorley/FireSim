// src/fuel/moisture/model.ts: the dead fuel moisture of every cell through time.
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel.Moisture;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class MoistureBreakdown
{
    public required MoistureFamily Family { get; set; }
    public required double M { get; set; }
    public required double MA { get; set; }
    public required double Anomaly { get; set; }
    public required double MLag { get; set; }
    public required double Lag { get; set; }
    public required double RainMemory { get; set; }
    public required double Dew { get; set; }
    public required double Offset { get; set; }
    public required double AirT { get; set; }
    public required double AirRH { get; set; }
    public required double FuelTemp { get; set; }
    public required double HoursSinceRainEff { get; set; }
}

public sealed class RainEvent
{
    public required double T { get; set; }
    public required double Mm { get; set; }
}

public sealed class MoistureCheckpoint
{
    /// <summary>Always 1.</summary>
    public required int V { get; set; }
    public required float[] MLag { get; set; }
    public required float[] LDew { get; set; }
    public required float[] HE { get; set; }
    public required float[] Field { get; set; }
    public required float[] Afdrs { get; set; }
    public required float[] Anomaly { get; set; }
    public required float[] FuelTemp { get; set; }
    public required float[] AirT { get; set; }
    public required float[] AirRH { get; set; }
    public required float[] Availability { get; set; }
    public required RainEvent[] Rain { get; set; }
    public required double TLastRain { get; set; }
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public required double LastTime { get; set; }
    public required bool Initialised { get; set; }
    public required (double DT, double DTd) AirOffset { get; set; }
    public required double ZS { get; set; }
}

public sealed class MoistureModel
{
    public float[] Field => throw new NotImplementedException();
    public float[] Afdrs => throw new NotImplementedException();
    public float[] Anomaly => throw new NotImplementedException();
    public float[] FuelTemp => throw new NotImplementedException();
    public float[] AirT => throw new NotImplementedException();
    public float[] AirRH => throw new NotImplementedException();
    public float[] Availability => throw new NotImplementedException();
    public List<string> Warnings => throw new NotImplementedException();
    public MoistureParams Params => throw new NotImplementedException();

    public MoistureModel(Terrain terrain, FuelMap fuel, TerrainDerived derived, Action<MoistureParams>? opts = null, MoistureCellResolver? resolve = null) => throw new NotImplementedException();

    public void RefreshFuel(int[]? cells = null) => throw new NotImplementedException();
    public void SetAirOffset(double dT, double dTd) => throw new NotImplementedException();
    public (double Kbdi, double Df) Drought => throw new NotImplementedException();
    public MoistureFamily FamilyAt(int k) => throw new NotImplementedException();
    public void Update(WeatherHour w, InsolationResult sun, double dtSeconds, MoistureContext ctx) => throw new NotImplementedException();
    public void Initialise(WeatherSeries series, double t0, (double Kbdi, double Df) drought, StableNightState night) => throw new NotImplementedException();
    public MoistureBreakdown Breakdown(int k) => throw new NotImplementedException();
    public MoistureCheckpoint Checkpoint() => throw new NotImplementedException();
    public void Restore(object cp) => throw new NotImplementedException();
}
