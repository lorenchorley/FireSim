// src/fire/spread/testing.ts: synthetic terrain, one fuel everywhere, a constant environment and the call order of a run.
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.FireSpread;

using Terrain = Fs.Solver.Core.Terrain;

internal sealed record Air(
    double WindKmh = 0, double WindFromDeg = 270, double MoisturePct = 8, double DroughtFactor = 10,
    bool Mountain = false, bool Pyrogenic = false, bool CrestURidge = false);

internal sealed class Scenario
{
    public required Terrain Terrain { get; init; }
    public required TerrainFeaturesExt Features { get; init; }
    public required FuelMap Fuel { get; init; }
    public required FireSpreadModel Model { get; init; }
    public required SpreadEnvironment Env { get; init; }

    public GridSpec G => Terrain.Grid;

    public int Cell(double x, double y) => Grid.CellAt(Terrain.Grid, x, y);

    /// <summary>Arrival time of the cell at (x, y).</summary>
    public double TArr(double x, double y) => Model.Field.ArrivalTime[Cell(x, y)];

    public void Line(double x0, double y0, double x1, double y1) => Model.Ignite(new Ignition
    {
        Id = "l", Kind = IgnitionKind.Line, Points = [(x0, y0), (x1, y1)], Time = 0, Origin = IgnitionOrigin.Observed,
    });

    public void Point(double x, double y, double? radius = null) => Model.Ignite(new Ignition
    {
        Id = "p", Kind = IgnitionKind.Point, Points = [(x, y)], Time = 0, Radius = radius, Origin = IgnitionOrigin.Observed,
    });
}

internal static class SpreadKit
{
    public const double Deg = Math.PI / 180;

    public static Terrain SyntheticTerrain(double extentM, double cellSize, Func<double, double, double> f)
    {
        GridSpec g = Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, extentM, cellSize);
        var z = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
        {
            for (int i = 0; i < g.Nx; i++) z[j * g.Nx + i] = (float)f(g.X0 + i * cellSize, g.Y0 + j * cellSize);
        }
        return Analysis.BuildTerrain(g, z, "synthetic");
    }

    /// <summary>One fuel type everywhere (per-cell values NaN: the type's steady-state row), with an optional override per cell.</summary>
    public static FuelMap UniformFuel(GridSpec g, FuelType type, Func<double, double, int, FuelType?>? other = null)
    {
        int n = g.Nx * g.Ny;
        float[] Nan()
        {
            var a = new float[n];
            Array.Fill(a, float.NaN);
            return a;
        }
        var t = new byte[n];
        for (int k = 0; k < n; k++)
        {
            int i = k % g.Nx;
            t[k] = (byte)(other?.Invoke(g.X0 + i * g.CellSize, g.Y0 + (k - i) / g.Nx * g.CellSize, k) ?? type);
        }
        return new FuelMap
        {
            Grid = g, Type = t, SurfaceHazard = Nan(), NearSurfaceHazard = Nan(), NearSurfaceHeight = Nan(), ElevatedHazard = Nan(),
            ElevatedHeight = Nan(), BarkHazard = Nan(), SurfaceLoad = Nan(), NearSurfaceLoad = Nan(), ElevatedLoad = Nan(), BarkLoad = Nan(),
            CanopyHeight = Nan(), CanopyCover = Nan(), Curing = Nan(), TimeSinceFire = Nan(), LastFireKind = new byte[n], Sources = ["test"],
        };
    }

    public static SpreadEnvironment Environment(GridSpec g, Air o, TerrainFeatures features)
    {
        int n = g.Nx * g.Ny;
        double speed = o.WindKmh / 3.6;
        var (u, v) = Units.WindToUV(speed, o.WindFromDeg);
        float[] Fill(double x)
        {
            var a = new float[n];
            Array.Fill(a, (float)x);
            return a;
        }
        float[] uRidge = Fill(double.NaN);
        if (o.CrestURidge)
        {
            for (int k = 0; k < n; k++) if (features.Crest(k, o.WindFromDeg) is not null) uRidge[k] = (float)speed;
        }
        return new SpreadEnvironment
        {
            WindU = Fill(u), WindV = Fill(v), WindBgU = Fill(u), WindBgV = Fill(v), FireIndU = Fill(0), FireIndV = Fill(0), URidge = uRidge,
            Moisture = Fill(o.MoisturePct), Availability = Fill(Availability.FuelAvailabilityMk2(o.DroughtFactor)), FuelTempC = Fill(35),
            AirT = Fill(30), AirRho = Fill(1.1), DroughtFactor = o.DroughtFactor, Kbdi = 100,
            Weather = new WeatherHour { Time = 1576810800000, Temperature = 30, RelativeHumidity = 20, WindSpeed10 = speed, WindDir10 = o.WindFromDeg },
            Time = 0, SunElevation = 50, LmstHour = 14, CloudFrac = 0, MountainPhenomena = o.Mountain, PyrogenicOn = o.Pyrogenic, Coupling = 0,
        };
    }

    /// <summary>
    /// FS_SPREAD_RULE names a rule of the grass fire study: every test of this folder then runs with that rule on, under the settings of the test itself.
    /// Not set in a normal run.
    /// </summary>
    private static Action<SpreadParams>? Under(Action<SpreadParams>? own)
    {
        if (System.Environment.GetEnvironmentVariable("FS_SPREAD_RULE") is not { Length: > 0 } name) return own;
        return p =>
        {
            Studies.GrassFireStudy.Rules[name]?.Invoke(p);
            own?.Invoke(p);
        };
    }

    public static Scenario Make(Terrain terrain, FuelMap fuel, Air? air = null, Action<SpreadParams>? @params = null, double seed = 2)
    {
        Air o = air ?? new Air();
        TerrainFeaturesExt features = TerrainFeaturesExt.ComputeTerrainFeatures(terrain, Analysis.TerrainDerived(terrain));
        SimOptions opts = SimOptions.Default();
        opts.FireCellSize = terrain.Grid.CellSize;
        opts.MountainPhenomena = o.Mountain;
        var model = new FireSpreadModel(terrain, fuel, features, opts, new Rng(seed), Under(@params));
        return new Scenario { Terrain = terrain, Features = features, Fuel = fuel, Model = model, Env = Environment(terrain.Grid, o, features) };
    }

    /// <summary>The lee-separation blend the atmosphere applies to the fire wind: U ← (1 − s)U + s·0.3·U_ridge·û_up.</summary>
    private static void LeeBlend(Scenario s, float[] baseU, float[] baseV)
    {
        float[] sep = s.Model.Aux().Sep;
        SpreadEnvironment env = s.Env;
        for (int k = 0; k < sep.Length; k++)
        {
            double w = sep[k];
            double ur = env.URidge[k];
            if (!(w > 0) || double.IsNaN(ur))
            {
                env.WindU[k] = baseU[k];
                env.WindV[k] = baseV[k];
                continue;
            }
            double gx = s.Terrain.Dzdx[k];
            double gy = s.Terrain.Dzdy[k];
            double gn = Math.Sqrt(gx * gx + gy * gy);
            double ux = gn > 0 ? gx / gn : 0;
            double uy = gn > 0 ? gy / gn : 0;
            env.WindU[k] = (float)((1 - w) * baseU[k] + w * 0.3 * ur * ux);
            env.WindV[k] = (float)((1 - w) * baseV[k] + w * 0.3 * ur * uy);
        }
    }

    /// <summary>Runs the model from its current time for <paramref name="duration"/> s; masks and minute tasks every 60 s.</summary>
    public static void Run(Scenario s, double duration, double dtA = 12, bool leeBlend = false, Action<double>? onStep = null)
    {
        FireSpreadModel model = s.Model;
        SpreadEnvironment env = s.Env;
        float[] baseU = [.. env.WindU];
        float[] baseV = [.. env.WindV];
        double t0 = model.Time;
        double nextMin = t0;
        model.RefreshMoistureCache(env);
        double t = t0;
        while (t < t0 + duration - 1e-9)
        {
            double dt = Math.Min(dtA, t0 + duration - t);
            env.Time = t;
            if (t >= nextMin)
            {
                model.RefreshMasks(env);
                if (leeBlend) LeeBlend(s, baseU, baseV);
            }
            model.Prepare(env);
            model.Step(dt, env);
            t += dt;
            env.Time = t;
            if (t >= nextMin)
            {
                model.MinuteTasks(env);
                nextMin += 60;
            }
            onStep?.Invoke(t);
        }
    }
}
