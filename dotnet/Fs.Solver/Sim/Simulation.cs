// src/sim/simulation.ts: the coupled simulation. This file builds it and holds its public methods; the step, the records, the
// snapshots and the checkpoints are in the other Simulation.*.cs files.
// Fs.Solver does not reference Fs.Explain: the insight engine comes in as an IExplainEngine (SimulationOptions.ExplainFactory).
using System.Diagnostics;
using Fs.Kernel;
using Fs.Solver.Atmosphere;
using Fs.Solver.Derived;
using Fs.Solver.Embers;
using Fs.Solver.Fire;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Scenario;
using Fs.Solver.Terrain;

namespace Fs.Solver.Sim;

using Atmos3d = Fs.Solver.Atmosphere.Atmosphere;
using FireStatistics = Fs.Solver.Sim.Stats;
using ScenarioWeather = Fs.Solver.Scenario.Weather;
using MoistureWeather = Fs.Solver.Fuel.Moisture.Weather;
using Terrain = Fs.Solver.Core.Terrain;

/// <summary>What the simulation gives to the insight engine when it builds it.</summary>
public sealed class ExplainEngineArgs
{
    public required Terrain Terrain { get; set; }
    public required TerrainDerived Derived { get; set; }
    public required FuelMap Fuel { get; set; }
    public required TerrainFeatures Features { get; set; }
    public required double StartTime { get; set; }
    public required FuelType FbiFuelType { get; set; }
    public required Func<int, Fuel.Moisture.MoistureBreakdown> MoistureBreakdown { get; set; }
}

/// <summary>The part of explain/engine.ts (InsightEngine) that the simulation calls.</summary>
public interface IExplainEngine
{
    Insight[] ForecastInsights(WeatherSeries series, double start, double duration, double lonDeg);
    CellExplanation ExplainAt(double x, double y, SimStateView s);
    void RefreshFuel();
    Insight[] Update(SimStateView s);
    /// <summary>Overlay rasters for SimSnapshot.layers ('dmz').</summary>
    OrderedDictionary<string, float[]> Layers();
    object Checkpoint();
    void Restore(object c);
}

public sealed class SimulationHooks
{
    public Action<SimSnapshot>? Snapshot { get; set; }
    public Action<double>? Rewound { get; set; }
}

public sealed class SimulationTestHooks
{
    public Action<float[], float[], double>? Moisture { get; set; }
    public bool? SurfaceHeating { get; set; }
    public Action<EmberLandingEvent>? EmberLanding { get; set; }
}

public sealed class SimulationOptions
{
    /// <summary>Threads for the parallel kernels (0 or 1: the calling thread). Results are the same on any number.</summary>
    public int Threads { get; set; }
    public TierRequest? Tier { get; set; }
    public SimulationHooks? Hooks { get; set; }
    public Func<double>? Clock { get; set; }
    public bool? SkipSpinUp { get; set; }
    public bool? PerfStats { get; set; }
    public double? MinSnapshotWallMs { get; set; }
    public SimulationTestHooks? TestHooks { get; set; }
    /// <summary>The head fire speed, in the figures and in the insight cards, of a fire without a burning cell. A comparison with a TypeScript recording needs AsInTypeScript.</summary>
    public HeadFireRule HeadFire { get; set; } = HeadFireRule.Moving;
    /// <summary>Changes a copy of the parameters of the fire spread, for example to turn on a correction. Null: those of the TypeScript.</summary>
    public Action<Fire.Spread.SpreadParams>? Spread { get; set; }
    /// <summary>Fields computed from the run for the looks of the map (falling ash, leaves that dry). Null: none. They change nothing in the run.</summary>
    public DerivedOptions? Derived { get; set; }
    /// <summary>Builds the insight engine. Not in the TypeScript, which imports the engine.</summary>
    public Func<ExplainEngineArgs, IExplainEngine>? ExplainFactory { get; set; }
}

public sealed class SimPerfAutoTune
{
    public required double StepMs { get; set; }
    public required double PredictedS { get; set; }
    public required double BudgetS { get; set; }
    public required QualityTier Chosen { get; set; }
    [WireNull] public double? WarmupMeanMs { get; set; }
}

public sealed class SimPerf
{
    public required int Steps { get; set; }
    public required double SimSeconds { get; set; }
    public required double WallMs { get; set; }
    public required OrderedDictionary<string, double> Modules { get; set; }
    public required OrderedDictionary<string, double> Init { get; set; }
    public required QualityTier Tier { get; set; }
    [WireNull] public SimPerfAutoTune? AutoTune { get; set; }
}

public enum SimMemoryPart
{
    [Wire("scenario")] Scenario,
    [Wire("fire")] Fire,
    [Wire("explain")] Explain,
    [Wire("moisture")] Moisture,
    [Wire("fuel")] Fuel,
    [Wire("atmosphere")] Atmosphere,
    [Wire("embers")] Embers,
    [Wire("checkpoints")] Checkpoints,
    [Wire("rasters")] Rasters,
}

public sealed class SimMemoryReport
{
    public required QualityTier Tier { get; set; }
    public required OrderedDictionary<SimMemoryPart, double> Parts { get; set; }
    public required double TotalBytes { get; set; }
    public required int Checkpoints { get; set; }
    public required double CheckpointBytes { get; set; }
}

public sealed class SimRuntimeOptions
{
    public required double Coupling { get; set; }
    public required bool Embers { get; set; }
    public required bool MountainPhenomena { get; set; }
    public required int MaxEmbers { get; set; }
}

public sealed class SimRngs
{
    public required Rng Embers { get; set; }
    public required Rng Fire { get; set; }
    public required Rng Explain { get; set; }
    public required Rng Atmosphere { get; set; }
}

/// <summary>
/// The orchestrator that owns and couples every physics module. One atmosphere step, in this order (do not reorder it):
/// 1 due records and ember spot ignitions; 2 stamps, weather, stable night; 3 every 600 s: insolation, heating, moisture;
/// 4 masks and the wind for the fire; 5-6 fire prepare and step; 7 fire heat of the previous step, air step; 8 embers;
/// 9 every 60 s: fire minute tasks, diagnostics, detectors; 10 clock, snapshot and checkpoint cadences.
/// Records at a time before now rewind to that time. A removed edit stays active before its removal time, except a wind
/// direction change (removed as if never added). Fuel edits do not change the canopy drag or albedo of the air.
/// <c>wx</c> is the forecast with the active wind direction changes; it feeds only the stamp pair of the air and the
/// direction fields of the weather.
/// </summary>
public sealed partial class Simulation
{
    const double Eps = 1e-6;

    sealed class PendingSpot
    {
        public required double X;
        public required double Y;
        public required double Travel;
        public required SpotProvenance Prov;
    }

    sealed class SimOpts
    {
        public double Coupling;
        public bool Embers;
        public bool MountainPhenomena;
        /// <summary>maxEmbers set by the user; null = the tier default.</summary>
        public int? MaxEmbersUser;
        /// <summary>Solver step limit (s) set by the user; 0 = automatic.</summary>
        public double MaxStepS;
        public SimOpts Copy() => (SimOpts)MemberwiseClone();
    }

    readonly ScenarioData _scenario;
    readonly Terrain _terrain;
    readonly TerrainDerived _derived;
    readonly TerrainFeatures _features;
    readonly FuelMapExt _fuelBase;
    readonly FuelMapExt _fuel;
    readonly Insight[] _forecastInsights;
    readonly double _startMs;
    readonly double _duration;
    readonly double _kbdi;
    readonly double _droughtFactor;
    readonly List<string> _warnings = [];

    readonly int _n;
    readonly double _lon;
    readonly FuelHistoryCompact _history;
    readonly SimOptions _simOptions;
    readonly SimulationHooks _hooks;
    readonly SimulationTestHooks _testHooks;
    readonly int _threads;
    readonly bool _heatingOn;
    readonly Func<double> _clock;
    readonly SimRngs _rngs;
    readonly MoistureModel _moisture;
    readonly FireSpreadModel _fire;
    AtmosBase _atm = null!;
    EmberModel _embers = null!;
    readonly IExplainEngine _explain;
    /// <summary>Ash and leaves that dry; null unless asked for. Nothing in the run reads it.</summary>
    readonly DerivedFields? _derivedFields;
    readonly FuelType _fbiFuel;
    TierRequest _tierReq;
    QualityTier _tierNow;
    SimOpts _opts;

    // environment (one object for the whole run: the fire step checks identity)
    readonly SpreadEnvironment _env;
    readonly FireWindContextExt _windCtx;
    readonly float[] _heatPrev;
    readonly float[] _crownPrev;
    readonly byte[] _burntMask;
    /// <summary>Head cells and head directions of the last prepare (fast tier pyrogenic head correction).</summary>
    readonly byte[] _headMask;
    readonly float[] _headDirX;
    readonly float[] _headDirY;
    readonly float[] _u10;
    bool _u10Valid;
    /// <summary>Slope flow speed signed along the fall line for the view (+ upslope, - downslope).</summary>
    readonly float[] _slopeFlowSigned;
    StableNightState _night;
    double _lastNightMs;
    int _stampIdx;
    /// <summary>The series the wind is read from (RefreshWx).</summary>
    WeatherSeries _wx;
    /// <summary>The changes <c>_wx</c> was made from ("" for none).</summary>
    string _wxKey = "";
    /// <summary>What the explain engine knows of the wind direction changes at the last view (WindKnown).</summary>
    string _wkKey = "";
    double? _wkFromMs;
    IReadOnlyList<SimWindChange> _wkChanges = [];
    AtmosDiagnostics? _diag;
    double _plumeTopAGL = double.NaN;
    InsolationResult? _lastSun;
    double _lastSunMs = double.NaN;
    double _lastSolarT = double.NaN;
    bool _moistureDirty;
    readonly float[] _frontRos;
    readonly int _frbNx;
    readonly int _frbNy;
    readonly CellFuelParams _scratchFuel = FuelMapExt.MakeCellFuelParams();
    /// <summary>Identity of the wind edits the atmosphere holds.</summary>
    string _atmWindKey = "";

    // clock and cadences
    double _t;
    double _nextSolar;
    double _nextMask;
    double _nextMinute = SimParams.MinuteS;
    double _nextSnapshot;
    /// <summary>Time of the newest snapshot the receiver holds from the current trajectory.</summary>
    double _lastSnapT = double.NegativeInfinity;
    /// <summary>Wall clock (ms) of the last emitted snapshot (coalescing).</summary>
    double _lastSnapWall = double.NegativeInfinity;
    readonly double _minSnapshotWallMs;
    readonly HeadFireRule _headFire;
    double _nextCheckpoint = SimParams.CheckpointIntervalS;
    double _lastSector = -1;
    /// <summary>Fast tier: next surface wind recomputation (s) and the "inputs changed" flag.</summary>
    double _nextWind;
    bool _windDirty = true;

    // records, spots, insights
    readonly OrderedDictionary<int, SimRecord> _records = new();
    int _recordSeq;
    List<int> _applied = [];
    HashSet<int> _appliedSet = [];
    List<SpotFire> _spots = [];
    List<PendingSpot> _pendingSpots = [];
    int _nextSpotId = 1;
    List<Insight> _pendingInsights = [];

    // checkpoints and replay
    SimCheckpoint? _cp0;
    List<SimCheckpoint> _ring = [];
    double _replayTarget = double.NegativeInfinity;
    double _suppressUntil = double.NegativeInfinity;

    // spin-up
    double _spinDone;
    double _spinTotal;
    int _spinTimed;
    /// <summary>Wall ms of the timed spin-up steps, in order (the Auto decision).</summary>
    readonly double[] _spinTimes = new double[SimParams.AutoTuneSteps];
    bool _ready;

    // performance
    readonly OrderedDictionary<string, double> _perfMods = new(StringComparer.Ordinal);
    readonly OrderedDictionary<string, double> _perfInit = new(StringComparer.Ordinal);
    int _perfSteps;
    double _perfSim;
    double _perfWall;
    SimPerfAutoTune? _autoTune;
    double _snapWall;
    double _snapSim;
    /// <summary>Always-on timing statistics; null when switched off. Never read by the physics.</summary>
    readonly PerfStats? _perfStats;
    /// <summary>Wall clock (ms) when the step in progress started, NaN outside a step.</summary>
    double _stepStartMs = double.NaN;
    /// <summary>The furthest time any step has reached: what lies below is computed again after a rewind.</summary>
    double _timeReached;
    /// <summary>Time of the checkpoint restored since the last 'rewound' notice, NaN when none.</summary>
    double _restoredAt = double.NaN;

    public ScenarioData Scenario => _scenario;
    public Terrain Terrain => _terrain;
    public TerrainDerived Derived => _derived;
    public TerrainFeatures Features => _features;
    public FuelMap FuelBase => _fuelBase;
    public FuelMap Fuel => _fuel;
    public Insight[] ForecastInsights => _forecastInsights;
    public double StartMs => _startMs;
    public double Duration => _duration;
    public double Kbdi => _kbdi;
    public double DroughtFactor => _droughtFactor;
    /// <summary>Warnings collected at init (moisture spin-up notes, drought fallbacks).</summary>
    public List<string> Warnings => _warnings;
    /// <summary>Independent streams: embers seed, fire seed + 1, explain seed + 2, atmosphere seed + 3.</summary>
    public SimRngs Rngs => _rngs;

    public Simulation(ScenarioData scenario, SimulationOptions? o = null)
    {
        o ??= new SimulationOptions();
        _clock = o.Clock ?? WallClockMs;
        _perfStats = o.PerfStats == false ? null : new PerfStats();
        _hooks = o.Hooks ?? new SimulationHooks();
        _testHooks = o.TestHooks ?? new SimulationTestHooks();
        _threads = o.Threads;
        _headFire = o.HeadFire;
        _heatingOn = _testHooks.SurfaceHeating != false;
        Func<ExplainEngineArgs, IExplainEngine> explainFactory = o.ExplainFactory
            ?? throw new ArgumentException("SimulationOptions.ExplainFactory is not set: the insight engine is in Fs.Explain.", nameof(o));
        double c0 = _clock();
        double c = c0;
        void Mark(string name)
        {
            double now = _clock();
            _perfInit[name] = _perfInit.GetValueOrDefault(name) + now - c;
            c = now;
        }
        _scenario = scenario;
        _wx = scenario.Weather;
        Terrain terrain = _terrain = scenario.Terrain;
        GridSpec g = terrain.Grid;
        GridSpec fg = scenario.Fuel.Grid;
        if (fg.Nx != g.Nx || fg.Ny != g.Ny || Math.Abs(fg.CellSize - g.CellSize) > 1e-9 || Math.Abs(fg.X0 - g.X0) > 1e-6 || Math.Abs(fg.Y0 - g.Y0) > 1e-6)
            throw new InvalidOperationException("Simulation: fuel.grid must equal terrain.grid (spec §0.2 grid identity)");
        int n = _n = g.Nx * g.Ny;
        _startMs = scenario.StartTime;
        _duration = scenario.Duration;
        _lon = g.Origin.Lon;
        SimOptions so = _simOptions = WithDefaults(scenario.Options);
        _nextSnapshot = SnapshotStep();
        _minSnapshotWallMs = o.MinSnapshotWallMs ?? 0;
        _opts = new SimOpts
        {
            Coupling = so.Coupling,
            Embers = so.Embers,
            MountainPhenomena = so.MountainPhenomena,
            MaxEmbersUser = null,
            MaxStepS = so.MaxStepS is double step && step > 0 ? step : 0,
        };
        _tierReq = o.Tier ?? so.Tier ?? TierRequest.Auto;
        QualityTier buildTier = _tierReq == TierRequest.Auto ? QualityTier.Standard : TierOf(_tierReq);
        _tierNow = buildTier;
        int tierDefaultEmbers = SimParams.MaxEmbersByTier(_tierReq == TierRequest.Fast ? QualityTier.Fast : QualityTier.Standard);
        if (scenario.Options.MaxEmbers != tierDefaultEmbers) _opts.MaxEmbersUser = scenario.Options.MaxEmbers;
        _rngs = new SimRngs { Embers = new Rng(so.Seed), Fire = new Rng(so.Seed + 1), Explain = new Rng(so.Seed + 2), Atmosphere = new Rng(so.Seed + 3) };

        // terrain features
        _derived = Analysis.TerrainDerived(terrain);
        _features = TerrainFeaturesExt.ComputeTerrainFeatures(terrain, _derived, scenario.TerrainHiRes);
        Mark("terrainFeatures");

        // fuel: immutable base and working copy; edits at t <= 0 applied now
        FuelMapExt baseMap = FuelMapExt.CloneFuelMap(AsExt(scenario.Fuel));
        FuelMapExt.EnsureFuelArrays(baseMap);
        _fuelBase = baseMap;
        _fuel = FuelMapExt.CloneFuelMap(baseMap);
        _history = scenario.FuelHistory ?? new FuelHistoryCompact { RecStart = new uint[n + 1], RecIndex = [], Tb = [], Kind = [] };
        foreach (ScenarioEdit scenarioEdit in scenario.Edits)
        {
            ScenarioEdit e = WholeMinute(scenarioEdit);
            AddRecord(new RecordBody.Edit { ScenarioEdit = e }, e is FuelEdit ? 0 : Math.Max(0, EditTime(e)));
        }
        foreach (Ignition ign in scenario.Ignitions) AddRecord(new RecordBody.Ignite { Ignition = ign }, Math.Max(0, ign.Time));
        foreach (SimRecord r in SortedRecords(_records.Values))
        {
            // A wind direction change at time 0 is applied by the first step, like an ignition: the air spins up on the
            // forecast, and removing the change later restores a checkpoint that does not hold it.
            if (r.Time > 0 || r.Body is not RecordBody.Edit edit || edit.ScenarioEdit is WindDirectionEdit) continue;
            if (edit.ScenarioEdit is FuelEdit fuelEdit) Edits.ApplyFuelEdit(_fuel, fuelEdit, _fuelBase, _history, _startMs);
            MarkApplied(r.Seq);
        }
        _fbiFuel = FireStatistics.DominantFuelType(_fuel);
        Mark("fuel");

        // drought, stable night, moisture spin-up
        WeatherSeries series = scenario.Weather;
        double? kbdi = series.Kbdi;
        double? df = series.DroughtFactor;
        if (!(Finite(kbdi) && Finite(df)))
        {
            DroughtState d = Drought.DroughtState(series.Daily, series.AnnualRainfall);
            kbdi = Finite(kbdi) ? kbdi : d.Kbdi;
            df = Finite(df) ? df : d.Df;
            _warnings.AddRange(d.Warnings);
        }
        _kbdi = kbdi!.Value;
        _droughtFactor = df!.Value;
        _night = Night.SpinUpStableNight(series, _startMs);
        _lastNightMs = _startMs;
        _moisture = new MoistureModel(terrain, _fuel, _derived);
        _moisture.Initialise(series, _startMs, (_kbdi, _droughtFactor), _night);
        _testHooks.Moisture?.Invoke(_moisture.Field, _moisture.Availability, 0);
        _warnings.AddRange(_moisture.Warnings);
        Mark("moistureSpinUp");

        // fire
        _fire = new FireSpreadModel(terrain, _fuel, _features, so, _rngs.Fire, o.Spread);
        // The level set runs serial and scalar whatever the thread count: with the band of the fire the vector and
        // chunked forms of its kernels were slower than the plain one (their bits are the same). The air uses the threads.
        _fire.SetTime(0);
        Mark("fireInit");

        // environment arrays
        float[] F32(double v = 0)
        {
            var a = new float[n];
            if (v != 0 || double.IsNaN(v)) Array.Fill(a, (float)v);
            return a;
        }
        WeatherHour w0 = WeatherNow(_startMs);
        double sun0 = Solar.SolarPosition(_startMs, g.Origin.Lat, g.Origin.Lon).Elevation;
        _env = new SpreadEnvironment
        {
            WindU = F32(), WindV = F32(), WindBgU = F32(), WindBgV = F32(), FireIndU = F32(), FireIndV = F32(), URidge = F32(double.NaN),
            Moisture = _moisture.Field, Availability = _moisture.Availability, FuelTempC = _moisture.FuelTemp,
            AirT = F32(w0.Temperature), AirRho = F32(1.1),
            DroughtFactor = _droughtFactor, Kbdi = _kbdi, Weather = w0, Time = 0,
            SunElevation = sun0, LmstHour = Physics.LmstHour(_startMs, _lon), CloudFrac = Clamp01((w0.CloudCover ?? 0) / 100),
            MountainPhenomena = _opts.MountainPhenomena, PyrogenicOn = false, Coupling = _opts.Coupling,
        };
        _heatPrev = F32();
        _crownPrev = F32();
        _burntMask = new byte[n];
        _headMask = new byte[n];
        _headDirX = F32();
        _headDirY = F32();
        _u10 = F32();
        _slopeFlowSigned = F32();
        FireAux aux = _fire.Aux();
        _windCtx = new FireWindContextExt
        {
            Sep = aux.Sep, FrontDist = aux.FrontDist, FirePowerW = 0, PlumeTopAGL = 1000, SlopeFlowOn = _heatingOn, Time = 0, Coupling = _opts.Coupling,
        };
        const int B = SimParams.FrontRosBlock;
        _frbNx = (g.Nx + B - 1) / B;
        _frbNy = (g.Ny + B - 1) / B;
        _frontRos = new float[_frbNx * _frbNy];
        _windFn = (x, y, z, @out) => _atm.Sample(x, y, z, @out);
        _turbFn = (x, y, z, @out) => _atm.SampleTurb(x, y, z, @out);
        _igniteFn = (x, y, travel, prov) => _pendingSpots.Add(new PendingSpot { X = x, Y = y, Travel = travel, Prov = CloneProv(prov) });
        _landingFn = Landing;

        // atmosphere of the build tier
        _atm = BuildAtmosphere(buildTier);
        Mark("atmosphereInit");
        _embers = BuildEmbers(buildTier);
        UpdatePyrogenic();
        _derivedFields = DerivedFields.Create(o.Derived, terrain, _fuel, so.Seed + 4);

        // explain engine and forecast cards
        _explain = explainFactory(new ExplainEngineArgs
        {
            Terrain = terrain,
            Derived = _derived,
            Fuel = _fuel,
            Features = _features,
            StartTime = _startMs,
            FbiFuelType = _fbiFuel,
            MoistureBreakdown = k => _moisture.Breakdown(k),
        });
        _forecastInsights = _explain.ForecastInsights(series, _startMs, _duration, _lon);
        Mark("explainInit");

        // t0 winds for the t0 snapshot and the moisture u10
        FireWinds();
        Mark("t0Winds");
        _spinTotal = _tierNow == QualityTier.Fast || o.SkipSpinUp == true ? 0 : SimParams.SpinUpS;
        if (_spinTotal == 0) FinishSpinUp();
        _perfInit["total"] = _clock() - c0;
    }

    // Public API

    /// <summary>Simulation time (s from the scenario start).</summary>
    public double Time => _t;

    /// <summary>The atmosphere tier in use.</summary>
    public QualityTier Tier => _tierNow;

    /// <summary>True once the 3-D spin-up (and the Auto decision) is done and the t0 checkpoint exists.</summary>
    public bool IsReady => _ready;

    public SimRuntimeOptions Options => new() { Coupling = _opts.Coupling, Embers = _opts.Embers, MountainPhenomena = _opts.MountainPhenomena, MaxEmbers = MaxEmbersNow() };

    /// <summary>Spot fires so far (copies).</summary>
    public SpotFire[] SpotFires => CopySpots(_spots).ToArray();

    /// <summary>Times (s) of the checkpoints currently held (t0 first).</summary>
    public double[] CheckpointTimes => (_cp0 is null ? _ring : _ring.Prepend(_cp0)).Select(x => x.Time).ToArray();

    /// <summary>The "now" of the user: the replay target while a rewind is being run again, else the simulation time.</summary>
    public double LogicalNow => Math.Max(_t, _replayTarget);

    /// <summary>3-D spin-up in chunks: steps until done or the wall deadline (ms, same clock) passes. True when finished.</summary>
    public bool SpinUp(double deadline = double.PositiveInfinity)
    {
        if (_ready) return true;
        if (_spinDone == 0)
        {
            InsolationResult sun = SolarAt(_startMs);
            _atm.SetNightState(_night);
            if (_heatingOn) _atm.SetSurfaceHeating(sun, _env.Weather, _kbdi, _night);
        }
        while (_spinDone < _spinTotal - Eps)
        {
            double dt = Math.Min(Math.Min(_atm.MaxStableDt(), SimParams.DtMaxS), _spinTotal - _spinDone);
            double c0 = _clock();
            _atm.Step(dt);
            double ms = _clock() - c0;
            _perfInit["spinUp"] = _perfInit.GetValueOrDefault("spinUp") + ms;
            _spinDone += dt;
            if (_tierReq == TierRequest.Auto && _spinTimed < SimParams.AutoTuneSteps)
            {
                _spinTimes[_spinTimed++] = ms;
                if (_spinTimed == SimParams.AutoTuneSteps && AutoTuneDecide())
                {
                    // Switched to the fast tier: no 3-D spin-up needed.
                    _spinDone = _spinTotal;
                    break;
                }
            }
            if (_clock() > deadline) break;
        }
        if (_spinDone >= _spinTotal - Eps) FinishSpinUp();
        return _ready;
    }

    /// <summary>
    /// Whole atmosphere steps while t &lt; until (clamped to the duration) or until the wall deadline passes or shouldStop
    /// returns true. True when until was reached.
    /// </summary>
    public bool Advance(double until, double deadline = double.PositiveInfinity, Func<bool>? shouldStop = null)
    {
        if (!_ready && !SpinUp(deadline)) return false;
        double target = Math.Min(until, _duration);
        while (_t < target - Eps)
        {
            StepOnce();
            if (shouldStop?.Invoke() == true || _clock() > deadline) break;
        }
        return _t >= target - Eps;
    }

    /// <summary>Add an observed fire; applies at ignition.Time (a time in the past rewinds and replays).</summary>
    public void Ignite(Ignition ignition)
    {
        double time = Math.Max(0, ignition.Time);
        Ignition copy = ignition.Copy();
        copy.Points = ((double X, double Y)[])ignition.Points.Clone();
        AddUserRecord(new RecordBody.Ignite { Ignition = copy }, time);
    }

    /// <summary>A fuel or wind edit applying from time (s); a wind direction change applies from its own time.</summary>
    public void Edit(ScenarioEdit edit, double time)
    {
        ScenarioEdit e = WholeMinute(DeepCopy(edit));
        double at = e is WindDirectionEdit turn ? turn.Time : Math.Max(0, double.IsFinite(time) ? time : LogicalNow);
        AddUserRecord(new RecordBody.Edit { ScenarioEdit = e }, at);
    }

    /// <summary>Remove an edit from now on. A wind direction change is removed as if it had never been made.</summary>
    public void RemoveEdit(string id)
    {
        if (UndoRecords(r => r.Body is RecordBody.Edit { ScenarioEdit: WindDirectionEdit w } && w.Id == id)) return;
        AddUserRecord(new RecordBody.RemoveEdit { Id = id }, LogicalNow);
    }

    /// <summary>Remove a marked ignition as if it had never been marked. False for an unknown id.</summary>
    public bool RemoveIgnition(string id) => UndoRecords(r => r.Body is RecordBody.Ignite ignite && ignite.Ignition.Id == id);

    /// <summary>
    /// Change an option from the next step (recorded at the current time). Exception: snapshotInterval (the display step)
    /// applies at once, without a record or a rewind.
    /// </summary>
    public void SetOption(SimOptionKey key, SimOptionValue value)
    {
        if (key == SimOptionKey.SnapshotInterval)
        {
            SetSnapshotInterval(NumberOf(value));
            return;
        }
        AddUserRecord(new RecordBody.Option { Key = key, Value = value }, LogicalNow);
    }

    /// <summary>The display step (s) in force.</summary>
    public double SnapshotInterval => SnapshotStep();

    /// <summary>
    /// Change the atmosphere tier: restore the latest checkpoint &lt;= now, rebuild the air for the new tier, spin it up
    /// for 900 s at the checkpoint time (a record at that time) and run again to now.
    /// </summary>
    public void SetQuality(QualityTier tier)
    {
        if (!_ready)
        {
            // Still spinning up: rebuild for the requested tier and start the spin-up again (no records yet).
            _tierReq = RequestOf(tier);
            if (tier != _tierNow)
            {
                _tierNow = tier;
                _atm = BuildAtmosphere(tier);
                _embers = BuildEmbers(tier);
                UpdatePyrogenic();
                FireWinds();
            }
            _spinDone = 0;
            _spinTimed = 0;
            _spinTotal = tier == QualityTier.Fast ? 0 : SimParams.SpinUpS;
            if (_spinTotal == 0) FinishSpinUp();
            return;
        }
        if (tier == _tierNow && _replayTarget == double.NegativeInfinity) return;
        double now = LogicalNow;
        SimCheckpoint? cp = CheckpointAtOrBefore(now);
        if (cp is null) return;
        AddRecord(new RecordBody.Quality { Tier = tier }, cp.Time);
        DropCheckpointsAfter(cp.Time);
        Restore(cp);
        _replayTarget = now;
        _suppressUntil = double.NegativeInfinity;
        NotifyRewound(cp.Time);
    }

    /// <summary>
    /// Restore the latest checkpoint &lt;= time, drop later spots and insights and mark time as the replay target (the caller
    /// runs Advance(time)). Option records later than time move to time. Returns the checkpoint time.
    /// </summary>
    public double Rewind(double time)
    {
        double target = Math.Max(0, Math.Min(double.IsFinite(time) ? time : 0, _duration));
        foreach (SimRecord r in _records.Values)
            if (r.Body is RecordBody.Option && r.Time > target) r.Time = target;
        if (target >= _t - Eps || !_ready)
        {
            // Nothing after target has been computed: no restore.
            if (_replayTarget > target) _replayTarget = target > _t + Eps ? target : double.NegativeInfinity;
            if (_suppressUntil > target) _suppressUntil = target;
            NotifyRewound(target);
            return _t;
        }
        SimCheckpoint? cp = CheckpointAtOrBefore(target);
        if (cp is null) return _t;
        // The receiver holds everything up to the target, except what an unfinished earlier replay has not sent again yet.
        double pending = _suppressUntil > _t + Eps ? _suppressUntil : double.PositiveInfinity;
        DropCheckpointsAfter(cp.Time);
        Restore(cp);
        _replayTarget = target;
        _suppressUntil = Math.Min(pending, target);
        NotifyRewound(target);
        return cp.Time;
    }

    /// <summary>"Why here?" at (x, y); time (s) evaluates the arrival state at min(time, now).</summary>
    public CellExplanation Explain(double x, double y, double? time = null)
    {
        double tv = time is double at && double.IsFinite(at) ? Math.Min(Math.Max(0, at), _t) : _t;
        return _explain.ExplainAt(x, y, View(tv));
    }

    /// <summary>A snapshot of the current state (copies), with the pending new insights (which it clears).</summary>
    public SimSnapshot Snapshot()
    {
        SimSnapshot snap = MakeSnapshot(false);
        _lastSnapT = Math.Max(_lastSnapT, snap.Time);
        return snap;
    }

    public SimStats Stats() => MakeStats();

    /// <summary>Cumulative wall time per module (ms).</summary>
    public SimPerf Perf() => new()
    {
        Steps = _perfSteps, SimSeconds = _perfSim, WallMs = _perfWall,
        Modules = new OrderedDictionary<string, double>(_perfMods, StringComparer.Ordinal),
        Init = new OrderedDictionary<string, double>(_perfInit, StringComparer.Ordinal),
        Tier = _tierNow, AutoTune = _autoTune,
    };

    public void ResetPerf()
    {
        _perfMods.Clear();
        _perfSteps = 0;
        _perfSim = 0;
        _perfWall = 0;
    }

    /// <summary>Approximate bytes held by the checkpoints.</summary>
    public double CheckpointBytes() => (_cp0?.Bytes ?? 0) + _ring.Sum(x => x.Bytes);

    /// <summary>Measured array memory of this simulation by part. Each buffer is counted once, under the first part that reaches it.</summary>
    public SimMemoryReport MemoryReport()
    {
        var counted = new HashSet<object>(ReferenceEqualityComparer.Instance);
        object[] skip = [_scenario];
        double Walk(object? v) => Datasets.TypedArrayFootprint(v, new TypedArrayFootprintOptions { Skip = skip, Counted = counted }).Bytes;
        double scenario = Datasets.TypedArrayFootprint(_scenario, new TypedArrayFootprintOptions { Counted = counted }).Bytes;
        var parts = new OrderedDictionary<SimMemoryPart, double>
        {
            [SimMemoryPart.Scenario] = scenario, [SimMemoryPart.Fire] = 0, [SimMemoryPart.Explain] = 0, [SimMemoryPart.Moisture] = 0,
            [SimMemoryPart.Fuel] = 0, [SimMemoryPart.Atmosphere] = 0, [SimMemoryPart.Embers] = 0, [SimMemoryPart.Checkpoints] = 0, [SimMemoryPart.Rasters] = 0,
        };
        parts[SimMemoryPart.Fuel] = Walk(new object?[] { _fuelBase, _fuel });
        parts[SimMemoryPart.Fire] = Walk(new object?[] { _fire });
        parts[SimMemoryPart.Moisture] = Walk(new object?[] { _moisture });
        parts[SimMemoryPart.Atmosphere] = Walk(new object?[] { _atm });
        parts[SimMemoryPart.Embers] = Walk(new object?[] { _embers });
        parts[SimMemoryPart.Explain] = Walk(new object?[] { _explain });
        parts[SimMemoryPart.Checkpoints] = Walk(new object?[] { _cp0, _ring });
        parts[SimMemoryPart.Rasters] = Walk(this);
        return new SimMemoryReport
        {
            Tier = _tierNow, Parts = parts, TotalBytes = parts.Values.Sum(), Checkpoints = _ring.Count + (_cp0 is null ? 0 : 1), CheckpointBytes = CheckpointBytes(),
        };
    }

    /// <summary>Read-only state view for tests and the developer panel.</summary>
    public SimStateView StateView() => View(_t);

    // Small helpers

    static double WallClockMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    static bool Finite(double? v) => v is double x && double.IsFinite(x);

    static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : double.IsFinite(v) ? v : 0;

    static double NumberOf(SimOptionValue v) => v.Flag is bool flag ? (flag ? 1 : 0) : v.Number;

    static bool FlagOf(SimOptionValue v) => v.Flag ?? (v.Number != 0 && !double.IsNaN(v.Number));

    static QualityTier TierOf(TierRequest r) => r switch
    {
        TierRequest.Fast => QualityTier.Fast,
        TierRequest.High => QualityTier.High,
        _ => QualityTier.Standard,
    };

    static TierRequest RequestOf(QualityTier t) => t switch
    {
        QualityTier.Fast => TierRequest.Fast,
        QualityTier.High => TierRequest.High,
        _ => TierRequest.Standard,
    };

    static SimOptions WithDefaults(SimOptions options)
    {
        SimOptions defaults = SimOptions.Default();
        SimOptions so = options.Copy();
        so.MaxStepS ??= defaults.MaxStepS;
        so.Tier ??= defaults.Tier;
        so.AtmosDz1 ??= defaults.AtmosDz1;
        return so;
    }

    static IEnumerable<SpotFire> CopySpots(IEnumerable<SpotFire> spots) => spots.Select(s => s.Copy());

    static SpotProvenance CloneProv(SpotProvenance p) => new()
    {
        SourceCell = p.SourceCell, EmberClass = p.EmberClass, EmitTime = p.EmitTime, MaxHeightAGL = p.MaxHeightAGL, FlightTime = p.FlightTime,
        Distance = p.Distance, MeanWindAloft = p.MeanWindAloft, LandingState = p.LandingState, LandingMoisture = p.LandingMoisture, PIgnite = p.PIgnite,
        LandingSlope = p.LandingSlope, LandingAspect = p.LandingAspect, LeeEddy = p.LeeEddy, RidgeDrop = p.RidgeDrop,
        ConvectiveNumber = p.ConvectiveNumber, SourceClass = p.SourceClass,
    };

    /// <summary>The fuel map as the class that carries the optional per-cell arrays.</summary>
    static FuelMapExt AsExt(FuelMap f) => f as FuelMapExt ?? new FuelMapExt
    {
        Grid = f.Grid, Type = f.Type, SurfaceHazard = f.SurfaceHazard, NearSurfaceHazard = f.NearSurfaceHazard, NearSurfaceHeight = f.NearSurfaceHeight,
        ElevatedHazard = f.ElevatedHazard, ElevatedHeight = f.ElevatedHeight, BarkHazard = f.BarkHazard, SurfaceLoad = f.SurfaceLoad,
        NearSurfaceLoad = f.NearSurfaceLoad, ElevatedLoad = f.ElevatedLoad, BarkLoad = f.BarkLoad, CanopyHeight = f.CanopyHeight,
        CanopyCover = f.CanopyCover, Curing = f.Curing, TimeSinceFire = f.TimeSinceFire, LastFireKind = f.LastFireKind, Sources = f.Sources,
        FuelClass = f.FuelClass, Wrf = f.Wrf, CanopyLoad = f.CanopyLoad, CanopyHeightEff = f.CanopyHeightEff, Flags = f.Flags,
        MoistureOffset = f.MoistureOffset, FireCount30 = f.FireCount30, FireCountTfi = f.FireCountTfi, BreakWidth = f.BreakWidth,
    };

    static BrushShape CopyShape(BrushShape s) => s switch
    {
        BrushShape.Circle c => new BrushShape.Circle { X = c.X, Y = c.Y, Radius = c.Radius },
        BrushShape.Polygon p => new BrushShape.Polygon { Points = ((double X, double Y)[])p.Points.Clone() },
        _ => throw new InvalidOperationException("unknown brush shape"),
    };

    static ScenarioEdit DeepCopy(ScenarioEdit edit)
    {
        ScenarioEdit e = edit.Copy();
        if (e is FuelEdit f) f.Shape = CopyShape(f.Shape);
        return e;
    }

    static double EditTime(ScenarioEdit e) => e switch
    {
        WindEdit w => w.Time,
        WindDirectionEdit d => d.Time,
        _ => 0,
    };
}
