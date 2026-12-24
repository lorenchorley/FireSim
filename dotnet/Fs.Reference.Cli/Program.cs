using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Checks;
using Fs.Reference.Fire;

// Command line of the reference simulation.
//   check [name ...]     the checks of DESIGN.md section 7 (all when no name is given); exit code 1 when one fails
//   filters rate ...     errors and stability for several strengths of the filters of DESIGN.md 2.4
//   steps                order of the steps with and without the filters of DESIGN.md 2.4
//   speed [cells] [threads ...]   time of one cell and one step of the air, for the cost table
var checks = new (string Id, Func<CheckResult> Run)[]
{
    ("A1", () => AirChecks.RestSteep()), ("A2", AirChecks.RestInversion), ("A3", () => AirChecks.Mass()), ("A4", AirChecks.Uniform), ("A5", AirChecks.Channel),
    ("A6", () => AirChecks.Bubble()), ("A7", () => AirChecks.Density()), ("A7b", () => AirChecks.DensityTheta()), ("A8", () => AirChecks.Hill(true)), ("A9", AirChecks.Turned), ("A10", AirChecks.Threads), ("A11", AirChecks.StepOrder),
    ("F1", FireChecks.F1), ("F2", FireChecks.F2), ("F3", FireChecks.F3), ("F4", FireChecks.F4), ("F5", FireChecks.F5), ("F6", FireChecks.F6), ("F7", FireChecks.F7),
};

if (args.Length > 0 && args[0] == "check")
{
    var names = args.Skip(1).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var unknown = names.Where(n => !checks.Any(c => c.Id.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
    if (unknown.Count > 0) { Console.Error.WriteLine("no such check: " + string.Join(", ", unknown)); return 2; }
    bool ok = true;
    // the two-dimensional checks use one thread each: several run at once inside this process, never more than the processors it was given
    var gate = new object();
    Parallel.ForEach(checks.Where(c => names.Count == 0 || names.Contains(c.Id)), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
    {
        var r = c.Run();
        lock (gate) { ok &= r.Pass; Console.WriteLine(r); }
    });
    return ok ? 0 : 1;
}
if (args.Length > 0 && args[0] == "speed")
{
    int n = args.Length > 1 ? int.Parse(args[1]) : 96;
    foreach (int threads in args.Length > 2 ? args.Skip(2).Select(int.Parse) : [1, 2, 4, 6])
    {
        var grid = new AirGrid(n, n, 50, 50, AirGrid.StretchedLevels(64, 5000, 10), AirGrid.CubicDecay(4000), (i, j) => 100 * Math.Sin(2 * Math.PI * i / n) * Math.Cos(2 * Math.PI * j / n));
        var air = new AirSolver(grid, new LayeredSounding([0, 5000], [300, 315]), new AirOptions { FilterLength = 50, MaxThreads = threads });
        air.Set(null, (x, y, z) => (8, 3));
        air.Step(0.5); air.Step(0.5);
        var clock = Stopwatch.StartNew();
        const int steps = 10;
        for (int s = 0; s < steps; s++) air.Step(0.5);
        Console.WriteLine($"{n}x{n}x64 cells, {threads} threads, {air.SmallSteps(0.5)} small steps: {clock.Elapsed.TotalSeconds / steps / ((double)n * n * 64) * 1e6:F3} microseconds a cell and step");
    }
    return 0;
}
if (args.Length > 0 && args[0] == "front")
{
    // which part of the front sets the error of the circle
    foreach (var (name, o) in new (string, FrontOptions)[] { ("as is", new()), ("half the steps", new() { Courant = 0.75 }), ("wider band", new() { Band = 12 }), ("rebuild after 1 cell", new() { RebuildAfter = 1 }), ("after 4 cells", new() { RebuildAfter = 4 }), ("small tolerance", new() { StepTolerance = 1e-6 }) })
        foreach (double h in new[] { 10, 5, 2.5, 1.25 })
        {
            var e = FireChecks.Circle(h, o); var f = e.Front;
            Console.WriteLine($"{name}, {h} m: mean {e.Mean:G4} s, largest {e.Largest:G4} s, steps {f.Steps} ({f.Rejected} again), rebuilds {f.Rebuilds}, points not found {f.AllFallbacks}");
        }
    return 0;
}
if (args.Length > 0 && args[0] == "rest")
{
    // where the false wind of A2 comes from: with the sharp inversion and with a smooth departure, against time
    foreach (var (name, z, t) in new (string, double[], double[])[] { ("inversion", [0, 300, 500, 4000], [300, 300.9, 304.5, 315]), ("straight", [0, 4000], [300, 315]) })
        foreach (var (dx, dt) in new[] { (100.0, 2.0), (50.0, 2.0), (50.0, 1.0) })
        {
            int n = (int)(10_000 / dx);
            var grid = new AirGrid(n, 1, dx, dx, AirGrid.EvenLevels((int)(4000 / dx), 4000), AirGrid.CubicDecay(3000), (i, j) => { double x = (i + 0.5) * dx - 5000; return 300 * 250_000 / (x * x + 250_000); });
            var air = new AirSolver(grid, new LayeredSounding([0, 4000], [300, 312]));
            air.SetResting(new LayeredSounding(z, t));
            Console.Write($"{name}, {dx} m, step {dt} s, max |w| (u) at");
            foreach (double at in new[] { 2, 10, 60, 300, 900, 1800, 3600 })
            {
                while (air.Time < at - 1e-9) air.Step(dt);
                var m = air.MaxSpeed(); double worst = 0; int wi = 0, wk = 0;
                for (int k = 0; k < grid.Nz; k++) for (int i = 0; i < n; i++) if (Math.Abs(air.W(i, 0, k)) > worst) { worst = Math.Abs(air.W(i, 0, k)); wi = i; wk = k; }
                Console.Write($"  {at} s: {m.W:G3} ({m.U:G3}) x{wi} k{wk}");
            }
            Console.WriteLine();
        }
    return 0;
}
if (args.Length > 0 && args[0] == "filters")
{
    // how strong the two filters may be: errors of A5 and order of A11 for several strengths, and whether long runs over hills stay quiet
    var gate = new object();
    var jobs = new List<Func<string>>();
    foreach (double rate in args.Skip(1).Select(a => double.Parse(a, System.Globalization.CultureInfo.InvariantCulture)))
    {
        var o = new AirOptions { FilterRate = rate, MaxThreads = 1 };
        jobs.Add(() => { var c = AirChecks.ChannelError(500, 250, 4, 1800, o); return $"rate {rate}: A5 at 500 m, w {c.W:G4}, theta {c.Theta:G4}"; });
        jobs.Add(() => { var c = AirChecks.ChannelError(1000, 500, 8, 1800, o); return $"rate {rate}: A5 at 1000 m, w {c.W:G4}, theta {c.Theta:G4}"; });
        jobs.Add(() => { var c = AirChecks.OrderOfSteps(0.8, 200, o); return $"rate {rate}: A11 order, w {c.W:F2}, theta {c.Theta:F2}"; });
        jobs.Add(() => $"rate {rate}: A2 at 50 m, 1 h: max |w| {AirChecks.RestWithInversion(50, 3600, o):G4}");
        jobs.Add(() => { var r = AirChecks.Range(AirChecks.SmallCase(1, 600, 1, o)); return $"rate {rate}: hill, bubble and wind, 600 s: w {r.WMin:F3} to {r.WMax:F3}, theta' {r.ThetaMin:F3} to {r.ThetaMax:F3}"; });
    }
    Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, j => { string line = j(); lock (gate) Console.WriteLine(line); });
    return 0;
}
if (args.Length > 0 && args[0] == "steps")
{
    foreach (double rate in new[] { 0, 1 })
        foreach (double dt in new[] { 0.4, 0.2 })
        {
            var (w, t) = AirChecks.OrderOfSteps(dt, 200, new AirOptions { FilterRate = rate });
            Console.WriteLine($"filter rate {rate} 1/s, dt {dt}: order of w {w:F2}, of theta {t:F2}");
        }
    return 0;
}
Console.Error.WriteLine("use: check [A1 ...] | steps | filters rate ... | speed [cells] [threads ...]");
return 2;
