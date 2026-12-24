// Calls the C# fire model as record.ts saw the TypeScript one called, and compares everything it gave after each call.
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.FireSpread;

using Terrain = Fs.Solver.Core.Terrain;

internal sealed class ModelReplay(Recording rec)
{
    private FireSpreadModel _model = null!;
    private Func<FireSpreadModel> _make = null!;
    private Rng _rng = null!;
    private FuelMapExt _fuel = null!;
    private SpreadEnvironment? _env;
    private int _n;
    private byte[] _mask = [];
    private float[] _dirX = [];
    private float[] _dirY = [];
    private readonly List<string> _differences = [];
    private StepTape? _tape;
    // A step of the app ends with its minute tasks, when it has them: the tape is read after those.
    private bool _tapeDue;

    public int Calls { get; private set; }
    public int Steps { get; private set; }
    public int Probes { get; private set; }

    /// <summary>After this many steps the model is replaced by a new one restored from its checkpoint; 0 = never.</summary>
    public int RestoreAfterStep { get; init; }

    public bool Restored { get; private set; }

    /// <summary>The probes' <c>steps.json</c> of the same run, or null: the recording made by the fixtures themselves.</summary>
    public string? TapePath { get; init; }

    /// <summary>Steps compared with the tape.</summary>
    public int TapeSteps { get; private set; }

    /// <summary>Replays the whole recording; returns the differences of the first call that differs, or an empty list.</summary>
    public IReadOnlyList<string> Run()
    {
        _tape = TapePath is null ? null : new StepTape(TapePath);
        foreach (string line in rec.Lines)
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            Call(doc.RootElement);
            if (_differences.Count > 0) break;
        }
        if (_differences.Count == 0) EndStep();
        return _differences;
    }

    private void Differ(string what) => _differences.Add($"call {Calls}: {what}");

    private void EndStep()
    {
        if (!_tapeDue) return;
        _tapeDue = false;
        foreach (string d in _tape!.Differences(Steps - 1, _model.Field, _rng.State)) Differ(d);
        TapeSteps++;
    }

    private void Call(JsonElement e)
    {
        string op = e.GetProperty("op").GetString()!;
        if (op == "ctor")
        {
            Construct(e);
            return;
        }
        // These calls belong to the next step of the app.
        if (op is "ignite" or "igniteAt" or "refreshMoistureCache" or "refreshMasks" or "prepare" or "step" or "stepFixed" or "refreshFuel") EndStep();
        switch (op)
        {
            case "setTime":
                _model.SetTime(Recording.Number(e, "t"));
                break;
            case "ignite":
                Environment_(e);
                _model.Ignite(Recording.IgnitionOf(e.GetProperty("ign")));
                break;
            case "igniteAt":
                {
                    Environment_(e);
                    JsonElement d = e.GetProperty("driver");
                    double x = Recording.Number(e, "x");
                    double y = Recording.Number(e, "y");
                    double time = Recording.Number(e, "time");
                    bool lit = d.ValueKind == JsonValueKind.Null ? _model.IgniteAt(x, y, time) : _model.IgniteAt(x, y, time, (SpreadDriver)d.GetInt32());
                    if (lit != Recording.Flag(e, "ret")) Differ($"igniteAt gave {lit}");
                    break;
                }
            case "refreshMoistureCache":
                _model.RefreshMoistureCache(Environment_(e)!);
                break;
            case "refreshMasks":
                _model.RefreshMasks(Environment_(e)!);
                break;
            case "prepare":
                _model.Prepare(Environment_(e)!);
                break;
            case "step":
                _model.Step(Recording.Number(e, "dt"), Environment_(e)!);
                Steps++;
                break;
            case "stepFixed":
                _model.StepFixed(Recording.Number(e, "dt"), Environment_(e)!);
                break;
            case "minuteTasks":
                _model.MinuteTasks(Environment_(e)!);
                break;
            case "refreshFuel":
                {
                    CopyFuel(rec.FuelOf(e.GetProperty("fuel")));
                    JsonElement cells = e.GetProperty("cells");
                    _model.RefreshFuel(cells.ValueKind == JsonValueKind.Null ? null : [.. cells.EnumerateArray().Select(c => c.GetInt32())]);
                    break;
                }
            case "headCells":
                {
                    JsonElement min = e.GetProperty("min");
                    int count = min.ValueKind == JsonValueKind.Null
                        ? _model.HeadCells(_mask, _dirX, _dirY)
                        : _model.HeadCells(_mask, _dirX, _dirY, Recording.Number(min));
                    if (count != e.GetProperty("ret").GetInt32()) Differ($"headCells gave {count}, not {e.GetProperty("ret")}");
                    Calls++;
                    return;
                }
            case "headCellsOut":
                HeadCellsOut(e);
                return;
            case "takeDebrisIgnitions":
                TakeDebris(e.GetProperty("ret"));
                Calls++;
                return;
            case "takeBreachEvents":
                TakeBreaches(e.GetProperty("ret"));
                Calls++;
                return;
            case "probe":
                Probe(e);
                Probes++;
                return;
            default:
                throw new FormatException($"unknown call {op}");
        }
        Calls++;
        CompareState(op, e.GetProperty("state"));
        if (op == "minuteTasks") EndStep();
        if (op != "step") return;
        _tapeDue = _tape is not null;
        if (Steps == RestoreAfterStep) Restore();
    }

    private void Construct(JsonElement e)
    {
        Terrain terrain = rec.TerrainOf(e.GetProperty("terrain"));
        var features = rec.FeaturesOf(e.GetProperty("features"), terrain, rec.DerivedOf(e.GetProperty("derived")));
        _fuel = rec.FuelOf(e.GetProperty("fuel"));
        SimOptions opts = SimOptions.Default();
        opts.MountainPhenomena = Recording.Flag(e, "mountainPhenomena");
        uint state = e.GetProperty("rng").GetUInt32();
        _rng = new Rng(1) { State = state };
        _make = () => new FireSpreadModel(terrain, _fuel, features, opts, _rng);
        _model = _make();
        _n = terrain.Grid.Nx * terrain.Grid.Ny;
        _mask = new byte[_n];
        _dirX = new float[_n];
        _dirY = new float[_n];
    }

    private void Restore()
    {
        FireSpreadCheckpoint saved = _model.Checkpoint();
        _model = _make();
        _model.Restore(saved);
        Restored = true;
    }

    private SpreadEnvironment? Environment_(JsonElement e)
    {
        JsonElement env = e.GetProperty("env");
        if (env.ValueKind == JsonValueKind.Null) return null;
        return _env = rec.EnvironmentOf(env, _env, _n);
    }

    /// <summary>The model holds the fuel map it was made with: an edit changes that map in place.</summary>
    private void CopyFuel(FuelMapExt edited)
    {
        foreach (var property in typeof(FuelMapExt).GetProperties())
        {
            if (property.GetValue(edited) is Array from && property.GetValue(_fuel) is Array to) from.CopyTo(to, 0);
        }
    }

    private void HeadCellsOut(JsonElement e)
    {
        var x = new float[_n];
        var y = new float[_n];
        for (int k = 0; k < _n; k++)
        {
            if (_mask[k] == 0) continue;
            x[k] = _dirX[k];
            y[k] = _dirY[k];
        }
        Text("headCells mask", e.GetProperty("mask"), Recording.Digest(_mask));
        Text("headCells dirX", e.GetProperty("dirX"), Recording.Digest(x));
        Text("headCells dirY", e.GetProperty("dirY"), Recording.Digest(y));
    }

    private void TakeDebris(JsonElement want)
    {
        DebrisIgnition[] got = _model.TakeDebrisIgnitions();
        if (got.Length != want.GetArrayLength())
        {
            Differ($"{got.Length} debris ignitions, not {want.GetArrayLength()}");
            return;
        }
        for (int i = 0; i < got.Length; i++)
        {
            JsonElement w = want[i];
            Same("debris x", w.GetProperty("x"), got[i].X);
            Same("debris y", w.GetProperty("y"), got[i].Y);
            Same("debris time", w.GetProperty("time"), got[i].Time);
            Same("debris sourceCell", w.GetProperty("sourceCell"), got[i].SourceCell);
            Same("debris travel", w.GetProperty("travel"), got[i].Travel);
            Text("debris emberClass", w.GetProperty("emberClass"), Wire<EmberClass>.Name(got[i].EmberClass));
        }
    }

    private void TakeBreaches(JsonElement want)
    {
        BreachEvent[] got = _model.TakeBreachEvents();
        if (got.Length != want.GetArrayLength())
        {
            Differ($"{got.Length} breach events, not {want.GetArrayLength()}");
            return;
        }
        for (int i = 0; i < got.Length; i++)
        {
            JsonElement w = want[i];
            Same("breach cell", w.GetProperty("cell"), got[i].Cell);
            Same("breach time", w.GetProperty("time"), got[i].Time);
            Same("breach probability", w.GetProperty("probability"), got[i].Probability);
            if (got[i].Breached != Recording.Flag(w, "breached")) Differ("breach outcome");
        }
    }

    // ── The state after a call ──

    private void CompareState(string op, JsonElement want)
    {
        Dictionary<string, object> got = StateOf(_model);
        int expected = 0;
        foreach (JsonProperty p in want.EnumerateObject())
        {
            expected++;
            // A checkpoint keeps the touched cells only, so phi differs in a few others after a restore, in the TypeScript too.
            if (Restored && p.Name == "ls.phi") continue;
            if (!got.TryGetValue(p.Name, out object? value)) Differ($"{op}: {p.Name} is missing");
            else Compare($"{op}: {p.Name}", p.Value, value);
        }
        if (expected != got.Count) Differ($"{op}: {got.Count} state entries, not {expected}");
    }

    private void Compare(string name, JsonElement want, object got)
    {
        switch (got)
        {
            case Array a when want.ValueKind == JsonValueKind.String:
                Text(name, want, Recording.Digest(a));
                break;
            // A recording made with FS_DUMP: name the first element that differs.
            case Array a when want.ValueKind == JsonValueKind.Object && want.TryGetProperty("a", out JsonElement dump):
                if (want.GetProperty("h").GetString() != Recording.Digest(a)) Differ($"{name} {FirstDifference(a, dump)}");
                break;
            case Dictionary<string, object> o:
                foreach (JsonProperty p in want.EnumerateObject())
                {
                    if (!o.TryGetValue(p.Name, out object? v)) Differ($"{name}.{p.Name} is missing");
                    else Compare($"{name}.{p.Name}", p.Value, v);
                }
                if (want.EnumerateObject().Count() != o.Count) Differ($"{name} has {o.Count} members");
                break;
            case object[] list:
                if (want.GetArrayLength() != list.Length) Differ($"{name}: {list.Length} items, not {want.GetArrayLength()}");
                else for (int i = 0; i < list.Length; i++) Compare($"{name}[{i}]", want[i], list[i]);
                break;
            case bool b:
                if (want.ValueKind != (b ? JsonValueKind.True : JsonValueKind.False)) Differ($"{name} is {b}");
                break;
            case string s:
                Text(name, want, s);
                break;
            case double d:
                Same(name, want, d);
                break;
            case int i:
                Same(name, want, i);
                break;
            case uint u:
                Same(name, want, u);
                break;
            default:
                Differ($"{name}: {got.GetType()} against {want.ValueKind}");
                break;
        }
    }

    private string FirstDifference(Array got, JsonElement dump)
    {
        Array want = got switch
        {
            float[] => rec.Array<float>(dump),
            double[] => rec.Array<double>(dump),
            byte[] => rec.Array<byte>(dump),
            int[] => rec.Array<int>(dump),
            _ => throw new ArgumentException($"no dump of {got.GetType()}"),
        };
        if (want.Length != got.Length) return $"has {got.Length} elements, not {want.Length}";
        int count = 0;
        string first = "";
        for (int i = 0; i < got.Length; i++)
        {
            object g = got.GetValue(i)!;
            object w = want.GetValue(i)!;
            if (g.Equals(w)) continue;
            if (count++ == 0) first = FormattableString.Invariant($"[{i}] is {g:R}, not {w:R}");
        }
        return $"{first} ({count} differ)";
    }

    private void Text(string name, JsonElement want, string got)
    {
        if (want.GetString() != got) Differ($"{name} is {got}, not {want.GetString()}");
    }

    private void Same(string name, JsonElement want, double got)
    {
        double w = Recording.Number(want);
        if (double.IsNaN(w) && double.IsNaN(got)) return;
        if (BitConverter.DoubleToInt64Bits(w) != BitConverter.DoubleToInt64Bits(got)) Differ(FormattableString.Invariant($"{name} is {got:R}, not {w:R}"));
    }

    private static Dictionary<string, object> StateOf(FireSpreadModel model)
    {
        var o = new Dictionary<string, object>();
        FireField f = model.Field;
        o["field.arrivalTime"] = f.ArrivalTime;
        o["field.burnState"] = f.BurnState;
        o["field.ros"] = f.Ros;
        o["field.intensity"] = f.Intensity;
        o["field.flameHeight"] = f.FlameHeight;
        o["field.spreadDir"] = f.SpreadDir;
        o["field.driver"] = f.Driver;
        o["field.phase"] = f.Phase;
        FireAux a = model.Aux();
        o["aux.vls"] = a.Vls;
        o["aux.vlsActive"] = a.VlsActive;
        o["aux.sep"] = a.Sep;
        o["aux.attach"] = a.Attach;
        o["aux.junction"] = a.Junction;
        o["aux.build"] = a.Build;
        o["aux.heatFlux"] = a.HeatFlux;
        o["aux.frontDist"] = a.FrontDist;
        o["aux.nc"] = a.Nc;
        o["aux.cfb"] = a.Cfb;
        o["aux.direction"] = a.Direction;
        o["aux.front"] = a.Front;
        o["aux.frontNormalX"] = a.FrontNormalX;
        o["aux.frontNormalY"] = a.FrontNormalY;
        var ls = model.LevelSet;
        o["ls.phi"] = ls.Phi;
        o["ls.sA2"] = ls.SA2;
        o["ls.sB2"] = ls.SB2;
        o["ls.sC"] = ls.SC;
        o["ls.sEx"] = ls.SEx;
        o["ls.sEy"] = ls.SEy;
        o["ls.sVls"] = ls.SVls;
        o["ls.sJun"] = ls.SJun;
        o["ls.sBurnt"] = ls.SBurnt;
        o["ls.sTx"] = ls.STx;
        o["ls.sTy"] = ls.STy;
        o["ls.prepStamp"] = ls.PrepStamp;
        o["ls.inBand"] = ls.InBand;
        o["heatRelease"] = model.HeatRelease();
        o["crownShare"] = model.CrownShare();
        o["frontCells"] = model.FrontCells();
        FireSpreadCheckpoint cp = model.Checkpoint();
        o["cp.band"] = cp.Band;
        o["cp.touched"] = cp.Cells.Touched;
        foreach (var (name, values) in cp.Cells.Arrays) o["cp." + name] = values;
        o["cp.active"] = cp.Active;
        o["cp.burnFront"] = cp.BurnFront;
        o["cp.junList"] = cp.JunList;
        o["cp.pendingIgn"] = cp.PendingIgn;
        o["cp.pendingDrv"] = cp.PendingDrv;
        o["cp.zones.active"] = cp.Zones.Active;
        o["cp.zones.tAct"] = cp.Zones.TAct;
        o["cp.zones.tp"] = cp.Zones.Tp;
        o["cp.zones.last"] = cp.Zones.Last;
        FireSpreadScalars s = cp.Scalars;
        o["scalars"] = new Dictionary<string, object>
        {
            ["t"] = cp.T, ["stamp"] = cp.Stamp, ["subCount"] = cp.SubCount, ["rng"] = cp.Rng, ["zoneCount"] = cp.Zones.Count,
            ["firstOrigin"] = s.FirstOrigin, ["lastMinuteT"] = s.LastMinuteT, ["frontDistT"] = s.FrontDistT, ["heatT0"] = s.HeatT0,
            ["heatT1"] = s.HeatT1, ["firePower"] = s.FirePower, ["headIndex"] = a.HeadIndex, ["leftDomain"] = a.LeftDomain,
            ["mCacheSet"] = s.MCacheSet, ["masksOn"] = s.MasksOn, ["prepared"] = s.Prepared, ["firePowerW"] = model.FirePowerW(),
            ["maxStableDt"] = model.MaxStableDt(),
        };
        o["pendingDebris"] = cp.PendingDebris.Select(d => (object)new Dictionary<string, object>
        {
            ["time"] = d.Time, ["x"] = d.X, ["y"] = d.Y, ["source"] = d.Source, ["travel"] = d.Travel,
        }).ToArray();
        o["debris"] = cp.Debris.Select(d => (object)new Dictionary<string, object> { ["t"] = d.T, ["path"] = Recording.Digest(d.Path) }).ToArray();
        o["overCap"] = cp.OverCap.Select(c => (object)new Dictionary<string, object>
        {
            ["k"] = c.K, ["intensity"] = c.Intensity, ["flameHeight"] = c.FlameHeight, ["nc"] = c.Nc,
        }).ToArray();
        return o;
    }

    // ── What the explanations read ──

    private void Probe(JsonElement e)
    {
        SpreadEnvironment env = Environment_(e)!;
        foreach (JsonElement c in e.GetProperty("cells").EnumerateArray())
        {
            int k = c.GetProperty("k").GetInt32();
            CellEvaluation ev = _model.EvaluateCell(k, env);
            SpreadFactors fx = _model.FactorsAt(k);
            JsonElement w = c.GetProperty("ev");
            string at = $"cell {k} evaluation ";
            Same(at + "ros", w.GetProperty("ros"), ev.Ros);
            Same(at + "rH", w.GetProperty("rH"), ev.RH);
            Same(at + "rB", w.GetProperty("rB"), ev.RB);
            Same(at + "rF", w.GetProperty("rF"), ev.RF);
            Same(at + "headDir", w.GetProperty("headDir"), ev.HeadDir);
            Same(at + "lb", w.GetProperty("lb"), ev.Lb);
            Same(at + "intensity", w.GetProperty("intensity"), ev.Intensity);
            Same(at + "flameHeight", w.GetProperty("flameHeight"), ev.FlameHeight);
            Same(at + "phase", w.GetProperty("phase"), ev.Phase);
            Same(at + "driver", w.GetProperty("driver"), (int)ev.Driver);
            if (ev.Validated != Recording.Flag(w, "validated")) Differ(at + "validated");
            Factors_(at, w.GetProperty("factors"), ev.Factors);
            Factors_($"cell {k} factorsAt ", c.GetProperty("fx"), fx);
            Same($"cell {k} age", c.GetProperty("age"), _model.AgeAt(k));
            Same($"cell {k} consumed", c.GetProperty("consumed"), _model.FuelConsumed(k));
            if (_model.ValidatedAt(k) != Recording.Flag(c, "validated")) Differ($"cell {k} validatedAt");
            if (_differences.Count > 0) return;
        }
        var (field, aux) = _model.Shown();
        JsonElement s = e.GetProperty("shown");
        Text("shown ros", s.GetProperty("ros"), Recording.Digest(field.Ros));
        Text("shown intensity", s.GetProperty("intensity"), Recording.Digest(field.Intensity));
        Text("shown flameHeight", s.GetProperty("flameHeight"), Recording.Digest(field.FlameHeight));
        Text("shown nc", s.GetProperty("nc"), Recording.Digest(aux.Nc));
    }

    private void Factors_(string at, JsonElement w, SpreadFactors f)
    {
        Same(at + "base", w.GetProperty("base"), f.Base);
        Same(at + "wind", w.GetProperty("wind"), f.Wind);
        Same(at + "moisture", w.GetProperty("moisture"), f.Moisture);
        Same(at + "fuel", w.GetProperty("fuel"), f.Fuel);
        Same(at + "slope", w.GetProperty("slope"), f.Slope);
        Same(at + "terrain", w.GetProperty("terrain"), f.Terrain);
        Optional(at + "build", w, "build", f.Build);
        Optional(at + "fireWindShare", w, "fireWindShare", f.FireWindShare);
        Optional(at + "direction", w, "direction", f.Direction);
    }

    private void Optional(string name, JsonElement o, string member, double? got)
    {
        bool has = o.TryGetProperty(member, out JsonElement want);
        if (has != got.HasValue) Differ($"{name} present: {got.HasValue}, not {has}");
        else if (has) Same(name, want, got!.Value);
    }
}
