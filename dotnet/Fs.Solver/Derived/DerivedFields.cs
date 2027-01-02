// The derived fields of one run. They read the simulation after a step and never write to it, so a run is the same with and
// without them (WholeRunDerivedTests proves it on the recorded runs).
using Fs.Solver.Embers;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Derived;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class DerivedFields
{
    /// <summary>Names of the layers of a snapshot that hold the fields.</summary>
    public const string AshLayer = "ash", LeafLayer = "leafBrown";

    public sealed class State
    {
        public AshFall.State? Ash;
        public float[]? Lost;
        public double Due;
    }

    readonly HotCells _hot = new();

    public AshFall? Ash { get; }
    public LeafDrying? Leaves { get; }

    DerivedFields(DerivedOptions o, Terrain terrain, FuelMap fuel, double seed)
    {
        if (o.Ash) Ash = new AshFall(terrain.Grid, terrain.Elevation, seed);
        if (o.LeafDrying) Leaves = new LeafDrying(fuel, o.LeafUpdateSeconds);
    }

    /// <summary>Null when nothing is asked for: the run then does no work and holds no memory for them.</summary>
    public static DerivedFields? Create(DerivedOptions? o, Terrain terrain, FuelMap fuel, double seed) =>
        o is { Ash: true } or { LeafDrying: true } ? new DerivedFields(o, terrain, fuel, seed) : null;

    public void Step(double dt, FireSpreadModel fire, SpreadEnvironment env, WindFn wind)
    {
        _hot.Read(fire.HeatRelease());
        Ash?.Step(dt, new AshInput { Heat = fire.HeatRelease(), Hot = _hot, Intensity = fire.Field.Intensity, Wind = wind, AirTempC = env.Weather?.Temperature ?? 25 });
        Leaves?.Step(dt, fire, env, _hot);
    }

    public void AddLayers(OrderedDictionary<string, float[]> layers)
    {
        if (Ash is not null) layers[AshLayer] = (float[])Ash.Ground.Clone();
        if (Leaves is not null) layers[LeafLayer] = (float[])Leaves.Lost.Clone();
    }

    public State Checkpoint() => new() { Ash = Ash?.Checkpoint(), Lost = (float[]?)Leaves?.Lost.Clone(), Due = Leaves?.Due ?? 0 };

    public void Restore(State s)
    {
        if (s.Ash is not null) Ash?.Restore(s.Ash);
        if (Leaves is null || s.Lost is null) return;
        s.Lost.CopyTo(Leaves.Lost, 0);
        Leaves.Due = s.Due;
    }
}
