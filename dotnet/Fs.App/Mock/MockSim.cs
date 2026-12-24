// MockSimController: plausible synthetic snapshots, spot fires, embers, insight cards and explanations, so the screens
// can be built and tested before the real engine is wired in. From src/ui/mockSim.ts.
using Fs.Solver;
using static Fs.App.Core.Units;
using static Fs.App.Format;
using Direction = Fs.App.Mock.MockWindDirection;

namespace Fs.App.Mock;

public sealed class MockSimController : ISimController
{
    private const double ResidenceS = 20 * 60;
    private const int TickMs = 70;
    /// <summary>Simulated seconds computed per tick at least.</summary>
    private const double TickSimS = 600;

    private static readonly Dictionary<InsightKind, InsightConfidence> Confidence = new()
    {
        [InsightKind.UpslopeRun] = InsightConfidence.Physics, [InsightKind.DownslopeBacking] = InsightConfidence.Physics, [InsightKind.GullyChimney] = InsightConfidence.RuleOfThumb,
        [InsightKind.EruptiveSlope] = InsightConfidence.ModelEstimate, [InsightKind.RidgeCrest] = InsightConfidence.RuleOfThumb, [InsightKind.LeeSlopeEddy] = InsightConfidence.SubGrid,
        [InsightKind.VorticityLateralSpread] = InsightConfidence.SubGrid, [InsightKind.Spotting] = InsightConfidence.ModelEstimate, [InsightKind.SpotFire] = InsightConfidence.ModelEstimate,
        [InsightKind.MassSpotting] = InsightConfidence.ModelEstimate, [InsightKind.WindChange] = InsightConfidence.RuleOfThumb, [InsightKind.MoistGully] = InsightConfidence.RuleOfThumb,
        [InsightKind.AspectDryFuel] = InsightConfidence.Physics, [InsightKind.HeavyFuel] = InsightConfidence.Physics, [InsightKind.RecentBurn] = InsightConfidence.Physics, [InsightKind.CrownFire] = InsightConfidence.RuleOfThumb,
    };

    private readonly Lock _gate = new();
    private ScenarioData? _scenario;
    private FuelMap? _baseFuel;
    private FuelMap? _fuel;
    private List<Ignition> _ignitions = [];
    private List<(ScenarioEdit Edit, double Time)> _edits = [];
    private List<SpotFire> _spots = [];
    private float[]? _moistureDelta;
    private MockFireResult? _result;
    private bool _dirty = true;
    private double _time;
    private double _target;
    private Timer? _timer;
    private (double Coupling, bool Embers, bool Mountain) _options = (1, true, true);
    private readonly Dictionary<string, double> _lastInsight = [];
    private IReadOnlyList<WindChange> _windChanges = [];
    private (string Key, WeatherSeries Series)? _wx;
    private double _msPerSimMinute;
    private int _insightSeq;
    private bool _disposed;
    private int _maxEmbers = 4000;
    private double _step = 60;

    /// <summary>Last quality tier requested (recorded only).</summary>
    public QualityTier? Quality { get; private set; }

    private event Action<Insight[]>? Ready;
    private event Action<SimSnapshot>? Snapshot;
    private event Action<SimStatus>? Status;
#pragma warning disable CS0414 // The demo engine has no errors to report.
    private event Action<string>? Error;
#pragma warning restore CS0414
    private event Action<double>? Rewound;

    public Action OnReady(Action<Insight[]> cb)
    {
        Ready += cb;
        return () => Ready -= cb;
    }

    public Action OnSnapshot(Action<SimSnapshot> cb)
    {
        Snapshot += cb;
        return () => Snapshot -= cb;
    }

    public Action OnStatus(Action<SimStatus> cb)
    {
        Status += cb;
        return () => Status -= cb;
    }

    public Action OnError(Action<string> cb)
    {
        Error += cb;
        return () => Error -= cb;
    }

    public Action OnRewound(Action<double> cb)
    {
        Rewound += cb;
        return () => Rewound -= cb;
    }

    public async Task<Insight[]> Init(ScenarioData scenario)
    {
        Insight[] forecast;
        lock (_gate)
        {
            Pause();
            _scenario = scenario;
            _baseFuel = scenario.Fuel;
            _fuel = CloneFuel(scenario.Fuel);
            _ignitions = [.. scenario.Ignitions];
            _edits = scenario.Edits.Select(e => (e, e is WindDirectionEdit w ? w.Time : 0)).ToList();
            _wx = null;
            _result = null;
            _dirty = true;
            _options = (scenario.Options.Coupling, scenario.Options.Embers, scenario.Options.MountainPhenomena);
            _maxEmbers = scenario.Options.MaxEmbers;
            _step = Math.Max(1, scenario.Options.SnapshotInterval > 0 ? scenario.Options.SnapshotInterval : 60);
            _time = 0;
            _target = 0;
            _lastInsight.Clear();
            RebuildFuel();
            _windChanges = WeatherCalc.DetectWindChanges(scenario.Weather.Hours)
                .Where(c => c.Time > scenario.StartTime && c.Time < scenario.StartTime + scenario.Duration * 1000).ToList();
            forecast = _windChanges.Select(WindChangeForecast).ToArray();
        }

        await Task.Delay(30);
        Ready?.Invoke(forecast);
        lock (_gate) EmitSnapshot(0, 0);
        return forecast;
    }

    public void Run(double until)
    {
        lock (_gate)
        {
            if (_scenario is null) return;
            _target = Math.Min(until, _scenario.Duration);
            if (_time >= _target)
            {
                EmitStatus(false);
                return;
            }

            if (_timer is null)
            {
                _timer = new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
                _timer.Change(TickMs, Timeout.Infinite);
            }

            EmitStatus(true);
        }
    }

    public void Pause()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            EmitStatus(false);
        }
    }

    public void Ignite(Ignition ignition)
    {
        lock (_gate)
        {
            _ignitions.Add(ignition);
            _dirty = true;
            if (ignition.Time < _time) RewindTo(ignition.Time);
        }
    }

    public void Edit(ScenarioEdit edit, double time)
    {
        lock (_gate)
        {
            var e = edit;
            if (edit is WindDirectionEdit w)
            {
                var copy = (WindDirectionEdit)w.Copy();
                copy.Time = Direction.Time(w.Time, _scenario?.Duration ?? double.PositiveInfinity);
                e = copy;
            }

            var at = e is WindDirectionEdit d ? d.Time : time;
            _edits = _edits.Where(x => x.Edit.Id != e.Id).ToList();
            _edits.Add((e, at));
            RebuildFuel();
            _dirty = true;
            if (at < _time) RewindTo(at);
        }
    }

    public void RemoveEdit(string id)
    {
        lock (_gate)
        {
            var gone = _edits.Select(x => x.Edit).OfType<WindDirectionEdit>().FirstOrDefault(e => e.Id == id);
            _edits = _edits.Where(e => e.Edit.Id != id).ToList();
            RebuildFuel();
            _dirty = true;
            if (gone is not null && Direction.RerunFrom(gone) < _time) RewindTo(Direction.RerunFrom(gone));
        }
    }

    public void RemoveIgnition(string id)
    {
        lock (_gate)
        {
            var ign = _ignitions.Find(i => i.Id == id);
            if (ign is null) return;
            _ignitions = _ignitions.Where(i => i.Id != id).ToList();
            _dirty = true;
            if (ign.Time < _time) RewindTo(ign.Time);
        }
    }

    public void Rewind(double time)
    {
        lock (_gate)
        {
            RewindTo(time);
            EmitStatus(_timer is not null);
        }
    }

    private void RewindTo(double time)
    {
        _time = SnapTime(Math.Max(0, time));
        foreach (var k in _lastInsight.Where(p => p.Value > _time).Select(p => p.Key).ToList()) _lastInsight.Remove(k);
        Rewound?.Invoke(_time);
    }

    public void SetOption(SimOptionKey key, SimOptionValue option)
    {
        lock (_gate)
        {
            var value = option.Flag is { } flag ? flag ? 1 : 0 : option.Number;
            switch (key)
            {
                case SimOptionKey.Coupling: _options.Coupling = value; break;
                case SimOptionKey.MaxEmbers: _maxEmbers = (int)Math.Max(0, value); break;
                case SimOptionKey.SnapshotInterval:
                    if (double.IsFinite(value) && value > 0) _step = Math.Max(1, Math.Min(3600, value));
                    return;
                case SimOptionKey.MaxStepS: return;
                case SimOptionKey.Embers: _options.Embers = value != 0; break;
                case SimOptionKey.MountainPhenomena: _options.Mountain = value != 0; break;
            }

            _dirty = true;
        }
    }

    public void SetQuality(QualityTier tier) => Quality = tier;

    public async Task<CellExplanation> Explain(double x, double y, double? time = null)
    {
        await Task.Delay(40);
        lock (_gate) return ExplainNow(x, y, time ?? _time);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            Ready = null;
            Snapshot = null;
            Status = null;
            Error = null;
            Rewound = null;
            _scenario = null;
            _result = null;
        }
    }

    // ── internals ──

    private double SnapTime(double t) => Math.Floor(t / _step + 1e-9) * _step;

    private void EmitStatus(bool running)
    {
        if (_disposed) return;
        Status?.Invoke(new SimStatus { Time = _time, Running = running, Speed = running ? Math.Max(_step, TickSimS) / (TickMs / 1000.0) : 0, Until = _target });
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_scenario is null || _timer is null) return;
            if (_time >= _target)
            {
                Pause();
                return;
            }

            var prev = _time;
            var reach = Math.Min(_target, prev + Math.Max(_step, TickSimS));
            _time = reach >= _target ? _target : Math.Max(prev + 1, SnapTime(reach));
            EmitSnapshot(prev, _time);
            if (_time >= _target) Pause();
            else
            {
                EmitStatus(true);
                _timer?.Change(TickMs, Timeout.Infinite);
            }
        }
    }

    private void RebuildFuel()
    {
        if (_baseFuel is null) return;
        var fuel = CloneFuel(_baseFuel);
        var g = fuel.Grid;
        var delta = new float[g.Nx * g.Ny];
        var anyDelta = false;
        foreach (var (edit, _) in _edits)
        {
            if (edit is not FuelEdit fe) continue;
            ForEachCellIn(g, fe, k =>
            {
                ApplyFuelEditCell(fuel, fe, k);
                if (fe.MoistureDelta is { } d && d != 0)
                {
                    delta[k] = (float)(delta[k] + d);
                    anyDelta = true;
                }
            });
        }

        _fuel = fuel;
        _moistureDelta = anyDelta ? delta : null;
    }

    private List<WindEdit> WindEdits() => _edits.Select(e => e.Edit).OfType<WindEdit>().ToList();

    private List<WindDirectionEdit> DirectionEdits() => Direction.Edits(_edits.Select(e => e.Edit));

    /// <summary>The forecast with the active Wind direction changes applied (memoised).</summary>
    private WeatherSeries WindSeries()
    {
        var sc = _scenario!;
        var list = DirectionEdits();
        var key = string.Join(';', list.Select(e => FormattableString.Invariant($"{e.Id},{e.Dir},{e.Time}")));
        if (_wx?.Key != key) _wx = (key, list.Count > 0 ? TurnedSeries(list) : sc.Weather);
        return _wx!.Value.Series;
    }

    /// <summary>The added stamps get the speed weatherAt gives the forecast there, so a change turns the wind only.</summary>
    private WeatherSeries TurnedSeries(List<WindDirectionEdit> list)
    {
        var sc = _scenario!;
        var turned = Direction.Apply(sc.Weather, sc.StartTime, list).Copy();
        var have = sc.Weather.Hours.Select(h => h.Time).ToHashSet();
        turned.Hours = turned.Hours.Select(h =>
        {
            if (have.Contains(h.Time)) return h;
            var added = h.Copy();
            added.WindSpeed10 = WeatherSeriesHelpers.WeatherAt(sc.Weather, h.Time).WindSpeed10;
            return added;
        }).ToArray();
        return turned;
    }

    private List<Seed> Seeds()
    {
        var s = new List<Seed>();
        var cs = _scenario!.Terrain.Grid.CellSize;
        foreach (var ign in _ignitions)
        {
            if (ign.Kind == IgnitionKind.Point)
            {
                var (x, y) = ign.Points[0];
                var r = ign.Radius ?? cs;
                s.Add(new Seed(x, y, ign.Time));
                for (var a = 0; a < 8; a++) s.Add(new Seed(x + r * Math.Cos(a * Math.PI / 4), y + r * Math.Sin(a * Math.PI / 4), ign.Time));
            }
            else
            {
                var pts = ign.Points;
                for (var p = 0; p < pts.Length - (ign.Kind == IgnitionKind.Area ? 0 : 1); p++)
                {
                    var a = pts[p];
                    var b = pts[(p + 1) % pts.Length];
                    var length = double.Hypot(b.X - a.X, b.Y - a.Y);
                    var steps = (int)Math.Max(1, Math.Ceiling(length / cs));
                    for (var t = 0; t <= steps; t++) s.Add(new Seed(a.X + (b.X - a.X) * t / steps, a.Y + (b.Y - a.Y) * t / steps, ign.Time));
                }
            }
        }

        foreach (var sp in _spots) s.Add(new Seed(sp.X, sp.Y, sp.Time));
        return s;
    }

    private SolveInput Input()
    {
        var sc = _scenario!;
        return new SolveInput(sc.Terrain, _fuel!, WindSeries(), sc.StartTime, sc.Duration, Seeds(), WindEdits(), _moistureDelta,
            new MockFireOptions(_options.Coupling, _options.Mountain));
    }

    /// <summary>Solve, then place spot fires from intense heads (seeded), then solve again including them.</summary>
    private void EnsureSolved()
    {
        if (!_dirty && _result is not null) return;
        var started = TimeProvider.System.GetTimestamp();
        var sc = _scenario!;
        _spots = [];
        var res = MockFire.SolveArrival(Input());
        if (_options.Embers && _ignitions.Count > 0)
        {
            var spots = PlaceSpots(res);
            if (spots.Count > 0)
            {
                _spots = spots;
                res = MockFire.SolveArrival(Input());
            }
        }

        _result = res;
        _dirty = false;
        _msPerSimMinute = TimeProvider.System.GetElapsedTime(started).TotalMilliseconds / Math.Max(1, sc.Duration / 60);
    }

    private List<SpotFire> PlaceSpots(MockFireResult res)
    {
        var sc = _scenario!;
        var g = sc.Terrain.Grid;
        var rng = new Rng(sc.Options.Seed * 7919 + _ignitions.Count);
        var output = new List<SpotFire>();
        var n = g.Nx * g.Ny;
        for (double t = 600; t < sc.Duration && output.Count < 8; t += 600)
        {
            var best = -1;
            double bestI = 0;
            for (var k = 0; k < n; k++)
            {
                double a = res.Arrival[k];
                if (a > t - 600 && a <= t && res.Intensity[k] > bestI) (bestI, best) = (res.Intensity[k], k);
            }

            if (best < 0 || bestI < 2500) continue;
            if (rng.Next() > Math.Min(0.75, bestI / 12000)) continue;
            var bx = g.X0 + best % g.Nx * g.CellSize;
            var by = g.Y0 + best / g.Nx * g.CellSize;
            var w = MockFire.WindAt(WindSeries(), sc.StartTime, WindEdits(), bx, by, t);
            if (MsToKmh(w.Speed) < 15) continue;
            var dist = Math.Min(2500, Math.Max(180, rng.LogNormal(450, 0.55)));
            var az = WrapDeg(w.Dir + 180 + rng.Range(-18, 18));
            var x = bx + dist * Math.Sin(az * Math.PI / 180);
            var y = by + dist * Math.Cos(az * Math.PI / 180);
            var cell = Grids.CellAt(g, x, y);
            if (cell < 0 || !MockFire.IsBurnable((FuelType)_fuel!.Type[cell]) || res.Arrival[cell] < t + 400) continue;
            output.Add(new SpotFire { Id = output.Count + 1, X = x, Y = y, Time = t + 180, Distance = dist, Travel = dist * 1.08 });
        }

        return output;
    }

    private void EmitSnapshot(double prevT, double t)
    {
        if (_scenario is null || _disposed) return;
        EnsureSolved();
        Snapshot?.Invoke(BuildSnapshot(t, prevT));
    }

    private SimSnapshot BuildSnapshot(double t, double prevT)
    {
        var sc = _scenario!;
        var res = _result!;
        var g = sc.Terrain.Grid;
        var n = g.Nx * g.Ny;
        var fuel = _fuel!;
        var nowMs = sc.StartTime + t * 1000;
        var w = WeatherSeriesHelpers.WeatherAt(WindSeries(), nowMs);
        var hourLocal = LocalHour(nowMs, sc.Weather.Timezone);
        var fire = new FireField
        {
            Grid = g, ArrivalTime = new float[n], BurnState = new byte[n], Ros = new float[n], Intensity = new float[n],
            FlameHeight = new float[n], SpreadDir = new float[n], Driver = new byte[n], Phase = new byte[n],
        };
        var moisture = new float[n];
        int burnt = 0, burning = 0, headK = -1, mCount = 0;
        double maxRos = 0, maxI = 0, mSum = 0;
        var burningList = new List<int>();
        for (var k = 0; k < n; k++)
        {
            var type = (FuelType)fuel.Type[k];
            var m = MockFire.IsBurnable(type) ? MockFire.CellMoisture(sc.Terrain, fuel, k, w, hourLocal, _moistureDelta?[k] ?? 0) : 0;
            moisture[k] = (float)m;
            if (MockFire.IsBurnable(type))
            {
                mSum += m;
                mCount++;
            }

            double a = res.Arrival[k];
            if (a <= t)
            {
                fire.ArrivalTime[k] = (float)a;
                fire.Ros[k] = res.Ros[k];
                fire.Intensity[k] = res.Intensity[k];
                fire.FlameHeight[k] = res.FlameHeight[k];
                fire.SpreadDir[k] = res.SpreadDir[k];
                fire.Driver[k] = res.Driver[k];
                fire.Phase[k] = res.Phase[k];
                burnt++;
                if (res.Ros[k] > maxRos) maxRos = res.Ros[k];
                if (res.Intensity[k] > maxI) maxI = res.Intensity[k];
                if (t - a < ResidenceS)
                {
                    fire.BurnState[k] = (byte)BurnState.Burning;
                    burning++;
                    burningList.Add(k);
                    if (headK < 0 || res.Ros[k] > res.Ros[headK]) headK = k;
                }
                else fire.BurnState[k] = (byte)BurnState.BurntOut;
            }
            else
            {
                fire.ArrivalTime[k] = float.PositiveInfinity;
                fire.BurnState[k] = (byte)(MockFire.IsBurnable(type) ? BurnState.Unburnt : BurnState.NonFlammable);
            }
        }

        var edges = 0;
        for (var j = 0; j < g.Ny; j++)
            for (var i = 0; i < g.Nx; i++)
            {
                var k = j * g.Nx + i;
                if (!(res.Arrival[k] <= t)) continue;
                if (i + 1 < g.Nx && !(res.Arrival[k + 1] <= t)) edges++;
                if (i > 0 && !(res.Arrival[k - 1] <= t)) edges++;
                if (j + 1 < g.Ny && !(res.Arrival[k + g.Nx] <= t)) edges++;
                if (j > 0 && !(res.Arrival[k - g.Nx] <= t)) edges++;
            }

        var spots = _spots.Where(s => s.Time <= t).ToList();
        var embers = MakeEmbers(t, burningList, w.WindSpeed10, w.WindDir10);
        var df = sc.Weather.DroughtFactor ?? 8;
        var fi = WeatherCalc.Ffdi(w.Temperature, w.RelativeHumidity, MsToKmh(w.WindSpeed10), df);
        double headRos = headK >= 0 ? res.Ros[headK] : 0;
        var u = Math.Max(0.5, w.WindSpeed10);
        var nc = maxI > 0
            ? 2 * 9.81 * (headK >= 0 ? res.Intensity[headK] : maxI) * 1000 / (1.1 * 1005 * (w.Temperature + 273.15) * Math.Pow(Math.Max(0.3, u - headRos), 3))
            : 0;
        var stats = new SimStats
        {
            Time = t,
            BurntAreaHa = burnt * g.CellSize * g.CellSize / 10_000,
            BurningCells = burning,
            PerimeterKm = edges * g.CellSize / 1000,
            MaxRos = maxRos,
            MaxIntensity = maxI,
            HeadDir = headK >= 0 ? res.SpreadDir[headK] : double.NaN,
            HeadRos = headRos,
            ActiveEmbers = embers.Count,
            SpotFires = spots.Count,
            EmbersLeftDomain = (int)JsRound(spots.Count * 3.5),
            ConvectiveNumber = nc,
            Weather = w,
            DeadFuelMoistureMean = mCount > 0 ? mSum / mCount : double.NaN,
            Ffdi = fi,
            FireDangerRating = WeatherCalc.RatingFromIndex(fi).Label,
            MsPerSimMinute = _msPerSimMinute,
        };
        // No atmosphere, layers or fire wind: the demo engine has no air. Nothing is faked.
        var snap = new SimSnapshot { Time = t, Fire = fire, Moisture = moisture, Embers = embers, SpotFires = [.. spots], Stats = stats, Insights = [], Engine = EngineInfoNow(embers.Count) };
        snap.Insights = [.. DetectInsights(prevT, t, snap, headK)];
        return snap;
    }

    /// <summary>The demo engine's EngineInfo, flagged Mock: there is no atmosphere model, so those numbers are 0.</summary>
    private EngineInfo EngineInfoNow(int activeEmbers)
    {
        var sc = _scenario!;
        var g = sc.Terrain.Grid;
        var requested = sc.Options.Tier ?? TierRequest.Auto;
        var tier = Quality ?? (requested == TierRequest.Auto ? QualityTier.Standard : Enum.Parse<QualityTier>(requested.ToString()));
        var hours = sc.Weather.Hours;
        var stamp = hours.Length > 1 ? (hours[1].Time - hours[0].Time) / 1000 : 3600;
        return new EngineInfo
        {
            Mock = true,
            Tier = tier,
            TierRequested = requested,
            TierCause = Quality is not null ? TierCause.Changed : requested == TierRequest.Auto ? TierCause.AutoDefault : TierCause.Requested,
            TierReason = "Demo engine: the tier is recorded but changes nothing (there is no atmosphere model).",
            Atmosphere = new EngineAtmosphereInfo
            {
                Kind = AtmosphereEngineKind.Diagnostic, Nx = 0, Ny = 0, Nz = 0, DxM = 0, DzFirstM = 0, TopM = 0, Stretch = 1,
                SpunUp = false, UpperAir = UpperAirSource.None, ViewDecimated = false,
            },
            Fire = new EngineFireInfo { Nx = g.Nx, Ny = g.Ny, CellM = g.CellSize, MaxSpreadRate = 0, ForestHeadCapMs = 0, ValidSlopeDeg = (0, 0) },
            Embers = new EngineEmberInfo { On = _options.Embers, Active = activeEmbers, Max = _maxEmbers, SubStepMinS = 0, SubStepMaxS = 0, Classes = [] },
            Cadence = new EngineCadenceInfo
            {
                DisplayStepS = _step, SolverMaxStepS = 0, SolverBoundS = 0, SolverFloorS = 0, MoistureUpdateS = 0, DetectorsS = 0,
                CheckpointS = 0, CheckpointRing = 0, WeatherStampS = double.IsFinite(stamp) && stamp > 0 ? stamp : 3600, WeatherInterpolation = "linear",
            },
            Run = new EngineRunInfo { Seed = sc.Options.Seed, Deterministic = false, Steps = 0, Checkpoints = 0, CheckpointBytes = 0, SpinUpS = 0 },
            Models = new EngineModelsInfo
            {
                Spread = [], Coupling = _options.Coupling, MountainPhenomena = _options.Mountain, EmbersOn = _options.Embers,
                Pyrogenic = false, HeathModel = HeathModel.Refit2024,
            },
        };
    }

    private EmberParticles MakeEmbers(double t, List<int> burning, double windMs, double windDir)
    {
        var sc = _scenario!;
        if (!_options.Embers || burning.Count == 0) return new EmberParticles { Count = 0, Data = [] };
        var res = _result!;
        var g = sc.Terrain.Grid;
        var rng = new Rng(Math.Floor(t) + 17);
        var hot = burning.Where(k => res.Intensity[k] > 1500).ToList();
        var count = Math.Min(900, Math.Min(_maxEmbers, hot.Count * 6));
        var data = new float[count * 4];
        var (u, v) = WindToUV(1, windDir);
        for (var e = 0; e < count; e++)
        {
            var k = hot[rng.Int(hot.Count)];
            var x0 = g.X0 + k % g.Nx * g.CellSize;
            var y0 = g.Y0 + k / g.Nx * g.CellSize;
            var d = Math.Pow(rng.Next(), 2) * Math.Min(2500, 60 * windMs + res.Intensity[k] / 20);
            var side = rng.Normal() * 0.12 * d;
            var x = x0 + u * d - v * side;
            var y = y0 + v * d + u * side;
            var kk = Grids.CellAt(g, x, y);
            var zg = kk >= 0 ? sc.Terrain.Elevation[kk] : sc.Terrain.MinElevation;
            var frac = d / Math.Max(1, 60 * windMs + res.Intensity[k] / 20);
            data[e * 4] = (float)x;
            data[e * 4 + 1] = (float)y;
            data[e * 4 + 2] = (float)(zg + 20 + (1 - frac) * rng.Range(40, 450));
            data[e * 4 + 3] = (float)(1 - frac * 0.8);
        }

        return new EmberParticles { Count = count, Data = data };
    }

    // ── insights ──

    private Insight NewInsight(InsightKind kind, InsightSeverity severity, double time, double x, double y, string title, string body, string? safety, InsightFactor[] factors, string? source = null)
    {
        _insightSeq += 1;
        var word = Wire<InsightKind>.Name(kind);
        // Detector key as in the spec: spatial cards on 500 m tiles, domain cards once per domain.
        var key = kind is InsightKind.WindChange or InsightKind.HighDrought or InsightKind.General
            ? FormattableString.Invariant($"{word}:domain:{JsRound(time / 3600)}")
            : FormattableString.Invariant($"{word}:{Math.Floor(x / 500)}:{Math.Floor(y / 500)}");
        return new Insight
        {
            Id = FormattableString.Invariant($"mock-{word}-{JsRound(time)}-{_insightSeq}"),
            Kind = kind, Severity = severity, Time = time, X = x, Y = y, Title = title, Body = body, Safety = safety,
            Factors = factors, Source = source, Confidence = Confidence.GetValueOrDefault(kind, InsightConfidence.ModelEstimate), Key = key,
        };
    }

    private static InsightFactor Factor(string label, string value, string? effect = null) => new() { Label = label, Value = value, Effect = effect };

    private Insight WindChangeForecast(WindChange c)
    {
        var sc = _scenario!;
        var t = (c.Time - sc.StartTime) / 1000;
        return NewInsight(InsightKind.WindChange, InsightSeverity.Watch, t, 0, 0,
            $"Wind change at {FormatClock(c.Time, sc.Weather.Timezone)}",
            $"The forecast has the wind swinging from {CompassName(c.FromDir)} to {CompassName(c.ToDir)} at about {JsRound(c.SpeedAfterKmh)} km/h. When it does, the long flank of any fire becomes a wide head fire.",
            "Plan where the fire will run after the change and who needs to know. Education only. LACES first.",
            [
                Factor("Direction", $"{CompassName(c.FromDir)} → {CompassName(c.ToDir)}", $"{JsRound(Math.Abs(c.Turn))}° turn"),
                Factor("Wind after", $"{JsRound(c.SpeedAfterKmh)} km/h"),
            ],
            "Cheney et al. 2001 (dead man zone); Lahaye et al. 2018");
    }

    /// <summary>The cards of the user's own Wind direction changes: one per change of 45° or more to 15 km/h or more.</summary>
    private List<Insight> OwnWindChangeCards(double prevT, double t, List<WindDirectionEdit> known, double x, double y)
    {
        var sc = _scenario!;
        var output = new List<Insight>();
        var order = known.Where(e => double.IsFinite(e.Time) && double.IsFinite(e.Dir)).ToList();
        var swings = Direction.PlanSwings(sc.Weather, sc.StartTime, order);
        foreach (var c in swings)
        {
            var post = WeatherSeriesHelpers.WeatherAt(sc.Weather, c.T0 + Direction.WindTurnS * 1000).WindSpeed10;
            var shift = Math.Abs(AngleDiffDeg(c.To, c.From));
            if (shift < 45 || post * 3.6 < 15) continue;
            var e = known.First(k => k.Id == c.Id);
            var start = (c.T0 - sc.StartTime) / 1000;
            var raised = Math.Max(e.MadeAt ?? e.Time, start - 1800);
            if (raised < prevT || raised > t || !Cool($"own-{c.Id}", t, 1e9)) continue;
            var inS = start - raised;
            var clock = FormatClock(c.T0, sc.Weather.Timezone);
            var kmh = JsRound(MsToKmh(post));
            var card = NewInsight(InsightKind.WindChange, InsightSeverity.Watch, raised, x, y,
                "Your wind change: this flank becomes the head",
                $"You set the wind to swing from the {CompassWord(c.From)} to the {CompassWord(c.To)}, starting at about {clock}{(inS >= 60 ? $" (in {FormatDuration(inS)})" : "")}. " +
                $"It takes {Direction.WindTurnS / 60} minutes to turn, and the wind will then be about {kmh} km/h. When it has turned, the long side of the fire facing the new wind becomes the front and runs at full speed almost at once.",
                "Know the change time; move off the flank that will become the head, or into the black, before it. Education only. LACES first. Follow your Crew Leader.",
                [
                    Factor("New wind", $"from the {CompassWord(c.To)}, about {kmh} km/h", $"{JsRound(shift)}° turn"),
                    Factor("Change time", $"about {clock}"),
                ],
                "Cheney 2001; Linton coroner 2002");
            card.Key = $"wind-change:user:{c.Id}";
            output.Add(card);
        }

        return output;
    }

    private bool Cool(string kind, double t, double cooldown = 3600)
    {
        if (_lastInsight.TryGetValue(kind, out var last) && t - last < cooldown) return false;
        _lastInsight[kind] = t;
        return true;
    }

    private List<Insight> DetectInsights(double prevT, double t, SimSnapshot snap, int headK)
    {
        var sc = _scenario!;
        var output = new List<Insight>();
        if (t <= prevT) return output;
        var g = sc.Terrain.Grid;
        var res = _result!;
        var tz = sc.Weather.Timezone;
        var hasFire = snap.Stats.BurningCells > 0;
        var hx = headK >= 0 ? g.X0 + headK % g.Nx * g.CellSize : 0;
        var hy = headK >= 0 ? g.Y0 + headK / g.Nx * g.CellSize : 0;

        // Wind change approaching: Danger 30 minutes before, when there is fire on the ground.
        var known = DirectionEdits().Where(e => (e.MadeAt ?? e.Time) <= t).ToList();
        foreach (var c in Direction.ForecastSwingsKept(_windChanges, sc.StartTime, known))
        {
            var ct = (c.Time - sc.StartTime) / 1000;
            if (hasFire && ct - 1800 > prevT && ct - 1800 <= t && Cool(FormattableString.Invariant($"wc-{c.Time}"), t, 1e9))
            {
                output.Add(NewInsight(InsightKind.DeadManZone, InsightSeverity.Danger, ct - 1800, hx, hy,
                    "Wind change in 30 minutes",
                    $"At {FormatClock(c.Time, tz)} the wind swings from {CompassName(c.FromDir)} to {CompassName(c.ToDir)}. The {CompassName(WrapDeg(c.ToDir + 180))}-facing flank becomes the head fire and will move out at full speed almost at once. Ground it would reach within about 5 minutes is the dead man zone.",
                    "Get into the black or a safety refuge before the change. Make sure everyone knows the time of the change. Education only. LACES first. Follow your Crew Leader.",
                    [
                        Factor("New wind", $"{CompassName(c.ToDir)} {JsRound(c.SpeedAfterKmh)} km/h", $"{JsRound(Math.Abs(c.Turn))}° turn"),
                        Factor("Fire edge length", $"{snap.Stats.PerimeterKm.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} km"),
                    ],
                    "Cheney, Gould & McCaw 2001; Linton 1998 coronial findings"));
            }
        }

        output.AddRange(OwnWindChangeCards(prevT, t, known, hasFire ? hx : 0, hasFire ? hy : 0));
        if (!hasFire || headK < 0) return output;
        var terrain = sc.Terrain;
        var fuel = _fuel!;
        var f = res.Factors;
        double slopeF = f[headK * 6 + 4];
        double windF = f[headK * 6 + 1];
        double thetaUp = terrain.SlopeDeg[headK];
        var rosTxt = FormatRos(res.Ros[headK]);
        var flat = res.Ros[headK] / Math.Max(0.01, slopeF);

        if (slopeF > 2.2 && thetaUp > 24 && _options.Mountain && Cool("eruptive", t, 5400))
        {
            output.Add(NewInsight(InsightKind.EruptiveSlope, InsightSeverity.Danger, t, hx, hy,
                "Steep slope: flames may stick",
                $"The head is climbing a slope of about {JsRound(thetaUp)}°. Above about 24° flames lie down onto the fuel ahead and the fire can accelerate on its own, without any change in the weather. Models under-predict here — treat {rosTxt} as the low end.",
                "Never be above a fire on a slope this steep. Escape routes go downhill, sideways or into the black. Education only. LACES first. Follow your Crew Leader.",
                [Factor("Slope", $"{JsRound(thetaUp)}°", $"{FormatMultiplier(slopeF)} spread"), Factor("Spread now", rosTxt)],
                "Wu et al. 2000; Viegas 2005; IRPG 2025 p. 35"));
        }
        else if (slopeF > 1.6 && Cool("upslope", t, 3600))
        {
            output.Add(NewInsight(InsightKind.UpslopeRun, InsightSeverity.Watch, t, hx, hy,
                "Fire running uphill",
                $"The fire is climbing a slope of about {JsRound(thetaUp)}°. Uphill, flames lean into the fuel above and pre-heat it, so it spreads about {FormatMultiplier(slopeF)} faster than on flat ground: {rosTxt} instead of about {FormatRos(flat)}.",
                "Never position yourself upslope of a fire. Your escape route should not go uphill.",
                [
                    Factor("Slope", $"{JsRound(thetaUp)}°", $"{FormatMultiplier(slopeF)} spread"),
                    Factor("Wind", $"{JsRound(MsToKmh(snap.Stats.Weather.WindSpeed10))} km/h", FormatMultiplier(windF)),
                ],
                "McArthur 1967; Noble et al. 1980"));
        }

        foreach (var s in snap.SpotFires.Where(s => s.Time > prevT && s.Time <= t))
        {
            var first = snap.SpotFires.Length == 1 || Equals(snap.SpotFires[0], s);
            var far = s.Distance > 500;
            output.Add(NewInsight(first ? InsightKind.Spotting : InsightKind.SpotFire, far ? InsightSeverity.Danger : InsightSeverity.Watch, s.Time, s.X, s.Y,
                first ? "Embers starting spot fires" : $"Spot fire {FormatDistance(s.Distance)} ahead",
                $"Burning bark carried by the {JsRound(MsToKmh(snap.Stats.Weather.WindSpeed10))} km/h wind has started a new fire about {FormatDistance(s.Distance)} ahead of the front, in dry fuel. New fires can start in front of you, not just at the edge.",
                far ? "Post a lookout that can see downwind. A spot fire below you will run uphill to meet the main fire. Education only. LACES first. Follow your Crew Leader." : "Post a lookout that can see downwind of the fire.",
                [
                    Factor("Distance ahead", FormatDistance(s.Distance)),
                    Factor("Litter moisture", $"{snap.Stats.DeadFuelMoistureMean.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}%"),
                ],
                "Storey et al. 2020; doc 06"));
        }

        if (((Landform)terrain.Landform[headK] == Landform.Ridge || terrain.Tpi[headK] > 25) && Cool("ridge", t, 5400))
        {
            output.Add(NewInsight(InsightKind.RidgeCrest, InsightSeverity.Watch, t, hx, hy,
                "Fire reaching the ridge",
                "At the ridge top the fire meets stronger wind, and embers are thrown over into the next valley. Fires often start on the far side before the main fire arrives.",
                "If you are on the ridge or in the next valley, post a lookout facing the far side too.",
                [Factor("Height above surroundings", $"{JsRound(terrain.Tpi[headK])} m")],
                "Sharples 2009; doc 02"));
        }

        var wet = (SpreadDriver)res.Driver[headK] == SpreadDriver.Backing ? -1 : FindWetBurning(t);
        if (wet >= 0 && Cool("moist", t, 7200))
        {
            var litter = JsRound(snap.Moisture[wet]);
            output.Add(NewInsight(InsightKind.MoistGully, InsightSeverity.Info, t, g.X0 + wet % g.Nx * g.CellSize, g.Y0 + wet / g.Nx * g.CellSize,
                "Shady gully: wetter, but not safe",
                $"Litter in this {Labels.FUEL_LABELS[(FuelType)fuel.Type[wet]].ToLowerInvariant()} is about {litter}% moisture, so the fire is creeping here. In drought or strong wind, gullies like this burn too.",
                "Do not rely on a moist gully to stop a fire tomorrow.",
                [Factor("Litter moisture", $"{litter}%")],
                "Nyman et al. 2015; doc 04"));
        }

        if (snap.Stats.ConvectiveNumber > 10 && Cool("plume", t, 7200))
        {
            output.Add(NewInsight(InsightKind.PlumeDominated, InsightSeverity.Watch, t, hx, hy,
                "The fire is making its own weather",
                $"The fire's heat is now stronger than the wind (convective number about {JsRound(snap.Stats.ConvectiveNumber)}). Smoke goes straight up and winds near the fire are pulled towards it from all sides. Normal wind-based predictions become unreliable.",
                "Expect erratic winds near the fire. Watch the column for collapse.",
                [Factor("Byram convective number", $"{JsRound(snap.Stats.ConvectiveNumber)}", "> 10 plume-dominated")],
                "Morvan & Frangieh 2018; doc 07"));
        }

        var hour = LocalHour(sc.StartTime + t * 1000, tz);
        if ((hour >= 20 || hour < 5) && Cool("night", t, 6 * 3600))
        {
            output.Add(NewInsight(InsightKind.NightSlowdown, InsightSeverity.Info, t, hx, hy,
                "Night: the fire slows, the ridges don’t",
                "After dark, humidity rises and cool air drains down the slopes, so most of the fire quietens. Ridge tops above the cold air and the mid-slope thermal belt can stay active all night.",
                "Night work still needs lookouts; expect the fire to pick up again mid-morning.",
                [Factor("Local time", FormatClock(sc.StartTime + t * 1000, tz))],
                "Sharples 2009; Holden & Jolly 2011"));
        }

        if (hour >= 13 && hour < 17 && snap.Stats.Ffdi > 25 && Cool("afternoon", t, 6 * 3600))
        {
            output.Add(NewInsight(InsightKind.AfternoonPeak, InsightSeverity.Watch, t, hx, hy,
                "Peak burning period",
                $"It is {FormatClock(sc.StartTime + t * 1000, tz)}: the hottest, driest part of the day. Litter moisture is about {snap.Stats.DeadFuelMoistureMean.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}% and the FFDI is about {JsRound(snap.Stats.Ffdi)}.",
                "The critical burn period is 14:00–17:00. Re-check your escape routes.",
                [Factor("FFDI", $"{JsRound(snap.Stats.Ffdi)}", snap.Stats.FireDangerRating), Factor("Temperature", $"{JsRound(snap.Stats.Weather.Temperature)} °C")],
                "IRPG 2025 common denominators"));
        }

        return output;
    }

    private int FindWetBurning(double t)
    {
        var res = _result!;
        var fuel = _fuel!;
        for (var k = 0; k < res.Arrival.Length; k += 7)
        {
            double a = res.Arrival[k];
            if (a <= t && t - a < ResidenceS && (FuelType)fuel.Type[k] is FuelType.WetForest or FuelType.Rainforest) return k;
        }

        return -1;
    }

    // ── explanation ──

    private CellExplanation ExplainNow(double x, double y, double t)
    {
        var sc = _scenario ?? throw new InvalidOperationException("Not initialised");
        EnsureSolved();
        var terrain = sc.Terrain;
        var g = terrain.Grid;
        var fuel = _fuel!;
        var k = Math.Max(0, Grids.CellAt(g, x, y));
        var res = _result!;
        var nowMs = sc.StartTime + t * 1000;
        var w = WeatherSeriesHelpers.WeatherAt(WindSeries(), nowMs);
        var input = Input();
        var wind = MockFire.WindAt(input.Weather, input.StartTime, input.WindEdits, x, y, t);
        var type = (FuelType)fuel.Type[k];
        var moisture = MockFire.IsBurnable(type) ? MockFire.CellMoisture(terrain, fuel, k, w, LocalHour(nowMs, sc.Weather.Timezone), _moistureDelta?[k] ?? 0) : 0;
        var burnt = res.Arrival[k] <= t;
        SpreadFactors factors;
        double ros;
        var driver = SpreadDriver.None;
        if (burnt)
        {
            var f = res.Factors.AsSpan(k * 6, 6);
            factors = new SpreadFactors { Base = f[0], Wind = f[1], Moisture = f[2], Fuel = f[3], Slope = f[4], Terrain = f[5] };
            ros = res.Ros[k];
            driver = (SpreadDriver)res.Driver[k];
        }
        else
        {
            var d = MockFire.DirectionalRos(input, k, WrapDeg(wind.Dir + 180), wind, moisture);
            factors = d.F;
            ros = d.Ros;
        }

        double slope = terrain.SlopeDeg[k];
        double aspect = terrain.AspectDeg[k];
        var lf = (Landform)terrain.Landform[k];
        double tsf = fuel.TimeSinceFire[k];
        var kmh = MsToKmh(wind.Speed);
        static string Hazard(double v) => new[] { "nil", "low", "moderate", "high", "very high" }[(int)Math.Max(0, Math.Min(4, JsRound(v)))];
        var fuelSummary = MockFire.IsBurnable(type)
            ? $"{Labels.FUEL_LABELS[type]}: litter {Hazard(fuel.SurfaceHazard[k])}, shrubs {Hazard(fuel.ElevatedHazard[k])} ({FormatMetres(fuel.ElevatedHeight[k])}), bark {Hazard(fuel.BarkHazard[k])}; about {JsRound(fuel.SurfaceLoad[k] + fuel.NearSurfaceLoad[k] + fuel.ElevatedLoad[k] + fuel.BarkLoad[k])} t/ha fine fuel"
            : $"{Labels.FUEL_LABELS[type]} — nothing to burn";
        var upAz = WrapDeg((double.IsFinite(aspect) ? aspect : 0) + 180);
        var narrative = new List<string>();
        if (slope >= 5)
            narrative.Add($"Uphill is towards the {CompassName(upAz)}. A fire running up this slope would spread about {FormatMultiplier(Math.Exp(0.069 * Math.Min(45, slope)))} faster than on flat ground{(slope > 20 ? " — and on slopes this steep real fires often go faster than any model" : "")}.");
        var still = factors.Base * factors.Fuel * factors.Moisture;
        narrative.Add(
            $"The {JsRound(kmh)} km/h {CompassName(wind.Dir)} wind pushes a head fire towards the {CompassName(WrapDeg(wind.Dir + 180))}" +
            (still > 0 && factors.Wind >= 1.5 ? $": on flat ground it goes from {FormatRos(still)} in still air to {FormatRos(still * factors.Wind)}." : $": {FormatMultiplier(factors.Wind)} on its own."));
        if (MockFire.IsBurnable(type))
        {
            narrative.Add($"Litter moisture is about {JsRound(moisture)}% — {(moisture < 7 ? "very dry: embers will catch easily" : moisture < 12 ? "dry enough to carry fire well" : moisture < 20 ? "moist: fire spreads slowly" : "wet: fire struggles to spread")}.");
            narrative.Add($"{(FormatYears(tsf) == "No record" ? "No recorded fire here" : $"Last burnt {FormatYears(tsf)} ago")}; {(fuel.BarkHazard[k] >= 3 ? "stringy bark makes this a strong ember source" : "bark is not a major ember source")}.");
        }

        if (burnt)
            narrative.Add($"Fire arrived at {FormatClock(sc.StartTime + res.Arrival[k] * 1000.0, sc.Weather.Timezone)} ({FormatDuration(t - res.Arrival[k])} ago), moving at {FormatRos(ros)} with flames about {FormatMetres(res.FlameHeight[k])} — {FormatIntensity(res.Intensity[k])}. Main driver: {Labels.DRIVER_LABELS[driver].ToLowerInvariant()}.");
        else if (MockFire.IsBurnable(type))
            narrative.Add($"Not burnt yet. A head fire arriving now would move at about {FormatRos(ros)}.");

        return new CellExplanation
        {
            X = x, Y = y, Elevation = terrain.Elevation[k], SlopeDeg = slope, AspectDeg = aspect, Landform = lf, FuelType = type,
            FuelSummary = fuelSummary, DeadFuelMoisture = moisture, TimeSinceFire = tsf, WindSpeed10 = wind.Speed, WindDir10 = wind.Dir,
            ArrivalTime = burnt ? res.Arrival[k] : double.PositiveInfinity, Ros = ros, Intensity = burnt ? res.Intensity[k] : 0,
            FlameHeight = burnt ? res.FlameHeight[k] : 0, Driver = driver, Factors = factors, Narrative = [.. narrative],
        };
    }

    // ── helpers ──

    private static FuelMap CloneFuel(FuelMap f) => new()
    {
        Grid = f.Grid,
        Type = [.. f.Type], SurfaceHazard = [.. f.SurfaceHazard], NearSurfaceHazard = [.. f.NearSurfaceHazard],
        NearSurfaceHeight = [.. f.NearSurfaceHeight], ElevatedHazard = [.. f.ElevatedHazard], ElevatedHeight = [.. f.ElevatedHeight],
        BarkHazard = [.. f.BarkHazard], SurfaceLoad = [.. f.SurfaceLoad], NearSurfaceLoad = [.. f.NearSurfaceLoad],
        ElevatedLoad = [.. f.ElevatedLoad], BarkLoad = [.. f.BarkLoad], CanopyHeight = [.. f.CanopyHeight], CanopyCover = [.. f.CanopyCover],
        Curing = [.. f.Curing], TimeSinceFire = [.. f.TimeSinceFire], LastFireKind = [.. f.LastFireKind], Sources = [.. f.Sources],
    };

    /// <summary>Visit every cell whose centre lies inside a fuel edit's shape.</summary>
    public static void ForEachCellIn(GridSpec g, FuelEdit edit, Action<int> visit)
    {
        IReadOnlyList<(double X, double Y)> ring = edit.Shape switch
        {
            BrushShape.Circle c => BrushGeometry.StrokeToPolygon([(c.X, c.Y)], c.Radius),
            BrushShape.Polygon p => p.Points,
            _ => [],
        };
        double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y0 = double.PositiveInfinity, y1 = double.NegativeInfinity;
        foreach (var p in ring)
        {
            x0 = Math.Min(x0, p.X);
            x1 = Math.Max(x1, p.X);
            y0 = Math.Min(y0, p.Y);
            y1 = Math.Max(y1, p.Y);
        }

        var i0 = (int)Math.Max(0, Math.Floor((x0 - g.X0) / g.CellSize));
        var i1 = (int)Math.Min(g.Nx - 1, Math.Ceiling((x1 - g.X0) / g.CellSize));
        var j0 = (int)Math.Max(0, Math.Floor((y0 - g.Y0) / g.CellSize));
        var j1 = (int)Math.Min(g.Ny - 1, Math.Ceiling((y1 - g.Y0) / g.CellSize));
        for (var j = j0; j <= j1; j++)
            for (var i = i0; i <= i1; i++)
                if (BrushGeometry.PointInRing(g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize, ring)) visit(j * g.Nx + i);
    }

    private static void ApplyFuelEditCell(FuelMap f, FuelEdit e, int k)
    {
        static float C(double v) => (float)Math.Min(4, Math.Max(0, v));
        if (e.SetType is { } type)
        {
            f.Type[k] = (byte)type;
            if (type == FuelType.NonFuel)
            {
                f.SurfaceHazard[k] = f.NearSurfaceHazard[k] = f.ElevatedHazard[k] = f.BarkHazard[k] = 0;
                f.SurfaceLoad[k] = f.NearSurfaceLoad[k] = f.ElevatedLoad[k] = f.BarkLoad[k] = 0;
            }
        }

        if (e.SurfaceHazardDelta is { } s && s != 0)
        {
            f.SurfaceHazard[k] = C(f.SurfaceHazard[k] + s);
            f.SurfaceLoad[k] = (float)Math.Max(0, f.SurfaceLoad[k] + s * 4);
        }

        if (e.NearSurfaceHazardDelta is { } ns && ns != 0) f.NearSurfaceHazard[k] = C(f.NearSurfaceHazard[k] + ns);
        if (e.ElevatedHazardDelta is { } el && el != 0)
        {
            f.ElevatedHazard[k] = C(f.ElevatedHazard[k] + el);
            f.ElevatedLoad[k] = (float)Math.Max(0, f.ElevatedLoad[k] + el * 2);
        }

        if (e.BarkHazardDelta is { } b && b != 0)
        {
            f.BarkHazard[k] = C(f.BarkHazard[k] + b);
            f.BarkLoad[k] = (float)Math.Max(0, f.BarkLoad[k] + b);
        }

        if (e.ElevatedHeight is { } eh) f.ElevatedHeight[k] = (float)eh;
        if (e.SetTimeSinceFire is { } tsf)
        {
            f.TimeSinceFire[k] = (float)tsf;
            var acc = 1 - Math.Exp(-tsf / 5);
            f.SurfaceHazard[k] = (float)(f.SurfaceHazard[k] * (0.3 + 0.7 * acc));
            f.SurfaceLoad[k] = (float)(f.SurfaceLoad[k] * acc);
            f.ElevatedHazard[k] = (float)(f.ElevatedHazard[k] * (0.2 + 0.8 * acc));
            f.ElevatedLoad[k] = (float)(f.ElevatedLoad[k] * acc);
        }
    }
}
