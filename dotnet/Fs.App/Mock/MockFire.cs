// A deliberately simple fire spread for the demo engine (NOT the simulation model). From src/ui/mockFire.ts.
using static Fs.App.Core.Units;

namespace Fs.App.Mock;

public sealed record Seed(double X, double Y, double Time);

public sealed record MockFireOptions(double Coupling, bool MountainPhenomena);

public sealed class MockFireResult
{
    public required float[] Arrival { get; init; }
    public required float[] Ros { get; init; }
    public required float[] SpreadDir { get; init; }
    public required float[] Intensity { get; init; }
    public required float[] FlameHeight { get; init; }
    public required byte[] Driver { get; init; }
    public required byte[] Phase { get; init; }
    /// <summary>6 per cell: base, wind, moisture, fuel, slope, terrain.</summary>
    public required float[] Factors { get; init; }
}

public sealed record SolveInput(
    Terrain Terrain, FuelMap Fuel, WeatherSeries Weather, double StartTime, double Horizon, IReadOnlyList<Seed> Seeds,
    IReadOnlyList<WindEdit> WindEdits, float[]? MoistureDelta, MockFireOptions Options);

public sealed record DirectionalRate(double Ros, SpreadFactors F, SpreadDriver Driver, double ThetaD);

public static class MockFire
{
    private const double H = 18_600;

    private static readonly double[] BaseRos = [0, 0, 0.06, 0.045, 0.028, 0.03, 0.014, 0.004, 0.035, 0.04, 0.03, 0.025, 0.008];

    private static readonly (int Di, int Dj)[] Stencil =
    [
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
        (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2),
    ];

    public static bool IsBurnable(FuelType t) => t != FuelType.NonFuel && t != FuelType.Water;

    public static double SlopeFactor(double thetaDeg)
    {
        var t = Clamp(thetaDeg, -35, 35);
        if (t >= 0) return Math.Exp(0.069 * t);
        var up = Math.Exp(0.069 * -t);
        return up / (2 * up - 1);
    }

    public static double WindFactor(double kmh) => 1 + 0.6 * Math.Pow(Math.Max(0, kmh) / 10, 2);

    public static double LengthBreadth(double kmh) => 1 + 0.0065 * Math.Pow(Math.Max(0, kmh), 1.5);

    public static double MoistureFactor(double m)
    {
        if (m >= 30) return 0;
        return Clamp(Math.Exp(-0.105 * (m - 8)), 0, 2.2) * (m > 22 ? (30 - m) / 8 : 1);
    }

    public static double FuelFactor(FuelMap fuel, int k) =>
        Clamp(0.2 * fuel.SurfaceHazard[k] + 0.1 * fuel.NearSurfaceHazard[k] + 0.08 * fuel.ElevatedHazard[k] - 0.02, 0.2, 2.2);

    public static double FineFuel(FuelMap fuel, int k) =>
        fuel.SurfaceLoad[k] + (double)fuel.NearSurfaceLoad[k] + 0.6 * fuel.ElevatedLoad[k] + 0.5 * fuel.BarkLoad[k];

    public static double CellMoisture(Terrain terrain, FuelMap fuel, int k, WeatherHour w, double hourLocal, double delta = 0)
    {
        var basis = DeadFuelMoisture(w.Temperature, w.RelativeHumidity, hourLocal, w.CloudCover ?? 0);
        double asp = terrain.AspectDeg[k];
        double slope = terrain.SlopeDeg[k];
        double adj = 0;
        if (double.IsFinite(asp) && slope > 5)
        {
            var northness = Math.Cos(asp * Deg);
            var day = hourLocal > 9 && hourLocal < 18 ? 1 : 0.3;
            adj -= northness * 1.6 * day * Math.Min(1, slope / 25);
        }

        if (terrain.Tpi[k] < -8) adj += Math.Min(4, -terrain.Tpi[k] / 12);
        adj += fuel.CanopyCover[k] * 1.5;
        if ((FuelType)fuel.Type[k] == FuelType.WetForest) adj += 4;
        if ((FuelType)fuel.Type[k] == FuelType.Rainforest) adj += 10;
        return Clamp(basis + adj + delta, 2, 40);
    }

    // deadFuelMoisture and moisturePeriod of src/ui/weatherCalc.ts.
    private static double DeadFuelMoisture(double tC, double rh, double localHour, double cloudCover)
    {
        if (localHour >= 12 && localHour < 17 && cloudCover < 50) return 2.76 + 0.124 * rh - 0.0187 * tC;
        if (localHour >= 7 && localHour < 19) return 3.6 + 0.169 * rh - 0.045 * tC;
        return 3.08 + 0.198 * rh - 0.0483 * tC;
    }

    /// <summary>Wind at a point and time including user wind edits (m/s, direction FROM).</summary>
    public static (double Speed, double Dir) WindAt(WeatherSeries weather, double startTime, IReadOnlyList<WindEdit> windEdits, double x, double y, double t)
    {
        var w = WeatherSeriesHelpers.WeatherAt(weather, startTime + t * 1000);
        var speed = w.WindSpeed10;
        var dir = w.WindDir10;
        foreach (var e in windEdits)
        {
            if (t < e.Time) continue;
            var d = double.Hypot(x - e.X, y - e.Y);
            if (d >= e.Radius) continue;
            var a = 1 - Math.Pow(d / e.Radius, 2);
            var (u0, v0) = WindToUV(speed, dir);
            var (u1, v1) = WindToUV(e.Speed, e.Dir);
            var (_, nd) = UvToWind(u0 + (u1 - u0) * a, v0 + (v1 - v0) * a);
            speed += (e.Speed - speed) * a;
            dir = nd;
        }

        return (speed, dir);
    }

    public static DirectionalRate DirectionalRos(SolveInput input, int k, double az, (double Speed, double Dir) wind, double moisture)
    {
        var (terrain, fuel, options) = (input.Terrain, input.Fuel, input.Options);
        var type = fuel.Type[k];
        var basis = type < BaseRos.Length ? BaseRos[type] : 0;
        var fM = MoistureFactor(moisture);
        var fF = FuelFactor(fuel, k);
        var kmh = MsToKmh(wind.Speed);
        var lb = LengthBreadth(kmh);
        var e = Math.Sqrt(Math.Max(0, 1 - 1 / (lb * lb)));
        var windTo = WrapDeg(wind.Dir + 180);
        var phi = AngleDiffDeg(az, windTo) * Deg;
        var fW = WindFactor(kmh) * (1 - e) / (1 - e * Math.Cos(phi));
        var s = terrain.Dzdx[k] * Math.Sin(az * Deg) + terrain.Dzdy[k] * Math.Cos(az * Deg);
        var thetaD = Math.Atan(s) * Rad;
        var fS = SlopeFactor(thetaD);
        double fT = 1;
        if (options.MountainPhenomena && thetaD > 24 && (terrain.Curvature[k] < 0 || terrain.Tpi[k] < -5)) fT = 1 + Math.Min(0.8, (thetaD - 24) / 12);
        if (options.Coupling > 0 && kmh > 20 && Math.Abs(phi) < 0.6) fT *= 1 + 0.2 * options.Coupling;
        var ros = basis * fM * fF * fW * fS * fT;
        var lw = Math.Log(Math.Max(1e-6, fW));
        var ls = Math.Log(Math.Max(1e-6, fS));
        var driver = fT > 1.3 && thetaD > 24 ? SpreadDriver.Eruptive
            : fW < 0.9 && fS < 1.1 ? SpreadDriver.Backing
            : lw > 0.4 && ls > 0.4 ? SpreadDriver.WindAndSlope
            : ls > lw && ls > 0.3 ? SpreadDriver.Slope
            : lw > 0.3 ? SpreadDriver.Wind
            : fM > 1.3 ? SpreadDriver.DryFuel
            : SpreadDriver.Fuel;
        return new DirectionalRate(ros, new SpreadFactors { Base = basis, Wind = fW, Moisture = fM, Fuel = fF, Slope = fS, Terrain = fT }, driver, thetaD);
    }

    /// <summary>Arrival times from the seeds up to the horizon: a time-dependent Dijkstra over 16 neighbours.</summary>
    public static MockFireResult SolveArrival(SolveInput input)
    {
        var (terrain, fuel) = (input.Terrain, input.Fuel);
        var g = terrain.Grid;
        int nx = g.Nx, ny = g.Ny, n = nx * ny;
        var cellSize = g.CellSize;
        var arrival = new float[n];
        Array.Fill(arrival, float.PositiveInfinity);
        var ros = new float[n];
        var spreadDir = new float[n];
        var intensity = new float[n];
        var flameHeight = new float[n];
        var driver = new byte[n];
        var phase = new byte[n];
        var factors = new float[n * 6];
        var done = new bool[n];
        var heap = new PriorityQueue<int, (double Time, long Order)>();
        long order = 0;
        void Push(double time, int k) => heap.Enqueue(k, (time, order++));

        var stencil = Stencil.Select(s => (s.Di, s.Dj, D: double.Hypot(s.Di, s.Dj) * cellSize, Az: WrapDeg(Math.Atan2(s.Di, s.Dj) * Rad))).ToArray();

        foreach (var s in input.Seeds)
        {
            var i = (int)JsRound((s.X - g.X0) / cellSize);
            var j = (int)JsRound((s.Y - g.Y0) / cellSize);
            if (i < 0 || j < 0 || i >= nx || j >= ny) continue;
            var k = j * nx + i;
            if (!IsBurnable((FuelType)fuel.Type[k])) continue;
            if (s.Time < arrival[k])
            {
                arrival[k] = (float)s.Time;
                Push(s.Time, k);
            }
        }

        var hourBucket = double.NaN;
        double hourLocal = 12;
        WeatherHour? wNow = null;
        while (heap.TryDequeue(out var cell, out var priority))
        {
            var t = priority.Time;
            var k = cell;
            if (done[k] || t > arrival[k]) continue;
            done[k] = true;
            if (t > input.Horizon) continue;
            var bucket = Math.Floor(t / 600);
            if (bucket != hourBucket)
            {
                hourBucket = bucket;
                wNow = WeatherSeriesHelpers.WeatherAt(input.Weather, input.StartTime + t * 1000);
                hourLocal = Format.LocalHour(input.StartTime + t * 1000, input.Weather.Timezone);
            }

            var i = k % nx;
            var j = k / nx;
            var x = g.X0 + i * cellSize;
            var y = g.Y0 + j * cellSize;
            var wind = WindAt(input.Weather, input.StartTime, input.WindEdits, x, y, t);
            var moisture = CellMoisture(terrain, fuel, k, wNow!, hourLocal, input.MoistureDelta?[k] ?? 0);
            var best = DirectionalRos(input, k, WrapDeg(wind.Dir + 180), wind, moisture);
            var bestAz = WrapDeg(wind.Dir + 180);
            var up = WrapDeg(Math.Atan2(terrain.Dzdx[k], terrain.Dzdy[k]) * Rad);
            if (terrain.SlopeDeg[k] > 3)
            {
                var u = DirectionalRos(input, k, up, wind, moisture);
                if (u.Ros > best.Ros) (best, bestAz) = (u, up);
            }

            ros[k] = (float)best.Ros;
            spreadDir[k] = (float)bestAz;
            driver[k] = (byte)best.Driver;
            var w = FineFuel(fuel, k) * 0.1;
            intensity[k] = (float)(H * w * best.Ros);
            flameHeight[k] = (float)(0.0775 * Math.Pow(intensity[k], 0.46));
            phase[k] = (byte)(intensity[k] > 10_000 ? 3 : intensity[k] > 2_000 ? 2 : 1);
            var f = best.F;
            new[] { (float)f.Base, (float)f.Wind, (float)f.Moisture, (float)f.Fuel, (float)f.Slope, (float)f.Terrain }.CopyTo(factors, k * 6);

            foreach (var s in stencil)
            {
                var ii = i + s.Di;
                var jj = j + s.Dj;
                if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                var kk = jj * nx + ii;
                if (done[kk] || !IsBurnable((FuelType)fuel.Type[kk])) continue;
                var r = DirectionalRos(input, k, s.Az, wind, moisture).Ros;
                if (r <= 1e-5) continue;
                var ta = t + s.D / r;
                if (ta < arrival[kk])
                {
                    arrival[kk] = (float)ta;
                    Push(ta, kk);
                }
            }
        }

        for (var k = 0; k < n; k++)
            if (arrival[k] > input.Horizon) arrival[k] = float.PositiveInfinity;
        return new MockFireResult { Arrival = arrival, Ros = ros, SpreadDir = spreadDir, Intensity = intensity, FlameHeight = flameHeight, Driver = driver, Phase = phase, Factors = factors };
    }
}
