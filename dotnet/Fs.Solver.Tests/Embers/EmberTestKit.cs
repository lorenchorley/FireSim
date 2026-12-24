// src/embers/testing.ts: synthetic terrain, uniform fuel, planar fire fronts and the analytic wind, turbulence and
// landing callbacks of the ember tests. Same numbers as the TypeScript (FsMath), so that the same seed gives the same run.
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.Embers;

using Terrain = Fs.Solver.Core.Terrain;

internal sealed class UniformFuel
{
    public FuelType Type = FuelType.DryForestShrubby;
    public double BarkHazard = 3;
    public int Flags = (int)FuelFlag.Stringybark;
    public double SurfaceHazard = 3.4;
    public double NearSurfaceHazard = 2.9;
    public double CanopyHeight = 20;
    public double Curing = 100;
}

internal sealed class PlanarFront
{
    public required double X0;
    public required double Y0;
    public required double DirDeg;
    public required double Ros;
    public required double Intensity;
    public required double FlameHeight;
    public double HalfLength = double.PositiveInfinity;
    public bool StartLine = true;
}

internal sealed class LandingSetup
{
    public required double Moisture;
    public double FuelTempC = 30;
}

internal sealed class LineFireSpec
{
    public required double U10Kmh;
    public required double RosMh;
    public required double Intensity;
    public required double FlameHeight;
    public QualityTier Tier = QualityTier.Fast;
    public UniformFuel Fuel = new();
    public double Moisture = 5;
    public double FuelTempC = 35;
    public double Seconds = 3600;
    public double Dt = 10;
    public double Seed = 7;
    public double Extent = 20000;
    public double HalfLength = 1000;
    public int MaxEmbers = 4000;
    public double DirDeg = 90;
    public EmberEnvironment? Env;
    public Action<double, EmberModel>? OnStep;

    public LineFireSpec With(Action<LineFireSpec> change)
    {
        var copy = (LineFireSpec)MemberwiseClone();
        change(copy);
        return copy;
    }
}

internal sealed class Spot
{
    public required double X;
    public required double Y;
    public required double T;
    public required double Travel;
    public required SpotProvenance Prov;
}

internal sealed class LineFireResult
{
    public required EmberModel Model;
    public required List<EmberLandingEvent> Events;
    public required List<Spot> Spots;
    public required double FrontKm;
    public required double Hours;
}

internal static class EmberTestKit
{
    public static GridSpec Square(double extent, double cell = 30) => Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, extent, cell);

    public static Terrain TerrainFrom(GridSpec g, Func<double, double, double> f)
    {
        var z = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++) z[j * g.Nx + i] = (float)f(g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize);
        return Analysis.BuildTerrain(g, z, "synthetic test surface");
    }

    public static Terrain Flat(GridSpec g, double z0 = 500) => TerrainFrom(g, (_, _) => z0);

    public static FuelMap UniformMap(GridSpec g, UniformFuel? o = null)
    {
        o ??= new UniformFuel();
        int n = g.Nx * g.Ny;
        float[] F(double v)
        {
            var a = new float[n];
            Array.Fill(a, (float)v);
            return a;
        }
        var type = new byte[n];
        Array.Fill(type, (byte)o.Type);
        var flags = new ushort[n];
        Array.Fill(flags, (ushort)o.Flags);
        return new FuelMap
        {
            Grid = g,
            Type = type,
            SurfaceHazard = F(o.SurfaceHazard),
            NearSurfaceHazard = F(o.NearSurfaceHazard),
            NearSurfaceHeight = F(0.2),
            ElevatedHazard = F(3.3),
            ElevatedHeight = F(2),
            BarkHazard = F(o.BarkHazard),
            SurfaceLoad = F(14.5),
            NearSurfaceLoad = F(1.9),
            ElevatedLoad = F(4.9),
            BarkLoad = F(2.67),
            CanopyHeight = F(o.CanopyHeight),
            CanopyCover = F(0.6),
            Curing = F(o.Curing),
            TimeSinceFire = F(double.NaN),
            LastFireKind = new byte[n],
            Sources = ["test"],
            Flags = flags,
        };
    }

    public static FireAux Aux(int n) => new()
    {
        Vls = new float[n], VlsActive = new byte[n], Sep = new float[n], Attach = new float[n], Junction = new float[n], Build = new float[n],
        HeatFlux = new float[n], FrontDist = new float[n], Nc = new float[n], Cfb = new float[n], Direction = new float[n], Debris = [],
        Front = [], FrontNormalX = new float[n], FrontNormalY = new float[n], HeadIndex = -1, LeftDomain = false,
    };

    private static double Sin(double deg) => FsMath.Sin((deg * Math.PI) / 180);

    private static double Cos(double deg) => FsMath.Cos((deg * Math.PI) / 180);

    /// <summary>Arrival times of a planar front spreading at Ros from the line through (X0, Y0).</summary>
    public static FireField PlanarFire(GridSpec g, PlanarFront p)
    {
        int n = g.Nx * g.Ny;
        double nxv = Sin(p.DirDeg);
        double nyv = Cos(p.DirDeg);
        var arrival = new float[n];
        Array.Fill(arrival, float.PositiveInfinity);
        for (int j = 0; j < g.Ny; j++)
        {
            for (int i = 0; i < g.Nx; i++)
            {
                double dx = g.X0 + i * g.CellSize - p.X0;
                double dy = g.Y0 + j * g.CellSize - p.Y0;
                double along = dx * nxv + dy * nyv;
                double across = Math.Abs(-dx * nyv + dy * nxv);
                if (across > p.HalfLength) continue;
                if (p.StartLine && along < 0) continue;
                arrival[j * g.Nx + i] = (float)(along / p.Ros);
            }
        }
        float[] F(double v)
        {
            var a = new float[n];
            Array.Fill(a, (float)v);
            return a;
        }
        var burnState = new byte[n];
        Array.Fill(burnState, (byte)BurnState.Unburnt);
        return new FireField
        {
            Grid = g,
            ArrivalTime = arrival,
            BurnState = burnState,
            Ros = F(p.Ros),
            Intensity = F(p.Intensity),
            FlameHeight = F(p.FlameHeight),
            SpreadDir = F(p.DirDeg),
            Driver = new byte[n],
            Phase = new byte[n],
        };
    }

    /// <summary>Cells with tArr at most t + dt and t - tArr below the window.</summary>
    public static int[] BurningAt(FireField fire, double t, double dt, double window)
    {
        var cells = new List<int>();
        var a = fire.ArrivalTime;
        for (int k = 0; k < a.Length; k++)
        {
            double ta = a[k];
            if (ta <= t + dt && t - ta < window) cells.Add(k);
        }
        return [.. cells];
    }

    public static WindFn UniformWind(double u, double v, double w = 0) => (_, _, _, @out) =>
    {
        @out[0] = (float)u;
        @out[1] = (float)v;
        @out[2] = (float)w;
    };

    /// <summary>Power-law profile U10 (z/10)^(1/7), capped at 2.2 U10, blowing from dirFrom (deg).</summary>
    public static WindFn PowerLawWind(double u10, double dirFrom, double alpha = 1.0 / 7, double cap = 2.2)
    {
        double r = (dirFrom * Math.PI) / 180;
        double ex = -FsMath.Sin(r);
        double ey = -FsMath.Cos(r);
        return (_, _, z, @out) =>
        {
            double s = u10 * Math.Min(cap, FsMath.Pow(Math.Max(z, 2) / 10, alpha));
            @out[0] = (float)(s * ex);
            @out[1] = (float)(s * ey);
            @out[2] = 0;
        };
    }

    public static TurbFn ConstTurb(double zi, double ws, double us) => (_, _, _, @out) =>
    {
        @out[0] = (float)zi;
        @out[1] = (float)ws;
        @out[2] = (float)us;
    };

    public static readonly TurbFn NoTurb = ConstTurb(0, 0, 0);

    /// <summary>Landing callback of a planar front: burnt when tArr is at most now(), distance along the spread normal.</summary>
    public static LandingFn PlanarLanding(GridSpec g, FireField fire, PlanarFront front, Func<double> now, LandingSetup s)
    {
        double nxv = Sin(front.DirDeg);
        double nyv = Cos(front.DirDeg);
        return (x, y) =>
        {
            double i = FsConv.Round((x - g.X0) / g.CellSize);
            double j = FsConv.Round((y - g.Y0) / g.CellSize);
            int k = i >= 0 && j >= 0 && i < g.Nx && j < g.Ny ? FsConv.ToInt32(j * g.Nx + i) : -1;
            double t = now();
            double ta = k >= 0 ? fire.ArrivalTime[k] : double.PositiveInfinity;
            double along = (x - front.X0) * nxv + (y - front.Y0) * nyv;
            double d = along - Math.Max(0, front.Ros * t);
            return new LandingInfo
            {
                Moisture = s.Moisture,
                FuelType = FuelType.DryForestShrubby,
                Burnable = true,
                Burnt = ta <= t,
                FuelTempC = s.FuelTempC,
                SurfaceHazard = 3.4,
                NearSurfaceHazard = 2.9,
                Family = FuelFamily.Vesta2,
                Curing = 100,
                BedWindMs = 1.5,
                DistToFront = Math.Abs(d),
                FrontDirX = d >= 0 ? nxv : -nxv,
                FrontDirY = d >= 0 ? nyv : -nyv,
                RosLocal = front.Ros,
            };
        };
    }

    /// <summary>W-weighted quantile of values.</summary>
    public static double WeightedQuantile(IReadOnlyList<double> values, IReadOnlyList<double> weights, double q)
    {
        if (values.Count == 0) return double.NaN;
        var idx = Enumerable.Range(0, values.Count).OrderBy(i => values[i]).ToList();
        double total = 0;
        foreach (double w in weights) total += w;
        double sum = 0;
        foreach (int i in idx)
        {
            sum += weights[i];
            if (sum >= q * total) return values[i];
        }
        return values[idx[^1]];
    }

    /// <summary>A planar head front on a flat surface with the analytic callbacks: the spotting runs.</summary>
    public static LineFireResult RunLineFire(LineFireSpec o)
    {
        var g = Square(o.Extent, 30);
        var terrain = Flat(g);
        var fuel = UniformMap(g, o.Fuel);
        double dir = o.DirDeg;
        double off = o.Extent / 2 - 2000;
        double ux = Sin(dir);
        double uy = Cos(dir);
        var front = new PlanarFront
        {
            X0 = -off * ux, Y0 = -off * uy, DirDeg = dir, Ros = o.RosMh / 3600, Intensity = o.Intensity, FlameHeight = o.FlameHeight,
            HalfLength = o.HalfLength,
        };
        var fire = PlanarFire(g, front);
        var aux = Aux(g.Nx * g.Ny);
        double now = 0;
        var events = new List<EmberLandingEvent>();
        var model = new EmberModel(terrain, fuel, new EmberModelOptions { MaxEmbers = o.MaxEmbers, Tier = o.Tier, OnLanding = events.Add }, new Rng(o.Seed));
        if (o.Env != null) model.SetEnvironment(o.Env);
        var wind = PowerLawWind(o.U10Kmh / 3.6, (dir + 180) % 360);
        var turb = ConstTurb(1500, 2, 0.8);
        var landing = PlanarLanding(g, fire, front, () => now, new LandingSetup { Moisture = o.Moisture, FuelTempC = o.FuelTempC });
        var spots = new List<Spot>();
        double dt = o.Dt;
        for (double t = 0; t < o.Seconds; t += dt)
        {
            now = t;
            model.Emit(fire, fuel, BurningAt(fire, t, dt, 200), dt, t, aux);
            now = t + dt;
            model.Step(dt, wind, turb, landing, (x, y, travel, prov) => spots.Add(new Spot { X = x, Y = y, T = now, Travel = travel, Prov = prov }));
            o.OnStep?.Invoke(t + dt, model);
        }
        return new LineFireResult { Model = model, Events = events, Spots = spots, FrontKm = (2 * o.HalfLength) / 1000, Hours = o.Seconds / 3600 };
    }

    /// <summary>W-weighted quantile of the travel of ignition-capable landings (p at least 0.05), optionally of one class.</summary>
    public static double CapableQuantile(IEnumerable<EmberLandingEvent> events, double q, EmberClass? cls = null, double pMin = 0.05)
    {
        var a = events.Where(e => e.P >= pMin && (cls == null || e.EmberClass == cls)).ToList();
        return WeightedQuantile(a.ConvertAll(e => e.Travel), a.ConvertAll(e => e.Weight), q);
    }

    /// <summary>McArthur Mk5 forest: FFDI, spread rate (m/h), flame height (m) and spot distance (km), flat.</summary>
    public static (double Ffdi, double RosMh, double FlameHeight, double SpotKm) Mk5(double tC, double rh, double u10Kmh, double df, double w = 15)
    {
        double ffdi = 2 * FsMath.Exp(-0.45 + 0.987 * FsMath.Log(df) - 0.0345 * rh + 0.0338 * tC + 0.0234 * u10Kmh);
        double r = 0.0012 * ffdi * w; // km/h
        return (ffdi, 1000 * r, 13 * r + 0.24 * w - 2, Math.Max(0, r * (4.17 - 0.033 * w) - 0.36));
    }

    /// <summary>AFDRS forest spotting envelope S(R) (m; R in m/h, U10 in km/h).</summary>
    public static double SpottingEnvelope(double rosMh, double u10Kmh, double fhs)
    {
        double Raw(double r) =>
            Math.Abs(176.969 * FsMath.Atan(fhs) * Math.Sqrt(r / FsMath.Pow(u10Kmh, 0.25)) + 1568800 / fhs * FsMath.Pow(r / FsMath.Pow(u10Kmh, 0.25), -1.5) - 3015.09);
        if (rosMh < 150) return 50;
        if (rosMh < 1000) return 50 + ((Raw(1000) - 50) * (rosMh - 150)) / 850;
        return Math.Max(Raw(rosMh), Raw(1000));
    }

    /// <summary>The check of vitest's toBeCloseTo: the difference is below half of the last digit.</summary>
    public static void Close(double expected, double actual, int digits = 2)
    {
        if (double.IsInfinity(expected))
        {
            Assert.AreEqual(expected, actual);
            return;
        }
        Assert.IsTrue(Math.Abs(expected - actual) < Math.Pow(10, -digits) / 2, $"expected {expected} to {digits} digits, got {actual}");
    }

    public static void Above(double limit, double actual) => Assert.IsTrue(actual > limit, $"{actual} is not above {limit}");

    public static void Below(double limit, double actual) => Assert.IsTrue(actual < limit, $"{actual} is not below {limit}");

    public static void Between(double low, double high, double actual) => Assert.IsTrue(actual > low && actual < high, $"{actual} is not between {low} and {high}");
}
