using System.Diagnostics;
using Fs.Reference.Air;
using static Fs.Reference.Air.Physics;

namespace Fs.Reference.Checks;

/// <summary>The checks A1 to A11 of DESIGN.md section 7. Each returns its measured numbers, so that the tests and the command line show the same thing.</summary>
public static class AirChecks
{
    static CheckResult Done(string id, string title, Stopwatch w, params Measure[] m) => new(id, title, m, w.Elapsed.TotalSeconds);

    static double Order(double coarse, double fine) => Math.Log2(coarse / fine);

    static double Bell(double x, double h, double a) => h * a * a / (x * x + a * a);

    /// <summary>A1: a 45° hill in air equal to the sounding.</summary>
    public static CheckResult RestSteep(double seconds = 3600)
    {
        var clock = Stopwatch.StartNew();
        const int n = 80; const double dx = 50;
        // largest slope of the bell is 0.65·h/a
        double h = 500, a = 0.6495 * h;
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.StretchedLevels(40, 4000, 20), AirGrid.CubicDecay(3000), (i, j) => Bell((i + 0.5 - n / 2) * dx, h, a));
        var air = new AirSolver(grid, new LayeredSounding([0, 1000, 4000], [300, 303, 312]));
        air.Set(null, null);
        while (air.Time < seconds) air.Step(1);
        return Done("A1", "rest over a 45 degree hill", clock, new Measure("max |w| (m/s)", air.MaxSpeed().W, "< 1e-8", air.MaxSpeed().W < 1e-8));
    }

    /// <summary>3 K more between 300 and 500 m, with corners.</summary>
    public static readonly Sounding SharpInversion = new LayeredSounding([0, 300, 500, 4000], [300, 300.9, 304.5, 315]);

    /// <summary>The same 3 K spread smoothly around 400 m, as a hyperbolic tangent of scale 100 m, given every 5 m.</summary>
    public static readonly Sounding SmoothInversion = Smooth();

    static LayeredSounding Smooth()
    {
        double[] z = [.. Enumerable.Range(0, 801).Select(n => 5.0 * n)];
        return new(z, [.. z.Select(h => 300 + 0.003 * h + 1.5 * (1 + Math.Tanh((h - 400) / 100)))]);
    }

    /// <summary>Largest |w| ever in A2 for a cell size.</summary>
    public static double RestWithInversion(double dx, double seconds = 3600, AirOptions? options = null, Sounding? actual = null, Action<AirSolver>? look = null)
    {
        int n = (int)(10_000 / dx);
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(4000 / dx), 4000), AirGrid.CubicDecay(3000), (i, j) => Bell((i + 0.5) * dx - 5000, 300, 500));
        var air = new AirSolver(grid, new LayeredSounding([0, 4000], [300, 312]), options);
        air.SetResting(actual ?? SharpInversion);
        double dt = dx / 25, most = 0;
        while (air.Time < seconds - 1e-9) { air.Step(dt); most = Math.Max(most, air.MaxSpeed().W); look?.Invoke(air); }
        return most;
    }

    public static CheckResult RestInversion()
    {
        var clock = Stopwatch.StartNew();
        double c = RestWithInversion(50), f = RestWithInversion(25);
        return Done("A2", "rest with an inversion the subtracted state does not know", clock,
            new Measure("max |w| at 50 m (m/s)", c, "< 0.05", c < 0.05), new Measure("50 m over 25 m", c / f, ">= 3", c / f >= 3));
    }

    /// <summary>A2b: A2 with the smooth inversion, for the order of the pressure force without the corners.</summary>
    public static CheckResult RestSmoothInversion()
    {
        var clock = Stopwatch.StartNew();
        double c = RestWithInversion(50, 3600, null, SmoothInversion), f = RestWithInversion(25, 3600, null, SmoothInversion);
        return Done("A2b", "rest with a smooth inversion", clock, new Measure("max |w| at 50 m (m/s)", c, "< 0.05", c < 0.05), new Measure("50 m over 25 m", c / f, ">= 3", c / f >= 3));
    }

    /// <summary>18 K/km everywhere.</summary>
    public static readonly Sounding StrongStable = new LayeredSounding([0, 4000], [300, 372]);

    /// <summary>Exact rest over the hill of A2 with a bubble of 0.01 K beside it: root of the sum of the squared winds at the given times (m/s).</summary>
    public static double[] Disturbance(Sounding rest, double dx, double[] times)
    {
        int n = (int)(10_000 / dx);
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(4000 / dx), 4000), AirGrid.CubicDecay(3000), (i, j) => Bell((i + 0.5) * dx - 5000, 300, 500));
        var air = new AirSolver(grid, rest);
        air.Set((x, y, z) => { double r = Math.Sqrt(Sq((x - 5300) / 300) + Sq((z - 300) / 150)); return (rest.Theta(z) + (r < 1 ? 0.01 * Sq(Math.Cos(Math.PI * r / 2)) : 0), rest.Pressure(z)); }, null);
        return [.. times.Select(t =>
        {
            while (air.Time < t - 1e-9) air.Step(dx / 25);
            double e = 0;
            for (int k = 0; k < grid.Nz; k++) for (int i = 0; i < n; i++) e += Sq(air.U(i, 0, k)) + Sq(air.W(i, 0, k));
            return Math.Sqrt(e);
        })];
    }

    /// <summary>A12: does a small disturbance of exact rest grow over a hill, with 18 K/km and with the sharp inversion; 50 m cells, one hour.</summary>
    public static CheckResult Growth()
    {
        var clock = Stopwatch.StartNew();
        double[] a = Disturbance(StrongStable, 50, [300, 3600]), b = Disturbance(SharpInversion, 50, [300, 3600]);
        return Done("A12", "a disturbance of 0.01 K of exact rest over a hill", clock, new Measure("18 K/km: at 1 h over 5 min", a[1] / a[0], "< 2", a[1] / a[0] < 2),
            new Measure("sharp inversion", b[1] / b[0], "< 2", b[1] / b[0] < 2));
    }

    /// <summary>A small three-dimensional case with everything on: hill, bubble, wind, turbulence.</summary>
    public static AirSolver SmallCase(int threads, int steps, double dt = 1, AirOptions? options = null)
    {
        const int n = 32; const double dx = 100;
        var grid = new AirGrid(n, n, dx, dx, AirGrid.StretchedLevels(30, 3000, 40), AirGrid.CubicDecay(2500),
            (i, j) => { double x = ((i + n) % n + 0.5 - n / 2) * dx, y = ((j + n) % n + 0.5 - n / 2) * dx; return 200 * Math.Exp(-(x * x + 2 * y * y) / 250_000); });
        var air = new AirSolver(grid, new LayeredSounding([0, 3000], [300, 309]), (options ?? new AirOptions()) with { FilterLength = 100, MaxThreads = threads });
        air.Set((x, y, z) =>
        {
            double r = Math.Sqrt(Sq((x - 1300) / 400) + Sq((y - 1700) / 400) + Sq((z - 700) / 300));
            return (air.Base.Theta(z) + (r < 1 ? 2 * Sq(Math.Cos(Math.PI * r / 2)) : 0), air.Base.Pressure(z));
        }, (x, y, z) => (5, 2));
        for (int s = 0; s < steps; s++) air.Step(dt);
        return air;
    }

    static double Sq(double x) => x * x;

    public static CheckResult Mass(int steps = 1000)
    {
        var clock = Stopwatch.StartNew();
        var a = SmallCase(1, 0); var b = SmallCase(1, steps);
        var start = a.Mass(); var end = b.Mass();
        double change = Math.Abs(end.Departure - start.Departure) / start.Resting;
        double most = a.Snapshot()[3].Zip(b.Snapshot()[3]).Max(p => Math.Abs(p.First - p.Second));
        return Done("A3", $"mass over {steps} steps, bubble and wind over a hill", clock, new Measure("relative change", change, "< 1e-12", change < 1e-12),
            new Measure("largest change in one cell (kg/m³)", most, "reported", true), new Measure("departure at the start", start.Departure, "reported", true), new Measure("departure at the end", end.Departure, "reported", true));
    }

    /// <summary>Largest error of a uniform wind through a bent grid (A4), as a part of the wind.</summary>
    public static double UniformWind(double dx, double seconds = 600)
    {
        const double wind = 10, length = 4000, top = 4000;
        int n = (int)(length / dx);
        // the grid bends in the middle; ground and top are flat
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(top / dx), top), z => Sq(Math.Sin(Math.PI * z / top)), (i, j) => 100 * Math.Sin(2 * Math.PI * (i + 0.5) * dx / 2000));
        var air = new AirSolver(grid, new IsothermalSounding(290));
        air.Set(null, (x, y, z) => (wind, 0), level: true);
        double dt = dx / 100;
        while (air.Time < seconds - 1e-9) air.Step(dt);
        double e = air.MaxSpeed().W;
        for (int k = 0; k < grid.Nz; k++) for (int i = 0; i < n; i++) e = Math.Max(e, Math.Abs(air.U(i, 0, k) - wind));
        return e / wind;
    }

    public static CheckResult Uniform()
    {
        var clock = Stopwatch.StartNew();
        double c = UniformWind(100), f = UniformWind(50);
        return Done("A4", "uniform wind through a bent grid", clock, new Measure("error at 100 m, part of the wind", c, "< 0.01", c < 0.01),
            new Measure("order", Order(c, f), ">= 1.8", Order(c, f) >= 1.8));
    }

    /// <summary>Relative root-mean-square errors of w and theta' for A5.</summary>
    public static (double W, double Theta) ChannelError(double dx, double dz, double dt, double seconds = 1800, AirOptions? options = null)
    {
        const double length = 300_000, height = 10_000, t0 = 250, wind = 20, d = 5000, dT = 0.01;
        double xc = length / 2;
        int n = (int)(length / dx), nz = (int)(height / dz);
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels(nz, height), AirGrid.LinearDecay(height), (i, j) => 0);
        var sounding = new IsothermalSounding(t0);
        var air = new AirSolver(grid, sounding, options);
        double delta = G / (Rd * t0);
        air.Set((x, y, z) =>
        {
            double p = sounding.Pressure(z), t = t0 + dT * Math.Exp(delta * z / 2) * Math.Sin(Math.PI * z / height) * Math.Exp(-Sq((x - xc) / d));
            return (t * Math.Pow(P0 / p, Rd / Cp), p);
        }, (x, y, z) => (wind, 0));
        int steps = (int)Math.Round(seconds / dt);
        for (int s = 0; s < steps; s++) air.Step(dt);
        var exact = new ChannelWaves(length, height, t0, wind, d, xc, dT, seconds);
        double ew = 0, nw = 0, et = 0, nt = 0;
        for (int k = 0; k < nz; k++)
            for (int i = 0; i < n; i++)
            {
                double x = (i + 0.5) * dx, w = exact.W(x, grid.ZF[k]), t = exact.ThetaPrime(x, grid.ZC[k]);
                ew += Sq(air.W(i, 0, k) - w); nw += w * w; et += Sq(air.ThetaPrime(i, 0, k) - t); nt += t * t;
            }
        return (Math.Sqrt(ew / nw), Math.Sqrt(et / nt));
    }

    public static CheckResult Channel()
    {
        var clock = Stopwatch.StartNew();
        var a = ChannelError(1000, 500, 8); var b = ChannelError(500, 250, 4); var c = ChannelError(250, 125, 2);
        return Done("A5", "sound and gravity waves in a channel", clock,
            new Measure("error of w at 1000, 500, 250 m: first", a.W, "reported", true), new Measure("second", b.W, "reported", true), new Measure("third", c.W, "reported", true),
            new Measure("error of theta' at 250 m", c.Theta, "reported", true),
            new Measure("order of w", Order(b.W, c.W), ">= 1.8", Order(b.W, c.W) >= 1.8), new Measure("order of theta'", Order(b.Theta, c.Theta), ">= 1.8", Order(b.Theta, c.Theta) >= 1.8));
    }

    public sealed record Extremes(double UMin, double UMax, double WMin, double WMax, double ThetaMin, double ThetaMax);

    public static Extremes Range(AirSolver air)
    {
        var g = air.G; double[] r = [0, 0, 0, 0, 0, 0];
        for (int j = 0; j < g.Ny; j++) for (int k = 0; k < g.Nz; k++) for (int i = 0; i < g.Nx; i++)
        {
            double u = air.U(i, j, k), w = air.W(i, j, k), t = air.ThetaPrime(i, j, k);
            r[0] = Math.Min(r[0], u); r[1] = Math.Max(r[1], u); r[2] = Math.Min(r[2], w); r[3] = Math.Max(r[3], w); r[4] = Math.Min(r[4], t); r[5] = Math.Max(r[5], t);
        }
        return new(r[0], r[1], r[2], r[3], r[4], r[5]);
    }

    /// <summary>A6: the smooth bubble of 0.5 K, radius 250 m, centre 350 m up, in a box of 1 km. The walls are planes of symmetry, so periodic sides are the same.</summary>
    public static AirSolver WarmBubble(double dx, double dt, double seconds = 600, AirOptions? options = null, int small = 0)
    {
        int n = (int)Math.Round(1000 / dx);
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels(n, 1000), AirGrid.LinearDecay(1000), (i, j) => 0);
        var neutral = LayeredSounding.Neutral(300);
        var air = new AirSolver(grid, neutral, options);
        air.Set((x, y, z) => { double r = Math.Sqrt(Sq(x - 500) + Sq(z - 350)) / 250; return (300 + (r < 1 ? 0.25 * (1 + Math.Cos(Math.PI * r)) : 0), neutral.Pressure(z)); }, null);
        int steps = (int)Math.Round(seconds / dt);
        for (int s = 0; s < steps; s++) air.Step(dt, small);
        return air;
    }

    public static CheckResult Bubble(double dx = 5, double dt = 0.1)
    {
        var clock = Stopwatch.StartNew();
        var r = Range(WarmBubble(dx, dt));
        Measure M(string name, double value, double published) => new($"{name} (published {published})", value, "within 5 %", Math.Abs(value / published - 1) <= 0.05);
        return Done("A6", $"warm bubble, {dx} m cells, 600 s", clock, M("u max", r.UMax, 2.161), M("w min", r.WMin, -1.967), M("w max", r.WMax, 2.758), M("theta' max", r.ThetaMax, 0.5259));
    }

    /// <summary>A7: the cold bubble of Straka et al. 1993: 15 K colder in temperature, or in potential temperature as several later papers do. Returns the place on the ground where theta' = -1 K (m from the centre), and the coldest theta'.</summary>
    public static (double Front, double Coldest) ColdBubble(double dx, double dt, bool inTheta = false, AirOptions? options = null)
    {
        const double length = 51_200, top = 6400;
        int n = (int)(length / dx);
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(top / dx), top), AirGrid.LinearDecay(top), (i, j) => 0);
        var neutral = LayeredSounding.Neutral(300);
        var air = new AirSolver(grid, neutral, (options ?? new AirOptions()) with { ConstantViscosity = 75 });
        air.Set((x, y, z) =>
        {
            double r = Math.Sqrt(Sq((x - length / 2) / 4000) + Sq((z - 3000) / 2000));
            return (300 + (r < 1 ? -7.5 * (1 + Math.Cos(Math.PI * r)) / (inTheta ? 1 : neutral.Exner(z)) : 0), neutral.Pressure(z));
        }, null);
        int steps = (int)Math.Round(900 / dt);
        for (int s = 0; s < steps; s++) air.Step(dt);
        for (int i = n - 2; i > n / 2; i--)
        {
            double a = air.ThetaPrime(i, 0, 0), b = air.ThetaPrime(i + 1, 0, 0);
            if (a <= -1 && b > -1) return ((i + 0.5 + (-1 - a) / (b - a)) * dx - length / 2, Range(air).ThetaMin);
        }
        return (double.NaN, Range(air).ThetaMin);
    }

    public static CheckResult Density(double dx = 50, double dt = 0.5)
    {
        var clock = Stopwatch.StartNew();
        var (front, cold) = ColdBubble(dx, dt);
        return Done("A7", $"cold bubble, {dx} m cells, 900 s", clock, new Measure("front (m)", front, "14409 to 15027", front >= 14409 && front <= 15027), new Measure("theta' min (K)", cold, "reported", true));
    }

    /// <summary>A7b: the same with the 15 K in potential temperature, which moves less far. Published at 50 m with this start: 14629 to 14885 m.</summary>
    public static CheckResult DensityTheta(double dx = 50, double dt = 0.5)
    {
        var clock = Stopwatch.StartNew();
        var (front, cold) = ColdBubble(dx, dt, true);
        return Done("A7b", $"cold bubble, 15 K in potential temperature, {dx} m cells, 900 s", clock, new Measure("front (m)", front, "14629 to 14885", front >= 14629 && front <= 14885), new Measure("theta' min (K)", cold, "reported", true));
    }

    /// <summary>A8: relative root-mean-square error of w between 5 half widths before and 10 after the hill, up to 8 km.</summary>
    public static double HillError(double dx, double dz, double dt, double seconds = 3000, AirOptions? options = null)
    {
        const double length = 100_000, top = 25_000, a = 1000, h = 1, wind = 20, t0 = 250;
        int n = (int)(length / dx); double hill = 0.4 * length;
        var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(top / dz), top), AirGrid.LinearDecay(top), (i, j) =>
        {
            double x = (i + 0.5) * dx - hill, s = 0;
            for (int m = -3; m <= 3; m++) s += Bell(x + m * length, h, a);
            return s;
        });
        var air = new AirSolver(grid, new IsothermalSounding(t0), (options ?? new AirOptions()) with { DampingFrom = 12_500, DampingRate = 0.05 });
        air.Set(null, (x, y, z) => (wind, 0));
        int steps = (int)Math.Round(seconds / dt);
        for (int s = 0; s < steps; s++) air.Step(dt);
        var exact = new HillWaves(length, t0, wind, h, a);
        double e = 0, m2 = 0;
        for (int k = 1; k < grid.Nz && grid.ZF[k] <= 8000; k++)
            for (int i = 0; i < n; i++)
            {
                double x = (i + 0.5) * dx - hill;
                if (x < -5 * a || x > 10 * a) continue;
                double w = exact.W(x, grid.ZF[k]);
                e += Sq(air.W(i, 0, k) - w); m2 += w * w;
            }
        return Math.Sqrt(e / m2);
    }

    public static CheckResult Hill(bool fine)
    {
        var clock = Stopwatch.StartNew();
        double c = HillError(250, 250, 4);
        var m = new List<Measure> { new("relative error of w, 4 cells in the half width", c, "<= 0.10", c <= 0.10) };
        if (fine) { double f = HillError(125, 125, 2); m.Add(new("8 cells", f, "<= 0.05", f <= 0.05)); m.Add(new("order", Order(c, f), "reported", true)); }
        return Done("A8", "wind over a low hill", clock, [.. m]);
    }

    /// <summary>A9: the same two-dimensional case along x and along y; largest difference of w and theta over the largest w and theta'.</summary>
    public static CheckResult Turned()
    {
        var clock = Stopwatch.StartNew();
        const int n = 64, steps = 100; const double dx = 100;
        AirSolver Run(bool alongX)
        {
            double Terrain(int i, int j) { int c = alongX ? i : j; return 250 * Math.Exp(-Sq((((c + n) % n) + 0.5 - n / 2) * dx / 600)); }
            var grid = new AirGrid(alongX ? n : 1, alongX ? 1 : n, dx, dx, AirGrid.StretchedLevels(30, 3000, 40), AirGrid.CubicDecay(2500), Terrain);
            var air = new AirSolver(grid, new LayeredSounding([0, 3000], [300, 309]), new AirOptions { FilterLength = 100 });
            air.Set((x, y, z) =>
            {
                double r = Math.Sqrt(Sq(((alongX ? x : y) - 2200) / 600) + Sq((z - 800) / 400));
                return (air.Base.Theta(z) + (r < 1 ? 2 * Sq(Math.Cos(Math.PI * r / 2)) : 0), air.Base.Pressure(z));
            }, (x, y, z) => alongX ? (6, 0) : (0, 6));
            for (int s = 0; s < steps; s++) air.Step(1, 6);
            return air;
        }
        var a = Run(true); var b = Run(false);
        double dw = 0, mw = 0, dt = 0, mt = 0;
        for (int k = 0; k < a.G.Nz; k++) for (int i = 0; i < n; i++)
        {
            dw = Math.Max(dw, Math.Abs(a.W(i, 0, k) - b.W(0, i, k))); mw = Math.Max(mw, Math.Abs(a.W(i, 0, k)));
            dt = Math.Max(dt, Math.Abs(a.Theta(i, 0, k) - b.Theta(0, i, k))); mt = Math.Max(mt, Math.Abs(a.ThetaPrime(i, 0, k)));
        }
        return Done("A9", "the same case along x and along y", clock, new Measure("w", dw / mw, "< 1e-9", dw / mw < 1e-9), new Measure("theta", dt / mt, "< 1e-9", dt / mt < 1e-9));
    }

    public static CheckResult Threads()
    {
        var clock = Stopwatch.StartNew();
        var a = SmallCase(1, 30).Snapshot(); var b = SmallCase(6, 30).Snapshot();
        long differ = 0;
        for (int f = 0; f < a.Length; f++) for (int n = 0; n < a[f].Length; n++) if (BitConverter.DoubleToInt64Bits(a[f][n]) != BitConverter.DoubleToInt64Bits(b[f][n])) differ++;
        return Done("A10", "1 and 6 threads", clock, new Measure("values that differ", differ, "0", differ == 0));
    }

    /// <summary>Order of the steps alone on a fixed grid, from the differences between dt, dt/2 and dt/4, with the same number of small steps in each.</summary>
    public static (double W, double Theta) OrderOfSteps(double dt, double seconds, AirOptions? options, int small = 24)
    {
        AirSolver Run(double d) => WarmBubble(20, d, seconds, options, small);
        var a = Run(dt); var b = Run(dt / 2); var c = Run(dt / 4);
        (double W, double T) Diff(AirSolver p, AirSolver q)
        {
            double w = 0, t = 0;
            for (int k = 0; k < p.G.Nz; k++) for (int i = 0; i < p.G.Nx; i++) { w += Sq(p.W(i, 0, k) - q.W(i, 0, k)); t += Sq(p.Theta(i, 0, k) - q.Theta(i, 0, k)); }
            return (Math.Sqrt(w), Math.Sqrt(t));
        }
        var d1 = Diff(a, b); var d2 = Diff(b, c);
        return (Order(d1.W, d2.W), Order(d1.T, d2.T));
    }

    public static CheckResult StepOrder()
    {
        var clock = Stopwatch.StartNew();
        var (w, t) = OrderOfSteps(0.8, 200, null); var (w4, t4) = OrderOfSteps(0.4, 200, null);
        return Done("A11", "order of the steps alone", clock, new Measure("w", w, ">= 1.8", w >= 1.8), new Measure("theta", t, ">= 1.8", t >= 1.8),
            new Measure("w from half the step", w4, "reported", true), new Measure("theta from half the step", t4, "reported", true));
    }
}
