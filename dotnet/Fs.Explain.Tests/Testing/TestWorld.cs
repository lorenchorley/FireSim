// src/explain/testing/simState.ts: the SimStateView test double of the explain tests. Synthetic terrain (any z = f(x, y)),
// simple terrain features, a uniform fuel map, fire painting (discs, lines), uniform winds, a constant weather series.
using Fs.Solver.Fuel;

namespace Fs.Explain.Tests.Testing;

internal sealed class WorldOptions
{
    public double ExtentM = 6030;
    public double CellSize = 30;
    public Func<double, double, double>? Elevation;
    public FuelType FuelType = FuelType.DryForestShrubby;
    public double WindSpeed = 10 / 3.6;
    public double WindDir = 270;
    public double Moisture = 12;
    public double Temperature = 22;
    public double Rh = 45;
    public double Cloud = 20;
    public double StartMs = TestWorld.TSpring10am;
    public double DroughtFactor = 5;
    public double Kbdi = 50;
}

internal sealed class Paint
{
    public double T { get; set; }
    public double? Ros { get; set; }
    public double? Intensity { get; set; }
    public double? FlameHeight { get; set; }
    public double? HeadTo { get; set; }
    public double? Ring { get; set; }
    public SpreadDriver Driver { get; set; } = SpreadDriver.Wind;
    public double? W { get; set; }
    public double Behind { get; set; } = 90;
    public double Direction { get; set; } = 1;
}

internal sealed class TestWorld
{
    public static readonly LatLon Origin = new() { Lat = -33.7, Lon = 150.3 };
    /// <summary>15 Oct 2025 00:00 UTC = 10:00 AEST.</summary>
    public const double TSpring10am = 1760486400000;

    public readonly GridSpec Grid;
    public readonly int N;
    public readonly Terrain Terrain;
    public readonly TerrainDerived Derived;
    public readonly TerrainFeatures Features;
    public readonly FuelMapExt Fuel;
    public readonly SimStateView View;
    public double StartMs;
    /// <summary>Per-cell factor overrides for factorsAt / evaluateCell.</summary>
    public SpreadFactors Factors = new() { Base = 15.43 / 3600, Wind = 4, Moisture = 1.2, Fuel = 1, Slope = 1, Terrain = 1, Build = 1, FireWindShare = 0, Direction = 1 };
    /// <summary>Changes made to every cell evaluation.</summary>
    public Action<CellEvaluation>? Evaluation;
    /// <summary>Known outward normal azimuth per cell (set by the painters; NaN = geometric from the burn state).</summary>
    public readonly float[] NormalAz;

    public TestWorld(WorldOptions? o = null)
    {
        o ??= new WorldOptions();
        GridSpec g = Grid = Fs.Solver.Core.Grid.MakeGridSpec(Origin, o.ExtentM, o.CellSize);
        int n = N = g.Nx * g.Ny;
        NormalAz = Filled(float.NaN);
        Func<double, double, double> zf = o.Elevation ?? ((_, _) => 600);
        var z = new float[n];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
                z[j * g.Nx + i] = (float)zf(g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize);
        Terrain = Analysis.BuildTerrain(g, z, "test");
        Derived = Analysis.TerrainDerived(Terrain);
        Features = BuildFeatures(Terrain, Derived);
        Fuel = UniformFuel(g, o.FuelType);
        StartMs = o.StartMs;
        var fire = new FireField
        {
            Grid = g,
            ArrivalTime = Filled(float.PositiveInfinity),
            BurnState = new byte[n],
            Ros = new float[n],
            Intensity = new float[n],
            FlameHeight = new float[n],
            SpreadDir = Filled(float.NaN),
            Driver = new byte[n],
            Phase = new byte[n],
        };
        for (int k = 0; k < n; k++)
            if (Fuel.Type[k] == (byte)FuelType.NonFuel || Fuel.Type[k] == (byte)FuelType.Water) fire.BurnState[k] = (byte)BurnState.NonFlammable;
        var aux = new FireAux
        {
            Vls = new float[n],
            VlsActive = new byte[n],
            Sep = new float[n],
            Attach = new float[n],
            Junction = Filled(1),
            Build = Filled(1),
            HeatFlux = new float[n],
            FrontDist = Filled(float.PositiveInfinity),
            Nc = new float[n],
            Cfb = new float[n],
            Direction = new float[n],
            Debris = [],
            Front = [],
            FrontNormalX = new float[n],
            FrontNormalY = new float[n],
            HeadIndex = -1,
            LeftDomain = false,
        };
        double ws = o.WindSpeed, wd = o.WindDir;
        var weather = new WeatherHour
        {
            Time = StartMs,
            Temperature = o.Temperature,
            RelativeHumidity = o.Rh,
            WindSpeed10 = ws,
            WindDir10 = wd,
            CloudCover = o.Cloud,
            Precipitation = 0,
        };
        WeatherSeries series = ConstantSeries(StartMs - 48 * 3.6e6, 96 + 48, weather);
        var diag = new AtmosDiagnostics
        {
            SpunUp = false,
            Synthetic = true,
            UpperAirSource = UpperAirSource.None,
            Inversion = new Inversion { Present = false, DTheta = 0, TopASL = double.NaN, MixedLayerTopAGL = double.NaN, BreakEta = null },
            CHaines = null,
            Pft = null,
            FrH = double.NaN,
            NSquared = double.NaN,
            PlumeTopASL = double.NaN,
            PlumeLclASL = double.NaN,
            FirePowerMW = 0,
            MaxUpdraft = 0,
            URidgeMedian = ws,
            FireInfluence = new float[n],
            HeatFlux = new float[n],
            SlopeFlow = new float[n],
            Kappa = 0.78,
        };
        var embers = new EmberStats
        {
            Active = 0,
            LeftDomain = 0,
            Landings10min = 0,
            Ignitions10min = 0,
            ShortRange10min = 0,
            MaxIgnitableDistance10min = 0,
            BeyondEdgeHistogram = new float[30],
            IgnitionCapableShare = 0,
        };
        View = new SimStateView
        {
            Time = 0,
            Terrain = Terrain,
            Derived = Derived,
            Features = Features,
            Fuel = Fuel,
            Fire = fire,
            Aux = aux,
            Moisture = Filled((float)o.Moisture),
            MoistureAfdrs = Filled((float)o.Moisture),
            MoistureAnomaly = new float[n],
            Availability = Filled(0.9f),
            WindU = new float[n],
            WindV = new float[n],
            WindBgU = new float[n],
            WindBgV = new float[n],
            FireIndU = new float[n],
            FireIndV = new float[n],
            URidge = Filled((float)ws),
            SurfaceHeatFlux = new float[n],
            SlopeFlowS = new float[n],
            AirT = Filled((float)weather.Temperature),
            AirRH = Filled((float)weather.RelativeHumidity),
            Weather = weather,
            Series = series,
            DroughtFactor = o.DroughtFactor,
            Kbdi = o.Kbdi,
            SunElevation = 0,
            LmstHour = 0,
            CloudFrac = o.Cloud / 100,
            Night = Physics.InitialStableNight(),
            SpotFires = [],
            EmberStats = embers,
            AtmosDiag = diag,
            Tier = QualityTier.Fast,
            Coupling = 1,
            FactorsAt = k =>
            {
                SpreadFactors f = Copy(Factors);
                float d = aux.Direction[k];
                f.Direction = d == 0 || float.IsNaN(d) ? 1 : d;
                return f;
            },
            EvaluateCell = _ => null!,
        };
        View.EvaluateCell = _ =>
        {
            SpreadFactors fa = Factors;
            double ros = fa.Base * fa.Wind * fa.Moisture * fa.Fuel * fa.Slope * fa.Terrain;
            var e = new CellEvaluation
            {
                Ros = ros,
                RH = ros,
                RB = ros * 0.1,
                RF = ros * 0.3,
                HeadDir = Units.WrapDeg(View.Weather.WindDir10 + 180),
                Lb = 2,
                Intensity = 1000,
                FlameHeight = 2,
                Phase = 1,
                Factors = Copy(fa),
                Driver = SpreadDriver.Wind,
                Validated = true,
            };
            Evaluation?.Invoke(e);
            return e;
        };
        SetWind(ws, wd);
        SetTime(0);
    }

    static SpreadFactors Copy(SpreadFactors f) => new()
    {
        Base = f.Base, Wind = f.Wind, Moisture = f.Moisture, Fuel = f.Fuel, Slope = f.Slope, Terrain = f.Terrain,
        Build = f.Build, FireWindShare = f.FireWindShare, Direction = f.Direction,
    };

    float[] Filled(float v)
    {
        var a = new float[N];
        Array.Fill(a, v);
        return a;
    }

    /// <summary>Cell index of a local point (clamped).</summary>
    public int Cell(double x, double y)
    {
        GridSpec g = Grid;
        int i = (int)Math.Min(g.Nx - 1, Math.Max(0, Math.Floor((x - g.X0) / g.CellSize + 0.5)));
        int j = (int)Math.Min(g.Ny - 1, Math.Max(0, Math.Floor((y - g.Y0) / g.CellSize + 0.5)));
        return j * g.Nx + i;
    }

    public double X(int k) => Grid.X0 + k % Grid.Nx * Grid.CellSize;
    public double Y(int k) => Grid.Y0 + k / Grid.Nx * Grid.CellSize;

    public void ForEach(Action<int, double, double> fn)
    {
        for (int k = 0; k < N; k++) fn(k, X(k), Y(k));
    }

    /// <summary>Uniform fire wind = background wind (m/s, FROM), also the ambient weather wind and U_ridge.</summary>
    public void SetWind(double speed, double dirFrom, bool bg = true, bool weather = true)
    {
        var (u, v) = Units.WindToUV(speed, dirFrom);
        SimStateView s = View;
        Array.Fill(s.WindU, (float)u);
        Array.Fill(s.WindV, (float)v);
        if (bg)
        {
            Array.Fill(s.WindBgU, (float)u);
            Array.Fill(s.WindBgV, (float)v);
            Array.Fill(s.URidge, (float)speed);
            s.AtmosDiag.URidgeMedian = speed;
        }
        if (weather)
        {
            s.Weather.WindSpeed10 = speed;
            s.Weather.WindDir10 = dirFrom;
            foreach (WeatherHour h in s.Series.Hours)
            {
                h.WindSpeed10 = speed;
                h.WindDir10 = dirFrom;
            }
        }
    }

    /// <summary>Simulation time (s from start): updates weather.time, sun elevation and LMST.</summary>
    public void SetTime(double tSim)
    {
        SimStateView s = View;
        s.Time = tSim;
        double ms = StartMs + tSim * 1000;
        s.Weather.Time = ms;
        s.SunElevation = Solar.SolarPosition(ms, Origin.Lat, Origin.Lon).Elevation;
        s.LmstHour = Physics.LmstHour(ms, Origin.Lon);
    }

    /// <summary>
    /// Paint a burnt disc: cells within r burn (ring of width Ring m Burning, interior BurntOut), arrival time T, radial
    /// spread direction, direction = head factor relative to HeadTo (default the wind's TO direction).
    /// </summary>
    public void IgniteDisc(double cx, double cy, double r, Paint? o = null)
    {
        o ??= new Paint();
        FireField f = View.Fire;
        double ring = o.Ring ?? 2.5 * Grid.CellSize;
        double headTo = o.HeadTo ?? Units.WrapDeg(View.Weather.WindDir10 + 180);
        ForEach((k, x, y) =>
        {
            double d = double.Hypot(x - cx, y - cy);
            if (d > r || f.BurnState[k] == (byte)BurnState.NonFlammable) return;
            f.BurnState[k] = (byte)(d > r - ring ? BurnState.Burning : BurnState.BurntOut);
            f.ArrivalTime[k] = (float)o.T;
            f.Ros[k] = (float)(o.Ros ?? 0.02);
            f.Intensity[k] = (float)(o.Intensity ?? 800);
            f.FlameHeight[k] = (float)(o.FlameHeight ?? 1.5);
            f.Driver[k] = (byte)o.Driver;
            double az = d > 1e-6 ? Units.WrapDeg(Math.Atan2(x - cx, y - cy) * 180 / Math.PI) : headTo;
            f.SpreadDir[k] = (float)az;
            NormalAz[k] = (float)az;
            double c = Math.Cos((az - headTo) * Math.PI / 180);
            View.Aux.Direction[k] = (float)(0.1 + 0.9 * Math.Pow(Math.Max(0, c), 2));
        });
        RefreshFront();
    }

    /// <summary>A straight burning line, half-width W, spreading towards spreadTo (unburnt ahead, burnt-out strip behind).</summary>
    public void IgniteLine(double x0, double y0, double x1, double y1, double spreadTo, Paint? o = null)
    {
        o ??= new Paint();
        FireField f = View.Fire;
        double w = o.W ?? 1.2 * Grid.CellSize;
        double ux = Math.Sin(spreadTo * Math.PI / 180), uy = Math.Cos(spreadTo * Math.PI / 180);
        double lx = x1 - x0, ly = y1 - y0, len = double.Hypot(lx, ly);
        ForEach((k, x, y) =>
        {
            if (f.BurnState[k] == (byte)BurnState.NonFlammable) return;
            double t = ((x - x0) * lx + (y - y0) * ly) / (len * len);
            if (t < 0 || t > 1) return;
            double along = (x - x0) * ux + (y - y0) * uy;
            if (along > w || along < -o.Behind) return;
            f.BurnState[k] = (byte)(along > w - 1.6 * Grid.CellSize ? BurnState.Burning : BurnState.BurntOut);
            f.ArrivalTime[k] = (float)o.T;
            f.Ros[k] = (float)(o.Ros ?? 0.05);
            f.Intensity[k] = (float)(o.Intensity ?? 1000);
            f.FlameHeight[k] = (float)(o.FlameHeight ?? 2);
            f.SpreadDir[k] = (float)spreadTo;
            NormalAz[k] = (float)spreadTo;
            View.Aux.Direction[k] = (float)o.Direction;
        });
        RefreshFront();
    }

    /// <summary>Rebuild aux.front, outward normals (per cell), frontDist and headIndex from the burn state.</summary>
    public void RefreshFront()
    {
        SimStateView s = View;
        FireField f = s.Fire;
        byte[] bs = f.BurnState;
        GridSpec g = Grid;
        var front = new List<int>();
        var src = new byte[N];
        const byte unburnt = (byte)BurnState.Unburnt;
        for (int k = 0; k < N; k++)
        {
            if (bs[k] != (byte)BurnState.Burning) continue;
            src[k] = 1;
            int j = k / g.Nx, i = k - j * g.Nx;
            bool open = (i > 0 && bs[k - 1] == unburnt) || (i < g.Nx - 1 && bs[k + 1] == unburnt)
                || (j > 0 && bs[k - g.Nx] == unburnt) || (j < g.Ny - 1 && bs[k + g.Nx] == unburnt);
            if (!open) continue;
            front.Add(k);
            double known = NormalAz[k];
            if (!double.IsNaN(known))
            {
                s.Aux.FrontNormalX[k] = (float)Math.Sin(known * Math.PI / 180);
                s.Aux.FrontNormalY[k] = (float)Math.Cos(known * Math.PI / 180);
                continue;
            }
            // Outward normal: towards unburnt neighbours.
            double sx = 0, sy = 0;
            for (int dj = -2; dj <= 2; dj++)
                for (int di = -2; di <= 2; di++)
                {
                    int ii = i + di, jj = j + dj;
                    if ((di == 0 && dj == 0) || ii < 0 || jj < 0 || ii >= g.Nx || jj >= g.Ny) continue;
                    byte b = bs[jj * g.Nx + ii];
                    double wgt = b == unburnt ? 1 : b == (byte)BurnState.NonFlammable ? 0 : -1;
                    double r = double.Hypot(di, dj);
                    sx += wgt * di / r;
                    sy += wgt * dj / r;
                }
            double n = double.Hypot(sx, sy);
            if (n == 0) n = 1;
            s.Aux.FrontNormalX[k] = (float)(sx / n);
            s.Aux.FrontNormalY[k] = (float)(sy / n);
        }
        s.Aux.Front = [.. front];
        Statics.DistanceTransform(g, src, s.Aux.FrontDist, new int[N]);
        int head = -1;
        foreach (int k in front)
            if (head < 0 || (double)s.Aux.Direction[k] * f.Ros[k] > (double)s.Aux.Direction[head] * f.Ros[head]) head = k;
        s.Aux.HeadIndex = head;
    }

    /// <summary>Cells matching a predicate.</summary>
    public List<int> Cells(Func<int, double, double, bool> pred)
    {
        var result = new List<int>();
        ForEach((k, x, y) =>
        {
            if (pred(k, x, y)) result.Add(k);
        });
        return result;
    }

    /// <summary>Upslope azimuth at k (NaN on flat).</summary>
    public double Upslope(int k) => Analysis.UpslopeAzimuth(Terrain, k);

    /// <summary>Simple TerrainFeatures from landforms (tests override masks directly where they need a feature).</summary>
    public static TerrainFeatures BuildFeatures(Terrain terrain, TerrainDerived derived)
    {
        GridSpec g = terrain.Grid;
        int n = g.Nx * g.Ny;
        var ridge = new byte[n];
        var saddle = new byte[n];
        var cliff = new byte[n];
        var gullyAxis = new float[n];
        Array.Fill(gullyAxis, float.NaN);
        for (int k = 0; k < n; k++)
        {
            var lf = (Landform)terrain.Landform[k];
            if (lf is Landform.Ridge or Landform.Peak or Landform.Spur || derived.RelPos[k] >= 0.9) ridge[k] = 1;
            if (lf == Landform.Saddle) saddle[k] = 1;
            if (lf == Landform.Cliff) cliff[k] = 1;
        }
        float[] z = terrain.Elevation;
        var gullyBase = new int[n];
        Array.Fill(gullyBase, -1);
        return new TerrainFeatures
        {
            FlowAcc = new float[n],
            Drainage = new byte[n],
            Trench = new float[n],
            GullyAxis = gullyAxis,
            GullyBase = gullyBase,
            Saddle = saddle,
            Ridge = ridge,
            Cliff = cliff,
            NarrowValley = new byte[n],
            Slope30 = (float[])terrain.SlopeDeg.Clone(),
            ValleyDrop = new float[n],
            CrestRise = new float[n],
            CrestDist = new float[n],
            Crest = (k, windFromDeg) =>
            {
                double r = windFromDeg * Math.PI / 180;
                int j0 = k / g.Nx, i0 = k - j0 * g.Nx;
                for (int s = 1; s <= 600 / g.CellSize; s++)
                {
                    int i = (int)Math.Floor(i0 + Math.Sin(r) * s + 0.5);
                    int j = (int)Math.Floor(j0 + Math.Cos(r) * s + 0.5);
                    if (i < 0 || j < 0 || i >= g.Nx || j >= g.Ny) return null;
                    int q = j * g.Nx + i;
                    if (ridge[q] != 0 && z[q] > z[k])
                        return new CrestInfo { D = s * g.CellSize, ZCrest = z[q], Relief = z[q] - ((double)z[k] - derived.HeightAboveValley[k]), KCrest = q };
                }
                return null;
            },
        };
    }

    /// <summary>Uniform fuel map of one type with moderate (non-heavy) default hazards.</summary>
    public static FuelMapExt UniformFuel(GridSpec g, FuelType type)
    {
        int n = g.Nx * g.Ny;
        FuelTypeInfo row = Catalogue.FuelTypes[(int)type];
        float[] F(double v)
        {
            var a = new float[n];
            Array.Fill(a, (float)v);
            return a;
        }
        var types = new byte[n];
        Array.Fill(types, (byte)type);
        return new FuelMapExt
        {
            Grid = g,
            Type = types,
            SurfaceHazard = F(Math.Min(row.FhsMax.Surface, 2.5)),
            NearSurfaceHazard = F(Math.Min(row.FhsMax.NearSurface, 2.2)),
            NearSurfaceHeight = F(row.NearSurfaceHeight),
            ElevatedHazard = F(Math.Min(row.FhsMax.Elevated, 2)),
            ElevatedHeight = F(row.ElevatedHeight),
            BarkHazard = F(row.BarkClass == BarkClass.None ? 0 : 2),
            SurfaceLoad = F(row.Surface.Load * 0.8),
            NearSurfaceLoad = F(row.NearSurface.Load * 0.8),
            ElevatedLoad = F(row.Elevated.Load * 0.8),
            BarkLoad = F(row.Bark.Load),
            CanopyHeight = F(row.CanopyHeight),
            CanopyCover = F(row.CanopyCover),
            Curing = F(80),
            TimeSinceFire = F(double.NaN),
            LastFireKind = new byte[n],
            Sources = ["test"],
            Flags = new ushort[n],
        };
    }

    /// <summary>A constant hourly series of n hours from t0 (each hour a copy of w with its own time).</summary>
    public static WeatherSeries ConstantSeries(double t0, int n, WeatherHour w)
    {
        var hours = new WeatherHour[n];
        for (int a = 0; a < n; a++)
            hours[a] = new WeatherHour
            {
                Time = t0 + a * 3.6e6,
                Temperature = w.Temperature,
                RelativeHumidity = w.RelativeHumidity,
                WindSpeed10 = w.WindSpeed10,
                WindDir10 = w.WindDir10,
                CloudCover = w.CloudCover,
                Precipitation = w.Precipitation,
            };
        return new WeatherSeries { Kind = WeatherSourceKind.Fixture, Source = "test", Location = new LatLon { Lat = Origin.Lat, Lon = Origin.Lon }, Timezone = "Australia/Sydney", Hours = hours };
    }
}
