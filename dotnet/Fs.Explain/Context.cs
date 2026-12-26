// src/explain/context.ts: what one 60 s detector cycle builds from the SimStateView and shares between the rules.
using System.Runtime.CompilerServices;

namespace Fs.Explain;

/// <summary>Serialisable engine memory of the stateful detectors (checkpointed with the engine, spec §12.4).</summary>
public sealed class EngineMemory
{
    /// <summary>Sim seconds of the last detector cycle (NaN before the first).</summary>
    public double LastRunT = double.NaN;
    public double PrevRunT = double.NaN;
    /// <summary>Highest spot-fire id already processed.</summary>
    public double SpotMaxId = double.NegativeInfinity;
    public int SpotSeen;
    /// <summary>Maximum head ROS (m/s) since the registered sunrise (night-slowdown).</summary>
    public double DayMaxRos;
    public double DayKey = double.NaN;
    /// <summary>Mean front moisture at the first cycle after sunset, and that sunset (unix ms).</summary>
    public double SunsetM = double.NaN;
    public double SunsetKey = double.NaN;
    /// <summary>Ring of [t, u, v] of the mean front 10 m wind (katabatic S17).</summary>
    public List<double> WindHist = [];
    /// <summary>Local dates already covered by daily cards.</summary>
    public string HighDroughtDay = "";
    public string AfternoonDay = "";
    public string S13Day = "";
    /// <summary>Maximum Δθ seen since the registered sunrise ("breaking now").</summary>
    public double MorningDThetaMax;
    public double MorningKey = double.NaN;
    public double DmzT = double.NaN;
    public double DmzChange = double.NaN;
    public int DmzCells;
    public double DmzAreaHa;
    public double DmzX = double.NaN;
    public double DmzY = double.NaN;

    public EngineMemory Copy()
    {
        var m = (EngineMemory)MemberwiseClone();
        m.WindHist = [.. WindHist];
        return m;
    }
}

public sealed class CycleContext
{
    public readonly Terrain Terrain;
    public readonly TerrainDerived Derived;
    public readonly FuelMap Fuel;
    public readonly TerrainFeatures Features;
    public readonly StaticMaps Statics;
    public readonly GridSpec Grid;
    public readonly int Nx;
    public readonly int Ny;
    public readonly double Cs;
    public readonly int N;
    public readonly Tiles Tiles;
    public readonly TileTopK Acc;
    public readonly CellHash FrontHash;
    public readonly CellHash HeadHash;
    /// <summary>Front cells [0, NFront) and their outward-normal / spread azimuths (deg).</summary>
    public readonly int[] Front;
    public readonly float[] FrontNormal;
    public readonly float[] FrontSpread;
    /// <summary>Directional slope θ (deg, + uphill) along the spread direction of each front entry.</summary>
    public readonly float[] FrontTheta;
    public int NFront;
    /// <summary>Front sampling stride of the per-front detectors; count thresholds scale with it (<see cref="KFor"/>).</summary>
    public int FStride = 1;
    public readonly int[] Head;
    public int NHead;
    /// <summary>The head fire (front cell of maximum ROS among head cells), −1 without fire.</summary>
    public int HeadK = -1;
    public double HeadX;
    public double HeadY;
    public double HeadDir = double.NaN;
    public double HeadRos;
    /// <summary>Nothing burns and the edge cannot go on. Never true with the head fire rule of the TypeScript.</summary>
    public bool FireStopped;
    /// <summary>No cell burns (never set with the rule of the TypeScript).</summary>
    public bool NothingBurns;
    public readonly float[] Scratch;
    /// <summary>Per-cell visit stamps (compare with <see cref="NextStamp"/>).</summary>
    public readonly int[] Stamp;
    int stampId;
    public readonly float[] CellNormal;
    public readonly float[] CellSpread;
    public readonly float[] CellNx;
    public readonly float[] CellNy;
    /// <summary>Spot fires not seen by an earlier cycle.</summary>
    public List<SpotFire> NewSpots = [];
    public int Cycle;
    /// <summary>Optional AFDRS FBI provider (spec §2.4 fire/ afdrsFbi).</summary>
    public Func<WeatherHour, double>? AfdrsFbi;
    /// <summary>Optional service the engine attaches (the DMZ overlay): <c>services.dmz</c>.</summary>
    public Action<CycleContext, DmzChange>? ServiceDmz;
    readonly float[] tileFireDistV;
    readonly int[] tileFireStamp;
    readonly float[] tileDt;
    readonly int[] tileDtNearest;
    readonly byte[] tileHasFire;
    int tileDtCycle = -1;

    public SimStateView S = null!;
    public EngineMemory Mem = null!;
    public ForecastAnalysis? Forecast;
    /// <summary>Seconds since the scenario start.</summary>
    public double T;
    /// <summary>unix ms now.</summary>
    public double NowMs;
    /// <summary>unix ms of the scenario start (NaN if unknown).</summary>
    public double StartMs = double.NaN;
    public double Lat;
    public double Lon;
    public string TimeZone = "Australia/Sydney";
    public double URidgeMedian = double.NaN;
    public double AmbientSpeed;
    public double AmbientFrom;
    public bool FrontDistOk;
    /// <summary>Domain centre (m).</summary>
    public readonly double Cx;
    public readonly double Cy;

    public CycleContext(Terrain terrain, TerrainDerived derived, FuelMap fuel, TerrainFeatures features, StaticMaps statics)
    {
        Terrain = terrain;
        Derived = derived;
        Fuel = fuel;
        Features = features;
        Statics = statics;
        GridSpec g = Grid = terrain.Grid;
        Nx = g.Nx;
        Ny = g.Ny;
        Cs = g.CellSize;
        N = g.Nx * g.Ny;
        Tiles = statics.Tiles;
        // K up to 32: "≥ 200 m of head" is 20 cells on a 10 m grid (plume-dominated).
        Acc = new TileTopK(Tiles, 32);
        FrontHash = new CellHash(g, Params.Engine.HashBucketM);
        HeadHash = new CellHash(g, Params.Engine.HashBucketM);
        Front = new int[N];
        FrontNormal = new float[N];
        FrontSpread = new float[N];
        FrontTheta = new float[N];
        Head = new int[N];
        Scratch = new float[N];
        Stamp = new int[N];
        CellNormal = new float[N];
        CellSpread = new float[N];
        CellNx = new float[N];
        CellNy = new float[N];
        tileFireDistV = new float[Tiles.Count];
        tileFireStamp = new int[Tiles.Count];
        Array.Fill(tileFireStamp, -1);
        tileDt = new float[Tiles.Count];
        tileDtNearest = new int[Tiles.Count];
        tileHasFire = new byte[Tiles.Count];
        Lat = g.Origin.Lat;
        Lon = g.Origin.Lon;
        Cx = g.X0 + (g.Nx - 1) * g.CellSize / 2;
        Cy = g.Y0 + (g.Ny - 1) * g.CellSize / 2;
    }

    /// <summary>Build the per-cycle view.</summary>
    public void Prepare(SimStateView s, EngineMemory mem, double startMs, ForecastAnalysis? forecast)
    {
        Cycle++;
        S = s;
        Mem = mem;
        Forecast = forecast;
        StartMs = startMs;
        TimeZone = string.IsNullOrEmpty(s.Series.Timezone) ? "Australia/Sydney" : s.Series.Timezone;
        // Clock.
        if (s.Time > 1e11)
        {
            NowMs = s.Time;
            double st = double.IsFinite(startMs) ? startMs : s.Series.Hours.Length > 0 ? s.Series.Hours[0].Time : s.Time;
            T = (s.Time - st) / 1000;
        }
        else
        {
            T = s.Time;
            NowMs = double.IsFinite(startMs) ? startMs + s.Time * 1000 : s.Weather.Time;
        }
        AmbientSpeed = s.Weather.WindSpeed10;
        AmbientFrom = s.Weather.WindDir10;
        double ur = s.AtmosDiag.URidgeMedian;
        URidgeMedian = double.IsFinite(ur) ? ur : RidgeMedianFallback();
        FrontDistOk = s.Aux.FrontDist.Length == N;
        BuildFront();
        FStride = FsConv.ToInt32(Math.Max(1, Math.Ceiling(NFront / Params.Engine.MaxFrontExamined)));
        BuildHead();
        FrontHash.Build(Front, NFront);
        HeadHash.Build(Head, NHead);
    }

    /// <summary>U_ridge,median when the atmosphere does not report it (D42).</summary>
    double RidgeMedianFallback()
    {
        int[] reps = Statics.RidgeReps;
        float[] buf = Scratch;
        int n = 0;
        if (reps.Length > 0)
        {
            for (int a = 0; a < reps.Length; a++) buf[n++] = (float)BgSpeed(reps[a]);
        }
        else
        {
            float[] u = S.URidge;
            int stride = Math.Max(1, (u.Length + 4095) / 4096);
            for (int k = 0; k < u.Length; k += stride) buf[n++] = u[k];
        }
        return Util.MedianFinite(buf.AsSpan(0, n));
    }

    void BuildFront()
    {
        SimStateView s = S;
        int nx = Nx, ny = Ny;
        byte[] bs = s.Fire.BurnState;
        int[] af = s.Aux.Front;
        float[] nxA = s.Aux.FrontNormalX;
        float[] nyA = s.Aux.FrontNormalY;
        bool perCell = nxA.Length == N && nyA.Length == N;
        bool perEntry = !perCell && nxA.Length == af.Length && nyA.Length == af.Length && af.Length > 0;
        float[] cnx = CellNx;
        float[] cny = CellNy;
        int n = 0;
        for (int a = 0; a < af.Length; a++)
        {
            int k = af[a];
            if (k < 0 || k >= N) continue;
            Front[n] = k;
            double az = double.NaN;
            if (perCell || perEntry)
            {
                int idx = perCell ? k : a;
                double vx = nxA[idx];
                double vy = nyA[idx];
                double m = Math.Sqrt(vx * vx + vy * vy);
                if (m > 1e-6)
                {
                    az = Util.AzimuthOf(vx, vy);
                    cnx[k] = (float)(vx / m);
                    cny[k] = (float)(vy / m);
                }
            }
            FrontNormal[n] = (float)az;
            n++;
        }
        if (n == 0)
        {
            // Rebuild from the burn state: burning cells with an unburnt 4-neighbour.
            const byte unburnt = (byte)BurnState.Unburnt;
            for (int k = 0; k < N; k++)
            {
                if (bs[k] != (byte)BurnState.Burning) continue;
                int j = k / nx;
                int i = k - j * nx;
                bool open =
                    (i > 0 && bs[k - 1] == unburnt) ||
                    (i < nx - 1 && bs[k + 1] == unburnt) ||
                    (j > 0 && bs[k - nx] == unburnt) ||
                    (j < ny - 1 && bs[k + nx] == unburnt);
                if (!open) continue;
                Front[n] = k;
                FrontNormal[n] = float.NaN;
                n++;
            }
        }
        NFront = n;
        float[] sd = s.Fire.SpreadDir;
        float[] dzdx = Terrain.Dzdx;
        float[] dzdy = Terrain.Dzdy;
        for (int a = 0; a < n; a++)
        {
            int k = Front[a];
            double nrm = FrontNormal[a];
            bool vecOk = !double.IsNaN(nrm);
            if (!vecOk) nrm = GeometricNormal(k);
            double sp = sd[k];
            double spread = !double.IsNaN(sp) ? sp : nrm;
            if (double.IsNaN(nrm)) nrm = spread;
            if (!vecOk)
            {
                if (!double.IsNaN(nrm))
                {
                    double r = nrm * Units.Deg;
                    cnx[k] = (float)FsMath.Sin(r);
                    cny[k] = (float)FsMath.Cos(r);
                }
                else
                {
                    cnx[k] = 0;
                    cny[k] = 0;
                }
            }
            FrontSpread[a] = (float)spread;
            FrontNormal[a] = (float)nrm;
            CellNormal[k] = (float)nrm;
            CellSpread[k] = (float)spread;
            // θ along the spread direction (reuse the normal's unit vector when the spread follows the normal).
            if (!double.IsNaN(spread))
            {
                double sx = cnx[k];
                double sy = cny[k];
                if (spread != nrm)
                {
                    double r = spread * Units.Deg;
                    sx = FsMath.Sin(r);
                    sy = FsMath.Cos(r);
                }
                FrontTheta[a] = (float)(FsMath.Atan(dzdx[k] * sx + dzdy[k] * sy) * Units.Rad);
            }
            else
            {
                FrontTheta[a] = float.NaN;
            }
        }
    }

    /// <summary>Outward normal from the burnt/unburnt neighbourhood (unit vectors towards unburnt neighbours).</summary>
    public double GeometricNormal(int k)
    {
        byte[] bs = S.Fire.BurnState;
        int nx = Nx, ny = Ny;
        int j = k / nx;
        int i = k - j * nx;
        double sx = 0;
        double sy = 0;
        for (int dj = -1; dj <= 1; dj++)
        {
            for (int di = -1; di <= 1; di++)
            {
                if (di == 0 && dj == 0) continue;
                int ii = i + di;
                int jj = j + dj;
                if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                var b = (BurnState)bs[jj * nx + ii];
                double w = b == BurnState.Unburnt ? 1 : b == BurnState.NonFlammable ? 0 : -1;
                double r = FsMath.Hypot(di, dj);
                sx += w * di / r;
                sy += w * dj / r;
            }
        }
        return Util.AzimuthOf(sx, sy);
    }

    void BuildHead()
    {
        SimStateView s = S;
        float[] dir = s.Aux.Direction;
        bool hasDir = dir.Length == N;
        float[] ros = s.Fire.Ros;
        double thr = Params.Engine.HeadDirectionMin;
        int n = 0;
        double maxRos = 0;
        for (int a = 0; a < NFront; a++)
        {
            double r = ros[Front[a]];
            if (r > maxRos) maxRos = r;
        }
        for (int a = 0; a < NFront; a++)
        {
            int k = Front[a];
            bool isHead = hasDir && dir[k] > 0 ? dir[k] >= thr : ros[k] >= thr * maxRos && maxRos > 0;
            if (isHead) Head[n++] = k;
        }
        NHead = n;
        // The head fire.
        int hk = -1;
        int hi = s.Aux.HeadIndex;
        if (hi >= 0 && hi < N && s.Fire.BurnState[hi] == (byte)BurnState.Burning)
        {
            hk = hi;
        }
        else if (hi >= 0 && hi < s.Aux.Front.Length)
        {
            int k = s.Aux.Front[hi];
            if (k >= 0 && k < N) hk = k;
        }
        if (hk < 0)
        {
            int best = -1;
            for (int a = 0; a < n; a++)
            {
                int k = Head[a];
                if (best < 0 || ros[k] > ros[best]) best = k;
            }
            if (best < 0 && NFront > 0) best = Front[0];
            hk = best;
        }
        // Not in the TypeScript: without a burning cell, the speed is that with which the edge can go on now.
        double? rosNow = null;
        FireStopped = false;
        NothingBurns = s.HeadOnceNothingBurns is not null && !s.Fire.BurnState.AsSpan().Contains((byte)BurnState.Burning);
        if (hk >= 0 && NothingBurns && s.HeadOnceNothingBurns is { } now)
        {
            (int cell, double speed) = now();
            FireStopped = cell < 0 || !(speed > 0);
            if (!FireStopped) hk = cell;
            rosNow = FireStopped ? 0 : speed;
        }
        HeadK = hk;
        if (hk >= 0)
        {
            GridSpec g = Grid;
            int j = hk / g.Nx;
            HeadX = g.X0 + (hk - j * g.Nx) * g.CellSize;
            HeadY = g.Y0 + j * g.CellSize;
            double sd = s.Fire.SpreadDir[hk];
            HeadDir = !double.IsNaN(sd) ? sd : GeometricNormal(hk);
            HeadRos = rosNow ?? ros[hk];
        }
        else
        {
            HeadX = Cx;
            HeadY = Cy;
            HeadDir = double.NaN;
            HeadRos = 0;
        }
    }

    /// <summary>A "≥ K front cells" count threshold under the front sampling stride.</summary>
    public int KFor(double k) => FsConv.ToInt32(Math.Max(1, Math.Ceiling(k / FStride)));

    /// <summary>A fresh stamp value for <see cref="Stamp"/>.</summary>
    public int NextStamp()
    {
        if (stampId >= 0x7ffffffe)
        {
            Array.Clear(Stamp);
            stampId = 0;
        }
        return ++stampId;
    }

    /// <summary>Distance (m) from cell k to the nearest burning cell (∞ without fire).</summary>
    public double DistToFire(int k, double rMax = 1e9)
    {
        if (NFront == 0) return double.PositiveInfinity;
        if (FrontDistOk)
        {
            double d = S.Aux.FrontDist[k];
            if (!double.IsNaN(d)) return d;
        }
        GridSpec g = Grid;
        int j = k / g.Nx;
        FrontHash.Nearest(g.X0 + (k - j * g.Nx) * g.CellSize, g.Y0 + j * g.CellSize, Math.Min(rMax, 30000));
        return FrontHash.LastDist;
    }

    /// <summary>Lower bound (m) of the distance from any cell of tile t to the fire, cached per cycle.</summary>
    public double TileFireDist(int t)
    {
        if (tileFireStamp[t] == Cycle) return tileFireDistV[t];
        double d = double.PositiveInfinity;
        if (NFront > 0)
        {
            if (FrontDistOk)
            {
                GridSpec g = Grid;
                double cpt = Tiles.CellsPerTile;
                int i0 = FsConv.ToInt32(Math.Floor(Tiles.Tx(t) * cpt));
                int j0 = FsConv.ToInt32(Math.Floor(Tiles.Ty(t) * cpt));
                int i1 = FsConv.ToInt32(Math.Min(g.Nx, Math.Floor((Tiles.Tx(t) + 1) * cpt)));
                int j1 = FsConv.ToInt32(Math.Min(g.Ny, Math.Floor((Tiles.Ty(t) + 1) * cpt)));
                float[] fd = S.Aux.FrontDist;
                for (int j = j0; j < j1; j++)
                {
                    for (int k = j * g.Nx + i0, e = j * g.Nx + i1; k < e; k++)
                    {
                        double v = fd[k];
                        if (v < d) d = v;
                    }
                }
                if (double.IsNaN(d)) d = 0;
            }
            else
            {
                if (tileDtCycle != Cycle) BuildTileDt();
                d = tileDt[t];
            }
        }
        tileFireDistV[t] = (float)d;
        tileFireStamp[t] = Cycle;
        return d;
    }

    void BuildTileDt()
    {
        Tiles t0 = Tiles;
        Array.Clear(tileHasFire);
        for (int a = 0; a < NFront; a++) tileHasFire[t0.OfCell(Front[a])] = 1;
        var tg = new GridSpec { Nx = t0.Tnx, Ny = t0.Tny, CellSize = t0.TileM, X0 = 0, Y0 = 0, Origin = Grid.Origin };
        Explain.Statics.DistanceTransform(tg, tileHasFire, tileDt, tileDtNearest);
        double diag = Math.Sqrt(2) * t0.TileM;
        for (int t = 0; t < t0.Count; t++) tileDt[t] = (float)Math.Max(0, 0.92 * tileDt[t] - diag);
        tileDtCycle = Cycle;
    }

    /// <summary>Fire-wind speed (m/s) at cell k.</summary>
    public double WindSpeed(int k) => FsMath.Hypot(S.WindU[k], S.WindV[k]);
    /// <summary>Azimuth the fire wind blows TOWARDS at cell k (NaN if calm).</summary>
    public double WindTo(int k) => Util.AzimuthOf(S.WindU[k], S.WindV[k]);
    /// <summary>Background 10 m wind speed (m/s) at cell k (U_ridge at a crest cell, D42).</summary>
    public double BgSpeed(int k) => FsMath.Hypot(S.WindBgU[k], S.WindBgV[k]);
    public double BgTo(int k) => Util.AzimuthOf(S.WindBgU[k], S.WindBgV[k]);
    /// <summary>Local x (m) of cell k.</summary>
    public double X(int k) => Grid.X0 + k % Nx * Cs;
    /// <summary>Local y (m) of cell k.</summary>
    public double Y(int k) => Grid.Y0 + k / Nx * Cs;
    /// <summary>Distance (m) from (x, y) to the head fire (∞ without fire).</summary>
    public double DistToHead(double x, double y) => HeadK < 0 ? double.PositiveInfinity : FsMath.Hypot(x - HeadX, y - HeadY);
    /// <summary>Upslope azimuth (aspect + 180°), NaN on flat cells.</summary>
    public double Upslope(int k) => Statics.UpslopeAz[k];

    /// <summary>Directional slope (deg, + uphill) along azimuth az at cell k.</summary>
    public double SlopeAlong(int k, double az)
    {
        double r = az / Units.Rad;
        return FsMath.Atan(Terrain.Dzdx[k] * FsMath.Sin(r) + Terrain.Dzdy[k] * FsMath.Cos(r)) * Units.Rad;
    }

    /// <summary>Share (0–1) of the local ROS or wind that comes from sub-grid terms at cell k (spec §10.1).</summary>
    public double SubgridShare(int k)
    {
        SimStateView s = S;
        FireAux aux = s.Aux;
        double sh = 0;
        double ae = k < aux.Attach.Length ? aux.Attach[k] : 0;
        if (ae > 0)
        {
            double g = 1 + (Params.Eruptive.GMax - 1) * ae;
            sh = (g - 1) / g;
        }
        if (k < aux.VlsActive.Length && aux.VlsActive[k] != 0)
        {
            double v = Math.Min(1, Math.Max(0, ((k < aux.Vls.Length ? aux.Vls[k] : 0) - 0.5) / 0.5));
            double rv = (0.4 + 2.4 * v) / 3.6; // §7.9 mean lateral rate (m/s)
            double r = s.Fire.Ros[k];
            sh = Math.Max(sh, r > 0 ? Math.Min(1, rv / r) : 1);
        }
        double sep = k < aux.Sep.Length ? aux.Sep[k] : 0;
        if (sep > sh) sh = sep;
        if (s.SlopeFlowS.Length == N)
        {
            double top = Math.Abs(s.SlopeFlowS[k]);
            if (top > 0) sh = Math.Max(sh, Math.Min(1, top / Math.Max(0.1, WindSpeed(k))));
        }
        return sh;
    }

    /// <summary>Spatial key of cell k's tile.</summary>
    public string Key(string kind, int k) => Tiles.Key(kind, Tiles.OfCell(k));
}

/// <summary>Stand-alone contexts: a rule's detector called without the engine, e.g. in tests.</summary>
public static class Context
{
    sealed class Entry
    {
        public required CycleContext Ctx;
        public required EngineMemory Mem;
    }

    static readonly ConditionalWeakTable<Terrain, Entry> Standalone = new();

    public static EngineMemory FreshMemory() => new();

    /// <summary>A prepared context for <paramref name="s"/> with a fresh memory (cached per terrain object).</summary>
    public static CycleContext StandaloneContext(SimStateView s)
    {
        if (!Standalone.TryGetValue(s.Terrain, out var e) || e.Ctx.Fuel != s.Fuel || e.Ctx.Features != s.Features)
        {
            var statics = new StaticMaps(s.Terrain, s.Derived, s.Fuel, s.Features);
            e = new Entry { Ctx = new CycleContext(s.Terrain, s.Derived, s.Fuel, s.Features, statics), Mem = FreshMemory() };
            Standalone.AddOrUpdate(s.Terrain, e);
        }
        e.Ctx.Prepare(s, e.Mem, double.NaN, null);
        return e.Ctx;
    }
}
