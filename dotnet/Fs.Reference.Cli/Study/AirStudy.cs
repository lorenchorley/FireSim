using Fs.Reference.Coupled;
using Fs.Solver.Core;

namespace Fs.Reference.Cli.Study;

/// <summary>
/// DESIGN.md section 12: why the application draws in too much air in the case heath-calm. Each call is one change; the constants of the application come from the environment, in a copy of the
/// source that air.sh makes. In the product nothing reads the environment, so there this prints the case as it is.
/// </summary>
public static class AirStudy
{
    const double Wind = 1.948;   // mean 10 m wind of the reference without its fire (COMPARISON.md)
    static readonly double[] Heights = [15, 50, 100, 200, 300, 500, 800, 1200, 1800];

    static string Row(WindMap w) => string.Join(" | ", new[] { 300.0, 400 }.Select(r => { var a = w.Ring(r); return $"{a.Upwind:F3} {a.Side:F3} {a.Downwind:F3} {a.All:F3}"; }));

    /// <summary>The application: name of the change, tier, side of the site (m).</summary>
    public static void Application(string name, TierRequest tier, double extent)
    {
        var how = new AppSetup { Fuel = FuelType.Heath, Moisture = 8, Wind = Wind, Minutes = 7, WindFrom = 180, WindTo = 360, LastSize = 360, Extent = extent };
        var with = AppRun.Start(tier, 10, SlowStart.Off, true, how); var none = AppRun.Start(tier, 10, SlowStart.Off, false, how); var dark = AppRun.Start(tier, 10, SlowStart.Off, true, how with { Lit = false, Minutes = 6 });
        var g = with.Grid; int middle = Grid.CellAt(g, 0, 0);
        var made = new WindMap([.. with.MeanU.Zip(dark.MeanU, (a, b) => a - b)], [.. with.MeanV.Zip(dark.MeanV, (a, b) => a - b)], g.Nx, g.Ny, g.CellSize, g.X0, g.Y0);
        var s = with.Map.Shape(360); var o = none.Map.Shape(360);
        Console.WriteLine($"{name,-26} {tier,-8} shown {Row(with.Made)}  less never lit {Row(made)}  area {s.Hectares:F3} ({s.Hectares - o.Hectares:+0.000;-0.000}) head {s.Head:F1} ({s.Head - o.Head:+0.0;-0.0}) width {s.Width:F1}{(with.Whole && none.Whole ? "" : " CUT")}"
            + $"  never lit {dark.MeanU[middle]:F3} {dark.MeanV[middle]:F3}  up {with.Minutes.Skip(2).Take(4).Average(m => m.StrongestUpdraught):F1}  heat {with.Minutes.Skip(2).Take(4).Average(m => m.HeatMegawatt):F0}  {with.Seconds + none.Seconds + dark.Seconds:F0} s");
        if (tier == TierRequest.Fast) return;
        Console.WriteLine($"   air at 400 m, all sides, towards the fire, at {string.Join(" ", Heights)} m: " + string.Join(" ", Heights.Select(z => $"{Inflow(with, dark, z):F3}")));
        var d = with.Weather; Console.WriteLine($"   layers: evenly mixed up to {d.Inversion.MixedLayerTopAGL:F0} m, N2 {d.NSquared:E2} 1/s2, top of the plume {d.PlumeTopASL - 100:F0} m above the ground; wind up over the middle at minute 5 by level: "
            + string.Join(" ", with.Air.Where(x => Math.Abs(x.Time - 300) < 10).Take(1).SelectMany(x => Enumerable.Range(0, x.Air.Nz).Select(k => $"{x.Air.Levels[k]:F0}:{x.Air.W.Skip(k * x.Air.Grid.Nx * x.Air.Grid.Ny).Take(x.Air.Grid.Nx * x.Air.Grid.Ny).Max():F1}"))));
    }

    /// <summary>Mean flow (m/s, not brought to 10 m) towards the fire at 400 m and a height, minutes 3 to 6, less the run that was never lit.</summary>
    static double Inflow(AppRun with, AppRun dark, double height)
    {
        double sum = 0; int count = 0;
        foreach (var (run, sign) in new[] { (with, 1), (dark, -1) })
        {
            var air = run.Air.Where(a => a.Time > 170 && a.Time < 370).ToArray(); if (sign == 1) count = air.Length;
            foreach (var (_, a) in air)
            {
                int k = 0; while (k < a.Nz - 2 && a.Levels[k + 1] < height) k++;
                double part = Math.Clamp((height - a.Levels[k]) / (a.Levels[k + 1] - a.Levels[k]), 0, 1); int plane = a.Grid.Nx * a.Grid.Ny;
                for (int n = 0; n < 2; n++)
                {
                    double weight = n == 0 ? 1 - part : part; int at = (k + n) * plane;
                    sum += sign * weight / air.Length * new WindMap([.. a.U.Skip(at).Take(plane).Select(x => (double)x)], [.. a.V.Skip(at).Take(plane).Select(x => (double)x)], a.Grid.Nx, a.Grid.Ny, a.Grid.CellSize, a.Grid.X0, a.Grid.Y0).Ring(400).All;
                }
            }
        }
        return count > 0 ? sum : double.NaN;
    }

    /// <summary>The reference at its level 1 with one thing changed.</summary>
    public static void Reference(string name, Func<Case, Case> change)
    {
        var site = change(Cases.HeathCalm()); var run = new CoupledRun(site, site.First, site.First); var g = run.Air.Inner.G; int n = g.Nx * g.Ny, count = 0; double next = 180, most = 0;
        double x0 = site.First.InnerCell / 2 - site.InnerMargin - site.Centre.X, y0 = site.First.InnerCell / 2 - site.InnerMargin - site.Centre.Y;
        var sum = new double[Heights.Length]; double[] u = new double[n], v = new double[n], ub = new double[n], vb = new double[n];
        var each = new Every(() =>
        {
            if (run.Time <= next || run.Time > 360) return;
            next += 20; count++; most += run.Air.Inner.MaxSpeed().W;
            for (int h = 0; h < Heights.Length; h++)
            {
                run.Air.WindAt(Heights[h], u, v); run.AirWithoutFire.WindAt(Heights[h], ub, vb);
                sum[h] += new WindMap([.. u.Zip(ub, (a, b) => a - b)], [.. v.Zip(vb, (a, b) => a - b)], g.Nx, g.Ny, site.First.InnerCell, x0, y0).Ring(400).All;
            }
        });
        var r = run.Finish(each); var (mu, mv) = run.MeanMade(); var map = run.MapAt(360, 60); var s = map.Shape(360);
        Console.WriteLine($"reference, {name,-20} made {Row(new(mu, mv, g.Nx, g.Ny, site.First.InnerCell, x0, y0))}  area {s.Hectares:F3} head {s.Head:F1} width {s.Width:F1}  without fire {r.History.Average(h => h.Without):F3}  up {most / count:F1}  {r.Seconds:F0} s");
        Console.WriteLine($"   air at 400 m, all sides, towards the fire, at {string.Join(" ", Heights)} m: " + string.Join(" ", sum.Select(a => $"{a / count:F3}")));
        Console.WriteLine("   strongest wind up at the end by height: " + string.Join(" ", Enumerable.Range(0, g.Nz).Select(k => { double w = 0; for (int j = 0; j < g.Ny; j++) for (int i = 0; i < g.Nx; i++) w = Math.Max(w, run.Air.Inner.W(i, j, k)); return $"{g.CentreHeight(0, 0, k):F0}:{w:F1}"; })));
    }

    sealed class Every(Action look) : IProgress<double> { public void Report(double value) => look(); }
}
