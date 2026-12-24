using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Checks;
using Fs.Reference.Fire;

// Command line of the reference simulation.
//   check [name ...]     the checks of DESIGN.md section 7 (all when no name is given; A6-10m and A6-3m are A6 with other cells); exit code 1 when one fails
//   filters              stability and errors for several strengths of the filters of DESIGN.md 2.4
//   front                what sets the error of the front, on the circle
//   rest [turbulence]    what sets the false wind of A2
//   steps                order of the steps with and without the filters of DESIGN.md 2.4
//   speed [cells] [threads ...]   time of one cell and one step of the air, for the cost table
var checks = new (string Id, Func<CheckResult> Run)[]
{
    ("A1", () => AirChecks.RestSteep()), ("A2", AirChecks.RestInversion), ("A2b", AirChecks.RestSmoothInversion), ("A3", () => AirChecks.Mass()), ("A4", AirChecks.Uniform), ("A5", AirChecks.Channel),
    ("A6", () => AirChecks.Bubble()), ("A6-10m", () => AirChecks.Bubble(10, 0.2)), ("A6-3m", () => AirChecks.Bubble(10.0 / 3, 0.2 / 3)), ("A7", () => AirChecks.Density()), ("A7b", () => AirChecks.DensityTheta()), ("A8", () => AirChecks.Hill(true)), ("A9", AirChecks.Turned), ("A10", AirChecks.Threads), ("A11", AirChecks.StepOrder),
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
    Parallel.ForEach(checks.Where(c => names.Count == 0 ? !c.Id.Contains('-') : names.Contains(c.Id)), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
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
    foreach (var (name, o) in new (string, FrontOptions)[] { ("as is", new()), ("half the steps", new() { Courant = 0.75 }), ("band of 8", new() { Band = 8 }), ("band of 16", new() { Band = 16 }), ("rebuild after 1 cell", new() { RebuildAfter = 1 }), ("after 4 cells", new() { RebuildAfter = 4 }), ("small tolerance", new() { StepTolerance = 1e-6 }) })
        foreach (double h in new[] { 10, 5, 2.5, 1.25 })
        {
            var e = FireChecks.Circle(h, o); var f = e.Front;
            Console.WriteLine($"{name}, {h} m: mean {e.Mean:G4} s, largest {e.Largest:G4} s, steps {f.Steps} ({f.Rejected} again), rebuilds {f.Rebuilds}, points not found {f.AllFallbacks}");
        }
    return 0;
}
if (args.Length > 0 && args[0] == "rest")
{
    // where the false wind of A2 comes from: a sharp inversion, a smooth one, no inversion; against time and cell size
    var gate = new object();
    if (args.Length > 1 && args[1] == "turbulence")
    {
        // A2 as a real run would have it: with the turbulence closure on
        Console.WriteLine($"sharp, 50 m, 1 h, closure of 100 m on: max |w| {AirChecks.RestWithInversion(50, 3600, new AirOptions { FilterLength = 100 }):G4}");
        return 0;
    }
    var cases = from p in new (string, Sounding)[] { ("sharp", AirChecks.SharpInversion), ("smooth", AirChecks.SmoothInversion), ("none", new LayeredSounding([0, 4000], [300, 315])) } from dx in new[] { 25.0, 50.0, 100.0 } select (p, dx);
    Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
    {
        var ((name, sounding), dx) = c;
        var line = new System.Text.StringBuilder($"{name}, {dx} m, max |w| (u) at");
        AirChecks.RestWithInversion(dx, 900, null, sounding, air =>
        {
            foreach (double at in new[] { 60, 300, 600, 900 })
                if (Math.Abs(air.Time - at) < 1e-6) { var m = air.MaxSpeed(); line.Append($"  {at} s: {m.W:G3} ({m.U:G3})"); }
        });
        lock (gate) Console.WriteLine(line);
    });
    return 0;
}
if (args.Length > 0 && args[0] == "filters")
{
    // how strong the two filters must be to stay stable, and what they cost in accuracy
    var gate = new object();
    var jobs = new List<Func<string>>();
    foreach (double rate in new[] { 0, 0.01, 0.1 })
        foreach (double damping in new[] { 0, 0.05, 0.1, 0.2 })
        {
            var o = new AirOptions { FilterRate = rate, DivergenceDamping = damping, MaxThreads = 1 };
            string name = $"off-centring rate {rate}, damping {damping}: ";
            jobs.Add(() => { var (f, c) = AirChecks.ColdBubble(100, 1, true, o); return $"{name}cold bubble 100 m, front {f:F0} m, coldest {c:F3} K"; });
            jobs.Add(() => $"{name}hill 250 m, step 4 s, error {AirChecks.HillError(250, 250, 4, 3000, o):G4}");
            jobs.Add(() => $"{name}hill 250 m, step 2 s, error {AirChecks.HillError(250, 250, 2, 3000, o):G4}");
            jobs.Add(() => { var c = AirChecks.ChannelError(1000, 500, 8, 1800, o); return $"{name}channel 1000 m, w {c.W:G4}, theta {c.Theta:G4}"; });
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
Console.Error.WriteLine("use: check [A1 ...] | front | rest | steps | filters | speed [cells] [threads ...]");
return 2;
