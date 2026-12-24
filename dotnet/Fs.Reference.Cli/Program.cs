using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Checks;
using Fs.Reference.Coupled;
using Fs.Reference.Fire;

// Command line of the reference simulation.
//   check [name ...]     the checks of DESIGN.md section 7 (all when no name is given; A6-10m and A6-3m are A6 with other cells); exit code 1 when one fails
//   filters              stability and errors for several strengths of the filters of DESIGN.md 2.4
//   run CASE [options]   a fire and its air on three levels of detail, with the error (DESIGN.md section 4 to 6)
//   front                what sets the error of the front, on the circle
//   rest [turbulence]    what sets the false wind of A2
//   steps                order of the steps with and without the filters of DESIGN.md 2.4
//   speed [cells] [threads ...]   time of one cell and one step of the air, for the cost table
var checks = new (string Id, Func<CheckResult> Run)[]
{
    ("A1", () => AirChecks.RestSteep()), ("A2", AirChecks.RestInversion), ("A2b", AirChecks.RestSmoothInversion), ("A3", () => AirChecks.Mass()), ("A4", AirChecks.Uniform), ("A5", AirChecks.Channel),
    ("A6", () => AirChecks.Bubble()), ("A6-10m", () => AirChecks.Bubble(10, 0.2)), ("A6-3m", () => AirChecks.Bubble(10.0 / 3, 0.2 / 3)), ("A7", () => AirChecks.Density()), ("A7b", () => AirChecks.DensityTheta()), ("A8", () => AirChecks.Hill(true)), ("A9", AirChecks.Turned), ("A10", AirChecks.Threads), ("A11", AirChecks.StepOrder),
    ("F1", FireChecks.F1), ("F2", FireChecks.F2), ("F3", FireChecks.F3), ("F4", FireChecks.F4), ("F5", FireChecks.F5), ("F6", FireChecks.F6), ("F7", FireChecks.F7),
    ("C1", CoupledChecks.C1), ("C2", CoupledChecks.C2), ("C3", CoupledChecks.C3), ("C4", CoupledChecks.C4), ("C5", CoupledChecks.C5), ("C6", CoupledChecks.C6),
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
if (args.Length > 0 && args[0] == "run")
{
    // run CASE [--minutes m] [--spinup s] [--rule none|application|all] [--level n] [--folder path] [--out path]; Ctrl+C stops, and the same command goes on when there is a folder
    string? Option(string name) { int n = Array.IndexOf(args, name); return n >= 0 && n + 1 < args.Length ? args[n + 1] : null; }
    if (args.Length < 2) { Console.Error.WriteLine("use: run grass-flat|grass-hill [options]"); return 2; }
    var site = Cases.ByName(args[1]);
    if (Option("--minutes") is { } minutes) site = site with { Duration = 60 * double.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture) };
    if (Option("--spinup") is { } spin) site = site with { SpinUp = double.Parse(spin, System.Globalization.CultureInfo.InvariantCulture) };
    if (Option("--rule") is { } rule) site = site with { Rule = rule switch { "none" => WindRule.WithoutFire, "application" => WindRule.AsApplication, "all" => WindRule.All, _ => throw new ArgumentException("--rule none|application|all") } };
    string? folder = Option("--folder");
    if (folder != null) Directory.CreateDirectory(folder);
    using var stop = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
    try
    {
        if (Option("--level") is { } only)
        {
            var level = Cases.FirstLevel;
            for (int n = int.Parse(only); level.Number < n;) level = level.Finer();
            var run = new CoupledRun(site, level, Cases.FirstLevel);
            string? file = folder == null ? null : Path.Combine(folder, $"level{level.Number}.restart");
            if (file != null && File.Exists(file)) run.Load(file);
            LevelResult r;
            try { r = run.Finish(null, file == null ? null : () => run.Save(file), stop.Token); } finally { if (file != null) run.Save(file); }
            foreach (var h in r.History) Console.WriteLine($"{h.Time,6:F0} s  {h.Hectares,8:F3} ha  {h.HeatMegawatt,8:F1} MW  strongest wind up {h.StrongestUpdraught:F2} m/s");
            Console.WriteLine($"level {level.Number}: {r.Seconds:F0} s of calculation, {r.OuterSteps} air steps, {r.FrontSteps} front steps");
            return 0;
        }
        int shown = -1;
        var watch = new Watch(p => { int tenth = p.Level * 10 + (int)(p.Part * 10); if (tenth > shown) { shown = tenth; Console.Error.WriteLine($"level {p.Level}, {100 * p.Part:F0} %"); } });
        var all = Series.Run(site, Cases.FirstLevel, folder, 0, watch, stop.Token);
        if (Option("--out") is { } path) all.Write(path);
        foreach (var a in all.Area) Console.WriteLine($"{a.Time,6:F0} s  {a.Hectares.Coarse:F3}  {a.Hectares.Middle:F3}  {a.Hectares.Fine:F3} ha, error {a.Hectares.Error:F3}, order {a.Hectares.Order:F2}");
        Console.WriteLine($"arrival, {all.Arrival.Cells} cells: mean change {all.Arrival.MeanChangeCoarseToMiddle:F2} s then {all.Arrival.MeanChangeMiddleToFine:F2} s, order {all.Arrival.Order:F2}, error {all.Arrival.MeanError:F2} s; cells reached by one level only {all.Arrival.DifferCoarseToMiddle}, {all.Arrival.DifferMiddleToFine}");
        foreach (var l in all.Levels) Console.WriteLine($"level {l.Level.Number}: {l.Seconds:F0} s of calculation");
        foreach (string w in all.Warnings) Console.WriteLine("note: " + w);
        return 0;
    }
    catch (OperationCanceledException) { Console.Error.WriteLine("stopped" + (folder == null ? "" : "; the same command goes on from here")); return 3; }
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
if (args.Length > 0 && args[0] == "why")
{
    // what feeds the false wind of A2 and A2b after the start: one thing changed at a time, 50 m cells, one hour
    var gate = new object(); var o = new AirOptions { MaxThreads = 1 };
    var variants = new (string Name, AirOptions Options, double Steps)[]
    {
        ("as it is", o, 25), ("half the step", o, 50), ("heat, no upwind part across", o with { UpwindAcross = 0 }, 25), ("heat, no upwind part up", o with { UpwindUp = 0 }, 25),
        ("heat, no upwind part", o with { UpwindAcross = 0, UpwindUp = 0 }, 25), ("closure of 50 m", o with { FilterLength = 50 }, 25), ("no weighting of the pressure", o with { DivergenceDamping = 0 }, 25),
    };
    var all = from p in new (string, Sounding)[] { ("smooth", AirChecks.SmoothInversion), ("sharp", AirChecks.SharpInversion) } from v in variants select (p, v);
    Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
    {
        var line = new System.Text.StringBuilder($"{c.p.Item1}, {c.v.Name}: max |w| at");
        AirChecks.RestWithInversion(50, 3600, c.v.Options, c.p.Item2, air =>
        {
            foreach (double at in new[] { 300, 600, 900, 1200, 1800, 2400, 3000, 3600 }) if (Math.Abs(air.Time - at) < 1e-6)
            {
                double most = 0; int mi = 0, mk = 0;
                for (int k = 0; k < air.G.Nz; k++) for (int i = 0; i < air.G.Nx; i++) if (Math.Abs(air.W(i, 0, k)) > most) { most = Math.Abs(air.W(i, 0, k)); mi = i; mk = k; }
                line.Append($"  {at}: {most:G3} @{(mi + 0.5) * 50 - 5000},{air.G.FaceHeight(mi, 0, mk):F0}");
            }
        }, c.v.Steps);
        lock (gate) Console.WriteLine(line);
    });
    return 0;
}
if (args.Length > 0 && args[0] == "disturb")
{
    // the resting state is exact here (the subtracted air is the air itself): does a disturbance of 0.01 K or 1 K grow? 50 m cells, hill of A2
    var gate = new object();
    double Hill(double x, double height) => height * 250_000 / (x * x + 250_000);
    var strong = new LayeredSounding([0, 4000], [300, 372]); var o = new AirOptions { MaxThreads = 1 };
    var variants = new (string, AirOptions)[]
    {
        ("force 0", o), ("force 0, weight from two", o with { WeightFromFour = false }), ("force 1, weight from two", o with { SlopeForce = 1, WeightFromFour = false }), ("force 2, weight from two", o with { SlopeForce = 2, WeightFromFour = false }),
        ("force 3, weight from two", o with { SlopeForce = 3, WeightFromFour = false }), ("force 1", o with { SlopeForce = 1 }), ("force 4", o with { SlopeForce = 4 }), ("force 5", o with { SlopeForce = 5 }),
    };
    var all = from s in new (string Name, Sounding Air)[] { ("sharp", AirChecks.SharpInversion), ("18 K/km", strong) } from v in variants select (s, v);
    Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, c =>
    {
        var grid = new AirGrid(200, 1, 50, 50, AirGrid.EvenLevels(80, 4000), AirGrid.CubicDecay(3000), (i, _) => Hill((i + 0.5) * 50 - 5000, 300));
        var air = new AirSolver(grid, c.s.Air, c.v.Item2);
        air.Set((x, y, z) => { double r = Math.Sqrt(Math.Pow((x - 5300) / 300, 2) + Math.Pow((z - 300) / 150, 2)); return (c.s.Air.Theta(z) + (r < 1 ? 0.01 * Math.Pow(Math.Cos(Math.PI * r / 2), 2) : 0), c.s.Air.Pressure(z)); }, null);
        var line = new System.Text.StringBuilder($"{c.s.Name}, {c.v.Item1}: rms / K at");
        for (int n = 1; n <= 1800; n++)
        {
            air.Step(2); if (n % 150 != 0) continue;
            double e = 0;
            for (int k = 0; k < grid.Nz; k++) for (int i = 0; i < grid.Nx; i++) e += air.W(i, 0, k) * air.W(i, 0, k) + air.U(i, 0, k) * air.U(i, 0, k);
            line.Append($"  {2 * n}: {Math.Sqrt(e) / 0.01:G3}");
        }
        lock (gate) Console.WriteLine(line);
    });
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
if (args.Length > 0 && args[0] == "coupling")
{
    // where the error of the coupling step in C6 comes from: the same run with each wind rule
    foreach (var rule in new[] { WindRule.WithoutFire, WindRule.All, WindRule.AsApplication })
    {
        var site = Cases.GrassFire(false, 4) with { SpinUp = 120, Rule = rule };
        var runs = new[] { 4.0, 2, 1, 0.5 }.Select(step => { var l = Cases.FirstLevel with { Step = step }; return new CoupledRun(site, l, l).Finish(); }).ToArray();
        foreach (var three in new[] { runs[..3], runs[1..] })
        {
            var a = Series.Combine(site, three).Arrival;
            Console.WriteLine($"{rule}, from {three[0].Level.Step} s: mean change of the arrival {a.MeanChangeCoarseToMiddle:G4} s, {a.MeanChangeMiddleToFine:G4} s, order {a.Order:F2}, {a.Cells} cells");
        }
    }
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
Console.Error.WriteLine("use: check [A1 ...] | run CASE [options] | front | rest | steps | filters | speed [cells] [threads ...]");
return 2;

sealed class Watch(Action<(int Level, double Part)> to) : IProgress<(int Level, double Part)> { public void Report((int Level, double Part) value) => to(value); }
