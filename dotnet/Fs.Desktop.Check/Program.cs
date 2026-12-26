// Fs.Desktop.Check zones            civil times and days of Sydney as the program writes them: run it on Linux and on Windows, compare the texts
// Fs.Desktop.Check run FOLDER [N] [TIMES]   a recorded run (dotnet/ts-export) calculated again on N threads (default 1), its hashes compared;
//                                  TIMES: that many runs in this process (the first one also compiles the code)
// Fs.Desktop.Check speed PUBLIC KM LEVEL TIER THREADS HOURS   Katoomba on a hot day, built from the folder "public" of the program without the
//                                  network, a fire line of 300 m west of the middle: the time of each hour of fire. LEVEL standard, finer or finest; TIER fast, standard or high
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Fs.App;
using Fs.Explain;
using Fs.Scenario.Data;
using Fs.Solver;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

return args switch
{
    ["zones"] => Zones(),
    ["run", var folder, .. var n] when n.Length <= 2 && n.All(x => int.TryParse(x, out var v) && v > 0) =>
        Enumerable.Range(0, n.Length == 2 ? int.Parse(n[1], CultureInfo.InvariantCulture) : 1).Max(_ => Run(folder, n.Length > 0 ? int.Parse(n[0], CultureInfo.InvariantCulture) : 1)),
    ["speed", var data, var km, var level, var tier, var threads, var hours] => await Speed(data, Number(km), level, Enum.Parse<TierRequest>(tier, true), (int)Number(threads), Number(hours)),
    _ => Usage(),
};

static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

static int Usage()
{
    Console.Error.WriteLine("Fs.Desktop.Check zones | run FOLDER [threads] [times] | speed PUBLIC KM LEVEL TIER THREADS HOURS");
    return 2;
}

static int Zones()
{
    // Winter, summer and the hours around the changes, now and in the years of the historic days.
    foreach (var year in (int[])[1994, 1997, 2001, 2003, 2006, 2007, 2008, 2013, 2019, 2024, 2025, 2026, 2027])
        foreach (var (month, day) in ((int, int)[])[(1, 15), (7, 15)])
            Line(new DateTimeOffset(year, month, day, 13, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
    foreach (var utc in (string[])["2026-04-04T15:59:00Z", "2026-04-04T16:00:00Z", "2026-10-03T15:59:00Z", "2026-10-03T16:00:00Z"])
        Line(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds());
    // Every hour of each year in one number: the first year that differs shows itself.
    for (var year = 1916; year <= 2100; year++)
    {
        var hash = new Dictionary<string, HashCodeOf>();
        var from = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var to = new DateTimeOffset(year + 1, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        for (double t = from; t < to; t += 3.6e6)
            foreach (var (name, text) in Words(t))
            {
                if (!hash.TryGetValue(name, out var h)) hash.Add(name, h = new HashCodeOf());
                h.Add(text);
            }
        Console.WriteLine($"{year} {string.Join(' ', hash.Select(h => $"{h.Key}={h.Value.Value:x8}"))}");
    }

    return 0;

    static void Line(double t) =>
        Console.WriteLine($"{DateTimeOffset.FromUnixTimeMilliseconds((long)t):yyyy-MM-dd'T'HH:mm'Z'} {string.Join(" | ", Words(t).Select(w => $"{w.Name}: {w.Text}"))}");
}

static (string Name, string Text)[] Words(double t) =>
[
    ("card", Text.Clock(t)),
    ("scenario", $"{Fs.Scenario.Time.CivilDate(t)} {Fs.Scenario.Time.ZoneOffsetMs(t) / 60000}"),
    ("data", Datasets.LocalDay(t)),
    ("screen", Format.FormatDateTime(t)),
];

static int Run(string folder, int threads)
{
    var init = (ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(folder, "init.bin")));
    using var meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "meta.json")));
    var runTo = meta.RootElement.GetProperty("runToS").GetDouble();
    var expected = JsonSerializer.Deserialize<Dictionary<string, uint>>(File.ReadAllText(Path.Combine(folder, "hashes.json")))!;
    var (same, different) = (0, 0);
    float[] arrival = [];
    var clock = Stopwatch.StartNew();

    void Compare(SimSnapshot s)
    {
        if (s.Time > runTo + 1e-6) return;
        var key = s.Time.ToString("R", CultureInfo.InvariantCulture);
        var got = Hash.SnapshotHash(s);
        arrival = s.Fire.ArrivalTime;
        var ok = expected.TryGetValue(key, out var want) && want == got;
        if (ok) same++;
        else different++;
        if (!ok) Console.WriteLine($"t={key} recorded={want:x8} here={got:x8} DIFFERENT: {string.Join(' ', Hash.SnapshotPartHashes(s).Select(p => $"{p.Key}={p.Value:x8}"))}");
    }

    var sim = new Simulation(init.Scenario, new SimulationOptions
    {
        MinSnapshotWallMs = 0, Threads = threads, HeadFire = HeadFireRule.AsInTypeScript, ExplainFactory = InsightEngine.Create, Hooks = new SimulationHooks { Snapshot = Compare },
    });
    Compare(sim.Snapshot());
    sim.SpinUp();
    var ready = clock.Elapsed;
    sim.Advance(runTo);
    sim.EmitRunEnd();
    var end = clock.Elapsed;

    var bytes = File.ReadAllBytes(Path.Combine(folder, "arrival.f32"));
    var cells = arrival.Where((a, i) => BitConverter.SingleToInt32Bits(float.IsFinite(a) ? a : -1f) != BitConverter.ToInt32(bytes, i * 4)).Count();
    Console.WriteLine($"{(OperatingSystem.IsWindows() ? "Windows" : "Linux")}, {threads} threads: {same} pictures of {expected.Count} the same, {different} different; {cells} of {arrival.Length} arrival times different; "
        + FormattableString.Invariant($"start {ready.TotalMilliseconds:0} ms, {runTo} s of fire in {(end - ready).TotalMilliseconds:0} ms; memory {Environment.WorkingSet / 1048576} MiB"));
    return same == expected.Count && different == 0 && cells == 0 ? 0 : 1;
}

static async Task<int> Speed(string data, double km, string level, TierRequest tier, int threads, double hours)
{
    Assets.SetNodePublicDir(data);
    var setup = SetupModel.RestoreSetup(null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) with { ExtentKm = (int)km, Online = false, Weather = WeatherChoice.Preset, PresetId = "hot-nw-sw-change", DurationH = (int)Math.Ceiling(hours) };
    setup = SetupModel.WithSite(setup, "katoomba");
    var request = SetupModel.BuildRequest(setup, new Settings(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    request.Options!.Tier = tier;
    request = DesktopDetailChoice.ApplyDetail(request, DesktopDetailChoice.Level(Enum.Parse<DetailChoice>(level, true)));
    var clock = Stopwatch.StartNew();
    var scenario = await new ScenarioBuilder().BuildScenario(request, _ => { });
    var built = clock.Elapsed.TotalSeconds;

    var pictures = 0;
    SimSnapshot? last = null;
    var sim = new Simulation(scenario, new SimulationOptions
    {
        MinSnapshotWallMs = 0, Threads = threads, ExplainFactory = InsightEngine.Create, Hooks = new SimulationHooks { Snapshot = s => (pictures, last) = (pictures + 1, s) },
    });
    clock.Restart();
    sim.SpinUp();
    var ready = clock.Elapsed.TotalSeconds;
    sim.Ignite(new Ignition { Id = "f", Kind = IgnitionKind.Line, Points = [(-180 * km, 0), (-180 * km, 300)], Time = 0, Origin = IgnitionOrigin.Observed });
    var each = new List<double>();
    for (var h = 1; h <= hours; h++)
    {
        clock.Restart();
        sim.Advance(h * 3600);
        each.Add(clock.Elapsed.TotalSeconds);
    }

    clock.Restart();
    var bytes = new FrameEncoder().Encode(last!).Length;
    Console.WriteLine(FormattableString.Invariant($"{km} km, {level} ({scenario.Terrain.Grid.CellSize} m), {tier} (runs as {last!.Engine?.Tier}), {threads} threads: built in {built:0.0} s, start {ready:0.0} s, an hour of fire in {string.Join(" / ", each.Select(s => s.ToString("0.0", CultureInfo.InvariantCulture)))} s; ")
        + FormattableString.Invariant($"{pictures} pictures of {bytes / 1048576.0:0.0} MiB, encoded in {clock.Elapsed.TotalMilliseconds:0} ms; burnt {last.Stats.BurntAreaHa:0} ha; peak {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB"));
    return 0;
}

/// <summary>FNV-1a over texts.</summary>
sealed class HashCodeOf
{
    public uint Value { get; private set; } = 2166136261;

    public void Add(string text)
    {
        foreach (var c in text) Value = (Value ^ c) * 16777619;
        Value = (Value ^ 0xffff) * 16777619;
    }
}
