using System.Diagnostics;
using Fs.Reference.Fire;

namespace Fs.Reference.Checks;

/// <summary>The checks F1 to F7 of DESIGN.md section 7: the front against exact answers.</summary>
public static class FireChecks
{
    /// <summary>Errors of one run: arrival time (mean and largest, s, over cells reached during the run), area (part of the exact one).</summary>
    public sealed record Errors(double Mean, double Largest, double Area, double MeanArrival, FrontSolver Front);

    static double Order(double coarse, double fine) => Math.Log2(coarse / fine);
    static CheckResult Done(string id, string title, Stopwatch w, params Measure[] m) => new(id, title, m, w.Elapsed.TotalSeconds);

    /// <summary>Compare with exact arrival times, for cells whose exact time lies between the two given ones. A cell the front did not reach counts with the last time.</summary>
    static Errors Compare(FrontSolver f, Func<double, double, double> exact, double from, double to, double area)
    {
        double sum = 0, most = 0, mean = 0; int n = 0;
        for (int j = 0; j < f.Ny; j++)
            for (int i = 0; i < f.Nx; i++)
            {
                double t = exact(f.X(i), f.Y(j));
                if (!(t > from && t < to)) continue;
                double e = Math.Abs(Math.Min(f.Arrival(i, j), f.Time) - t);
                sum += e; mean += t; most = Math.Max(most, e); n++;
            }
        return new(sum / n, most, area > 0 ? Math.Abs(f.Area() / area - 1) : double.NaN, mean / n, f);
    }

    /// <summary>F1: a circle of 50 m that grows at 0.5 m/s to 300 m. The centre is off the lattice points.</summary>
    public static Errors Circle(double h, FrontOptions? options = null)
    {
        const double r0 = 50, rate = 0.5, end = 500, x0 = 3.1, y0 = -1.7;
        int n = (int)(800 / h);
        var f = new FrontSolver(n, n, h, -400, -400, options);
        double R(double x, double y) => Math.Sqrt((x - x0) * (x - x0) + (y - y0) * (y - y0));
        f.Ignite((x, y) => R(x, y) - r0);
        f.AdvanceTo(end, new SpeedFunction((x, y, t) => Speed.Circle(rate), true));
        double r = r0 + rate * end;
        return Compare(f, (x, y) => (R(x, y) - r0) / rate, 0, end - 1, Math.PI * r * r);
    }

    static (double Flank, double Back) Shape(double head, double lb)
    {
        double cc = Math.Sqrt(1 - 1 / (lb * lb)), back = head * (1 - cc) / (1 + cc);
        return (0.5 * (head + back) / lb, back);
    }

    /// <summary>Time at which the ellipse that starts from a point at time 0 passes a place.</summary>
    static double Passage(in Speed s, double x, double y)
    {
        // (x - cT)ᵀ N (x - cT) = T², N = inverse of M
        double det = s.Mxx * s.Myy - s.Mxy * s.Mxy, nxx = s.Myy / det, nxy = -s.Mxy / det, nyy = s.Mxx / det;
        double a = 1 - (nxx * s.Cx * s.Cx + 2 * nxy * s.Cx * s.Cy + nyy * s.Cy * s.Cy);
        double b = nxx * x * s.Cx + nxy * (x * s.Cy + y * s.Cx) + nyy * y * s.Cy, c = nxx * x * x + 2 * nxy * x * y + nyy * y * y;
        // a T² + 2 b T - c = 0; the centre moves slower than the front, so a > 0
        return (-b + Math.Sqrt(b * b + a * c)) / a;
    }

    static Speed Sloped(double head, double lb, double headDeg, double slopeDeg, double upDeg)
    {
        var (flank, back) = Shape(head, lb);
        double g = Math.Tan(slopeDeg * Math.PI / 180), a = headDeg * Math.PI / 180, u = upDeg * Math.PI / 180;
        return Speed.Ellipse(head, flank, back, Math.Cos(a), Math.Sin(a), g * Math.Cos(u), g * Math.Sin(u));
    }

    /// <summary>F2: an ellipse, length to breadth 3, head 1 m/s, on a slope of 20 degrees whose uphill side is 30 degrees away from the head.</summary>
    public static Errors SlopeEllipse(double h, FrontOptions? options = null)
    {
        const double start = 200, end = 800;
        var s = Sloped(1, 3, 47, 20, 17);
        var f = new FrontSolver((int)(960 / h), (int)(960 / h), h, -200, -200, options);
        double k = Math.Sqrt(Math.Sqrt(s.Mxx * s.Myy - s.Mxy * s.Mxy));
        f.Ignite((x, y) => k * (Passage(s, x, y) - start));
        f.AdvanceTo(end - start, new SpeedFunction((x, y, t) => s, true));
        double area = Math.PI * Math.Sqrt(s.Mxx * s.Myy - s.Mxy * s.Mxy) * end * end;
        return Compare(f, (x, y) => Passage(s, x, y) - start, 0, end - start - 1, area);
    }

    /// <summary>F3: the wind turns by 90 degrees half way. The exact front is the sum of the two ellipses; its area comes from the sum of their support functions.</summary>
    public static (double AreaError, FrontSolver Front) TurningWind(double h, FrontOptions? options = null)
    {
        const double start = 200, turn = 300, end = 600;
        var a = Sloped(1, 3, 20, 0, 0); var b = Sloped(1, 3, 110, 0, 0);
        var f = new FrontSolver((int)(800 / h), (int)(800 / h), h, -200, -150, options);
        double k = Math.Sqrt(Math.Sqrt(a.Mxx * a.Myy - a.Mxy * a.Mxy));
        f.Ignite((x, y) => k * (Passage(a, x, y) - start));
        f.AdvanceTo(turn, new SpeedFunction((x, y, t) => a, true));
        f.AdvanceTo(end, new SpeedFunction((x, y, t) => b, true));
        double H(double q) => a.Along(Math.Cos(q), Math.Sin(q)) * (start + turn) + b.Along(Math.Cos(q), Math.Sin(q)) * (end - turn);
        // area = half the integral of H² - H'²; the trapezium rule on a full turn
        const int n = 20_000; double area = 0, d = 2 * Math.PI / n;
        for (int i = 0; i < n; i++) { double q = i * d, v = H(q), s = (H(q + 0.5 * d) - H(q - 0.5 * d)) / d; area += 0.5 * (v * v - s * s) * d; }
        return (Math.Abs(f.Area() / area - 1), f);
    }

    /// <summary>F4: speed 0.5·(1 + x/400) m/s from a point: T = arccosh(1 + a²d²/(2 v v0))/a, a = dv/dx.</summary>
    public static Errors GrowingSpeed(double h, FrontOptions? options = null)
    {
        const double v0 = 0.5, a = v0 / 400, start = 120, end = 600;
        double V(double x) => v0 + a * x;
        double T(double x, double y) => Math.Acosh(1 + a * a * (x * x + y * y) / (2 * v0 * V(x))) / a;
        var f = new FrontSolver((int)(800 / h), (int)(800 / h), h, -300, -400, options);
        f.Ignite((x, y) => v0 * (T(x, y) - start));
        f.AdvanceTo(end - start, new SpeedFunction((x, y, t) => Speed.Circle(V(x)), true));
        // the front is a circle: from the two places on the x axis reached at that time
        double c = Math.Cosh(a * end), s = Math.Sinh(a * end), r = v0 / a * s;
        return Compare(f, (x, y) => T(x, y) - start, 0, end - start - 1, Math.PI * r * r);
    }

    /// <summary>F5: two circles of 50 m, 210 m apart, grow at 0.5 m/s and merge.</summary>
    public static Errors Merge(double h, FrontOptions? options = null)
    {
        const double r0 = 50, rate = 0.5, half = 105, end = 300;
        var f = new FrontSolver((int)(800 / h), (int)(600 / h), h, -400, -300, options);
        double D(double x, double y) => Math.Sqrt((Math.Abs(x) - half) * (Math.Abs(x) - half) + y * y);
        f.Ignite((x, y) => D(x, y) - r0);
        f.AdvanceTo(end, new SpeedFunction((x, y, t) => Speed.Circle(rate), true));
        double r = r0 + rate * end, lens = 2 * (r * r * Math.Acos(half / r) - half * Math.Sqrt(r * r - half * half));
        return Compare(f, (x, y) => (D(x, y) - r0) / rate, 0, end - 1, 2 * Math.PI * r * r - lens);
    }

    /// <summary>F6: a straight front along two fuels side by side, 1 and 0.2 m/s. Behind the fast one the slow one burns from the side, at the angle of refraction.</summary>
    public static Errors TwoFuels(double h, FrontOptions? options = null)
    {
        const double fast = 1, slow = 0.2, length = 600, first = 40, end = 600;
        double slant = Math.Sqrt(1 / (slow * slow) - 1 / (fast * fast));
        double T(double x, double y) => y > 0 ? x / fast : Math.Min(x / slow, x / fast - y * slant);
        var f = new FrontSolver((int)((length + first) / h), (int)(400 / h), h, -first, -200, options);
        f.Ignite((x, y) => x);
        f.AdvanceTo(end, new SpeedFunction((x, y, t) => Speed.Circle(y > 0 ? fast : slow), true));
        return Compare(f, T, 0, end - 1, 0);
    }

    static Measure Reported(string name, double v) => new(name, v, "reported", true);
    static Measure Below(string name, double v, double mark) => new(name, v, $"< {mark}", v < mark);
    static Measure AtLeast(string name, double v, double mark) => new(name, v, $">= {mark}", v >= mark);

    static CheckResult Three(string id, string title, Func<double, FrontOptions?, Errors> run, double order, Func<Errors, Errors, Errors, Measure> main)
    {
        var clock = Stopwatch.StartNew();
        var a = run(10, null); var b = run(5, null); var c = run(2.5, null);
        return Done(id, title, clock, main(a, b, c),
            Reported("mean arrival error at 10 m (s)", a.Mean), Reported("at 5 m", b.Mean), Reported("at 2.5 m", c.Mean), Reported("largest at 2.5 m", c.Largest),
            Reported("area error at 10 m", a.Area), Reported("at 5 m", b.Area), Reported("at 2.5 m", c.Area),
            Reported("steps at 2.5 m", c.Front.Steps), Reported("points not found at 2.5 m", c.Front.AllFallbacks), Reported("order from 10 to 5 m", Order(a.Mean, b.Mean)), AtLeast("order from 5 to 2.5 m", Order(b.Mean, c.Mean), order));
    }

    public static CheckResult F1() => Three("F1", "circle, constant speed", Circle, 2.5, (a, b, c) => Below("area error at 10 m", a.Area, 0.001));
    public static CheckResult F2() => Three("F2", "ellipse on a slope", SlopeEllipse, 2, (a, b, c) => Below("area error at 5 m", b.Area, 0.005));

    public static CheckResult F3()
    {
        var clock = Stopwatch.StartNew();
        var a = TurningWind(10); var b = TurningWind(5); var c = TurningWind(2.5);
        return Done("F3", "wind that turns by 90 degrees", clock, Reported("area error at 10 m", a.AreaError), Below("area error at 5 m", b.AreaError, 0.005), Reported("at 2.5 m", c.AreaError));
    }

    public static CheckResult F4() => Three("F4", "speed that grows with x", GrowingSpeed, 2, (a, b, c) => Reported("area error at 5 m", b.Area));
    public static CheckResult F5() => Three("F5", "two circles merge", Merge, 0.9, (a, b, c) => Below("area error at 5 m", b.Area, 0.005));
    public static CheckResult F6() => Three("F6", "fast fuel beside slow fuel", TwoFuels, 0.8, (a, b, c) => Below("mean arrival error at 5 m, part of the mean arrival", b.Mean / b.MeanArrival, 0.01));

    public static CheckResult F7()
    {
        var clock = Stopwatch.StartNew();
        var a = SlopeEllipse(5, new FrontOptions { MaxThreads = 1 }).Front; var b = SlopeEllipse(5, new FrontOptions { MaxThreads = 6 }).Front;
        long differ = 0;
        for (int j = 0; j < a.Ny; j++) for (int i = 0; i < a.Nx; i++)
            if (BitConverter.DoubleToInt64Bits(a.Arrival(i, j)) != BitConverter.DoubleToInt64Bits(b.Arrival(i, j)) || BitConverter.DoubleToInt64Bits(a.Phi(i, j)) != BitConverter.DoubleToInt64Bits(b.Phi(i, j))) differ++;
        return Done("F7", "1 and 6 threads", clock, new Measure("values that differ", differ, "0", differ == 0));
    }
}
