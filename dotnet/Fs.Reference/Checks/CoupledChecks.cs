using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Coupled;

namespace Fs.Reference.Checks;

/// <summary>The checks C1 to C6 of DESIGN.md section 7: open sides, the inner box, heat, restart, steps of the coupling.</summary>
public static class CoupledChecks
{
    static CheckResult Done(string id, string title, Stopwatch w, params Measure[] m) => new(id, title, m, w.Elapsed.TotalSeconds);
    static double Sq(double x) => x * x;

    /// <summary>C1: the hill of the made-up case, no wind.</summary>
    public static CheckResult C1()
    {
        var clock = Stopwatch.StartNew();
        var c = Cases.GrassFire(true) with { Wind = _ => (0, 0) };
        var air = new AirBoxes(c, Cases.FirstLevel, new AirGround(c), 100, Environment.ProcessorCount);
        while (air.Outer.Time < 600 - 1e-9) air.Step();
        double o = air.Outer.MaxSpeed().W, i = air.Inner.MaxSpeed().W;
        return Done("C1", "rest with open sides and an inner box", clock, new Measure("outer box, max |w| (m/s)", o, "< 1e-8", o < 1e-8), new Measure("inner box", i, "< 1e-8", i < 1e-8));
    }

    /// <summary>C2: an even wind across both, flat ground, one row.</summary>
    public static CheckResult C2()
    {
        var clock = Stopwatch.StartNew();
        const double wind = 10; double[] levels = AirGrid.StretchedLevels(20, 2000, 40);
        AirSolver Make(int n, double cell) { var a = new AirSolver(new AirGrid(n, 1, cell, cell, levels, AirGrid.CubicDecay(1500), (_, _) => 0), new LayeredSounding([0, 2000], [300, 306])); a.Set(null, (_, _, _) => (wind, 0)); return a; }
        var outer = Make(60, 100); var inner = Make(60, 50);
        outer.HoldSides(); inner.StartFrom(outer, 15, 0);
        for (int s = 0; s < 600; s++) StepBoth(outer, inner, 15, 1);
        double Error(AirSolver a)
        {
            double e = a.MaxSpeed().W;
            for (int k = 0; k < a.G.Nz; k++) for (int i = 0; i < a.G.Nx; i++) e = Math.Max(e, Math.Abs(a.U(i, 0, k) - wind));
            return e / wind;
        }
        double o = Error(outer), n = Error(inner);
        return Done("C2", "even wind with open sides and an inner box", clock, new Measure("outer box", o, "< 1e-8", o < 1e-8), new Measure("inner box", n, "< 1e-8", n < 1e-8));
    }

    static void StepBoth(AirSolver outer, AirSolver inner, int i0, double dt)
    {
        var a = inner.StripFrom(outer, i0, 0);
        outer.Step(dt);
        inner.SetSides(a, inner.StripFrom(outer, i0, 0));
        inner.Step(dt / 2); inner.Step(dt / 2);
        inner.GiveBack(outer, i0, 0);
    }

    /// <summary>C3: a bubble of 2 K and 1 km radius in a box of 12.8 by 6.4 km; the inner box is the middle half.</summary>
    public static CheckResult C3()
    {
        var clock = Stopwatch.StartNew();
        const double cell = 160, length = 12_800, top = 6400, dt = 2; const int steps = 300, i0 = 20;
        var neutral = LayeredSounding.Neutral(300);
        AirSolver Make(double dx, double from, double wide)
        {
            var a = new AirSolver(new AirGrid((int)Math.Round(wide / dx), 1, dx, dx, AirGrid.EvenLevels(80, top), AirGrid.LinearDecay(top), (_, _) => 0), neutral);
            a.Set((x, y, z) => { double r = Math.Sqrt(Sq(x + from - length / 2) + Sq(z - 2000)) / 1000; return (300 + (r < 1 ? 1 + Math.Cos(Math.PI * r) : 0), neutral.Pressure(z)); }, null);
            return a;
        }
        var big = Make(cell, 0, length); var small = Make(cell / 2, 0, length); var outer = Make(cell, 0, length); var inner = Make(cell / 2, i0 * cell, length / 2);
        var side = inner.StripFrom(outer, i0, 0); inner.SetSides(side, side);
        for (int s = 0; s < steps; s++) { big.Step(dt); small.Step(dt / 2); small.Step(dt / 2); StepBoth(outer, inner, i0, dt); }
        double nested = 0, coarse = 0, size = 0; int n = 0;
        for (int k = 1; k < small.G.Nz; k++)
            for (int i = 16; i < inner.G.Nx - 16; i++)
            {
                double w = small.W(i + 2 * i0, 0, k); int b = (i + 2 * i0) / 2; double p = i % 2 == 0 ? 0.75 : 0.25;
                double c = i % 2 == 0 ? 0.25 * big.W(b - 1, 0, k) + p * big.W(b, 0, k) : 0.75 * big.W(b, 0, k) + p * big.W(b + 1, 0, k);
                nested += Sq(inner.W(i, 0, k) - w); coarse += Sq(c - w); size += w * w; n++;
            }
        double rn = Math.Sqrt(nested / size), rc = Math.Sqrt(coarse / size);
        return Done("C3", "warm bubble in an inner box", clock, new Measure("difference with the inner box, over that with big cells", rn / rc, "<= 0.5", rn / rc <= 0.5),
            new Measure("difference with the inner box (part of w)", rn, "reported", true), new Measure("with big cells", rc, "reported", true));
    }

    /// <summary>C4: a square of grass of 200 m that burns out. (With 360 s, the first setting, 2.2 % of the heat was still to come at the end.)</summary>
    public static CheckResult C4()
    {
        var clock = Stopwatch.StartNew();
        var grass = Cases.Grass(8);
        var c = Cases.GrassFire(false) with { SpinUp = 40, Duration = 900, Fuel = (x, y) => x is > 260 and < 460 && y is > 500 and < 700 ? grass : null };
        var run = new CoupledRun(c, Cases.FirstLevel, Cases.FirstLevel);
        run.Finish();
        double time = run.HeatGiven / run.HeatOfReachedCells - 1;
        // what enters now, against the power that was asked for: a made-up power on every column of the inner box
        var g = run.Air.Inner.G; var power = new double[g.Nx * g.Ny]; double sum = 0;
        for (int n = 0; n < power.Length; n++) { power[n] = 1000 + n % 7; sum += power[n] * g.Dx * g.Dy; }
        run.Air.Heat(power, 50);
        double o = Math.Abs(AirBoxes.HeatEntering(run.Air.Outer) / sum - 1), i = Math.Abs(AirBoxes.HeatEntering(run.Air.Inner) / sum - 1);
        return Done("C4", "heat of the fire", clock, new Measure("outer box", o, "< 1e-12", o < 1e-12), new Measure("inner box", i, "< 1e-12", i < 1e-12), new Measure("over the whole burn", time, "within 1 %", Math.Abs(time) < 0.01),
            new Measure("part still to come at the end", run.HeatToCome / run.HeatOfReachedCells, "reported", true), new Measure("heat (GJ)", run.HeatGiven / 1e9, "reported", true));
    }

    /// <summary>C5: stopped twice, during the spin-up and during the fire.</summary>
    public static CheckResult C5()
    {
        var clock = Stopwatch.StartNew();
        var c = Cases.GrassFire(true, 1) with { SpinUp = 40 };
        var whole = new CoupledRun(c, Cases.FirstLevel, Cases.FirstLevel); var a = whole.Finish();
        string file = Path.GetTempFileName();
        try
        {
            foreach (double at in new[] { 0.2, 0.7 })
            {
                using var stop = new CancellationTokenSource();
                var part = new CoupledRun(c, Cases.FirstLevel, Cases.FirstLevel);
                if (new FileInfo(file).Length > 0) part.Load(file);
                try { part.Finish(new StopAt(at, stop), null, stop.Token); } catch (OperationCanceledException) { }
                part.Save(file);
            }
            var last = new CoupledRun(c, Cases.FirstLevel, Cases.FirstLevel); last.Load(file);
            var b = last.Finish();
            long differ = 0;
            void Compare(double[] x, double[] y) { for (int n = 0; n < x.Length; n++) if (BitConverter.DoubleToInt64Bits(x[n]) != BitConverter.DoubleToInt64Bits(y[n])) differ++; }
            Compare(a.Arrival, b.Arrival); Compare(a.MeanU, b.MeanU);
            foreach (var (x, y) in whole.Air.Inner.Snapshot().Zip(last.Air.Inner.Snapshot())) Compare(x, y);
            return Done("C5", "stop, save, load, go on", clock, new Measure("values that differ", differ, "0", differ == 0), new Measure("cells reached", a.Arrival.Count(double.IsFinite), "reported", true));
        }
        finally { File.Delete(file); }
    }

    sealed class StopAt(double part, CancellationTokenSource stop) : IProgress<double> { public void Report(double value) { if (value >= part) stop.Cancel(); } }

    /// <summary>C6 as written first: 4, 2, 1 s.</summary>
    public static CheckResult C6() => Coupling("C6", 4);

    /// <summary>C6b: the same from the step that the runs use.</summary>
    public static CheckResult C6b() => Coupling("C6b", 2);

    static CheckResult Coupling(string id, double first)
    {
        var clock = Stopwatch.StartNew();
        var c = Cases.GrassFire(false, 4) with { SpinUp = 120 };
        LevelResult Run(double step) { var l = Cases.FirstLevel with { Step = step }; return new CoupledRun(c, l, l).Finish(); }
        var all = Series.Combine(c, [Run(first), Run(first / 2), Run(first / 4)]);
        return Done(id, $"steps of the coupling from {first} s", clock, new Measure("order of the arrival time", all.Arrival.Order, ">= 1.5", all.Arrival.Order >= 1.5),
            new Measure("mean change, first to second step (s)", all.Arrival.MeanChangeCoarseToMiddle, "reported", true), new Measure("second to third", all.Arrival.MeanChangeMiddleToFine, "reported", true), new Measure("cells", all.Arrival.Cells, "reported", true));
    }
}
