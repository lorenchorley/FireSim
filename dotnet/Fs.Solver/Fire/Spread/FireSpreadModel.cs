// src/fire/spread/FireSpreadModel.ts: the fire spread model. Also .Prepare.cs (masks and cells), .Arrival.cs (arrivals and after-step tasks)
// and .State.cs (reading, explaining, checkpoints). Call order of a step: Prepare, Step; RefreshMasks and MinuteTasks every 60 s.
namespace Fs.Solver.Fire.Spread;

using Fs.Kernel.LevelSet;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel;
using Terrain = Fs.Solver.Core.Terrain;

public sealed class DebrisTrajectory
{
    public required float[] Path { get; set; }
    public required double T { get; set; }
}

public sealed class DebrisIgnition
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Time { get; set; }
    public required int SourceCell { get; set; }
    public required double Travel { get; set; }
    /// <summary>Always <see cref="Core.EmberClass.Heavy"/>.</summary>
    public required EmberClass EmberClass { get; set; }
}

public sealed class BreachEvent
{
    public required int Cell { get; set; }
    public required double Time { get; set; }
    public required double Probability { get; set; }
    public required bool Breached { get; set; }
}

public sealed class PendingDebris
{
    public required double Time { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required int Source { get; set; }
    public required double Travel { get; set; }
}

public sealed class OverCapCell
{
    public required int K { get; set; }
    public required double Intensity { get; set; }
    public required double FlameHeight { get; set; }
    public required double Nc { get; set; }
}

public sealed class VlsZonesCheckpoint
{
    public required int Count { get; set; }
    public required byte[] Active { get; set; }
    public required double[] TAct { get; set; }
    public required double[] Tp { get; set; }
    public required double[] Last { get; set; }
}

public sealed class FireSpreadScalars
{
    public required double FirstOrigin { get; set; }
    public required double LastMinuteT { get; set; }
    public required double FrontDistT { get; set; }
    public required double HeatT0 { get; set; }
    public required double HeatT1 { get; set; }
    public required double FirePower { get; set; }
    public required int HeadIndex { get; set; }
    public required bool LeftDomain { get; set; }
    public required bool MCacheSet { get; set; }
    public required bool MasksOn { get; set; }
    public required bool Prepared { get; set; }
}

public sealed class FireSpreadCheckpoint
{
    /// <summary>Always 1.</summary>
    public required int Version { get; set; }
    public required double T { get; set; }
    public required int Stamp { get; set; }
    public required int SubCount { get; set; }
    public required int[] Band { get; set; }
    public required PackedState Cells { get; set; }
    public required int[] Active { get; set; }
    public required int[] Front { get; set; }
    public required int[] BurnFront { get; set; }
    public required int[] JunList { get; set; }
    public required VlsZonesCheckpoint Zones { get; set; }
    public required int[] PendingIgn { get; set; }
    public required int[] PendingDrv { get; set; }
    public required PendingDebris[] PendingDebris { get; set; }
    public required DebrisPath[] Debris { get; set; }
    public required OverCapCell[] OverCap { get; set; }
    public required uint Rng { get; set; }
    public required FireSpreadScalars Scalars { get; set; }
    /// <summary>Growth numbers of the pass that is not over yet (<see cref="BuildParams.ByWidthAndFuel"/>); null without that rule.</summary>
    public GrowthPass? Growth { get; set; }
    /// <summary>Cells that the front has entered and whose centre it has not reached (<see cref="HeatParams.FollowsFront"/>); null without that rule.</summary>
    public int[]? Entered { get; set; }
}

public sealed partial class FireSpreadModel
{
    private const double Deg = Math.PI / 180;
    private const double Rad = 180 / Math.PI;

    // pFlags bits.
    private const int FlagCapped = 1;
    private const int FlagEruptive = 2;

    /// <summary>Scratch of one cell preparation (see ComputeCell). It keeps its values from one cell to the next.</summary>
    private sealed class Prep
    {
        public bool Zero = true;
        public bool Fresh;
        public double UKmh;
        public double M;
        public double Fa;
        public double R0;
        public double Rw;
        public double Phase;
        public double Valid = 1;
        public double Cfb;
        public double Rs = 1;
        public readonly HybridOut Hyb = SpreadMath.CreateHybridOut();
        public readonly EllipseSpeedsOut Ell = SpreadMath.CreateEllipseSpeedsOut();
        public double A;
        public double E;
        public double G = 1;
        public double Build = 0.1;
        public double Origin;
        public double Grow;
        public double HeadMapShare = 1;
        public bool Eruptive;
        public double VlsR;
        public double Fws;
    }

    /// <summary>Scratch of the factor decomposition (base in m/s).</summary>
    private sealed class FactorScratch
    {
        public double Base;
        public double Wind = 1;
        public double Fuel = 1;
        public double Moisture = 1;
        public double Slope = 1;
        public double Terrain = 1;
    }

    private sealed class Hooks(FireSpreadModel model) : ILevelSetHooks
    {
        public void EnsureSpeed(int k) => model.PrepareCell(k, model._env!, model._subT);

        public void OnArrival(int k, double tA, double r, double nx, double ny) => model.RecordArrival(k, tA, r, nx, ny, model._env!, false);
    }

    private readonly FireField _field;
    private readonly SpreadParams _p;
    private readonly Terrain _terrain;
    private readonly FuelMap _fuel;
    private readonly TerrainFeatures _features;
    private readonly SimOptions _opts;
    private readonly Rng _rng;
    private readonly GridSpec _grid;
    private readonly int _nx;
    private readonly int _ny;
    private readonly int _n;
    private readonly double _h;
    private readonly LevelSetCore _ls;
    private readonly FuelCache _fc;
    private readonly StateRegistry _reg = new();

    private double _t;
    private SpreadEnvironment? _env;
    private bool _prepared;
    private double _subT;
    private double _firstOrigin = double.PositiveInfinity;
    // Ignition cells whose stored rate is above the speed limit, by cell.
    private readonly OrderedDictionary<int, OverCapCell> _overCap = [];
    // Buffers of Shown(), made the first time a stored rate is above the limit.
    private (float[] Ros, float[] Intensity, float[] FlameHeight, float[] Nc)? _shownBuf;

    // Static per cell.
    private readonly float[] _gX;
    private readonly float[] _gY;
    private readonly float[] _upX;
    private readonly float[] _upY;
    private readonly float[] _slope;
    // Flammable (not NonFuel/Water/cliff); 0 gives BurnState.NonFlammable.
    private readonly byte[] _flammable;
    // Flammable and enough fine fuel to spread.
    private readonly byte[] _canBurn;
    private readonly byte[] _treesNear;
    private readonly float[] _breakW;
    private readonly int[] _descent;
    private readonly int[] _steep;
    private readonly int _steepCount;
    private readonly float[] _cD;
    private readonly float[] _cZ;
    private readonly float[] _cRel;
    private readonly int[] _cK;
    private double _crestSector = -1;

    // Kernel cache (per prepared cell).
    private readonly float[] _kU;
    private readonly float[] _kM;
    private readonly float[] _kFA;
    private readonly float[] _kR0;
    private readonly float[] _kRw;
    private readonly float[] _kCfb;
    private readonly float[] _kRs;
    private readonly byte[] _kPhase;
    private readonly byte[] _kValid;

    // Prepared-cell state.
    private readonly float[] _pThetaE;
    private readonly float[] _pRHyb;
    private readonly float[] _pA;
    private readonly float[] _pE;
    private readonly float[] _pG;
    private readonly float[] _pLb;
    private readonly float[] _pRH;
    private readonly float[] _pRB;
    private readonly float[] _pRF;
    private readonly float[] _pFws;
    private readonly byte[] _pFlags;
    private readonly double[] _tPrep;
    private readonly double[] _origin;
    private readonly double[] _originEst;

    // Arrival records.
    private readonly float[] _fBase;
    private readonly float[] _fWind;
    private readonly float[] _fFuel;
    private readonly float[] _fMoist;
    private readonly float[] _fSlope;
    private readonly float[] _fTerrain;
    private readonly float[] _fShare;
    private readonly byte[] _cValid;
    private readonly float[] _wC;
    private readonly float[] _crownFrac;
    private readonly float[] _heat;
    private readonly float[] _crownOut;

    // Masks and aux.
    private readonly float[] _vls;
    private readonly byte[] _vlsActive;
    private readonly float[] _sep;
    private readonly int[] _vlsZone;
    private readonly float[] _attach;
    private readonly float[] _buildArr;
    private readonly float[] _frontDist;
    private readonly float[] _nc;
    private readonly float[] _cfb;
    private readonly float[] _direction;
    private readonly float[] _frontNX;
    private readonly float[] _frontNY;
    private readonly byte[] _isFront;
    private readonly byte[] _breachState;
    private readonly double[] _breachUntil;
    private readonly float[] _mCache;
    private readonly float[] _faCache;
    private bool _mCacheSet;
    private bool _masksOn;

    // Lists.
    private readonly int[] _active;
    private int _activeCount;
    private readonly int[] _frontBuf;
    private int _frontCount;
    private readonly int[] _burnFrontBuf;
    private int _burnFrontCount;
    private readonly int[] _junList;
    private int _junCount;
    private readonly byte[] _inJun;
    private int _zoneCount;
    private byte[] _zActive = new byte[16];
    private double[] _zTAct = new double[16];
    private double[] _zTp = new double[16];
    private double[] _zLast = new double[16];
    private byte[] _zSat = new byte[16];
    private readonly int[] _zoneOld;
    private readonly int[] _labelStack;
    private List<int> _pendingIgn = [];
    private List<int> _pendingDrv = [];
    private List<PendingDebris> _pendingDebris = [];
    private readonly List<DebrisPath> _debrisList = [];
    private readonly List<DebrisIgnition> _debrisOut = [];
    private readonly List<BreachEvent> _breachOut = [];
    private readonly DistanceTransform _dtf;

    // Scalars.
    private double _lastMinuteT = double.NaN;
    private double _frontDistT = double.NaN;
    private double _heatT0;
    private double _heatT1;
    private double _firePower;
    private int _headIndex = -1;
    private bool _leftDomain;
    private readonly FireAux _auxObj;
    // Front() and FrontCells() of the TypeScript are views of the buffers; here they are copies of the exact length.
    private int[] _auxFront = [];
    private int[] _burnFrontOut = [];

    // Scratch.
    private readonly CellFuelParams _pScratch = FuelMapExt.MakeCellFuelParams();
    private readonly HeadKernelOut _k = Models.Kernel.CreateHeadKernelOut();
    private readonly IntensityOut _io = Models.Kernel.CreateIntensityOut();
    private readonly ReferenceFactorsOut _rf = Factors.CreateReferenceFactorsOut();
    private readonly AttributionInput _att = Attribution.CreateAttributionInput();
    private readonly FactorScratch _fx = new();
    private readonly Prep _prep = new();
    private readonly Prep _prepEval = new();
    private readonly Func<int, bool> _vlsZoneMask;
    private readonly Func<int, bool> _fireSource;
    private float[]? _junNx;
    private float[]? _junNy;
    private int[]? _junAt;

    /// <summary>The solver's own arrays. To show or to explain a rate, an intensity or a flame height, read <see cref="Shown"/> instead.</summary>
    public FireField Field => _field;

    /// <summary>The level set, for the step statistics of the simulation and for tests.</summary>
    internal LevelSetCore LevelSet => _ls;

    /// <param name="terrain">fire-grid terrain (same grid as the fuel)</param>
    /// <param name="fuel">fuel map; kept, and read again by RefreshFuel</param>
    /// <param name="features">terrain features (crest search, trench, gully axis, slope30, ridge, cliff)</param>
    /// <param name="opts">simulation options (mountain phenomena is the default when the environment does not say)</param>
    /// <param name="rng">the fire random stream (seed + 1)</param>
    /// <param name="params">optional override of SPREAD_PARAMS</param>
    public FireSpreadModel(Terrain terrain, FuelMap fuel, TerrainFeatures features, SimOptions opts, Rng rng, Action<SpreadParams>? @params = null)
    {
        GridSpec g = terrain.Grid;
        if (fuel.Grid.Nx != g.Nx || fuel.Grid.Ny != g.Ny || Math.Abs(fuel.Grid.CellSize - g.CellSize) > 1e-9)
        {
            throw new ArgumentException("FireSpreadModel: fuel.grid must equal terrain.grid (spec §0.2 grid identity)");
        }
        _p = SpreadParams.ResolveSpreadParams(@params);
        _terrain = terrain;
        _fuel = fuel;
        _features = features;
        _opts = opts;
        _rng = rng;
        _grid = g;
        _nx = g.Nx;
        _ny = g.Ny;
        int n = _n = g.Nx * g.Ny;
        _h = g.CellSize;
        _ls = new LevelSetCore(g, _p.LevelSet);
        _fc = new FuelCache(fuel);
        StateRegistry reg = _reg;

        // Static.
        _gX = new float[n];
        _gY = new float[n];
        _upX = new float[n];
        _upY = new float[n];
        _slope = new float[n];
        _flammable = new byte[n];
        _canBurn = new byte[n];
        _treesNear = new byte[n];
        _breakW = new float[n];
        _descent = new int[n];
        InitStatic();
        // Steep cells: the only candidates of VLS and lee separation (slope30 >= least edge).
        double minSteep = Math.Min(_p.Vls.SlopeLoDeg, _p.Sep.SlopeLoDeg);
        int ns = 0;
        float[] s30 = features.Slope30;
        for (int k = 0; k < n; k++) if (FsConv.D(s30[k]) >= minSteep) ns++;
        _steep = new int[ns];
        ns = 0;
        for (int k = 0; k < n; k++) if (FsConv.D(s30[k]) >= minSteep) _steep[ns++] = k;
        _steepCount = ns;
        _cD = new float[ns];
        _cZ = new float[ns];
        _cRel = new float[ns];
        _cK = Filled(ns, -1);
        _zoneOld = new int[ns];
        _labelStack = new int[Math.Max(1, ns)];

        // Field.
        var burnState = new byte[n];
        for (int k = 0; k < n; k++) burnState[k] = (byte)(_flammable[k] != 0 ? BurnState.Unburnt : BurnState.NonFlammable);
        _field = new FireField
        {
            Grid = g,
            ArrivalTime = reg.Touched("tArr", Filled(n, float.PositiveInfinity), float.PositiveInfinity),
            BurnState = reg.Full("burnState", burnState),
            Ros = reg.Touched("ros", new float[n], 0f),
            Intensity = reg.Touched("intensity", new float[n], 0f),
            FlameHeight = reg.Touched("flameHeight", new float[n], 0f),
            SpreadDir = reg.Touched("spreadDir", Filled(n, float.NaN), float.NaN),
            Driver = reg.Touched("driver", new byte[n], (byte)0),
            Phase = reg.Touched("phase", new byte[n], (byte)0),
        };
        // Level-set arrays.
        LevelSetCore ls = _ls;
        reg.Touched("phi", ls.Phi, ls.Far);
        reg.Touched("sA2", ls.SA2, 0f);
        reg.Touched("sB2", ls.SB2, 0f);
        reg.Touched("sC", ls.SC, 0f);
        reg.Touched("sEx", ls.SEx, 0f);
        reg.Touched("sEy", ls.SEy, 1f);
        reg.Touched("sVls", ls.SVls, 0f);
        reg.Touched("sJun", ls.SJun, 1f);
        reg.Touched("sBurnt", ls.SBurnt, 0f);
        reg.Touched("prepStamp", ls.PrepStamp, 0);
        for (int k = 0; k < n; k++)
        {
            ls.STx[k] = _upY[k];
            ls.STy[k] = -_upX[k];
        }
        // Kernel cache.
        _kU = reg.Touched("kU", Filled(n, float.NaN), float.NaN);
        _kM = reg.Touched("kM", Filled(n, float.NaN), float.NaN);
        _kFA = reg.Touched("kFA", Filled(n, float.NaN), float.NaN);
        _kR0 = reg.Touched("kR0", new float[n], 0f);
        _kRw = reg.Touched("kRw", new float[n], 0f);
        _kCfb = reg.Touched("kCfb", new float[n], 0f);
        _kRs = reg.Touched("kRs", Filled(n, 1f), 1f);
        _kPhase = reg.Touched("kPhase", new byte[n], (byte)0);
        _kValid = reg.Touched("kValid", Filled(n, (byte)1), (byte)1);
        // Prepared state.
        _pThetaE = reg.Touched("pThetaE", new float[n], 0f);
        _pRHyb = reg.Touched("pRHyb", new float[n], 0f);
        _pA = reg.Touched("pA", new float[n], 0f);
        _pE = reg.Touched("pE", new float[n], 0f);
        _pG = reg.Touched("pG", Filled(n, 1f), 1f);
        _pLb = reg.Touched("pLb", Filled(n, 1f), 1f);
        _pRH = reg.Touched("pRH", new float[n], 0f);
        _pRB = reg.Touched("pRB", new float[n], 0f);
        _pRF = reg.Touched("pRF", new float[n], 0f);
        _pFws = reg.Touched("pFws", new float[n], 0f);
        _pFlags = reg.Touched("pFlags", new byte[n], (byte)0);
        _tPrep = reg.Touched("tPrep", new double[n], 0.0);
        _origin = reg.Touched("origin", Filled(n, double.PositiveInfinity), double.PositiveInfinity);
        _originEst = reg.Touched("originEst", Filled(n, double.PositiveInfinity), double.PositiveInfinity);
        _byWidth = _p.Build.ByWidthAndFuel;
        _grow = _byWidth ? reg.Touched("grow", Filled(n, NoGrowth), NoGrowth) : [];
        _growT = _byWidth ? reg.Touched("growT", new double[n], 0.0) : [];
        _followsFront = _p.Heat.FollowsFront;
        _share = _followsFront ? reg.Touched("heatShare", new float[n], 0f) : [];
        _caught = _followsFront ? reg.Touched("heatCaught", new float[n], 0f) : [];
        _toGive = _followsFront ? reg.Touched("heatToGive", new float[n], 0f) : [];
        _onRate = _followsFront ? reg.Touched("heatOnRate", new float[n], 0f) : [];
        _entered = _followsFront ? new int[n] : [];
        // Arrival records.
        _fBase = reg.Touched("fBase", new float[n], 0f);
        _fWind = reg.Touched("fWind", Filled(n, 1f), 1f);
        _fFuel = reg.Touched("fFuel", Filled(n, 1f), 1f);
        _fMoist = reg.Touched("fMoist", Filled(n, 1f), 1f);
        _fSlope = reg.Touched("fSlope", Filled(n, 1f), 1f);
        _fTerrain = reg.Touched("fTerrain", Filled(n, 1f), 1f);
        _fShare = reg.Touched("fShare", new float[n], 0f);
        _cValid = reg.Touched("cValid", Filled(n, (byte)1), (byte)1);
        _wC = reg.Touched("wC", new float[n], 0f);
        _crownFrac = reg.Touched("crownFrac", new float[n], 0f);
        _heat = reg.Touched("heat", new float[n], 0f);
        _crownOut = reg.Touched("crownOut", new float[n], 0f);
        // Masks and aux rasters.
        _vls = reg.Full("vls", new float[n]);
        _vlsActive = reg.Full("vlsActive", new byte[n]);
        _sep = reg.Full("sep", new float[n]);
        _vlsZone = reg.Full("vlsZone", new int[n]);
        _attach = reg.Touched("attach", new float[n], 0f);
        _buildArr = reg.Touched("build", new float[n], 0f);
        _frontDist = reg.Full("frontDist", Filled(n, float.PositiveInfinity));
        _nc = reg.Touched("nc", new float[n], 0f);
        _cfb = reg.Touched("cfb", new float[n], 0f);
        _direction = reg.Touched("direction", new float[n], 0f);
        _frontNX = reg.Touched("frontNX", new float[n], 0f);
        _frontNY = reg.Touched("frontNY", new float[n], 0f);
        _isFront = reg.Touched("isFront", new byte[n], (byte)0);
        _breachState = reg.Touched("breachState", new byte[n], (byte)0);
        _breachUntil = reg.Touched("breachUntil", new double[n], 0.0);
        _mCache = reg.Full("mCache", new float[n]);
        _faCache = reg.Full("faCache", new float[n]);
        _inJun = reg.Touched("inJun", new byte[n], (byte)0);
        // Lists.
        _active = new int[n];
        _frontBuf = new int[n];
        _burnFrontBuf = new int[n];
        _junList = new int[n];
        _dtf = new DistanceTransform(_nx, _ny);
        _vlsZoneMask = k => FsConv.D(_vls[k]) >= _p.Vls.ZoneMin;
        _fireSource = k => _isFront[k] == 1 || _field.BurnState[k] == (byte)BurnState.Burning;

        _auxObj = new FireAux
        {
            Vls = _vls,
            VlsActive = _vlsActive,
            Sep = _sep,
            Attach = _attach,
            Junction = ls.SJun,
            Build = _buildArr,
            HeatFlux = _heat,
            FrontDist = _frontDist,
            Nc = _nc,
            Cfb = _cfb,
            Direction = _direction,
            Debris = _debrisList,
            Front = [],
            FrontNormalX = _frontNX,
            FrontNormalY = _frontNY,
            HeadIndex = -1,
            LeftDomain = false,
        };
        ls.Hooks = new Hooks(this);
    }

    private static T[] Filled<T>(int n, T value)
    {
        var a = new T[n];
        Array.Fill(a, value);
        return a;
    }

    // ── Static cache ──

    private void InitStatic()
    {
        Terrain terrain = _terrain;
        int nx = _nx, ny = _ny, n = _n;
        double h = _h;
        for (int k = 0; k < n; k++)
        {
            bool flat = double.IsNaN(FsConv.D(terrain.AspectDeg[k]));
            double gx = flat ? 0 : terrain.Dzdx[k];
            double gy = flat ? 0 : terrain.Dzdy[k];
            double tn = Math.Sqrt(gx * gx + gy * gy);
            _gX[k] = (float)gx;
            _gY[k] = (float)gy;
            _upX[k] = (float)(tn > 0 ? gx / tn : 0);
            _upY[k] = (float)(tn > 0 ? gy / tn : 0);
            _slope[k] = (float)(FsMath.Atan(tn) * Rad);
        }
        RefreshStaticFuel(null);
        // Steepest-descent neighbour for rolling debris: the filled-surface D8 receiver when available.
        int[]? recv = (_features as TerrainFeaturesExt)?.Receiver;
        if (recv is not null && recv.Length == n) recv.CopyTo(_descent, 0);
        else
        {
            float[] z = terrain.Elevation;
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i;
                    int best = -1;
                    double bestS = 0;
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        for (int di = -1; di <= 1; di++)
                        {
                            if (di == 0 && dj == 0) continue;
                            int ii = i + di;
                            int jj = j + dj;
                            if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                            int m = jj * nx + ii;
                            double s = (FsConv.D(z[k]) - FsConv.D(z[m])) / (h * FsMath.Hypot(di, dj));
                            if (s > bestS)
                            {
                                bestS = s;
                                best = m;
                            }
                        }
                    }
                    _descent[k] = best;
                }
            }
        }
    }

    /// <summary>(Re)builds the static fuel-dependent flags of the given cells (all when null).</summary>
    private void RefreshStaticFuel(int[]? cells)
    {
        int nx = _nx, ny = _ny;
        double h = _h;
        byte[] cliff = _features.Cliff;
        float[]? bw = _fuel.BreakWidth;
        float[] cov = _fc.Cover;
        BreachParams P = _p.Breach;
        double rc = Math.Max(1, Math.Ceiling(P.TreeRadiusM / h));
        int r = FsConv.ToInt32(rc);
        int count = cells is not null ? cells.Length : _n;
        for (int a = 0; a < count; a++)
        {
            int k = cells is not null ? cells[a] : a;
            var type = (FuelType)_fc.Type[k];
            bool isCliff = _p.CliffNonFlammable && cliff[k] == 1;
            bool flam = _fc.Family[k] != FuelCache.FamNone && type != FuelType.NonFuel && type != FuelType.Water && !isCliff;
            _flammable[k] = (byte)(flam ? 1 : 0);
            _canBurn[k] = (byte)(flam && _fc.Spreadable[k] == 1 ? 1 : 0);
            double w = bw is not null ? bw[k] : 0;
            _breakW[k] = (float)(w > 0 ? w : 0);
            int i = k % nx;
            int j = (k - i) / nx;
            byte trees = 0;
            for (int dj = -r; dj <= r && trees == 0; dj++)
            {
                for (int di = -r; di <= r; di++)
                {
                    int ii = i + di;
                    int jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                    if (FsMath.Hypot(di, dj) * h > P.TreeRadiusM + 1e-6) continue;
                    if (FsConv.D(cov[jj * nx + ii]) >= P.TreeCover)
                    {
                        trees = 1;
                        break;
                    }
                }
            }
            _treesNear[k] = trees;
        }
    }

    /// <summary>
    /// Resolves again the fuel of edited cells (the fuel map changed): static cache, burnability and the kernel cache.
    /// A null <paramref name="cells"/> refreshes every cell.
    /// </summary>
    public void RefreshFuel(int[]? cells = null)
    {
        int count = cells is not null ? cells.Length : _n;
        for (int a = 0; a < count; a++)
        {
            int k = cells is not null ? cells[a] : a;
            _fc.Refresh(_fuel, k);
            _kU[k] = float.NaN;
            _kM[k] = float.NaN;
        }
        RefreshStaticFuel(cells);
        byte[] bs = _field.BurnState;
        for (int a = 0; a < count; a++)
        {
            int k = cells is not null ? cells[a] : a;
            if (_field.ArrivalTime[k] < float.PositiveInfinity) continue;
            bs[k] = (byte)(_flammable[k] != 0 ? BurnState.Unburnt : BurnState.NonFlammable);
            if (_canBurn[k] == 0) ZeroSpeed(k);
        }
    }

    // ── Public API ──

    /// <summary>Current model time (s from the scenario start).</summary>
    public double Time => _t;

    /// <summary>Sets the model clock, e.g. before the first step of a scenario that starts at t ≠ 0.</summary>
    public void SetTime(double t) => _t = t;

    /// <summary>
    /// Applies an ignition: point (radius), line (distance to the polyline) or area (signed distance to the polygon). Cells
    /// reaching φ ≤ 0 get tArr = origin = the ignition time (line/area: an earlier origin by the build head start).
    /// </summary>
    public void Ignite(Ignition ign)
    {
        double r = Math.Max(ign.Radius ?? 0, _p.LevelSet.IgnitionRadiusCells * _h);
        (double X, double Y)[] pts = ign.Points;
        if (pts.Length == 0) return;
        double org = ign.Time;
        Func<double, double, double> sd;
        if (ign.Kind == IgnitionKind.Point || pts.Length == 1)
        {
            var (px, py) = pts[0];
            sd = (x, y) => FsMath.Hypot(x - px, y - py) - r;
        }
        else if (ign.Kind == IgnitionKind.Line)
        {
            sd = (x, y) => Geometry.DistToPolyline(x, y, pts) - r;
            if (!_byWidth) org = SpreadMath.LineIgnitionOrigin(ign.Time, Geometry.PolylineLength(pts), _p.Build);
        }
        else
        {
            if (_p.LevelSet.AreaAsDrawn && pts.Length > 2) r = AreaMargin(pts, ign.Radius ?? 0, r);
            double margin = r;
            sd = (x, y) => Geometry.SignedDistToPolygon(x, y, pts) - margin;
            if (!_byWidth) org = SpreadMath.LineIgnitionOrigin(ign.Time, Geometry.PolylineLength(pts, true), _p.Build);
        }
        double x0 = double.PositiveInfinity;
        double x1 = double.NegativeInfinity;
        double y0 = double.PositiveInfinity;
        double y1 = double.NegativeInfinity;
        foreach (var (x, y) in pts)
        {
            x0 = Math.Min(x0, x);
            x1 = Math.Max(x1, x);
            y0 = Math.Min(y0, y);
            y1 = Math.Max(y1, y);
        }
        IgniteGeometry(sd, x0 - r, x1 + r, y0 - r, y1 + r, ign.Time, org, ign.Origin == IgnitionOrigin.Spot ? (int)SpreadDriver.Spotting : -1,
            _byWidth && ign.Kind != IgnitionKind.Point ? GreatestWidth(pts) : 0);
    }

    /// <summary>
    /// Spot-fire ignition at a point (embers, debris): radius 0.75 cells. False when the cell is outside the domain,
    /// not burnable or already burnt.
    /// </summary>
    public bool IgniteAt(double x, double y, double time, SpreadDriver driver = SpreadDriver.Spotting)
    {
        int k = Core.Grid.CellAt(_grid, x, y);
        if (k < 0 || _canBurn[k] == 0 || !(_ls.Phi[k] > 0) || _field.ArrivalTime[k] < float.PositiveInfinity) return false;
        double r = _p.LevelSet.IgnitionRadiusCells * _h;
        IgniteGeometry((xx, yy) => FsMath.Hypot(xx - x, yy - y) - r, x - r, x + r, y - r, y + r, time, time, (int)driver);
        return true;
    }

    /// <summary>
    /// Copies the moisture and availability fields the kernel uses (every 600 s). Between calls the kernel keeps the
    /// copied values (the first Prepare copies them once if this was never called).
    /// </summary>
    public void RefreshMoistureCache(SpreadEnvironment env)
    {
        env.Moisture.CopyTo(_mCache, 0);
        env.Availability.CopyTo(_faCache, 0);
        _mCacheSet = true;
    }

    /// <summary>Advances the front by dt (s) in CFL-bounded sub-steps, then heat, burn state and the front.</summary>
    public void Step(double dt, SpreadEnvironment env)
    {
        SyncClock(env);
        if (!_prepared || !ReferenceEquals(_env, env)) Prepare(env);
        double t0 = _t;
        double tEnd = t0 + dt;
        LevelSetCore ls = _ls;
        double t = t0;
        int guard = 0;
        while (tEnd - t > 1e-9 && ls.BandCount > 0)
        {
            _subT = t;
            double used = ls.Advance(t, tEnd - t);
            if (!(used > 0)) break;
            t += used;
            if (++guard > 1e6) throw new InvalidOperationException("FireSpreadModel.step: sub-step limit");
        }
        _t = tEnd;
        UpdateHeat(t0, tEnd);
        UpdateFront(env);
        _prepared = false;
    }

    /// <summary>
    /// One level-set sub-step of exactly <paramref name="dtSub"/> seconds (tests): the level set throws when it exceeds
    /// the CFL bound by more than its guard. Does not update heat or the front lists.
    /// </summary>
    public void StepFixed(double dtSub, SpreadEnvironment env)
    {
        SyncClock(env);
        if (!_prepared || !ReferenceEquals(_env, env)) Prepare(env);
        _subT = _t;
        _ls.StepFixed(_t, dtSub);
        _t += dtSub;
    }

    /// <summary>
    /// Every 60 s: decay and detect junction boosts (detect only with the pyrogenic potential off), roll debris
    /// (mountain phenomena), prune trajectories and refresh frontDist.
    /// </summary>
    public void MinuteTasks(SpreadEnvironment env)
    {
        SyncClock(env, true);
        double t = _t;
        double dt = double.IsFinite(_lastMinuteT) ? t - _lastMinuteT : 60;
        _lastMinuteT = t;
        DecayJunctions(dt);
        if (!env.PyrogenicOn) DetectJunctions();
        if (MountainOn(env)) RollDebris(env, dt > 0 ? dt : 60, t);
        double keep = _p.Debris.KeepS;
        if (_debrisList.Count > 0 && _debrisList[0].T < t - keep)
        {
            int w = 0;
            for (int a = 0; a < _debrisList.Count; a++)
            {
                DebrisPath d = _debrisList[a];
                if (d.T >= t - keep) _debrisList[w++] = d;
            }
            _debrisList.RemoveRange(w, _debrisList.Count - w);
        }
        RefreshFrontDist();
    }

    /// <summary>CFL bound (s) of the band at the current φ and speeds; ∞ with no moving cell.</summary>
    public double MaxStableDt() => _ls.Bound();

    /// <summary>The live arrays of the model; the same object at each call.</summary>
    public FireAux Aux()
    {
        FireAux a = _auxObj;
        a.Front = Exact(ref _auxFront, _frontBuf, _frontCount);
        a.HeadIndex = _headIndex;
        a.LeftDomain = _leftDomain;
        return a;
    }

    private static int[] Exact(ref int[] cache, int[] source, int count)
    {
        if (cache.Length != count) cache = count == 0 ? [] : new int[count];
        Array.Copy(source, cache, count);
        return cache;
    }

    /// <summary>Fire age at cell k: t − origin (s), NaN where no fire has reached it.</summary>
    public double AgeAt(int k)
    {
        double o = _origin[k];
        return o < double.PositiveInfinity ? _t - o : double.NaN;
    }

    /// <summary>Mean heat release of the last step per cell (kW/m²), the exact integral of q over the step / the step.</summary>
    public float[] HeatRelease() => _heat;

    /// <summary>Canopy share of the consumed fuel of heat-releasing cells (0 elsewhere).</summary>
    public float[] CrownShare() => _crownOut;

    /// <summary>Burning cells with at least one unburnt 4-neighbour: the ember emitters.</summary>
    public int[] FrontCells() => Exact(ref _burnFrontOut, _burnFrontBuf, _burnFrontCount);

    /// <summary>Fine fuel consumed in the flaming front at cell k (t/ha), 0 if unburnt.</summary>
    public double FuelConsumed(int k) => FsConv.D(_wC[k]);

    /// <summary>Whether the arrival record of cell k is inside every model's validated range (unburnt cells: true).</summary>
    public bool ValidatedAt(int k) => _cValid[k] == 1;

    /// <summary>Σ q·Δx²·1000 (W) over the last step.</summary>
    public double FirePowerW() => _firePower;

    /// <summary>
    /// Head cells and head directions for the pyrogenic head correction of the fast-tier fire wind. From the last prepare:
    /// every unburnt band cell near the front whose offset-ellipse speed along the local outward front normal is at least
    /// <paramref name="minDirection"/>·R_H gets mask 1 and the normal in (dirX, dirY); all other cells mask 0. Returns the count.
    /// </summary>
    public int HeadCells(byte[] mask, float[] dirX, float[] dirY, double minDirection = 0.8)
    {
        Array.Clear(mask);
        LevelSetCore ls = _ls;
        double[] phi = ls.Phi;
        int nx = _grid.Nx;
        int ny = _grid.Ny;
        double prepH = _p.LevelSet.PrepareCells * _h;
        int[] band = ls.Band;
        int count = 0;
        for (int a = 0; a < ls.BandCount; a++)
        {
            int k = band[a];
            double p = phi[k];
            if (!(p > 0 && p <= prepH)) continue;
            double rH = FsConv.D(_pRH[k]);
            if (!(rH > 0)) continue;
            double ex = FsConv.D(ls.SEx[k]);
            double ey = FsConv.D(ls.SEy[k]);
            int i = k % nx;
            int j = (k - i) / nx;
            double nX = ex;
            double nY = ey;
            if (i > 0 && i < nx - 1 && j > 0 && j < ny - 1)
            {
                double cx = phi[k + 1] - phi[k - 1];
                double cy = phi[k + nx] - phi[k - nx];
                double cn = Math.Sqrt(cx * cx + cy * cy);
                if (cn > 1e-9)
                {
                    nX = cx / cn;
                    nY = cy / cn;
                }
            }
            if (SpreadMath.OffsetEllipseSpeed(rH, FsConv.D(_pRB[k]), FsConv.D(_pRF[k]), nX * ex + nY * ey) >= minDirection * rH)
            {
                mask[k] = 1;
                dirX[k] = (float)nX;
                dirY[k] = (float)nY;
                count++;
            }
        }
        return count;
    }

    /// <summary>Debris ignitions applied since the last call; the simulation may list them as spot fires.</summary>
    public DebrisIgnition[] TakeDebrisIgnitions()
    {
        DebrisIgnition[] o = [.. _debrisOut];
        _debrisOut.Clear();
        return o;
    }

    /// <summary>Fire-break draws since the last call.</summary>
    public BreachEvent[] TakeBreachEvents()
    {
        BreachEvent[] o = [.. _breachOut];
        _breachOut.Clear();
        return o;
    }

    // ── Environment helpers ──

    /// <summary>
    /// Adopts a plausible env.Time as the model clock. <paramref name="forwardOnly"/> (MinuteTasks): the minute tasks run after
    /// Step but before the simulation advances its time, so their environment still carries the start of the step.
    /// </summary>
    private void SyncClock(SpreadEnvironment env, bool forwardOnly = false)
    {
        double et = env.Time;
        if (double.IsFinite(et) && Math.Abs(et) < 1e11 && et != _t && (!forwardOnly || et > _t)) _t = et;
    }

    private static bool MountainOn(SpreadEnvironment env) => env.MountainPhenomena;

    /// <summary>Domain wind direction FROM (deg): the grid-point weather, else the mean background wind.</summary>
    private double WindFrom(SpreadEnvironment env)
    {
        double w = env.Weather.WindDir10;
        if (double.IsFinite(w)) return w;
        double su = 0;
        double sv = 0;
        for (int k = 0; k < _n; k += 7)
        {
            su += FsConv.D(env.WindBgU[k]);
            sv += FsConv.D(env.WindBgV[k]);
        }
        return SpreadMath.AzimuthOf(-su, -sv);
    }
}
