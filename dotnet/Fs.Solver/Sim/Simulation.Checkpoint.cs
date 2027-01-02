// src/sim/simulation.ts, the checkpoints: what one holds, how it is taken and how it is restored.
using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Fs.Solver.Derived;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Sim;

public sealed partial class Simulation
{
    /// <summary>
    /// Rasters that carry across a step boundary: U_ridge, |U_bg10|, the 2 m air temperature (3-D tiers), the previous
    /// step's heat and crown share (sparse) and the front spread-rate blocks.
    /// </summary>
    sealed class CheckpointArrays
    {
        public required float[] URidge;
        public required float[] U10;
        public required float[]? AirT;
        public required int[] HeatIdx;
        public required float[] HeatVal;
        public required float[] CrownVal;
        public required float[] FrontRos;
    }

    sealed class SimCheckpoint
    {
        public required double Time;
        /// <summary>Array bytes held (memory cap of the ring).</summary>
        public double Bytes;
        public required QualityTier Tier;
        public required FireSpreadCheckpoint Fire;
        public required MoistureCheckpoint Moisture;
        public required object Atm;
        public required object Embers;
        public required object Explain;
        public required StableNightState Night;
        public required double LastNightMs;
        public required int StampIdx;
        public required double NextSolar;
        public required double NextMask;
        public required double NextMinute;
        public required double NextSnapshot;
        public required double NextCheckpoint;
        public required double LastSector;
        public required double NextWind;
        public required bool WindDirty;
        public required double LastSunMs;
        public required double LastSolarT;
        public required SimOpts Opts;
        /// <summary>A list, not an array, so that the byte count leaves it out (a plain array in the TypeScript).</summary>
        public required List<int> Applied;
        public required List<SpotFire> Spots;
        public required List<PendingSpot> PendingSpots;
        public required int NextSpotId;
        public required List<Insight> PendingInsights;
        public required double PlumeTopAGL;
        public required bool MoistureDirty;
        public required CheckpointArrays Arrays;
        /// <summary>Set after the byte count, so that the ring keeps the same checkpoints with and without the derived fields.</summary>
        public DerivedFields.State? Derived;
    }

    SimCheckpoint MakeCheckpoint()
    {
        SpreadEnvironment env = _env;
        int hot = 0;
        for (int k = 0; k < _heatPrev.Length; k++)
            if (_heatPrev[k] != 0 || _crownPrev[k] != 0) hot++;
        var heatIdx = new int[hot];
        var heatVal = new float[hot];
        var crownVal = new float[hot];
        hot = 0;
        for (int k = 0; k < _heatPrev.Length; k++)
        {
            if (_heatPrev[k] == 0 && _crownPrev[k] == 0) continue;
            heatIdx[hot] = k;
            heatVal[hot] = _heatPrev[k];
            crownVal[hot++] = _crownPrev[k];
        }
        var cp = new SimCheckpoint
        {
            Time = _t,
            Tier = _tierNow,
            Fire = _fire.Checkpoint(),
            Moisture = _moisture.Checkpoint(),
            Atm = _atm.Checkpoint(),
            Embers = _embers.Checkpoint(),
            Explain = _explain.Checkpoint(),
            Night = _night.Copy(),
            LastNightMs = _lastNightMs,
            StampIdx = _stampIdx,
            NextSolar = _nextSolar,
            NextMask = _nextMask,
            NextMinute = _nextMinute,
            NextSnapshot = _nextSnapshot,
            NextCheckpoint = _nextCheckpoint,
            LastSector = _lastSector,
            NextWind = _nextWind,
            WindDirty = _windDirty,
            LastSunMs = _lastSunMs,
            LastSolarT = _lastSolarT,
            Opts = _opts.Copy(),
            Applied = [.. _applied],
            Spots = CopySpots(_spots).ToList(),
            PendingSpots = CopyPending(_pendingSpots),
            NextSpotId = _nextSpotId,
            PendingInsights = [.. _pendingInsights],
            PlumeTopAGL = _plumeTopAGL,
            MoistureDirty = _moistureDirty,
            Arrays = new CheckpointArrays
            {
                URidge = Copy(env.URidge),
                U10 = Copy(U10Now()),
                AirT = _tierNow != QualityTier.Fast ? Copy(env.AirT) : null,
                HeatIdx = heatIdx,
                HeatVal = heatVal,
                CrownVal = crownVal,
                FrontRos = Copy(_frontRos),
            },
        };
        cp.Bytes = TypedBytes(cp, 0);
        cp.Derived = _derivedFields?.Checkpoint();
        return cp;
    }

    static List<PendingSpot> CopyPending(List<PendingSpot> list) =>
        list.Select(s => new PendingSpot { X = s.X, Y = s.Y, Travel = s.Travel, Prov = CloneProv(s.Prov) }).ToList();

    SimCheckpoint? CheckpointAtOrBefore(double time)
    {
        SimCheckpoint? best = _cp0 is not null && _cp0.Time <= time + Eps ? _cp0 : null;
        foreach (SimCheckpoint c in _ring)
            if (c.Time <= time + Eps && (best is null || c.Time > best.Time)) best = c;
        return best;
    }

    void DropCheckpointsAfter(double time) => _ring.RemoveAll(c => !(c.Time <= time + Eps));

    void Restore(SimCheckpoint cp)
    {
        _perfStats?.NoteRestore();
        _restoredAt = cp.Time;
        // Records applied at the checkpoint; fuel state from the base and that sequence when it differs.
        int[] fuelNow = Records.FuelSequence(_records, _applied);
        int[] fuelCp = Records.FuelSequence(_records, cp.Applied);
        _applied = [.. cp.Applied];
        _appliedSet = [.. _applied];
        // wx of the checkpoint's own records, before the atmosphere is built or restored: cp.StampIdx indexes its stamps.
        RefreshWx();
        if (!Records.SameSequence(fuelNow, fuelCp)) RebuildFuel(Records.ActiveEdits(_records, _applied).Fuel);
        _opts = cp.Opts.Copy();
        _night = cp.Night.Copy();
        _t = cp.Time;
        // Atmosphere and embers of the checkpoint's tier, wind edits as applied at the checkpoint.
        if (cp.Tier != _tierNow)
        {
            _tierNow = cp.Tier;
            NoteTierSwitch(cp.Time);
            _atm = BuildAtmosphere(cp.Tier);
            _embers = BuildEmbers(cp.Tier);
        }
        else SetWindEdits(Records.ActiveEdits(_records, _applied).Wind);
        _atm.SetCoupling(_opts.Coupling);
        _fire.Restore(cp.Fire);
        _moisture.Restore(cp.Moisture);
        _atm.Restore(cp.Atm);
        _embers.Restore(cp.Embers);
        _explain.Restore(cp.Explain);
        if (cp.Derived is not null) _derivedFields?.Restore(cp.Derived);
        _lastNightMs = cp.LastNightMs;
        _stampIdx = cp.StampIdx;
        _nextSolar = cp.NextSolar;
        _nextMask = cp.NextMask;
        _nextMinute = cp.NextMinute;
        // Based on the display step in force now (a live setting, not part of the checkpoint's trajectory).
        _nextSnapshot = NextSnapshotAfter(cp.Time);
        _lastSnapT = Math.Min(_lastSnapT, cp.Time);
        _nextCheckpoint = cp.NextCheckpoint;
        _lastSector = cp.LastSector;
        _nextWind = cp.NextWind;
        _lastSolarT = cp.LastSolarT;
        _lastSunMs = cp.LastSunMs;
        _lastSun = null;
        _spots = CopySpots(cp.Spots).ToList();
        _pendingSpots = CopyPending(cp.PendingSpots);
        _nextSpotId = cp.NextSpotId;
        _pendingInsights = [.. cp.PendingInsights];
        _plumeTopAGL = cp.PlumeTopAGL;
        _moistureDirty = cp.MoistureDirty;
        SpreadEnvironment env = _env;
        CheckpointArrays a = cp.Arrays;
        a.URidge.CopyTo(env.URidge, 0);
        a.U10.CopyTo(_u10, 0);
        _u10Valid = true;
        a.AirT?.CopyTo(env.AirT, 0);
        Array.Clear(_heatPrev);
        Array.Clear(_crownPrev);
        for (int q = 0; q < a.HeatIdx.Length; q++)
        {
            _heatPrev[a.HeatIdx[q]] = a.HeatVal[q];
            _crownPrev[a.HeatIdx[q]] = a.CrownVal[q];
        }
        a.FrontRos.CopyTo(_frontRos, 0);
        env.MountainPhenomena = _opts.MountainPhenomena;
        env.Time = _t;
        env.Weather = WeatherNow(_startMs + _t * 1000);
        UpdatePyrogenic();
        _windDirty = cp.WindDirty;
        if (_opts.MaxEmbersUser is int max) _embers.SetMaxEmbers(max);
        _diag = null;
        _replayTarget = double.NegativeInfinity;
        _suppressUntil = double.NegativeInfinity;
    }

    static readonly ConcurrentDictionary<Type, MemberInfo[]> DataMembers = new();

    /// <summary>Bytes of every array of numbers reachable from a value (checkpoint memory accounting).</summary>
    static double TypedBytes(object? v, int depth)
    {
        if (depth > 8 || v is null or string) return 0;
        if (v is Array array && array.GetType().GetElementType()!.IsPrimitive) return Buffer.ByteLength(array);
        Type type = v.GetType();
        if (type.IsPrimitive || type.IsEnum || v is Delegate) return 0;
        double b = 0;
        if (v is IDictionary map)
        {
            foreach (object? x in map.Values) b += TypedBytes(x, depth + 1);
            return b;
        }
        if (v is IEnumerable list)
        {
            foreach (object? x in list) b += TypedBytes(x, depth + 1);
            return b;
        }
        MemberInfo[] members = DataMembers.GetOrAdd(type, t =>
            t.GetFields(BindingFlags.Instance | BindingFlags.Public).Cast<MemberInfo>()
                .Concat(t.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.GetIndexParameters().Length == 0 && p.CanRead))
                .ToArray());
        foreach (MemberInfo m in members) b += TypedBytes(m is FieldInfo f ? f.GetValue(v) : ((PropertyInfo)m).GetValue(v), depth + 1);
        return b;
    }
}
