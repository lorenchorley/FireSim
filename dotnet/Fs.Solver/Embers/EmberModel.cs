// src/embers/EmberModel.ts: emission, flight, landing and ignition of embers. Particle values are float32 between calls and
// double inside them; the particle order and the order of the draws of the generator are part of the result.
// This file: types, state, public calls, checkpoint and particle storage. The rest: EmberModel.Emission.cs,
// EmberModel.Transport.cs, EmberModel.Landing.cs and EmberModel.Environment.cs.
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

/// <summary>The particle arrays of a checkpoint.</summary>
public sealed class EmberParticleArrays
{
    public required float[] Px { get; set; }
    public required float[] Py { get; set; }
    public required float[] Pz { get; set; }
    public required float[] Up { get; set; }
    public required float[] Vp { get; set; }
    public required float[] Wp { get; set; }
    public required float[] Age { get; set; }
    public required float[] Vt0 { get; set; }
    public required float[] TauB { get; set; }
    public required float[] FlameEnd { get; set; }
    [WireName("W")] public required float[] W { get; set; }
    public required float[] ZLaunch { get; set; }
    public required float[] MaxH { get; set; }
    public required float[] SumU { get; set; }
    public required float[] SumV { get; set; }
    public required float[] Cn { get; set; }
    public required float[] SrcX { get; set; }
    public required float[] SrcY { get; set; }
    public required float[] Rx { get; set; }
    public required float[] Ry { get; set; }
    public required float[] Rz { get; set; }
    public required float[] RiseT { get; set; }
    public required float[] Fl13 { get; set; }
    public required double[] TBirth { get; set; }
    public required byte[] Cls { get; set; }
    public required byte[] State { get; set; }
    public required byte[] SrcClass { get; set; }
    public required int[] SrcCell { get; set; }
}

public sealed class EmberEmitterArrays
{
    public required int N { get; set; }
    public required int[] Cell { get; set; }
    public required double[] Until { get; set; }
    public required double[] TArr { get; set; }
    public required float[] Tau { get; set; }
    public required float[] Amp { get; set; }
    public required byte[] Mask { get; set; }
    public required float[] Fl13 { get; set; }
    public required float[] Heat { get; set; }
    public required float[] Fh { get; set; }
    public required float[] Ho { get; set; }
    public required float[] I { get; set; }
}

public sealed class EmberSourceArrays
{
    public required int N { get; set; }
    public required double[] X { get; set; }
    public required double[] Y { get; set; }
    public required double[] Z0 { get; set; }
    public required double[] W0 { get; set; }
    public required double[] Alpha { get; set; }
}

public sealed class EmberPileArrays
{
    public required int[] Idx { get; set; }
    public required double[] T0 { get; set; }
    public required float[] N { get; set; }
}

public sealed class EmberPendingIgnition
{
    public required double Due { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Travel { get; set; }
    public required SpotProvenance Prov { get; set; }
}

public sealed class EmberHoldover
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double TLand { get; set; }
    /// <summary>Time up to which the conversion hazard has been integrated (s).</summary>
    public required double TCheck { get; set; }
    /// <summary>Expected smouldering real brands in the record.</summary>
    public required double N { get; set; }
    public required SpotProvenance Prov { get; set; }
}

/// <summary>Everything <see cref="EmberModel.Checkpoint"/> saves.</summary>
public sealed class EmberCheckpoint
{
    public required int V { get; set; }
    public required double Time { get; set; }
    public required uint Rng { get; set; }
    public required int MaxEmbers { get; set; }
    public required int Count { get; set; }
    public required EmberParticleArrays Arrays { get; set; }
    public required byte[] CellState { get; set; }
    public required EmberEmitterArrays Act { get; set; }
    public required double[] RateM { get; set; }
    public required double RateNorm { get; set; }
    public required double[] Emitted { get; set; }
    public required double[] WC { get; set; }
    public required double[] WCarry { get; set; }
    public required double[] LifeS { get; set; }
    public required double[] LifeN { get; set; }
    public required double FirePowerW { get; set; }
    public required double PowerM { get; set; }
    public required double PowerNorm { get; set; }
    public required double HeatCx { get; set; }
    public required double HeatCy { get; set; }
    public required double PlumeTop { get; set; }
    public required double WindToDeg { get; set; }
    public required EmberSourceArrays Sources { get; set; }
    public required EmberPileArrays Pile { get; set; }
    public required EmberPendingIgnition[] Pending { get; set; }
    public required EmberHoldover[] Holdovers { get; set; }
    public required double LastHoldoverCheck { get; set; }
    public required RollingWindowCheckpoint Win { get; set; }
    public required DecayRasterCheckpoint OvLanding { get; set; }
    public required DecayRasterCheckpoint OvIgnition { get; set; }
    public required int LeftDomain { get; set; }
    public required int BurntOut { get; set; }
    public required int Dropped { get; set; }
    public required double SubSteps { get; set; }
    /// <summary>The environment without the per-cell rasters and the crest function.</summary>
    public required EmberEnvironment Env { get; set; }
}

public sealed partial class EmberModel
{
    private const byte StReflamed = 1;
    private const byte StEddy = 2;
    private const byte StNeedLoft = 4;
    private const byte StRising = 8;
    private const byte StInjected = 16;

    private const int NClasses = EmberConstants.NClasses;
    private const int ClsFlake = EmberConstants.ClsFlake;
    private const int ClsRibbon = EmberConstants.ClsRibbon;
    private const int ClsLeaf = EmberConstants.ClsLeaf;
    private const int ClsTwig = EmberConstants.ClsTwig;

    private static readonly double E3 = 1 - FsMath.Exp(-3);

    public EmberParams Params { get; }
    public QualityTier Tier { get; }

    private int _maxEmbers;
    private readonly Terrain _terrain;
    private FuelMap _fuel;
    private readonly Rng _rng;
    private readonly FastRng _r;
    private readonly int _nCells;
    private readonly int _nx;
    private readonly int _ny;
    private readonly double _h;
    private readonly double _gx0;
    private readonly double _gy0;
    private readonly double _xMin;
    private readonly double _xMax;
    private readonly double _yMin;
    private readonly double _yMax;
    private readonly double _dxa;
    private readonly double _dz1;
    private readonly EmberLoft _loftMode;
    private readonly Func<int, EmberCellFuel>? _cellFuelFn;
    private readonly Action<EmberLandingEvent>? _onLanding;

    // Particles (structure of arrays). Internal: the tests read them to make the digests of the recordings.
    internal int Count;
    private int _cap;
    internal float[] Px = null!;
    internal float[] Py = null!;
    internal float[] Pz = null!;
    internal float[] Up = null!;
    internal float[] Vp = null!;
    internal float[] Wp = null!;
    internal float[] Age = null!;
    internal float[] Vt0 = null!;
    internal float[] TauB = null!;
    internal float[] FlameEnd = null!;
    internal float[] W = null!;
    internal float[] ZLaunch = null!;
    internal float[] MaxH = null!;
    internal float[] SumU = null!;
    internal float[] SumV = null!;
    internal float[] Cn = null!;
    internal float[] SrcX = null!;
    internal float[] SrcY = null!;
    internal float[] Rx = null!;
    internal float[] Ry = null!;
    internal float[] Rz = null!;
    internal float[] RiseT = null!;
    internal float[] Fl13 = null!;
    internal double[] TBirth = null!;
    internal byte[] Cls = null!;
    internal byte[] State = null!;
    internal byte[] SrcClass = null!;
    internal int[] SrcCell = null!;

    // Per-class constants.
    private readonly double[] _clsN = new double[NClasses];
    private readonly double[] _clsFloor = new double[NClasses];
    private readonly double[] _clsReflame = new double[NClasses];
    // Exponent code (0: n = 1, 1: n = 1/2, 2: n = 1/4, 3: other) and the floor ratio floor^(1/n) per class.
    private readonly byte[] _clsNCode = new byte[NClasses];
    private readonly double[] _clsRc = new double[NClasses];
    private readonly double[] _shareTable = new double[32 * NClasses];

    // Emission state. A cell is 0 unseen, 1 active emitter, 2 done.
    internal readonly byte[] CellState;
    internal int NAct;
    internal int[] ACell = new int[256];
    internal double[] AUntil = new double[256];
    internal double[] ATArr = new double[256];
    internal float[] ATau = new float[256];
    internal float[] AAmp = new float[256];
    internal byte[] AMask = new byte[256];
    internal float[] AFL13 = new float[256];
    internal float[] AHeat = new float[256];
    internal float[] AFH = new float[256];
    internal float[] AHO = new float[256];
    internal float[] AI = new float[256];
    private double[] _scratchN = new double[256 * NClasses];
    private double[] _scratchT0 = new double[256];
    private double[] _scratchT1 = new double[256];
    private readonly double[] _rateM = new double[NClasses];
    internal double RateNorm;
    internal readonly double[] WC = [1, 1, 1, 1, 1];
    // Weight of refused newborns, carried to the next particle of the class.
    internal readonly double[] WCarry = new double[NClasses];
    internal readonly double[] RateNow = new double[NClasses];
    internal readonly double[] LifeS = new double[NClasses];
    internal readonly double[] LifeN = new double[NClasses];
    private readonly double[] _lifePrior = new double[NClasses];
    private readonly double[] _lifeFloor = new double[NClasses];
    private readonly double[] _wTmpRate = new double[NClasses];
    private readonly double[] _wTmpLife = new double[NClasses];
    private readonly double[] _wTmpLow = new double[NClasses];
    private readonly byte[] _wTmpFree = new byte[NClasses];
    internal readonly int[] ClassPop = new int[NClasses];
    internal readonly double[] Emitted = new double[NClasses];
    private readonly double[] _classSum = new double[NClasses];
    internal double FirePowerW;
    internal double PowerM;
    internal double PowerNorm;
    private double _heatCx;
    private double _heatCy;
    internal double PlumeTop;
    internal double WindToDeg = 90;
    private readonly int[] _colIndex;
    private readonly List<int> _usedCols = [];
    private readonly int _nxa;
    private readonly int _nya;
    // Per-step cache of the turbulence scales per atmosphere column ([z_i, w*, u*]) and its step stamps.
    private readonly float[] _turbCache;
    private readonly uint[] _turbStamp;
    internal uint StepId;
    private readonly PlumeSources _sources = new();
    private readonly PlumeField _plume;
    private float[]? _sepField;
    private byte[]? _vlsActive;
    private float[]? _ncField;

    // Environment.
    private EmberEnvironment _env = new();
    private double _densLo;
    private readonly double _densDz = 50;
    private double[] _densLut = [1];
    private double[] _profH = [];
    private double[] _profU = [];
    private double[] _profV = [];
    private float[]? _reliefField;
    private bool _mountainOn = true;
    private double _modelTop = double.PositiveInfinity;
    private readonly double _zRef;

    // Landing and ignition. Pile synergy per fire cell: start of the current window and real brands landed in it.
    internal readonly double[] PileT0;
    internal readonly float[] PileN;
    internal List<EmberPendingIgnition> Pending = [];
    internal List<EmberHoldover> Holdovers = [];
    internal double LastHoldoverCheck = double.NegativeInfinity;
    private readonly RollingWindow _win;
    private readonly DecayRaster _ovLanding;
    private readonly DecayRaster _ovIgnition;
    internal int LeftDomain;
    internal int BurntOut;
    internal int Dropped;
    internal double SubSteps;
    internal double Time;
    // Time at which the particle that Advance just removed left (landing, burnout, exit).
    private double _goneAt;

    // Scratch.
    private readonly float[] _wOut = new float[3];
    private readonly float[] _tOut = new float[3];
    private readonly EmberDraw _draw = new() { Vt0 = 0, TauF = 0, TauB = 0, Weight = 1 };
    private readonly EmberCellFuel _cf = new()
    {
        Spotting = false, BarkClass = BarkClass.None, TauF = 30, Receptivity = 0, HOEff = 0, Family = FuelFamily.None, Flags = 0,
    };
    private readonly List<int> _victimList = [];
    private bool _victimsBuilt;

    public EmberModel(Terrain terrain, FuelMap fuel, EmberModelOptions opts, Rng rng)
    {
        Params = EmberParams.Resolve(opts.Params);
        Tier = opts.Tier;
        _maxEmbers = Math.Max(1, opts.MaxEmbers);
        _terrain = terrain;
        _fuel = fuel;
        _rng = rng;
        _r = new FastRng(rng.State);
        var g = terrain.Grid;
        _nx = g.Nx;
        _ny = g.Ny;
        _h = g.CellSize;
        _gx0 = g.X0;
        _gy0 = g.Y0;
        _nCells = g.Nx * g.Ny;
        _xMin = g.X0 - g.CellSize / 2;
        _xMax = g.X0 + (g.Nx - 0.5) * g.CellSize;
        _yMin = g.Y0 - g.CellSize / 2;
        _yMax = g.Y0 + (g.Ny - 0.5) * g.CellSize;
        double extent = Math.Max(g.Nx, g.Ny) * g.CellSize;
        static double ClampA(double v) => Math.Min(270, Math.Max(100, v));
        _dxa = opts.AtmosCellSize ?? (opts.Tier == QualityTier.High ? ClampA(extent / 60) : ClampA(extent / 45));
        _dz1 = opts.AtmosDz1 ?? (opts.Tier == QualityTier.High ? 25 : 30);
        var loft = opts.Loft ?? EmberLoft.Auto;
        _loftMode = loft == EmberLoft.Auto ? (opts.Tier == QualityTier.Fast ? EmberLoft.Briggs : EmberLoft.Plume) : loft;
        _cellFuelFn = opts.CellFuel;
        _onLanding = opts.OnLanding;
        CellState = new byte[_nCells];
        PileT0 = new double[_nCells];
        Array.Fill(PileT0, double.NegativeInfinity);
        PileN = new float[_nCells];
        _nxa = FsConv.ToInt32(Math.Ceiling((_xMax - _xMin) / _dxa) + 1);
        int nya = FsConv.ToInt32(Math.Ceiling((_yMax - _yMin) / _dxa) + 1);
        _nya = nya;
        _colIndex = new int[_nxa * nya];
        Array.Fill(_colIndex, -1);
        _turbCache = new float[3 * _nxa * nya];
        _turbStamp = new uint[_nxa * nya];
        _plume = new PlumeField(Params.Transport);
        var p = Params;
        _win = new RollingWindow(p.Stats.BinSeconds, p.Stats.Bins, p.Stats.EdgeBins);
        _ovLanding = new DecayRaster(_nCells, p.Stats.OverlayTau);
        _ovIgnition = new DecayRaster(_nCells, p.Stats.OverlayTau);
        double zs = 0;
        for (int k = 0; k < _nCells; k++) zs += FsConv.D(terrain.Elevation[k]);
        _zRef = zs / _nCells;
        for (int c = 0; c < NClasses; c++)
        {
            var cp = p.Classes[c];
            _clsN[c] = cp.N;
            _clsFloor[c] = cp.VtFloor;
            _clsReflame[c] = cp.ReflameRate;
            _clsNCode[c] = (byte)(cp.N == 1 ? 0 : cp.N == 0.5 ? 1 : cp.N == 0.25 ? 2 : 3);
            _clsRc[c] = cp.VtFloor > 0 ? FsMath.Pow(cp.VtFloor, 1 / cp.N) : 0;
            _lifePrior[c] = Sampling.ProposalMeanTauB(cp, p);
            _lifeFloor[c] = Math.Max(p.Weights.LifeFloorFrac * Sampling.MedianTauB(cp, p), p.Weights.LifeFloorAbs);
        }
        for (int m = 0; m < 32; m++)
        {
            double s = 0;
            for (int c = 0; c < NClasses; c++)
                if ((m & (1 << c)) != 0) s += p.Classes[c].Share;
            for (int c = 0; c < NClasses; c++) _shareTable[m * NClasses + c] = (m & (1 << c)) != 0 && s > 0 ? p.Classes[c].Share / s : 0;
        }
        AllocParticles(_maxEmbers);
        RebuildDensity();
    }

    /// <summary>Update the slowly varying context; a null property keeps the value it had.</summary>
    public void SetEnvironment(EmberEnvironment env)
    {
        var prev = _env;
        var e = new EmberEnvironment
        {
            Weather = env.Weather ?? prev.Weather,
            URidge = env.URidge ?? prev.URidge,
            Relief = env.Relief ?? prev.Relief,
            Sep = env.Sep ?? prev.Sep,
            Crest = env.Crest ?? prev.Crest,
            NSquared = env.NSquared ?? prev.NSquared,
            PlumeTopAGL = env.PlumeTopAGL ?? prev.PlumeTopAGL,
            ModelTopAGL = env.ModelTopAGL ?? prev.ModelTopAGL,
            MountainPhenomena = env.MountainPhenomena ?? prev.MountainPhenomena,
            AirDensity = env.AirDensity ?? prev.AirDensity,
            TemperatureC = env.TemperatureC ?? prev.TemperatureC,
            AmbientMoisture = env.AmbientMoisture ?? prev.AmbientMoisture,
            AmbientFuelTempC = env.AmbientFuelTempC ?? prev.AmbientFuelTempC,
        };
        _env = e;
        _mountainOn = e.MountainPhenomena ?? true;
        _modelTop = e.ModelTopAGL ?? double.PositiveInfinity;
        if (env.Relief != null) _reliefField = env.Relief;
        if (env.Weather != null || env.TemperatureC != null || env.AirDensity != null) RebuildDensity();
        if (env.Weather != null)
        {
            RebuildProfile(env.Weather);
            if (NAct == 0) WindToDeg = (env.Weather.WindDir10 + 180) % 360;
        }
    }

    /// <summary>Change the particle budget; keeps the first particles if it shrinks.</summary>
    public void SetMaxEmbers(int n)
    {
        int m = Math.Max(1, n);
        if (m == _maxEmbers) return;
        int keep = Math.Min(Count, m);
        _maxEmbers = m;
        var old = SnapshotArrays(keep);
        AllocParticles(m);
        LoadArrays(old, keep);
    }

    /// <summary>Packed [x, y, z ASL, temperature fraction] per particle.</summary>
    public EmberParticles Particles()
    {
        int n = Count;
        var data = new float[n * 4];
        for (int i = 0; i < n; i++)
        {
            data[i * 4] = Px[i];
            data[i * 4 + 1] = Py[i];
            data[i * 4 + 2] = Pz[i];
            bool flaming = Age[i] < FlameEnd[i];
            data[i * 4 + 3] = (float)(flaming ? 1 : 0.2 + 0.6 * Math.Max(0, 1 - FsConv.D(Age[i]) / FsConv.D(TauB[i])));
        }
        return new EmberParticles { Count = n, Data = data };
    }

    public EmberStatsExt Stats()
    {
        var w = _win;
        w.Advance(Time);
        double landings = w.Total(Win.Landings);
        double capable = w.Total(Win.Capable);
        double exitAlive = w.Total(Win.ExitAlive);
        var hist = w.HistTotal(new float[Params.Stats.EdgeBins]);
        Array.Clear(ClassPop);
        for (int q = 0; q < Count; q++) ClassPop[Cls[q]]++;
        double rate = 0;
        for (int c = 0; c < NClasses; c++) rate += RateNorm > 0 ? _rateM[c] / RateNorm : 0;
        var pop = new double[NClasses];
        for (int c = 0; c < NClasses; c++) pop[c] = ClassPop[c];
        return new EmberStatsExt
        {
            Base = new EmberStats
            {
                Active = Count,
                LeftDomain = LeftDomain,
                Landings10min = landings,
                Ignitions10min = FsConv.ToInt32(w.Total(Win.Ignitions)),
                ShortRange10min = w.Total(Win.ShortRange),
                MaxIgnitableDistance10min = w.MaxTotal(),
                BeyondEdgeHistogram = hist,
                IgnitionCapableShare = landings > 0 ? capable / landings : 0,
            },
            ExitShare10min = exitAlive + capable > 0 ? exitAlive / (exitAlive + capable) : 0,
            EmissionRate = rate,
            ClassWeights = (double[])WC.Clone(),
            ClassPopulation = pop,
            PlumeTopAGL = PlumeTop,
            FirePowerW = FirePowerW,
            Holdovers = Holdovers.Count,
            PendingIgnitions = Pending.Count,
            BurntOutInFlight = BurntOut,
            Dropped = Dropped,
            EmittedBrands = (double[])Emitted.Clone(),
            ParticleSteps = SubSteps,
        };
    }

    /// <summary>Landing density and expected ignitions on the fire grid, decayed to now (live buffers).</summary>
    public (float[] Landing, float[] Ignitions) Overlays() => (_ovLanding.At(Time), _ovIgnition.At(Time));

    /// <summary>The landing density decayed to now as a copy; the model state does not change.</summary>
    public float[] PeekLanding() => _ovLanding.Peek(Time);

    /// <summary>Add one particle directly; it is not lofted and has no emission bookkeeping.</summary>
    public bool InjectParticle(EmberInjection p)
    {
        int c = (int)p.EmberClass;
        if (c < 0 || c >= NClasses) return false;
        int i = AcquireSlot();
        if (i < 0) return false;
        double t = p.Time ?? Time;
        InitParticle(i, c, p.X, p.Y, p.Z, Ground(p.X, p.Y), p.Vt0, p.TauF ?? Math.Min(p.TauB, Params.Classes[c].TauF.Median), p.TauB,
            p.Weight ?? 1, t, p.SourceCell ?? CellIndex(p.X, p.Y), 0, 1);
        State[i] = StInjected;
        return true;
    }

    /// <summary>Current time of the model (s from the start of the scenario).</summary>
    public double Clock => Time;

    /// <summary>An <see cref="EmberCheckpoint"/>.</summary>
    public object Checkpoint()
    {
        int n = Count;
        int na = NAct;
        int ns = _sources.N;
        return new EmberCheckpoint
        {
            V = 1,
            Time = Time,
            Rng = _rng.State,
            MaxEmbers = _maxEmbers,
            Count = n,
            Arrays = SnapshotArrays(n),
            CellState = (byte[])CellState.Clone(),
            Act = new EmberEmitterArrays
            {
                N = na,
                Cell = ACell[..na],
                Until = AUntil[..na],
                TArr = ATArr[..na],
                Tau = ATau[..na],
                Amp = AAmp[..na],
                Mask = AMask[..na],
                Fl13 = AFL13[..na],
                Heat = AHeat[..na],
                Fh = AFH[..na],
                Ho = AHO[..na],
                I = AI[..na],
            },
            RateM = (double[])_rateM.Clone(),
            RateNorm = RateNorm,
            Emitted = (double[])Emitted.Clone(),
            WC = (double[])WC.Clone(),
            WCarry = (double[])WCarry.Clone(),
            LifeS = (double[])LifeS.Clone(),
            LifeN = (double[])LifeN.Clone(),
            FirePowerW = FirePowerW,
            PowerM = PowerM,
            PowerNorm = PowerNorm,
            HeatCx = _heatCx,
            HeatCy = _heatCy,
            PlumeTop = PlumeTop,
            WindToDeg = WindToDeg,
            Sources = new EmberSourceArrays
            {
                N = ns,
                X = _sources.X[..ns],
                Y = _sources.Y[..ns],
                Z0 = _sources.Z0[..ns],
                W0 = _sources.W0[..ns],
                Alpha = _sources.Alpha[..ns],
            },
            Pile = PileCheckpoint(),
            Pending = Pending.Select(ClonePending).ToArray(),
            Holdovers = Holdovers.Select(CloneHoldover).ToArray(),
            LastHoldoverCheck = LastHoldoverCheck,
            Win = _win.Checkpoint(),
            OvLanding = _ovLanding.Checkpoint(),
            OvIgnition = _ovIgnition.Checkpoint(),
            LeftDomain = LeftDomain,
            BurntOut = BurntOut,
            Dropped = Dropped,
            SubSteps = SubSteps,
            Env = ScalarEnv(_env),
        };
    }

    public void Restore(object c)
    {
        var s = (EmberCheckpoint)c;
        Time = s.Time;
        Array.Clear(_turbStamp);
        StepId = 0;
        _rng.State = s.Rng;
        _r.S = s.Rng;
        _r.Spare = double.NaN;
        if (s.MaxEmbers != _maxEmbers)
        {
            _maxEmbers = s.MaxEmbers;
            AllocParticles(s.MaxEmbers);
        }
        LoadArrays(s.Arrays, s.Count);
        s.CellState.CopyTo(CellState, 0);
        NAct = 0;
        EnsureActive(s.Act.N);
        NAct = s.Act.N;
        s.Act.Cell.CopyTo(ACell, 0);
        s.Act.Until.CopyTo(AUntil, 0);
        s.Act.TArr.CopyTo(ATArr, 0);
        s.Act.Tau.CopyTo(ATau, 0);
        s.Act.Amp.CopyTo(AAmp, 0);
        s.Act.Mask.CopyTo(AMask, 0);
        s.Act.Fl13.CopyTo(AFL13, 0);
        s.Act.Heat.CopyTo(AHeat, 0);
        s.Act.Fh.CopyTo(AFH, 0);
        s.Act.Ho.CopyTo(AHO, 0);
        s.Act.I.CopyTo(AI, 0);
        s.RateM.CopyTo(_rateM, 0);
        RateNorm = s.RateNorm;
        s.Emitted.CopyTo(Emitted, 0);
        s.WC.CopyTo(WC, 0);
        s.WCarry.CopyTo(WCarry, 0);
        s.LifeS.CopyTo(LifeS, 0);
        s.LifeN.CopyTo(LifeN, 0);
        FirePowerW = s.FirePowerW;
        PowerM = s.PowerM;
        PowerNorm = s.PowerNorm;
        _heatCx = s.HeatCx;
        _heatCy = s.HeatCy;
        PlumeTop = s.PlumeTop;
        WindToDeg = s.WindToDeg;
        foreach (int col in _usedCols) _colIndex[col] = -1;
        _usedCols.Clear();
        _sources.Clear();
        for (int q = 0; q < s.Sources.N; q++)
        {
            double cx = s.Sources.X[q];
            double cy = s.Sources.Y[q];
            int col = FsConv.ToInt32(Math.Floor((cx - _xMin) / _dxa) + Math.Floor((cy - _yMin) / _dxa) * _nxa);
            _colIndex[col] = _sources.Push(cx, cy, s.Sources.Z0[q], s.Sources.W0[q], s.Sources.Alpha[q]);
            _usedCols.Add(col);
        }
        Array.Fill(PileT0, double.NegativeInfinity);
        Array.Clear(PileN);
        for (int q = 0; q < s.Pile.Idx.Length; q++)
        {
            PileT0[s.Pile.Idx[q]] = s.Pile.T0[q];
            PileN[s.Pile.Idx[q]] = s.Pile.N[q];
        }
        Pending = s.Pending.Select(ClonePending).ToList();
        Holdovers = s.Holdovers.Select(CloneHoldover).ToList();
        LastHoldoverCheck = s.LastHoldoverCheck;
        _win.Restore(s.Win);
        _ovLanding.Restore(s.OvLanding);
        _ovIgnition.Restore(s.OvIgnition);
        LeftDomain = s.LeftDomain;
        BurntOut = s.BurntOut;
        Dropped = s.Dropped;
        SubSteps = s.SubSteps;
        // The per-cell rasters and the crest function belong to the simulation and stay as they are.
        SetEnvironment(s.Env);
    }

    // Sparse copy of the live pile-synergy windows.
    private EmberPileArrays PileCheckpoint()
    {
        double wnd = Params.Ignition.PileWindow;
        var idx = new List<int>();
        for (int k = 0; k < _nCells; k++)
            if (Time - PileT0[k] <= wnd) idx.Add(k);
        var t0 = new double[idx.Count];
        var n = new float[idx.Count];
        for (int q = 0; q < idx.Count; q++)
        {
            t0[q] = PileT0[idx[q]];
            n[q] = PileN[idx[q]];
        }
        return new EmberPileArrays { Idx = idx.ToArray(), T0 = t0, N = n };
    }

    private void AllocParticles(int cap)
    {
        _cap = cap;
        Px = new float[cap];
        Py = new float[cap];
        Pz = new float[cap];
        Up = new float[cap];
        Vp = new float[cap];
        Wp = new float[cap];
        Age = new float[cap];
        Vt0 = new float[cap];
        TauB = new float[cap];
        FlameEnd = new float[cap];
        W = new float[cap];
        ZLaunch = new float[cap];
        MaxH = new float[cap];
        SumU = new float[cap];
        SumV = new float[cap];
        Cn = new float[cap];
        SrcX = new float[cap];
        SrcY = new float[cap];
        Rx = new float[cap];
        Ry = new float[cap];
        Rz = new float[cap];
        RiseT = new float[cap];
        Fl13 = new float[cap];
        TBirth = new double[cap];
        Cls = new byte[cap];
        State = new byte[cap];
        SrcClass = new byte[cap];
        SrcCell = new int[cap];
        Count = 0;
    }

    private EmberParticleArrays SnapshotArrays(int n) => new()
    {
        Px = Px[..n], Py = Py[..n], Pz = Pz[..n], Up = Up[..n], Vp = Vp[..n], Wp = Wp[..n], Age = Age[..n],
        Vt0 = Vt0[..n], TauB = TauB[..n], FlameEnd = FlameEnd[..n], W = W[..n], ZLaunch = ZLaunch[..n],
        MaxH = MaxH[..n], SumU = SumU[..n], SumV = SumV[..n], Cn = Cn[..n], SrcX = SrcX[..n], SrcY = SrcY[..n],
        Rx = Rx[..n], Ry = Ry[..n], Rz = Rz[..n], RiseT = RiseT[..n], Fl13 = Fl13[..n],
        TBirth = TBirth[..n], Cls = Cls[..n], State = State[..n], SrcClass = SrcClass[..n], SrcCell = SrcCell[..n],
    };

    private void LoadArrays(EmberParticleArrays a, int n)
    {
        int m = Math.Min(n, _cap);
        static void S<T>(T[] dst, T[] src, int count) => Array.Copy(src, dst, Math.Min(count, src.Length));
        S(Px, a.Px, m); S(Py, a.Py, m); S(Pz, a.Pz, m); S(Up, a.Up, m); S(Vp, a.Vp, m); S(Wp, a.Wp, m);
        S(Age, a.Age, m); S(Vt0, a.Vt0, m); S(TauB, a.TauB, m); S(FlameEnd, a.FlameEnd, m); S(W, a.W, m);
        S(ZLaunch, a.ZLaunch, m); S(MaxH, a.MaxH, m); S(SumU, a.SumU, m); S(SumV, a.SumV, m); S(Cn, a.Cn, m);
        S(SrcX, a.SrcX, m); S(SrcY, a.SrcY, m); S(Rx, a.Rx, m); S(Ry, a.Ry, m); S(Rz, a.Rz, m);
        S(RiseT, a.RiseT, m); S(Fl13, a.Fl13, m); S(TBirth, a.TBirth, m); S(Cls, a.Cls, m); S(State, a.State, m);
        S(SrcClass, a.SrcClass, m); S(SrcCell, a.SrcCell, m);
        Count = m;
    }

    // Swap-remove particle i (the last particle moves into slot i), recording its residence up to time t.
    private void RemoveAt(int i, double t)
    {
        RecordResidence(i, t);
        int l = --Count;
        if (i == l) return;
        Px[i] = Px[l];
        Py[i] = Py[l];
        Pz[i] = Pz[l];
        Up[i] = Up[l];
        Vp[i] = Vp[l];
        Wp[i] = Wp[l];
        Age[i] = Age[l];
        Vt0[i] = Vt0[l];
        TauB[i] = TauB[l];
        FlameEnd[i] = FlameEnd[l];
        W[i] = W[l];
        ZLaunch[i] = ZLaunch[l];
        MaxH[i] = MaxH[l];
        SumU[i] = SumU[l];
        SumV[i] = SumV[l];
        Cn[i] = Cn[l];
        SrcX[i] = SrcX[l];
        SrcY[i] = SrcY[l];
        Rx[i] = Rx[l];
        Ry[i] = Ry[l];
        Rz[i] = Rz[l];
        RiseT[i] = RiseT[l];
        Fl13[i] = Fl13[l];
        TBirth[i] = TBirth[l];
        Cls[i] = Cls[l];
        State[i] = State[l];
        SrcClass[i] = SrcClass[l];
        SrcCell[i] = SrcCell[l];
    }

    // Residence of a slot, from birth to landing, burnout, exit or drop.
    private void RecordResidence(int i, double t)
    {
        if ((State[i] & StInjected) != 0) return;
        int c = Cls[i];
        LifeS[c] += Math.Max(0, t - TBirth[i]);
        LifeN[c] += 1;
    }

    private void SyncIn()
    {
        _r.S = _rng.State;
        _r.Spare = double.NaN; // the cached Box-Muller partner never outlives a public call
    }

    private void SyncOut() => _rng.State = _r.S;

    private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    // The environment without the per-cell rasters and the function, with its own copy of the weather.
    private static EmberEnvironment ScalarEnv(EmberEnvironment e)
    {
        WeatherHour? weather = null;
        if (e.Weather != null)
        {
            weather = e.Weather.Copy();
            weather.WindProfile = e.Weather.WindProfile?.Select(p => p.Copy()).ToArray();
            weather.PressureLevels = e.Weather.PressureLevels?.Select(p => p.Copy()).ToArray();
        }
        return new EmberEnvironment
        {
            Weather = weather,
            NSquared = e.NSquared,
            PlumeTopAGL = e.PlumeTopAGL,
            ModelTopAGL = e.ModelTopAGL,
            MountainPhenomena = e.MountainPhenomena,
            AirDensity = e.AirDensity,
            TemperatureC = e.TemperatureC,
            AmbientMoisture = e.AmbientMoisture,
            AmbientFuelTempC = e.AmbientFuelTempC,
        };
    }

    private static SpotProvenance CloneProv(SpotProvenance p, double? landingMoisture = null, double? pIgnite = null) => new()
    {
        SourceCell = p.SourceCell,
        EmberClass = p.EmberClass,
        EmitTime = p.EmitTime,
        MaxHeightAGL = p.MaxHeightAGL,
        FlightTime = p.FlightTime,
        Distance = p.Distance,
        MeanWindAloft = p.MeanWindAloft,
        LandingState = p.LandingState,
        LandingMoisture = landingMoisture ?? p.LandingMoisture,
        PIgnite = pIgnite ?? p.PIgnite,
        LandingSlope = p.LandingSlope,
        LandingAspect = p.LandingAspect,
        LeeEddy = p.LeeEddy,
        RidgeDrop = p.RidgeDrop,
        ConvectiveNumber = p.ConvectiveNumber,
        SourceClass = p.SourceClass,
    };

    private static EmberPendingIgnition ClonePending(EmberPendingIgnition p) => new()
    {
        Due = p.Due, X = p.X, Y = p.Y, Travel = p.Travel, Prov = CloneProv(p.Prov),
    };

    private static EmberHoldover CloneHoldover(EmberHoldover h) => new()
    {
        X = h.X, Y = h.Y, TLand = h.TLand, TCheck = h.TCheck, N = h.N, Prov = CloneProv(h.Prov),
    };
}
