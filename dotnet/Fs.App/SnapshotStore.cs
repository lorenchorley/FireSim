// Compact, exact history of snapshots for the time scrubber. From src/ui/snapshotStore.ts (read its header for the design).
namespace Fs.App;

public sealed class SnapshotStoreOptions
{
    /// <summary>Memory budget (bytes).</summary>
    public double MaxBytes { get; init; } = 150 * 1024 * 1024;
    /// <summary>Display step (s): the spacing of the snapshots the engine produces.</summary>
    public double MinInterval { get; init; } = 60;
    /// <summary>Simulated seconds between keyframes (raised to the display step).</summary>
    public double KeyInterval { get; init; } = 300;
}

public sealed class SnapshotStore
{
    /// <summary>Burning band (s) after a cell's arrival when its burn-out cannot be bracketed.</summary>
    public const double FlameBandS = 420;
    /// <summary>Cap (s) of the composition quantum.</summary>
    public const double MaxQuantumS = 30;

    private const double FrameBytes = 1024;
    private const double SpotBytes = 96;
    private const double Eps = 1e-6;
    private const double ShareKeys = 0.72, ShareEmbers = 0.2, ShareFrames = 0.08;
    private const double ShareWindKeys = 0.72, ShareWind = 0.04, ShareWindEmbers = 0.16, ShareWindFrames = 0.08;

    private interface IEntry
    {
        double Time { get; }
        double Bytes { get; }
    }

    private sealed class Frame : IEntry
    {
        public double Time { get; init; }
        public required SimStats Stats { get; init; }
        public int SpotCount { get; set; }
        public double Bytes { get; init; }
    }

    private sealed class Keyframe : IEntry
    {
        public double Time { get; init; }
        public float[]? Moisture { get; init; }
        public AtmosphereView? Atmosphere { get; init; }
        public OrderedDictionary<string, float[]>? Layers { get; init; }
        public FireWindRaster? FireWind { get; init; }
        public double Bytes { get; set; }
    }

    private sealed class EmberFrame : IEntry
    {
        public double Time { get; init; }
        public required EmberParticles Embers { get; init; }
        public double Bytes { get; init; }
    }

    private sealed class WindFrame : IEntry
    {
        public double Time { get; init; }
        public double? AirTime { get; init; }
        public required PackedWind Wind { get; init; }
        public double Bytes { get; init; }
    }

    private sealed record FireBuffer(float[] Arrival, byte[] BurnState);

    private List<Frame> _frames = [];
    private List<Keyframe> _keys = [];
    private List<EmberFrame> _embs = [];
    private List<WindFrame> _winds = [];
    private double _keyBytes;
    private double _embBytes;
    private double _windBytes;
    private bool _pressed;
    private (PackedWind Src, float[] U, float[] V, float[] W)? _windCache;
    private SimSnapshot? _head;
    private double _headBytes;
    private EngineInfo? _engine;
    private FireField? _fireSrc;
    private double _fireSrcBytes;
    private float[]? _burnEnd;
    private readonly List<SpotFire> _spotLog = [];
    private readonly FireBuffer?[] _bufs = [null, null];
    private int _nextBuf;
    private int _gen;
    private (int Gen, double T, double Q, SimSnapshot Snap)? _cache;
    private double _step;
    private double _keyEvery;
    private readonly double _keyBase;
    private bool _keyDue;
    private int _thinned;

    public double MaxBytes { get; }

    public SnapshotStore(SnapshotStoreOptions? opts = null)
    {
        opts ??= new SnapshotStoreOptions();
        MaxBytes = opts.MaxBytes;
        _step = Math.Max(1e-3, opts.MinInterval);
        _keyBase = Math.Max(1e-3, opts.KeyInterval);
        _keyEvery = Math.Max(_keyBase, _step);
    }

    public int Size => _frames.Count;
    public int KeyframeCount => _keys.Count;
    public double TotalBytes => _headBytes + _fireSrcBytes + _keyBytes + _windBytes + _embBytes + _frames.Count * FrameBytes + _spotLog.Count * SpotBytes + BufBytes() + (_burnEnd?.Length * 4.0 ?? 0);
    public double NewestBytes => _headBytes;
    public double KeyframeBytes => _keyBytes + _windBytes;
    public int WindFrameCount => _winds.Count;
    public double[] WindFrameTimes() => _winds.Select(w => w.Time).ToArray();
    /// <summary>How many times older history was thinned because the budget was reached.</summary>
    public int ThinnedCount => _thinned;
    public double Spacing => _frames.Count > 1 ? (_frames[^1].Time - _frames[0].Time) / (_frames.Count - 1) : _step;
    public double KeyframeSpacing => _keys.Count > 1 ? (_keys[^1].Time - _keys[0].Time) / (_keys.Count - 1) : _keyEvery;
    public double DisplayStep => _step;
    public double[] Times() => _frames.Select(f => f.Time).ToArray();
    public double[] KeyframeTimes() => _keys.Select(k => k.Time).ToArray();

    public (double Start, double End)? Range() => _frames.Count > 0 ? (_frames[0].Time, _frames[^1].Time) : null;

    /// <summary>Time and stats of every retained step, ascending.</summary>
    public IReadOnlyList<(double Time, SimStats Stats)> All() => _frames.Select(f => (f.Time, f.Stats)).ToList();

    public double? HeadTime() => _frames.Count > 0 ? _frames[^1].Time : null;

    public SimSnapshot? Latest() => _frames.Count == 0 ? null : _head ?? Compose(_frames[^1].Time, 0);

    public void SetStep(double seconds)
    {
        if (!(seconds > 0)) return;
        _step = seconds;
        _keyEvery = Math.Max(_keyBase, seconds);
        _cache = null;
    }

    /// <summary>A snapshot at or before existing ones invalidates them (re-simulation after a rewind).</summary>
    public bool Push(SimSnapshot snap)
    {
        if (!double.IsFinite(snap.Time)) return false;
        TruncateFrom(snap.Time);
        if (_head is not null) Demote(_head);
        _head = snap;
        if (snap.Engine is not null) _engine = snap.Engine;
        _headBytes = EstimateSnapshotBytes(snap);
        TrackBurnOut(snap.Fire, snap.Time, _frames.Count > 0 ? _frames[^1].Time : double.NaN);
        _fireSrc = snap.Fire;
        _fireSrcBytes = 0;
        SyncSpots(snap.SpotFires ?? []);
        _frames.Add(new Frame { Time = snap.Time, Stats = snap.Stats, SpotCount = snap.SpotFires?.Length ?? 0, Bytes = FrameBytes });
        EnforceBudget();
        return true;
    }

    public void TruncateAfter(double t) => DropWhile(time => time > t);

    public void TruncateFrom(double t) => DropWhile(time => time >= t);

    public void Clear()
    {
        _frames = [];
        _keys = [];
        _embs = [];
        _winds = [];
        _keyBytes = _embBytes = _windBytes = 0;
        _pressed = false;
        _windCache = null;
        _head = null;
        _engine = null;
        _headBytes = 0;
        _fireSrc = null;
        _fireSrcBytes = 0;
        _spotLog.Clear();
        _burnEnd = null;
        _bufs[0] = _bufs[1] = null;
        _thinned = 0;
        _cache = null;
        _gen++;
    }

    /// <summary>The picture for time t, or null if empty. <paramref name="quantum"/> rounds t down and returns the same object within it.</summary>
    public SimSnapshot? At(double t, double quantum = 0)
    {
        if (_frames.Count == 0) return null;
        var last = _frames[^1].Time;
        if (t >= last - Eps) return Latest();
        return Compose(Math.Max(_frames[0].Time, t), quantum > 0 ? quantum : 0);
    }

    public SimSnapshot? AtOrBefore(double t) => At(t, Quantum);

    public double Quantum => Math.Min(_step, MaxQuantumS);

    /// <summary>
    /// The picture for time t on fire arrays of its own, for a reader that is not the screen (the replay of the air views): the
    /// arrays and the cache behind the screen's picture stay as they are.
    /// </summary>
    public SimSnapshot? Detached(double t)
    {
        if (_frames.Count == 0) return null;
        if (t >= _frames[^1].Time - Eps && _head is not null) return _head;
        var (first, second, next, cache) = (_bufs[0], _bufs[1], _nextBuf, _cache);
        _bufs[0] = _bufs[1] = null;
        _cache = null;
        var snap = Compose(Math.Max(_frames[0].Time, t), 0);
        (_bufs[0], _bufs[1], _nextBuf, _cache) = (first, second, next, cache);
        return snap;
    }

    private SimSnapshot Compose(double t, double quantum)
    {
        var tq = quantum > 0 ? Math.Max(_frames[0].Time, Math.Floor(t / quantum + 1e-9) * quantum) : t;
        if (_cache is { } c && c.Gen == _gen && c.T == tq) return c.Snap;
        var frame = _frames[AtOrBeforeIndex(_frames, tq)];
        var key = _keys.Count > 0 ? _keys[AtOrBeforeIndex(_keys, tq)] : null;
        var head = _head;
        var emb = Nearest(_embs, tq);
        var snap = new SimSnapshot
        {
            Time = tq,
            Fire = RebuildFire(tq)!,
            Moisture = (key?.Moisture ?? head?.Moisture)!,
            Atmosphere = key is not null ? AirOf(key, tq) : head?.Atmosphere,
            Embers = emb?.Embers ?? head?.Embers ?? new EmberParticles { Count = 0, Data = [] },
            SpotFires = _spotLog.Take(frame.SpotCount).ToArray(),
            Stats = frame.Stats,
            Insights = [],
            Layers = key is not null ? key.Layers : head?.Layers,
            // The keyframe's own, up to a key interval older than the picture; its Time says which.
            FireWind = key is not null ? key.FireWind : head?.FireWind,
            // The engine info describes the engine now, so every picture carries the newest one.
            Engine = _engine,
        };
        _cache = (_gen, tq, quantum, snap);
        return snap;
    }

    /// <summary>A fast-tier keyframe holds its air without the wind volume: take the newest saved one at or before t.</summary>
    private AtmosphereView? AirOf(Keyframe key, double t)
    {
        var a = key.Atmosphere;
        if (a is null || a.Nz <= 0 || a.U.Length > 0 || AirView.AirKind(a) != AirKind.Diagnosed) return a;
        var wf = _winds.Count > 0 ? _winds[AtOrBeforeIndex(_winds, t)] : null;
        if (wf is null || wf.Time > t + Eps || wf.Wind.Count != a.Grid.Nx * a.Grid.Ny * a.Nz) return a;
        if (_windCache is not { } cached || cached.Src != wf.Wind)
        {
            var (u, v, w) = AirPack.UnpackWind(wf.Wind);
            _windCache = (wf.Wind, u, v, w);
        }

        var wind = _windCache!.Value;
        var copy = a.Copy();
        (copy.U, copy.V, copy.W) = (wind.U, wind.V, wind.W);
        if (wf.AirTime is not null) copy.Time = wf.AirTime;
        return copy;
    }

    /// <summary>The fire at time t from the newest arrays, into one of two rotating buffers.</summary>
    private FireField? RebuildFire(double t)
    {
        var src = _fireSrc;
        if (src?.ArrivalTime is null || src.BurnState is null) return src;
        var n = src.ArrivalTime.Length;
        var buf = _bufs[_nextBuf];
        if (buf is null || buf.Arrival.Length != n) buf = _bufs[_nextBuf] = new FireBuffer(new float[n], new byte[n]);
        _nextBuf ^= 1;
        var a = src.ArrivalTime;
        var b = src.BurnState;
        var arr = buf.Arrival;
        var bs = buf.BurnState;
        var end = _burnEnd;
        for (var k = 0; k < n; k++)
        {
            double at = a[k];
            if (at <= t)
            {
                arr[k] = a[k];
                bs[k] = end is not null ? (byte)(t < end[k] ? BurnState.Burning : BurnState.BurntOut) : b[k];
            }
            else
            {
                arr[k] = float.PositiveInfinity;
                bs[k] = (byte)(b[k] == (byte)BurnState.NonFlammable ? BurnState.NonFlammable : BurnState.Unburnt);
            }
        }

        return new FireField
        {
            Grid = src.Grid, ArrivalTime = arr, BurnState = bs, Ros = src.Ros, Intensity = src.Intensity,
            FlameHeight = src.FlameHeight, SpreadDir = src.SpreadDir, Driver = src.Driver, Phase = src.Phase,
        };
    }

    private void ForgetStaleWind()
    {
        if (_windCache is { } c && !_winds.Any(w => w.Wind == c.Src)) _windCache = null;
    }

    private double BufBytes()
    {
        double b = 0;
        foreach (var x in _bufs)
            if (x is not null) b += x.Arrival.Length * 4.0 + x.BurnState.Length;
        if (_windCache is { } c) b += (c.U.Length + c.V.Length + c.W.Length) * 4.0;
        return b;
    }

    /// <summary>The burn-out time lies in the step (prevT, T]: its midpoint, or arrival + flame band without an earlier snapshot.</summary>
    private void TrackBurnOut(FireField? f, double time, double prevT)
    {
        if (f?.BurnState is null || f.ArrivalTime is null) return;
        var n = f.BurnState.Length;
        if (_burnEnd is null || _burnEnd.Length != n)
        {
            _burnEnd = new float[n];
            Array.Fill(_burnEnd, float.PositiveInfinity);
        }

        var end = _burnEnd;
        var bs = f.BurnState;
        var a = f.ArrivalTime;
        for (var k = 0; k < n; k++)
        {
            if (bs[k] != (byte)BurnState.BurntOut || !float.IsPositiveInfinity(end[k])) continue;
            double at = a[k];
            end[k] = (float)(double.IsNaN(prevT) ? Math.Min(time, at + FlameBandS) : (Math.Max(prevT, at) + time) / 2);
        }
    }

    private void Demote(SimSnapshot h)
    {
        if (h.Embers?.Data is not null)
        {
            var bytes = h.Embers.Data.Length * 4.0 + 64;
            _embs.Add(new EmberFrame { Time = h.Time, Embers = h.Embers, Bytes = bytes });
            _embBytes += bytes;
        }

        var lastKey = _keys.Count > 0 ? _keys[^1] : null;
        if (lastKey is not null && !_keyDue && !(h.Time - lastKey.Time >= _keyEvery - Eps)) return;
        _keyDue = false;
        var atmosphere = h.Atmosphere;
        // The fast tier's diagnosed wind volume goes to the wind list, packed; the keyframe keeps the rest of its air view.
        var wind = atmosphere is not null && AirView.AirKind(atmosphere) == AirKind.Diagnosed && AirView.AirHas(atmosphere, AirField.Wind)
            ? AirPack.PackWind(atmosphere.U, atmosphere.V, atmosphere.W)
            : null;
        if (atmosphere is not null && wind is not null)
        {
            var bytes = AirPack.PackedWindBytes(wind);
            _winds.Add(new WindFrame { Time = h.Time, AirTime = atmosphere.Time, Wind = wind, Bytes = bytes });
            _windBytes += bytes;
            atmosphere = atmosphere.Copy();
            atmosphere.U = atmosphere.V = atmosphere.W = [];
        }

        var k = new Keyframe { Time = h.Time, Moisture = h.Moisture, Atmosphere = atmosphere, Layers = h.Layers, FireWind = h.FireWind };
        k.Bytes = KeyframeBytesOf(k.Moisture, k.Atmosphere, k.Layers, k.FireWind);
        _keys.Add(k);
        _keyBytes += k.Bytes;
    }

    private void SyncSpots(IReadOnlyList<SpotFire> spots)
    {
        var log = _spotLog;
        var i = 0;
        while (i < log.Count && i < spots.Count && log[i].Id == spots[i].Id) i++;
        if (i < log.Count)
        {
            // Diverged (or fewer): frames that counted more than the common prefix keep what is still valid.
            log.RemoveRange(i, log.Count - i);
            foreach (var f in _frames)
                if (f.SpotCount > i) f.SpotCount = i;
        }

        for (var j = i; j < spots.Count; j++) log.Add(spots[j]);
    }

    private void DropWhile(Func<double, bool> pred)
    {
        var f = _frames;
        var changed = false;
        while (f.Count > 0 && pred(f[^1].Time))
        {
            f.RemoveAt(f.Count - 1);
            changed = true;
        }

        while (_keys.Count > 0 && pred(_keys[^1].Time)) _keyBytes -= Pop(_keys).Bytes;
        while (_winds.Count > 0 && pred(_winds[^1].Time)) _windBytes -= Pop(_winds).Bytes;
        ForgetStaleWind();
        if (changed) _keyDue = true;
        while (_embs.Count > 0 && pred(_embs[^1].Time)) _embBytes -= Pop(_embs).Bytes;
        if (_head is not null && pred(_head.Time))
        {
            // The newest snapshot is gone but its fire arrays stay valid for every time up to the truncation point.
            _fireSrc = _head.Fire;
            _fireSrcBytes = FireBytes(_head.Fire);
            _head = null;
            _headBytes = 0;
            changed = true;
        }

        if (f.Count == 0)
        {
            _keys = [];
            _embs = [];
            _winds = [];
            _keyBytes = _embBytes = _windBytes = 0;
            _fireSrc = null;
            _fireSrcBytes = 0;
            _spotLog.Clear();
            _burnEnd = null;
            _head = null;
            _headBytes = 0;
        }
        else if (changed && _burnEnd is not null)
        {
            // Cells that burnt out after the last kept step were still burning then.
            var last = f[^1].Time;
            var end = _burnEnd;
            for (var k = 0; k < end.Length; k++)
                if (end[k] > last) end[k] = float.PositiveInfinity;
        }

        if (changed)
        {
            _cache = null;
            _gen++;
        }
    }

    private static T Pop<T>(List<T> list)
    {
        var last = list[^1];
        list.RemoveAt(list.Count - 1);
        return last;
    }

    private void EnforceBudget()
    {
        var over = TotalBytes > MaxBytes;
        // After the budget is first reached the wind list is held to its share at every step.
        if (!over && !_pressed) return;
        _pressed = true;
        var room = Math.Max(0, MaxBytes - _headBytes - _fireSrcBytes - BufBytes() - (_burnEnd?.Length * 4.0 ?? 0) - _spotLog.Count * SpotBytes);
        var headT = _frames[^1].Time;
        var hasWind = _winds.Count > 0;
        var keyShare = hasWind ? ShareWindKeys : ShareKeys;
        var embShare = hasWind ? ShareWindEmbers : ShareEmbers;
        var frameShare = hasWind ? ShareWindFrames : ShareFrames;
        if (over && _keyBytes > room * keyShare)
        {
            var before = _keys.Count;
            _keys = Fit(_keys, headT, _keyEvery, room * keyShare);
            _keyBytes = _keys.Sum(e => e.Bytes);
            if (_keys.Count < before) _thinned++;
        }

        if (_winds.Count > 0 && _windBytes > room * ShareWind)
        {
            var cap = room * ShareWind;
            _winds = Fit(_winds, headT, _keyEvery, cap);
            var bytes = _winds.Sum(e => e.Bytes);
            while (bytes > cap && _winds.Count > 0)
            {
                bytes -= _winds[0].Bytes;
                _winds.RemoveAt(0);
            }

            _windBytes = bytes;
            ForgetStaleWind();
        }

        if (!over) return;
        if (_embBytes > room * embShare)
        {
            var before = _embs.Count;
            _embs = Fit(_embs, headT, _step, room * embShare);
            _embBytes = _embs.Sum(e => e.Bytes);
            if (_embs.Count < before) _thinned++;
        }

        if (_frames.Count * FrameBytes > room * frameShare)
        {
            var before = _frames.Count;
            _frames = Fit(_frames, headT, _step, room * frameShare);
            if (_frames.Count < before) _thinned++;
        }
    }

    /// <summary>Index of the last entry with time ≤ t (0 if t is before all).</summary>
    private static int AtOrBeforeIndex<T>(List<T> list, double t)
        where T : IEntry
    {
        var lo = 0;
        var hi = list.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) >> 1;
            if (list[mid].Time <= t) lo = mid;
            else hi = mid - 1;
        }

        return Math.Max(0, lo);
    }

    private static T? Nearest<T>(List<T> list, double t)
        where T : class, IEntry
    {
        if (list.Count == 0) return null;
        var i = AtOrBeforeIndex(list, t);
        var a = list[i];
        var b = i + 1 < list.Count ? list[i + 1] : null;
        return b is not null && Math.Abs(b.Time - t) < Math.Abs(a.Time - t) ? b : a;
    }

    /// <summary>Keep the first, the last and any entry at least max(base, age / R) after the previous kept one, R tightening until it fits.</summary>
    private static List<T> Fit<T>(List<T> list, double headT, double baseS, double cap)
        where T : IEntry
    {
        static double Sum(List<T> l) => l.Sum(e => e.Bytes);
        var bytes = Sum(list);
        if (bytes <= cap) return list;
        var result = list;
        foreach (var r in (double[])[64, 32, 16, 8, 4, 2, 1, 0.5])
        {
            if (result.Count <= 2) break;
            var kept = new List<T> { result[0] };
            var lastT = result[0].Time;
            for (var i = 1; i < result.Count - 1; i++)
            {
                var e = result[i];
                if (e.Time - lastT >= Math.Max(baseS, (headT - e.Time) / r) - Eps)
                {
                    kept.Add(e);
                    lastT = e.Time;
                }
            }

            kept.Add(result[^1]);
            result = kept;
            bytes = Sum(result);
            if (bytes <= cap * 0.9) return result;
        }

        while (bytes > cap && result.Count > 2)
        {
            bytes -= result[1].Bytes;
            result.RemoveAt(1);
        }

        return result;
    }

    private static double FireBytes(FireField? f) => f is null
        ? 0
        : (f.ArrivalTime?.Length * 4.0 ?? 0) + (f.BurnState?.Length ?? 0) + (f.Ros?.Length * 4.0 ?? 0) + (f.Intensity?.Length * 4.0 ?? 0)
            + (f.FlameHeight?.Length * 4.0 ?? 0) + (f.SpreadDir?.Length * 4.0 ?? 0) + (f.Driver?.Length ?? 0) + (f.Phase?.Length ?? 0);

    private static double AtmosphereBytes(AtmosphereView? a)
    {
        if (a is null) return 0;
        float[]?[] arrays = [a.Levels, a.TerrainHeight, a.SurfaceU, a.SurfaceV, a.U, a.V, a.W, a.ThetaAnomaly, a.Smoke];
        return arrays.Sum(x => x?.Length * 4.0 ?? 0);
    }

    /// <summary>Retained bytes of the parts a keyframe holds.</summary>
    public static double KeyframeBytesOf(float[]? moisture, AtmosphereView? atmosphere, OrderedDictionary<string, float[]>? layers, FireWindRaster? fireWind)
    {
        var b = 256 + (moisture?.Length * 4.0 ?? 0) + AtmosphereBytes(atmosphere) + (fireWind is null ? 0 : Fs.Solver.Core.FireWind.FireWindBytes(fireWind));
        if (layers is not null)
            foreach (var v in layers.Values) b += v.Length * 4.0;
        return b;
    }

    /// <summary>Approximate retained bytes of a whole snapshot.</summary>
    public static double EstimateSnapshotBytes(SimSnapshot s) =>
        2048 + FireBytes(s.Fire) + KeyframeBytesOf(s.Moisture, s.Atmosphere, s.Layers, s.FireWind) + (s.Embers?.Data?.Length * 4.0 ?? 0)
        + (s.SpotFires?.Length ?? 0) * 64.0 + (s.Insights?.Length ?? 0) * 1024.0;
}
