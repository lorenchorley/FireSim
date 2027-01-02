using System.Diagnostics;
using Fs.Reference.Air;
using Fs.Reference.Checks;
using Fs.Reference.Cli;
using Fs.Reference.Coupled;
using Fs.Reference.Fire;
using TierRequest = Fs.Solver.Core.TierRequest;

// Command line of the reference simulation.
//   check [name ...]     the checks of DESIGN.md section 7 (all when no name is given; A6-10m and A6-3m are A6 with other cells); exit code 1 when one fails
//   filters              stability and errors for several strengths of the filters of DESIGN.md 2.4
//   run CASE [options]   a fire and its air on three levels of detail, with the error (DESIGN.md section 4 to 6)
//   arrival [none|application|all] [minutes]   what sets the error of the arrival times: one thing refined at a time
//   narrow cells|levels FOLDER   does the change of the arrival get smaller when the inner air cells go down to 12.5 m
//   explain FOLDER CASE [options of run]   from the level files of a finished run: how much of the change between levels the wind without the fire explains
//   split [none|application|all] [fire step lowest levels air air+levels all]   which part of level 3 makes the change from level 2
//   compare FOLDER [levels] [own|same] [alone|10|30|drawn]  own: the application with 4 m/s; same: with the mean wind that the reference has. The application's engine against the levels of `run grass-flat --minutes 4.5 --folder FOLDER` (DESIGN.md section 10)
//   strength             heat of the head and convective number of the two cases that are compared with the application
//   calm FOLDER [levels] the application's engine against the levels of `run heath-calm --folder FOLDER` (DESIGN.md section 11)
//   margin               size of a drawn fire in the application with and without the margin around an area that is lit
//   front                what sets the error of the front, on the circle
//   rest [turbulence]    what sets the false wind of A2
//   steps                order of the steps with and without the filters of DESIGN.md 2.4
//   speed [cells] [threads ...]   time of one cell and one step of the air, for the cost table
var checks = new (string Id, Func<CheckResult> Run)[]
{
    ("A1", () => AirChecks.RestSteep()), ("A2", AirChecks.RestInversion), ("A2b", AirChecks.RestSmoothInversion), ("A3", () => AirChecks.Mass()), ("A4", AirChecks.Uniform), ("A5", AirChecks.Channel),
    ("A6", () => AirChecks.Bubble()), ("A6-10m", () => AirChecks.Bubble(10, 0.2)), ("A6-3m", () => AirChecks.Bubble(10.0 / 3, 0.2 / 3)), ("A7", () => AirChecks.Density()), ("A7b", () => AirChecks.DensityTheta()), ("A8", () => AirChecks.Hill(true)), ("A9", AirChecks.Turned), ("A10", AirChecks.Threads), ("A11", AirChecks.StepOrder), ("A12", AirChecks.Growth),
    ("F1", FireChecks.F1), ("F2", FireChecks.F2), ("F3", FireChecks.F3), ("F4", FireChecks.F4), ("F5", FireChecks.F5), ("F6", FireChecks.F6), ("F7", FireChecks.F7),
    ("C1", CoupledChecks.C1), ("C2", CoupledChecks.C2), ("C3", CoupledChecks.C3), ("C4", CoupledChecks.C4), ("C5", CoupledChecks.C5), ("C6", CoupledChecks.C6), ("C6b", CoupledChecks.C6b),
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
    if (args.Length < 2) { Console.Error.WriteLine("use: run grass-flat|grass-hill|grass-wide|heath-calm [options]"); return 2; }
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
            var level = site.First;
            for (int n = int.Parse(only); level.Number < n;) level = level.Finer();
            var run = new CoupledRun(site, level, site.First);
            string? file = folder == null ? null : Path.Combine(folder, $"level{level.Number}.restart");
            if (file != null && File.Exists(file)) run.Load(file);
            LevelResult r;
            // the time in the file, so that a run in pieces shows how far it is
            void Say(string what) { if (file != null) Console.WriteLine($"level {level.Number} {what} at {run.Time:F1} s of {site.Duration:F0} s after the ignition, {run.AirTime:F1} s of air; {Environment.ProcessorCount} threads, processor time {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:F0} s, {GC.CollectionCount(2)} full collections, {GC.GetTotalPauseDuration().TotalSeconds:F0} s of pauses for memory"); }
            Say("goes on");
            // after any other error the step may be half done: the last file on the disk is then the one to go on from
            try { r = run.Finish(null, file == null ? null : () => run.Save(file), stop.Token); } catch (OperationCanceledException) { if (file != null) run.Save(file); Say("is saved"); throw; }
            if (file != null) run.Save(file);
            foreach (var h in r.History) Console.WriteLine($"{h.Time,6:F0} s  {h.Hectares,8:F3} ha  {h.HeatMegawatt,8:F1} MW  strongest wind up {h.StrongestUpdraught:F2} m/s");
            Console.WriteLine($"level {level.Number}: {r.Seconds:F0} s of calculation, {r.OuterSteps} air steps, {r.FrontSteps} front steps");
            return 0;
        }
        int shown = -1;
        var watch = new Watch(p => { int tenth = p.Level * 10 + (int)(p.Part * 10); if (tenth > shown) { shown = tenth; Console.Error.WriteLine($"level {p.Level}, {100 * p.Part:F0} %"); } });
        var all = Series.Run(site, site.First, folder, 0, watch, stop.Token);
        if (Option("--out") is { } path) all.Write(path);
        foreach (var a in all.Area) Console.WriteLine($"{a.Time,6:F0} s  {a.Hectares.Coarse:F3}  {a.Hectares.Middle:F3}  {a.Hectares.Fine:F3} ha, error {a.Hectares.Error:F3}, order {a.Hectares.Order:F2}");
        Console.WriteLine($"arrival, {all.Arrival.Cells} cells: mean change {all.Arrival.MeanChangeCoarseToMiddle:F2} s then {all.Arrival.MeanChangeMiddleToFine:F2} s, order {all.Arrival.Order:F2}, error {all.Arrival.MeanError:F2} s; cells reached by one level only {all.Arrival.DifferCoarseToMiddle}, {all.Arrival.DifferMiddleToFine}");
        foreach (var l in all.Levels) Console.WriteLine($"level {l.Level.Number}: {l.Seconds:F0} s of calculation");
        foreach (string w in all.Warnings) Console.WriteLine("note: " + w);
        return 0;
    }
    catch (OperationCanceledException) { Console.Error.WriteLine("stopped" + (folder == null ? "" : "; the same command goes on from here")); return 3; }
}
if (args.Length > 0 && args[0] == "split")
{
    // split [none|application|all] [names]: from level 2 of grass-flat, 1 minute, one thing at a time is taken from level 3
    var rule = args.Length > 1 ? args[1] switch { "none" => WindRule.WithoutFire, "all" => WindRule.All, _ => WindRule.AsApplication } : WindRule.AsApplication;
    var site = Cases.GrassFire(false, 1) with { SpinUp = 20, Rule = rule };
    var two = Cases.FirstLevel.Finer(); var three = two.Finer();
    var parts = new (string Name, Level Level)[]
    {
        ("fire", two with { FireCell = three.FireCell }), ("step", two with { Step = three.Step }), ("lowest", two with { Lowest = three.Lowest }), ("levels", two with { Levels = three.Levels, Lowest = three.Lowest }),
        ("air", two with { OuterCell = three.OuterCell }), ("air+levels", three with { FireCell = two.FireCell, Step = two.Step }), ("all", three),
    };
    var start = new CoupledRun(site, two, Cases.FirstLevel).Finish();
    foreach (var (name, level) in parts.Where(p => args.Length < 3 || args.Skip(2).Contains(p.Name)))
    {
        var r = new CoupledRun(site, level, Cases.FirstLevel).Finish();
        double[] Mean(Func<double, double, bool> test) => [.. Enumerable.Range(0, r.Arrival.Length).Where(k => start.Arrival[k] > 0 && r.Arrival[k] > 0 && test((k % r.Nx + 0.5) * r.Cell - 350, (k / r.Nx + 0.5) * r.Cell - 600)).Select(k => r.Arrival[k] - start.Arrival[k])];
        var head = Mean((x, y) => x > Math.Abs(y)); var flank = Mean((x, y) => Math.Abs(y) >= Math.Abs(x));
        Console.WriteLine($"{rule}, level 2 with {name} of level 3: head {head.Average():F3} s (size {head.Average(Math.Abs):F3}), flank {flank.Average():F3} s (size {flank.Average(Math.Abs):F3}); area {start.History[^1].Hectares:F4} to {r.History[^1].Hectares:F4} ha; {r.Seconds:F0} s");
    }
    return 0;
}
if (args.Length > 1 && args[0] == "compare")
{
    int count = args.Length > 2 ? int.Parse(args[2]) : 2; const double radius = 60;
    var site = Cases.GrassFire(false, 4.5); var level = Cases.FirstLevel;
    var refs = new List<(LevelResult R, ArrivalMap Map)>();
    for (int n = 0; n < count; n++, level = level.Finer())
    {
        var run = new CoupledRun(site, level, Cases.FirstLevel); run.Load(Path.Combine(args[1], $"level{level.Number}.restart"));
        Console.WriteLine($"level {level.Number}: places without a time, time from the cells around, largest and mean error of that (s): {run.Repaired}");
        var r = run.Finish(); refs.Add((r, run.MapAt(240, radius)));
    }
    static string Row(string name, ArrivalMap map, IEnumerable<string> winds) => $"{name,-44} " + string.Join(" | ", new[] { 60, 120, 180, 240 }.Select(t => { var s = map.Shape(t); return $"{s.Hectares:F3} {s.Head:F1} {s.Width:F1}"; })) + " | " + string.Join(" ", winds);
    static string Diff(ArrivalMap a, ArrivalMap b) { var d = ArrivalMap.Difference(a, b, 240); return $"   arrival, {d.Count} places: mean {d.Mean:F2} s ({100 * d.MeanShare:F1} %), 90 % {d.Ninety:F2} s ({100 * d.NinetyShare:F1} %), with sign {d.Signed:F2} s"; }
    Console.WriteLine("area (ha), head (m from the middle), width (m) at 1 | 2 | 3 | 4 minutes | at 4 minutes: wind without fire at 10 m; made by the fire: most, upwind, side, downwind (m/s, towards the fire)");
    foreach (var (r, map) in refs)
    {
        var h = r.History.MinBy(x => Math.Abs(x.Time - 240))!;
        Console.WriteLine(Row($"reference level {r.Level.Number}", map, new[] { h.Without, h.Most, h.Upwind, h.Side, h.Downwind }.Select(x => $"{x:F3}")) + $"  (own area {h.Hectares:F3})");
    }
    for (int n = 1; n < refs.Count; n++) Console.WriteLine($"level {n} against {n + 1}" + Diff(refs[n - 1].Map, refs[n].Map));
    var best = refs[^1].Map; var fuel = Cases.Grass(8);
    Console.WriteLine($"head rate at 4 m/s in the reference {FireModel.SpeedOf(fuel, 4, 0, 0, 0, false).Along(1, 0):F5} m/s");
    // the wind of the reference without its fire falls slowly, by the drag of the ground; the application holds its wind
    bool same = args.Length > 3 && args[3] == "same";
    var past = refs[^1].R.History.Where(x => x.Time < 250).OrderBy(x => x.Time).ToArray(); double sum = 0, last = 0, value = past[0].Without;
    foreach (var x in past) { sum += 0.5 * (value + x.Without) * (x.Time - last); last = x.Time; value = x.Without; }
    double wind = same ? sum / last : 4;
    Console.WriteLine($"10 m wind without fire in the reference: {past[0].Without:F3} m/s at {past[0].Time:F0} s, {past[^1].Without:F3} at {past[^1].Time:F0} s, mean {sum / last:F3}; given to the application: {wind:F3}");
    void App(TierRequest tier, double cell, SlowStart start, bool coupled, bool exact)
    {
        var a = AppRun.Start(tier, cell, start, coupled, new AppSetup { Wind = wind, ExactCircle = exact }); var h = a.Minutes[3];
        Console.WriteLine(Row($"{tier}, {cell} m, start {start}{(coupled ? "" : ", no fire wind")}{(exact ? "" : ", circle as drawn")}", a.Map, new[] { h.Without, h.Most, h.Upwind, h.Side, h.Downwind }.Select(x => $"{x:F3}"))
            + $"  (own area {string.Join(" ", a.Minutes.Take(4).Select(m => $"{m.OwnHectares:F3}"))}; head rate {a.HeadRate:F5}, moisture {a.Moisture:F2}, availability {a.Availability:F2}; size {(a.Whole ? "whole" : "CUT")}, run to {a.Until:F0} s; {a.Seconds:F0} s)");
        if (coupled) { Console.WriteLine(Diff(a.Map, best)); return; }
        // the front alone, in the wind that the application has here
        var front = new FrontSolver(480, 480, 2.5, 0, 0) ; front.Ignite((x, y) => Math.Sqrt((x - 350) * (x - 350) + (y - 600) * (y - 600)) - radius);
        var alone = ArrivalMap.Of(front, new SpeedFunction((_, _, _) => FireModel.SpeedOf(fuel, h.Without, 0, 0, 0, false), true), (350, 600), radius, 240);
        Console.WriteLine(Row("   the reference's front in this steady wind", alone, []) + "\n" + Diff(a.Map, alone));
    }
    TierRequest[] tiers = [TierRequest.Fast, TierRequest.Standard, TierRequest.High];
    string part = args.Length > 4 ? args[4] : "all";
    if (part is "alone" or "all")
    foreach (double cell in new[] { 30.0, 10 }) foreach (var tier in tiers) App(tier, cell, SlowStart.Off, false, true);
    foreach (double cell in new[] { 30.0, 10 }.Where(x => part == "all" || part == $"{x}")) foreach (var tier in tiers) foreach (var start in new[] { SlowStart.Off, SlowStart.ByWidthAndFuel, SlowStart.Old }) App(tier, cell, start, true, true);
    if (part is "drawn" or "all")
    foreach (var tier in tiers) foreach (var start in new[] { SlowStart.Off, SlowStart.ByWidthAndFuel, SlowStart.Old }) App(tier, 30, start, true, false);
    return 0;
}
if (args.Length > 2 && args[0] == "after")
{
    // after CASE FILE [level]: how the cells beside the last size are reached when the front goes on alone
    var site = Cases.ByName(args[1]); if (args[1] == "grass-flat") site = site with { Duration = 270 };
    var at = site.First; for (int k = args.Length > 3 ? int.Parse(args[3]) : 1; k > 1; k--) at = at.Finer();
    var run = new CoupledRun(site, at, site.First); run.Load(args[2]); run.Finish();
    for (int k = 0; k < 16; k++)
    {
        var map = run.Read(60); double t = args[1] == "grass-flat" ? 240 : 360;
        Console.WriteLine($"front at {run.Front.Time:F0} s, edge {run.Front.ReachedEdge}, own area {run.Front.Area() / 1e4:F3} ha; first place without a time beside the front of {t} s: {map.Gap(t)}; reach at 0, 90, 180, 270 degrees "
            + string.Join(" ", new[] { 0.0, 0.5, 1, 1.5 }.Select(q => $"{map.Reach(q * Math.PI, t):F1}")) + $"; area {map.Shape(t).Hectares:F3}; arrival behind the fire at 62, 65, 70 m: {map.At(-62, 0):F0} {map.At(-65, 0):F0} {map.At(-70, 0):F0} s");
        run.FrontAlone(60);
    }
    return 0;
}
if (args.Length > 2 && args[0] == "inflow")
{
    // inflow NAME fast|standard|high [side of the site]: one row of the study of DESIGN.md section 12
    Fs.Reference.Cli.Study.AirStudy.Application(args[1], Enum.Parse<TierRequest>(args[2], true), args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 6000);
    return 0;
}
if (args.Length > 3 && args[0] == "pulses")
{
    // pulses NAME fast|standard|high CELL: heat, smoke and wind of heath-calm minute by minute (DESIGN.md section 13)
    Fs.Reference.Cli.Study.AirStudy.Pulses(args[1], Enum.Parse<TierRequest>(args[2], true), double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
    return 0;
}
if (args.Length > 1 && args[0] == "inflow-reference")
{
    foreach (string name in args.Skip(1))
        Fs.Reference.Cli.Study.AirStudy.Reference(name, c => name switch
        {
            "as-it-is" => c,
            "cs-0.25" => c with { SmagorinskyConstant = 0.25 },
            "cs-0.10" => c with { SmagorinskyConstant = 0.10 },
            "no-wall-length" => c with { WallLength = false },
            "cs-0.25-no-wall-length" => c with { SmagorinskyConstant = 0.25, WallLength = false },
            "no-drag" => c with { GroundDrag = false },
            "heat-100" => c with { HeatDepth = 100 },
            _ => throw new ArgumentException($"no change named {name}"),
        });
    return 0;
}
if (args.Length > 0 && args[0] == "strength") { CalmCompare.Strength(); return 0; }
if (args.Length > 1 && args[0] == "calm") { CalmCompare.Run(args[1], args.Length > 2 ? int.Parse(args[2]) : 2); return 0; }
if (args.Length > 0 && args[0] == "margin")
{
    // margin: grass-flat in the application, slow start off, with and without the 0.75 cells that it adds around an area that is lit
    foreach (double wind in new[] { 3.831 })
        foreach (double cell in new[] { 10.0, 20, 30 })
        {
            string line = $"{cell} m:";
            foreach (double margin in new[] { 0.75, 0 })
            {
                var a = AppRun.Start(TierRequest.Standard, cell, SlowStart.Off, true, new AppSetup { Wind = wind, ExactCircle = false, MarginCells = margin }); var s = a.Map.Shape(240);
                line += $"  margin {margin} cells: {s.Hectares:F3} ha{(a.Whole ? "" : " CUT")}, head {s.Head:F1} m, width {s.Width:F1} m, own area at the start and at 4 minutes {a.AtStart:F3} and {a.Minutes[3].OwnHectares:F3} ha;";
            }
            Console.WriteLine(line);
        }
    return 0;
}
if (args.Length > 2 && args[0] == "narrow")
{
    // narrow cells|levels FOLDER: does the change of the arrival get smaller when the inner air cells go down to 12.5 m? Runs go on from the files in the folder
    Directory.CreateDirectory(args[2]);
    bool cells = args[1] == "cells";
    var site = Cases.Small(cells ? 600 : 300); var two = Cases.FirstLevel.Finer(); var three = two.Finer();
    Level[] levels = cells ? [two, two with { OuterCell = 50 }, two with { OuterCell = 25 }] : [three, three.Finer()];
    LevelResult? before = null;
    foreach (var level in levels)
    {
        var run = new CoupledRun(site, level, Cases.FirstLevel); string file = Path.Combine(args[2], $"{args[1]}-{level.InnerCell}.restart");
        if (File.Exists(file)) run.Load(file);
        var r = run.Finish(null, () => run.Save(file)); run.Save(file);
        Console.WriteLine($"inner cells {level.InnerCell} m, {level.Levels} levels: {r.History[^1].Hectares:F4} ha, strongest wind up {r.History[^1].StrongestUpdraught:F2} m/s, {r.OuterSteps} air steps, {r.Seconds:F0} s");
        if (before is { } b)
            foreach (var (where, test) in new (string, Func<double, double, bool>)[] { ("all", (_, _) => true), ("head", (x, y) => x > Math.Abs(y)), ("flank", (x, y) => Math.Abs(y) >= Math.Abs(x)) })
            {
                var d = Enumerable.Range(0, r.Arrival.Length).Where(k => b.Arrival[k] > 0 && r.Arrival[k] > 0 && test((k % r.Nx + 0.5) * r.Cell - 150, (k / r.Nx + 0.5) * r.Cell - 200)).Select(k => r.Arrival[k] - b.Arrival[k]).ToList();
                Console.WriteLine($"   change of the arrival, {where}: mean {d.Average():F3} s, mean size {d.Average(Math.Abs):F3} s, {d.Count} places");
            }
        before = r;
    }
    return 0;
}
if (args.Length > 2 && args[0] == "explain")
{
    // explain FOLDER CASE [--minutes m] [--spinup s] [--rule r]
    string? Given(string name) { int n = Array.IndexOf(args, name); return n >= 0 && n + 1 < args.Length ? args[n + 1] : null; }
    var site = Cases.ByName(args[2]); var inv = System.Globalization.CultureInfo.InvariantCulture;
    if (Given("--minutes") is { } m) site = site with { Duration = 60 * double.Parse(m, inv) };
    if (Given("--spinup") is { } sp) site = site with { SpinUp = double.Parse(sp, inv) };
    if (Given("--rule") is { } ru) site = site with { Rule = ru switch { "none" => WindRule.WithoutFire, "all" => WindRule.All, _ => WindRule.AsApplication } };
    var level = Cases.FirstLevel; var arrivals = new List<double[]>(); var alone = new List<double[]>(); var fuel = Cases.Grass(8); int nx = 0; double size = 0;
    for (int n = 0; n < 3; n++, level = level.Finer())
    {
        var run = new CoupledRun(site, level, Cases.FirstLevel); run.Load(Path.Combine(args[1], $"level{level.Number}.restart"));
        var r = run.Finish(); arrivals.Add(r.Arrival); nx = r.Nx; size = r.Cell;
        var g = run.AirWithoutFire.Inner.G; int i = g.Nx / 2, j = g.Ny / 2, o = j * g.Nx + i;
        var u = new double[g.Nx * g.Ny]; var v = new double[u.Length]; var uf = new double[u.Length]; var vf = new double[u.Length];
        run.AirWithoutFire.WindAt(site.WindHeight, u, v); run.Air.WindAt(site.WindHeight, uf, vf);
        double made = u.Zip(uf).Max(p => Math.Abs(p.First - p.Second));
        Console.WriteLine($"level {level.Number}: wind without fire at {site.WindHeight} m {u[o]:F4} (least {u.Min():F4}, most {u.Max():F4}) m/s; made by the fire at most {made:F2} m/s; strongest wind up {r.History[^1].StrongestUpdraught:F2} m/s; "
            + "centres " + string.Join(" ", Enumerable.Range(0, 5).Select(k => $"{g.CentreHeight(i, j, k) - g.FaceHeight(i, j, 0):F1} m {run.AirWithoutFire.Inner.U(i, j, k):F4}")));
        // the same fire in this wind alone, steady, on one lattice
        double ten = u[o] * Math.Log(10 / site.Roughness) / Math.Log(site.WindHeight / site.Roughness);
        var front = new FrontSolver((int)(site.Width / 5), (int)(site.Height / 5), 5, 0, 0); front.Ignite(site.Ignition);
        front.AdvanceTo(site.Duration, new SpeedFunction((_, _, _) => FireModel.SpeedOf(fuel, ten, 0, 0, 0, false), true));
        alone.Add([.. Enumerable.Range(0, front.Nx * front.Ny).Select(k => double.IsFinite(front.Arrival(k % front.Nx, k / front.Nx)) ? front.Arrival(k % front.Nx, k / front.Nx) : double.NaN)]);
    }
    foreach (var (name, a) in new[] { ("run", arrivals), ("wind without fire only", alone) })
        for (int n = 1; n < 3; n++)
            foreach (var (where, test) in new (string, Func<double, double, bool>)[] { ("all", (_, _) => true), ("head", (x, y) => x > Math.Abs(y)), ("flank", (x, y) => Math.Abs(y) >= Math.Abs(x)), ("back", (x, y) => -x > Math.Abs(y)) })
            {
                var d = Enumerable.Range(0, a[0].Length).Where(k => a[n - 1][k] > 0 && a[n][k] > 0 && test((k % nx + 0.5) * size - 350, (k / nx + 0.5) * size - 600)).Select(k => a[n][k] - a[n - 1][k]).ToList();
                if (d.Count > 0) Console.WriteLine($"{name}, level {n} to {n + 1}, {where}: mean {d.Average():F3} s, mean size {d.Average(Math.Abs):F3} s, {d.Count} places");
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
if (args.Length > 0 && args[0] == "arrival")
{
    // arrival [none|application|all] [minutes] [fire step levels air]: what sets the error of the arrival times. From the first level, one thing is refined at a time
    var rule = args.Length > 1 ? args[1] switch { "none" => WindRule.WithoutFire, "all" => WindRule.All, _ => WindRule.AsApplication } : WindRule.AsApplication;
    double minutes = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 2;
    var site = Cases.GrassFire(false, minutes) with { SpinUp = 60, Rule = rule };
    var first = Cases.FirstLevel;
    var parts = new (string Name, Func<int, Level> At)[]
    {
        ("fire cells 5, 2.5, 1.25 m", n => first with { FireCell = first.FireCell / (1 << n) }), ("step 2, 1, 0.5 s", n => first with { Step = first.Step / (1 << n) }),
        ("levels 16, 32, 64", n => first with { Levels = first.Levels << n, Lowest = first.Lowest / (1 << n) }), ("air cells 200, 100, 50 m", n => first with { OuterCell = first.OuterCell / (1 << n) }),
    };
    var start = new CoupledRun(site, first, first).Finish();
    // names after the minutes choose the parts: fire, step, levels, air
    foreach (var (name, at) in parts.Where(p => args.Length < 4 || args.Skip(3).Any(p.Name.StartsWith)))
    {
        var runs = new List<LevelResult> { start };
        for (int n = 1; n < 3; n++) runs.Add(new CoupledRun(site, at(n), first).Finish());
        Console.WriteLine($"{rule}, {name}: area " + string.Join("  ", runs.Select(r => $"{r.History[^1].Hectares:F4}")) + " ha; mean change of the arrival (largest) " + string.Join("  ", Enumerable.Range(1, runs.Count - 1).Select(n =>
        {
            var d = runs[n - 1].Arrival.Zip(runs[n].Arrival).Where(p => p.First > 0 && p.Second > 0).Select(p => Math.Abs(p.First - p.Second)).ToList();
            return $"{d.Average():F3} ({d.Max():F2}) s";
        })) + $"; {start.Arrival.Count(a => a > 0)} cells; {string.Join(" ", runs.Select(r => $"{r.Seconds:F0}"))} s");
    }
    return 0;
}
if (args.Length > 0 && args[0] == "coupling")
{
    // where the error of the coupling step in C6 comes from: the same run with each wind rule
    foreach (var rule in new[] { WindRule.All, WindRule.WithoutFire, WindRule.AsApplication })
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
