using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Checks;

// Command line of the reference simulation.
//   check [name ...]     the checks of DESIGN.md section 7 (all when no name is given); exit code 1 when one fails
//   steps                order of the steps with and without the filters of DESIGN.md 2.4
//   speed [cells] [threads ...]   time of one cell and one step of the air, for the cost table
var checks = new (string Id, Func<CheckResult> Run)[]
{
    ("A1", () => AirChecks.RestSteep()), ("A2", AirChecks.RestInversion), ("A3", () => AirChecks.Mass()), ("A4", AirChecks.Uniform), ("A5", AirChecks.Channel),
    ("A6", () => AirChecks.Bubble()), ("A7", () => AirChecks.Density()), ("A8", () => AirChecks.Hill(true)), ("A9", AirChecks.Turned), ("A10", AirChecks.Threads), ("A11", AirChecks.StepOrder),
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
Console.Error.WriteLine("use: check [A1 ...] | steps | speed [cells] [threads ...]");
return 2;
