// From src/ui/debugStats.test.ts. The engine report is written by hand (the engine is not ported); the words of the desktop,
// of the recording's span and of the Desktop detail come in as text, as in the port.
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.App.Tests;

[TestClass]
public sealed partial class DebugStatsTests
{
    private const string UA_WEBVIEW = "Mozilla/5.0 (Linux; Android 13; Pixel 7 Build/TQ3A.230901.001; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/120.0.6099.144 Mobile Safari/537.36";
    private const string UA_REDUCED = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36";
    private const string CUSTOM_NAME = "Smiths Creek Rd, 12 Example St";
    private const string CUSTOM_ID = "-33.715432,150.285123-20261011T0300Z-now";

    private static readonly double NOW = new DateTimeOffset(2026, 10, 11, 3, 32, 5, TimeSpan.Zero).ToUnixTimeMilliseconds(); // 14:32:05 at UTC+11

    private static readonly (string Id, string Title)[] Groups =
    [
        ("summary", "Summary"), ("run", "Run"), ("choices", "Choices"), ("grids", "Grids"), ("speed", "Speed"), ("history", "Speed history"),
        ("step", "Step"), ("duty", "Worker duty"), ("time", "Where the time goes"), ("quality", "Step quality"), ("embers", "Embers"),
        ("reruns", "Re-runs"), ("memory", "Memory"), ("display", "Display (main thread)"), ("hardware", "Phone: hardware"),
        ("software", "Phone: software and graphics"), ("canDo", "What this phone can do"), ("events", "Recent events"),
    ];

    // The row labels of the full statistics. A change here is a change people see in every paste.
    private static readonly Dictionary<string, string[]> Labels = new()
    {
        ["summary"] = ["In one line"],
        ["run"] = ["App version", "Build", "Platform", "Engine", "Place", "Area", "Fire cell", "Run length", "Scenario start", "Seed", "Deterministic", "Run clock", "Computed up to", "Wall time since the run started", "Wall time since the app started"],
        ["choices"] = ["Tier in use", "Tier asked for", "How it was decided", "Timing test", "Display step", "Solver step limit", "Playback speed asked for", "Fire and air feedback", "Embers", "Mountain phenomena"],
        ["grids"] = ["Atmosphere grid", "Atmosphere spacing", "First layer thickness", "Model top above the lowest ground", "Level stretch ratio", "3-D spin-up", "Upper air from", "Air in the pictures", "Fire grid", "Fire sub-step now"],
        ["speed"] = ["Computing speed, last 10 s", "Computing speed, last 60 s", "Computing speed, whole run on this tier", "Best 10 s window", "Worst 10 s window", "Playback speed asked for", "Playback speed achieved, last 10 s", "Share of the last 10 s playback waited for the simulation", "Pace signal"],
        ["history"] = ["Computing speed, one sample per 30 s of computing, oldest first", "Chart"],
        ["step"] = ["Outer step now", "Outer step, mean", "Steps taken", "Whole step, mean wall time", "Whole step, median (last 128)", "Whole step, 95th percentile (last 128)", "Whole step, longest (last 128)", "Steps over 100 ms and over 250 ms", "3-D air step, mean wall time"],
        ["duty"] = ["Share of wall time computing, last 10 s", "Share of wall time computing, last 60 s"],
        ["time"] = ["3-D air step", "Fire spread", "Coupling (wind sampling, heat)", "Embers", "Everything else"],
        ["quality"] = ["Air steps limited by", "Strongest horizontal wind in the air steps", "Strongest vertical wind in the air steps", "Pressure corrections per air step", "3-D spin-up wall time", "Fire sub-steps per outer step", "Burning cells"],
        ["embers"] = ["Tracked embers now", "Embers released, whole run", "Embers landed, whole run"],
        ["reruns"] = ["Rewinds (a change in the past)", "Simulated time computed again", "Tier switches", "Checkpoint restores"],
        ["memory"] = ["Engine memory (measured)", "Checkpoints (rewind points)", "History budget (the time scrubber)", "History held", "Full pictures (keyframes)", "Light frames kept", "Frames thinned away", "JavaScript heap, screen thread", "Storage used by the app"],
        ["display"] = ["Frame rate, last 10 s", "Frame time, mean and 95th percentile", "Frames slower than 30 per second, and over 100 ms", "Long tasks, last 60 s", "Draw calls and triangles", "Textures held by the graphics card", "Pixel ratio used and its cap", "Drawing size", "Last frame drawn", "Picture quality in use", "What that tier sets", "Cliff drawing (once per scenario)", "Wind glyphs"],
        ["hardware"] = ["Maker and model", "Android version", "CPU cores", "Architecture and bitness", "Memory class", "Screen", "Window", "Pixel ratio", "Refresh rate", "Touch points", "Battery"],
        ["software"] = ["WebView or browser", "User agent (as the WebView reports it)", "WebGL2", "GPU vendor and renderer", "Largest texture", "Float and half-float render targets", "Compressed textures", "WebGPU", "WebAssembly and SIMD", "Shared memory between threads", "Offscreen canvas and module workers", "Reduced motion, contrast, colour scheme"],
        ["canDo"] = ["Speed", "Memory", "Graphics"],
    };

    private static EnginePerfInfo Perf() => new()
    {
        Speed = new PerfSpeed { S10 = 871.4, S60 = 860.2, Mean = 842.9, Best10 = 905.1, Worst10 = 610.3 },
        History = [880, 870, null, 860, 850, 845, 840, 838, 836, 830, 828, 826, 820, 818, 815, 812, 810, 808, 806, 804],
        Step = new PerfStep { NowS = 10, MinS = 3, MeanS = 9.4, MaxS = 12, MedianMs = 11.5, P95Ms = 18.2, MaxMs = 41.7, Over100 = 0, Over250 = 0 },
        Duty = new PerfDuty { S10 = 0.42, S60 = 0.37 },
        Modules =
        [
            new() { Id = PerfModuleId.Air, Ms = 6.2, Share = 0.52, Share10 = 0.5 },
            new() { Id = PerfModuleId.Fire, Ms = 2.5, Share = 0.21, Share10 = 0.22 },
            new() { Id = PerfModuleId.Coupling, Ms = 1.1, Share = 0.09, Share10 = null },
            new() { Id = PerfModuleId.Embers, Ms = 1.4, Share = 0.12, Share10 = 0.1 },
            new() { Id = PerfModuleId.Other, Ms = null, Share = null, Share10 = null },
        ],
        Quality = new PerfStepQuality
        {
            LimitedBy = new PerfLimitedBy { CflH = 0.7, CflV = 0.05, Cap = 0.2, User = 0.05 },
            MaxWindH = 14.2, MaxWindV = 3.1, ProjectionCorrections = 2.4, SpinUpWallS = 1.9, FireSubSteps = 2.2, BurningCells = 640,
        },
        Embers = new PerfEmbers { Spawned = 12034, Landed = 9120 },
        Reruns = new PerfReruns { Rewinds = 2, RecomputedS = 5400, TierSwitches = 1, Restores = 2 },
        Events = [],
    };

    private static EngineInfo Engine() => new()
    {
        Tier = QualityTier.Standard,
        TierRequested = TierRequest.Auto,
        TierCause = TierCause.AutoTune,
        TierReason = "Auto: the 3-D air steps took about 41 ms each on this device, so the whole run should compute in about 2 min: the 3-D atmosphere was kept.",
        AutoTune = new EngineAutoTune { StepMs = 41.1, PredictedS = 124, BudgetS = 600, Chosen = QualityTier.Standard, Steps = 30, WarmupSteps = 10, WarmupMeanMs = 52.3 },
        Atmosphere = new EngineAtmosphereInfo
        {
            Kind = AtmosphereEngineKind.ThreeD, Nx = 45, Ny = 45, Nz = 20, DxM = 133, DzFirstM = 20, TopM = 3000, Stretch = 1.15,
            CurrentStepS = 5, MeanStepMs = 41.1, SpunUp = true, UpperAir = UpperAirSource.Preset, ViewDecimated = false,
        },
        Fire = new EngineFireInfo { Nx = 200, Ny = 200, CellM = 30, CurrentSubStepS = 2, MaxSpreadRate = 5, ForestHeadCapMs = 6, ValidSlopeDeg = (-30, 30) },
        Embers = new EngineEmberInfo { On = true, Active = 120, Max = 2000, StepS = 5, SubStepMinS = 0.5, SubStepMaxS = 5, Classes = [] },
        Cadence = new EngineCadenceInfo
        {
            DisplayStepS = 60, SolverMaxStepS = 0, SolverBoundS = 10, SolverFloorS = 0.5, MoistureUpdateS = 600, DetectorsS = 60,
            CheckpointS = 600, CheckpointRing = 4, WeatherStampS = 300, WeatherInterpolation = "linear",
        },
        Run = new EngineRunInfo { Seed = 1, Deterministic = true, SimSecondsPerWallSecond = 800, Steps = 120, MeanStepMs = 11.5, Checkpoints = 2, CheckpointBytes = 8e6, SpinUpS = 600 },
        Models = new EngineModelsInfo { Spread = [], Coupling = 1, MountainPhenomena = true, EmbersOn = true, Pyrogenic = true, HeathModel = HeathModel.Refit2024 },
        Memory = new EngineMemoryInfo { MeasuredAt = 1200, Parts = [new MemoryPart { Name = "fire", Bytes = 3e6 }], TotalBytes = 61e6 },
        Perf = Perf(),
    };

    private static DeviceNow PhoneNow() => DeviceInfo.Now(new DeviceRawNow
    {
        UserAgent = UA_WEBVIEW, Cores = 8, MemoryGb = 6, TouchPoints = 5, ScreenWidth = 412, ScreenHeight = 915, WindowWidth = 412, WindowHeight = 800,
        PixelRatio = 2.625, Brands = [new("Android WebView", "120")], HintsPresent = true, HintPlatform = "Android",
        ReducedMotion = false, MoreContrast = false, DarkScheme = false,
    }, android: true);

    private static DeviceLater PhoneLater() => DeviceInfo.Later(new DeviceRawLater
    {
        Hints = new RawHints("Pixel 7", "13.0.0", "arm", "64", [new("Android WebView", "120.0.6099.144")]),
        Battery = new RawBattery(0.64, false),
        Storage = new RawStorage(120e6, 30e9),
        FrameTimes = Enumerable.Range(0, 31).Select(i => i * 1000.0 / 60).ToArray(),
        Gl = new GlInfo(true, "ARM", "Mali-G710", 3379, true, true, false, ["ASTC"]),
        Gpu = new GpuInfo(true, new GpuAdapterInfo("arm", "valhall")),
        Wasm = true,
        Simd = true,
        CrossOriginIsolated = false,
        OffscreenCanvas = true,
        ModuleWorkers = true,
    });

    private static LogEvent[] Events() =>
    [
        new(NOW - 120_000, 0, EventKind.Run, "Run started."),
        new(NOW - 90_000, 0, EventKind.Tier, "Detailed 3-D air chosen: about 41 ms per air step."),
        new(NOW - 30_000, 1800, EventKind.Slow, "The simulation is falling behind: computing about 430×, asked for 600×."),
    ];

    private static WindGlyphStats Glyphs() => new(null, 3, 412, 2980, 45, 133, 14, 3.1, 4.2, 6, 2, "off", true, false);

    private static StoreFacts Store() => new(61e6, 96e6, 18, 54e6, 4e6, 150, 63, 60, (0, 9600));

    private static PaceFacts Pace() => new("waiting", 410, 0.27);

    /// <summary>Everything present, a custom place.</summary>
    private static DebugStatsInput Full() => new()
    {
        Engine = Engine(),
        Run = new RunFacts(CUSTOM_ID, 6000, 30, 21600, new DateTimeOffset(2026, 10, 11, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), 1),
        Playback = new PlaybackFacts(true, 5530, 5700, 600, false, false, Pace(), 430),
        Frames = new FrameStatsInfo(28.6, 34.9, 52.1, 41, 3, 120, 212, 910_000, 38, 1.5, 1.75, 1, 618, 1200, 2.4),
        LongTasks = new LongTaskSummary(true, 4, 612, 310),
        Quality = new QualityInfo("medium", "guess", 6, 4, 320, 32000, 170000, 1.75, 5000, 1500, true),
        TerrainKnown = true,
        Terrain = new TerrainDrawStats(0.047, 180, 70, 95, 40, 102400, 204000, "high"),
        WindGlyphs = Glyphs(),
        Store = Store(),
        HistoryBudget = new HistoryBudget(96 * 1048576.0, 4),
        Heap = new JsHeap(88e6, 120e6, 2.1e9),
        Device = PhoneNow(),
        DeviceLater = PhoneLater(),
        Events = Events(),
        Hide = [CUSTOM_NAME],
        Build = new BuildFacts("0.3.0", "BX3k9aQz", "capacitor"),
        Clock = new ClockFacts(NOW, 540_000, NOW - 125_000, 660),
        SiteNames = new Dictionary<string, string> { ["katoomba"] = "Katoomba – Narrow Neck & Megalong escarpment", ["tomah"] = "Mount Tomah" },
    };

    /// <summary>Nothing but the device's quick facts: opened before any run in a browser that tells little.</summary>
    private static DebugStatsInput Bare() => new()
    {
        Device = DeviceInfo.Now(new DeviceRawNow()),
        Build = new BuildFacts("0.3.0", "development", "development"),
        Clock = new ClockFacts(NOW, 4000, null, 0),
    };

    private static string Plain(string t) => t.Replace('\u00a0', ' ');

    private static StatRow Row(DebugStatsPage s, string group, string id)
    {
        var r = s.Groups.Single(g => g.Id == group).Rows.Single(x => x.Id == id);
        return r with { Value = Plain(r.Value), Note = r.Note is null ? null : Plain(r.Note) };
    }

    private static string Value(DebugStatsInput i, string group, string id) => Row(DebugStats.BuildDebugStats(i), group, id).Value;

    [GeneratedRegex(@"undefined|NaN|\bnull\b|\[object|Infinity")]
    private static partial Regex Bad();

    /// <summary>The first thing wrong with a page, or "": the groups, the empty texts, the repeated ids, the bad words, the end marker.</summary>
    private static string Problem(DebugStatsPage s)
    {
        if (!s.Groups.Select(g => (g.Id, g.Title)).SequenceEqual(Groups)) return "groups: " + string.Join(", ", s.Groups.Select(g => g.Id));
        foreach (var g in s.Groups)
        {
            if (g.Summary.Trim().Length == 0 || g.Rows.Length == 0) return $"{g.Id}: empty";
            if (g.Rows.Select(r => r.Id).Distinct().Count() != g.Rows.Length) return $"{g.Id}: a repeated row id";
            foreach (var r in g.Rows)
            {
                if (r.Label.Trim().Length == 0 || (r.Spark is null && r.Value.Trim().Length == 0)) return $"{g.Id}/{r.Id}: empty";
                var text = $"{g.Summary} {r.Label} {r.Value} {r.Note}";
                if (Bad().IsMatch(text)) return $"{g.Id}/{r.Id}: {text}";
            }
        }

        var copy = DebugStats.DebugStatsToText(s);
        if (Bad().IsMatch(copy)) return "copy: " + Bad().Match(copy).Value;
        return copy.EndsWith(DebugStats.END_MARKER, StringComparison.Ordinal) ? "" : "no end marker";
    }

    private static DebugStatsInput Missing(string what)
    {
        var i = Full();
        var e = i.Engine!;
        switch (what)
        {
            case "nothing": return i;
            case "everything": return Bare();
            case "no perf": e.Perf = null; return i;
            case "no engine": return i with { Engine = null };
            case "mock": e.Mock = true; return i with { MockEngine = true };
            case "no run": return i with { Run = null };
            case "no playback": return i with { Playback = null };
            case "no pace": return i with { Playback = i.Playback! with { Pace = null } };
            case "pace unmeasured": return i with { Playback = i.Playback! with { Pace = new PaceFacts("waiting", null, null) } };
            case "no frames": return i with { Frames = null };
            case "empty frame ring": return i with { Frames = i.Frames! with { Fps10 = null, FrameMeanMs = null, FrameP95Ms = null, Frames = 0, Over33 = 0, Over100 = 0, LastDrawAgeS = null } };
            case "no quality": return i with { Quality = null };
            case "terrain unknown": return i with { TerrainKnown = false, Terrain = null };
            case "nothing sharpened": return i with { Terrain = null };
            case "no glyphs": return i with { WindGlyphs = null };
            case "glyphs off": return i with { WindGlyphs = Glyphs() with { Idle = "off" } };
            case "glyphs eye level": return i with { WindGlyphs = Glyphs() with { Idle = "eye-level" } };
            case "glyphs no wind": return i with { WindGlyphs = Glyphs() with { Idle = "no-wind" } };
            case "glyphs budget": return i with { WindGlyphs = Glyphs() with { Idle = "budget", Count = 0, Segments = 0 } };
            case "glyphs level 0": return i with { WindGlyphs = Glyphs() with { Level = 0, Count = 0, Segments = 0 } };
            case "glyphs not built": return i with { WindGlyphs = Glyphs() with { Rebuilds = 0, LastMs = 0, SliceP95Ms = 0, SliceMaxMs = 0, SlicesLast = 0 } };
            case "glyphs not numbers": return i with { WindGlyphs = Glyphs() with { CellPx = double.NaN, CellM = double.PositiveInfinity, LastMs = double.NaN, SliceP95Ms = double.NaN, SliceMaxMs = double.PositiveInfinity } };
            case "sharpening unmeasured": return i with { Terrain = i.Terrain! with { SharpenedShare = null, SharpenMs = null, MaskMs = null, MeshMs = null, GradientMs = null, RockDetail = "off" } };
            case "no store": return i with { Store = null };
            case "empty store": return i with { Store = new StoreFacts(0, 0, 0, 0, 0, 0, 60, 60, null) };
            case "no budget": return i with { HistoryBudget = null };
            case "no heap": return i with { Heap = null };
            case "heap without limit": return i with { Heap = new JsHeap(5e7, null, null) };
            case "no long tasks": return i with { LongTasks = new LongTaskSummary(false, 0, 0, 0) };
            case "slow facts pending": return i with { DeviceLater = null };
            case "no events": return i with { Events = [], Errors = [] };
            case "perf of nulls":
                e.Perf = new EnginePerfInfo
                {
                    Speed = new PerfSpeed(), History = [null, null], Step = new PerfStep { Over100 = 0, Over250 = 0 }, Duty = new PerfDuty(), Modules = [],
                    Quality = new PerfStepQuality(), Embers = null, Reruns = Perf().Reruns, Events = [],
                };
                return i;
            case "no memory": e.Memory = null; return i;
            case "no timing test": e.AutoTune = null; e.TierRequested = TierRequest.Fast; e.TierCause = TierCause.Requested; return i;
            case "max speed": return i with { Playback = i.Playback! with { Speed = double.PositiveInfinity } };
            case "frames not numbers": return i with { Frames = i.Frames! with { Fps10 = double.NaN, FrameMeanMs = double.PositiveInfinity, LastDrawAgeS = double.NaN } };
            default: throw new ArgumentOutOfRangeException(nameof(what), what);
        }
    }

    /// <summary>
    /// What:  with each kind of data missing, the page keeps its 18 groups, has no bad word and ends with the marker.
    /// Why:   the screen would show "NaN" or lose a group when the device or the run does not say something.
    /// ELI18: The report stays complete and readable when a number is not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("nothing"), DataRow("everything"), DataRow("no perf"), DataRow("no engine"), DataRow("mock"), DataRow("no run"), DataRow("no playback")]
    [DataRow("no pace"), DataRow("pace unmeasured"), DataRow("no frames"), DataRow("empty frame ring"), DataRow("no quality"), DataRow("terrain unknown")]
    [DataRow("nothing sharpened"), DataRow("no glyphs"), DataRow("glyphs off"), DataRow("glyphs eye level"), DataRow("glyphs no wind"), DataRow("glyphs budget")]
    [DataRow("glyphs level 0"), DataRow("glyphs not built"), DataRow("glyphs not numbers"), DataRow("sharpening unmeasured"), DataRow("no store")]
    [DataRow("empty store"), DataRow("no budget"), DataRow("no heap"), DataRow("heap without limit"), DataRow("no long tasks"), DataRow("slow facts pending")]
    [DataRow("no events"), DataRow("perf of nulls"), DataRow("no memory"), DataRow("no timing test"), DataRow("max speed"), DataRow("frames not numbers")]
    public void BuildDebugStats_MissingData_KeepsEveryGroupAndPrintsNoBadWord(string what)
    {
        // Arrange
        var input = Missing(what);

        // Act
        var page = DebugStats.BuildDebugStats(input);

        // Assert
        Assert.AreEqual("", Problem(page));
    }

    /// <summary>
    /// What:  the row labels of a full report.
    /// Why:   a label that changes would break what developers read in a paste.
    /// ELI18: The names of the lines of the report stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_Full_HasTheSameRowLabels()
    {
        // Arrange
        var input = Full();

        // Act
        var page = DebugStats.BuildDebugStats(input);

        // Assert
        var got = page.Groups.Where(g => g.Id != "events").Select(g => $"{g.Id}: {string.Join(" | ", g.Rows.Select(r => r.Label))}").ToArray();
        CollectionAssert.AreEqual(Labels.Select(l => $"{l.Key}: {string.Join(" | ", l.Value)}").ToArray(), got);
    }

    /// <summary>
    /// What:  the values of a full report, one row each.
    /// Why:   a wrong number or a wrong unit would go unseen.
    /// ELI18: The report says the right number on each line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("speed", "s10", "871×")]
    [DataRow("speed", "best10", "905×")]
    [DataRow("speed", "wanted", "600×")]
    [DataRow("speed", "achieved", "410×")]
    [DataRow("speed", "waiting", "27 %")]
    [DataRow("speed", "pace", "Waiting for the simulation")]
    [DataRow("time", "air", "6.2 ms per step, 52 % of busy time")]
    [DataRow("time", "other", "Not measured yet")]
    [DataRow("choices", "tier", "Standard (3-D air)")]
    [DataRow("choices", "requested", "Auto (decided when the run starts, from a short timing test on this phone)")]
    [DataRow("choices", "cause", "The timing test")]
    [DataRow("choices", "autotune", "41 ms per 3-D air step over 30 steps; the warm-up steps before it averaged 52 ms")]
    [DataRow("memory", "history-budget", "100.7 MB")]
    [DataRow("memory", "history-held", "61.0 MB of 96.0 MB")]
    [DataRow("memory", "full-pictures", "18")]
    [DataRow("memory", "thinned", "About 11")]
    [DataRow("memory", "heap", "88.0 MB used of 120.0 MB, limit 2.1 GB")]
    [DataRow("display", "fps", "29 frames per second")]
    [DataRow("display", "slow-frames", "41 and 3")]
    [DataRow("display", "long-tasks", "4 (612 ms in all, longest 310 ms)")]
    [DataRow("display", "draw-calls", "212 and 910000")]
    [DataRow("display", "pixel-ratio", "1.50 and 1.75")]
    [DataRow("display", "picture-quality", "Medium (guessed from this phone: 6 cores, 4 GB)")]
    [DataRow("display", "picture-sets", "terrain 320 x 320 samples, 32000 trees, 170k canopy triangles, pixel ratio cap for this tier 1.75, 5000 flame sites, 1500 smoke puffs, tree sway on by default")]
    [DataRow("display", "cliffs", "5 % of the 10 m cells moved; sharpening 180 ms, rock mask 70 ms, mesh 95 ms, lighting 40 ms")]
    [DataRow("display", "wind-glyphs", "Level 3, 412 glyphs, 2,980 segments, rebuild 3.1 ms (p95 slice 4.2 ms, max 6.0 ms)")]
    [DataRow("hardware", "model", "Google Pixel 7")]
    [DataRow("hardware", "android", "13 (API level 33)")]
    [DataRow("hardware", "arch", "arm, 64-bit")]
    [DataRow("hardware", "memory-class", "About 6 GB")]
    [DataRow("hardware", "screen", "412 x 915 CSS pixels, about 1082 x 2402 device pixels")]
    [DataRow("hardware", "refresh", "About 60 Hz")]
    [DataRow("hardware", "battery", "64 %, not charging")]
    [DataRow("software", "webview", "Android WebView 120.0.6099.144")]
    [DataRow("software", "user-agent", UA_WEBVIEW)]
    [DataRow("software", "gpu", "ARM, Mali-G710")]
    [DataRow("software", "webgpu", "Yes, arm valhall")]
    [DataRow("software", "wasm", "Yes and Yes")]
    [DataRow("software", "compressed", "ASTC")]
    [DataRow("canDo", "speed", "On this phone the 3-D air step takes about 6.2 ms on average (41 ms in the timing test), and the run computes at about 843× real time.")]
    [DataRow("canDo", "graphics", "WebGL2 on Mali-G710, float render targets yes, WebGPU present.")]
    public void BuildDebugStats_Full_SaysTheValue(string group, string id, string value)
    {
        // Arrange
        var input = Full();

        // Act
        var got = Value(input, group, id);

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  the solver step limit is a range, one value, or the person's own setting.
    /// Why:   a range "10 s to 10 s" or a hidden setting would mislead.
    /// ELI18: The report says how long one calculation step can be.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0, 0.5, 10, "Automatic (0.5 s to 10 s)")]
    [DataRow(0, 10, 10, "Automatic (10 s)")]
    [DataRow(0, 9.98, 10.01, "Automatic (10 s)")]
    [DataRow(6, 10, 10, "6 s (your setting)")]
    public void BuildDebugStats_SolverLimit_IsARangeOneValueOrTheSetting(double set, double floor, double bound, string value)
    {
        // Arrange
        var input = Full();
        var c = input.Engine!.Cadence;
        (c.SolverMaxStepS, c.SolverFloorS, c.SolverBoundS) = (set, floor, bound);

        // Act
        var got = Value(input, "choices", "solver-limit");

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  before a run, the run rows and the header say "No run yet" and no run facts.
    /// Why:   the report would look like the report of a run.
    /// ELI18: Without a run, the report says that there is no run.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("run", "clock", "No run yet")]
    [DataRow("choices", "tier", "No run yet")]
    [DataRow("display", "fps", "No run yet")]
    [DataRow("display", "picture-quality", "No run yet")]
    [DataRow("display", "cliffs", "No run yet")]
    [DataRow("display", "wind-glyphs", "No run yet")]
    [DataRow("hardware", "cores", "Not reported")]
    [DataRow("summary", "headline", "No run yet. This phone: cores not reported, memory class not reported.")]
    [DataRow("canDo", "speed", "No run has measured this phone yet. Start a run, or look here again during one.")]
    public void BuildDebugStats_BeforeARun_SaysSo(string group, string id, string value)
    {
        // Arrange
        var input = Bare();

        // Act
        var got = Value(input, group, id);

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  a view that cannot say differs from no run.
    /// Why:   the 2-D map would be reported as "No run yet".
    /// ELI18: The report tells the difference between no run and no information.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("fps", "Not available (this view keeps no frame statistics)")]
    [DataRow("picture-quality", "Not available (this view does not report a picture tier)")]
    [DataRow("cliffs", "Not available")]
    [DataRow("wind-glyphs", "Not available (this view draws no wind glyphs)")]
    public void BuildDebugStats_AViewWithoutFigures_SaysNotAvailable(string id, string value)
    {
        // Arrange
        var input = Full() with { Frames = null, Quality = null, Terrain = null, TerrainKnown = false, WindGlyphs = null };

        // Act
        var got = Value(input, "display", id);

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  the status word and the run text of the header follow the playback.
    /// Why:   a paused or finished run would be reported as live.
    /// ELI18: The top line says if the run goes on, waits or is done.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, 5530, false, "Live", "run 01:32:10")]
    [DataRow(false, 5530, false, "Paused", "run 01:32:10 (paused)")]
    [DataRow(false, 21600, false, "Finished", "run 06:00:00 (finished)")]
    [DataRow(true, 5530, true, "Demo engine", "run 01:32:10")]
    public void BuildDebugStats_Playback_SetsTheHeader(bool playing, double viewTime, bool mock, string status, string run)
    {
        // Arrange
        var full = Full();
        var input = full with { MockEngine = mock, Playback = full.Playback! with { Playing = playing, ViewTime = viewTime } };

        // Act
        var header = DebugStats.BuildDebugStats(input).Header;

        // Assert
        Assert.AreEqual((status, run), (header.Status, header.Run));
    }

    /// <summary>
    /// What:  the first two lines of the copy: title, time with offset, app, run clock, seed.
    /// Why:   a paste could not be dated or matched to a build.
    /// ELI18: A copied report says when and from which version it comes.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DebugStatsToText_Full_StartsWithTitleAndHeader()
    {
        // Arrange
        var page = DebugStats.BuildDebugStats(Full());

        // Act
        var lines = DebugStats.DebugStatsToText(page).Split('\n');

        // Assert
        CollectionAssert.AreEqual(
            new[] { "FireSim: Simulation debug statistics", "Copied 2026-10-11 14:32:05 (UTC+11) | app 0.3.0 (build BX3k9aQz, capacitor) | run 01:32:10 | seed 1" },
            lines.Take(2).ToArray());
    }

    /// <summary>
    /// What:  a half-hour, negative or zero offset is named.
    /// Why:   the time of a paste would be read in the wrong zone.
    /// ELI18: The report names the time zone correctly.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(-180, "(UTC-3)")]
    [DataRow(330, "(UTC+5:30)")]
    [DataRow(0, "(UTC)")]
    public void BuildDebugStats_Offset_IsNamed(double offset, string name)
    {
        // Arrange
        var full = Full();
        var input = full with { Clock = full.Clock with { TzOffsetMin = offset } };

        // Act
        var copied = DebugStats.BuildDebugStats(input).Header.CopiedAt;

        // Assert
        Assert.IsTrue(copied.EndsWith(name, StringComparison.Ordinal), copied);
    }

    /// <summary>
    /// What:  the copy of a dirty report holds no custom name, coordinate, scenario id or link.
    /// Why:   a paste would give away where the person is.
    /// ELI18: The copied report never says the place that you chose.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DebugStatsToText_CustomPlace_HoldsNoNamePositionIdOrLink()
    {
        // Arrange
        var full = Full();
        var input = full with
        {
            Errors =
            [
                $"unhandled rejection: TypeError: Failed to fetch https://api.open-meteo.com/v1/forecast?latitude=-33.715432&longitude=150.285123 for {CUSTOM_NAME}\n    at fetchWeather (index-BX3k9aQz.js:1:2)",
                "error: Could not build \"Smiths Creek Rd, 12 Example St\" at -33.7154321, 150.2851234 (index-BX3k9aQz.js:77)",
            ],
            Events = [.. Events(), new(NOW - 10_000, 60, EventKind.Tier, $"Started near {CUSTOM_NAME}.")],
        };

        // Act
        var text = DebugStats.DebugStatsToText(DebugStats.BuildDebugStats(input));

        // Assert
        var found = new[] { CUSTOM_NAME, "Smiths Creek", CUSTOM_ID, "33.7", "150.2", "http://", "https://" }.Where(text.Contains).ToArray();
        Assert.IsTrue(found.Length == 0 && text.Contains("<place>") && text.Contains("A custom place (its name and position are never copied)"), string.Join(", ", found));
    }

    /// <summary>
    /// What:  a bundled site is named by its own name.
    /// Why:   every report would say "A custom place" and be hard to use.
    /// ELI18: A built-in place is not secret, so the report names it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_BundledSite_IsNamed()
    {
        // Arrange
        var full = Full();
        var input = full with { Run = full.Run! with { Id = "katoomba-20261011T0300Z-now" } };

        // Act
        var place = Value(input, "run", "place");

        // Assert
        Assert.AreEqual("Katoomba – Narrow Neck & Megalong escarpment", place);
    }

    /// <summary>
    /// What:  only the last five uncaught errors, newest first.
    /// Why:   a flood of errors would hide the rest of the report.
    /// ELI18: The report keeps only the newest problems.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_ManyErrors_KeepsTheLastFiveNewestFirst()
    {
        // Arrange
        var input = Full() with { Errors = Enumerable.Range(0, 8).Select(n => $"error: boom {n} (x.js:1)").ToArray() };

        // Act
        var rows = DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "events").Rows.Where(r => r.Id.StartsWith('x')).Select(r => r.Value).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { 7, 6, 5, 4, 3 }.Select(n => $"error: boom {n} (x.js:1)").ToArray(), rows);
    }

    /// <summary>
    /// What:  an error text is cut to one line without links, long decimals or hidden names.
    /// Why:   an error message would carry an address or a position into a paste.
    /// ELI18: The program cleans an error message before it shows it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("a\nb", null, "a")]
    [DataRow("see https://x.test/?q=-33.7154,150.2851 now", null, "see <link> now")]
    [DataRow("at -33.7154321, 150.2851234 and 41.1 ms", null, "at <number>, <number> and 41.1 ms")]
    [DataRow("Place: Foo Bar", "Foo Bar", "Place: <place>")]
    [DataRow("plain string: near -33.54,150.41 (maps/place/Mount+Tomah+Botanic+Garden)", "Mount Tomah Botanic Garden", "plain string: near <position> (maps/place/<place>)")]
    [DataRow("no data for Mount%20Tomah%20Botanic%20Garden", "Mount Tomah Botanic Garden", "no data for <place>")]
    [DataRow("took 1.5, 2.5 and 41.1 ms", null, "took <position> and 41.1 ms")]
    [DataRow("", null, "Unknown error")]
    [DataRow("ab", "a", "ab")]
    public void ScrubError_Text_IsCleaned(string text, string? hidden, string expected)
    {
        // Arrange
        string[] hide = hidden is null ? [] : [hidden];

        // Act
        var got = DebugStats.ScrubError(text, hide);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  a long error text is cut at 160 characters.
    /// Why:   one error would fill the report.
    /// ELI18: The program shortens a very long message.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ScrubError_LongText_Has160Characters()
    {
        // Arrange
        var text = new string('x', 500);

        // Act
        var got = DebugStats.ScrubError(text);

        // Assert
        Assert.AreEqual(160, got.Length);
    }

    /// <summary>
    /// What:  recent events newest first, with wall clock, run clock and kind.
    /// Why:   the order of what happened could not be read.
    /// ELI18: The report lists what happened, the newest first.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_Events_AreNewestFirstWithClocksAndKind()
    {
        // Arrange
        var input = Full();

        // Act
        var rows = DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "events").Rows.Select(r => r.Label).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { "14:31:35 (run 00:30:00, speed)", "14:30:35 (run 00:00:00, tier)", "14:30:05 (run 00:00:00, start)" }, rows);
    }

    /// <summary>
    /// What:  each kind of event has its word.
    /// Why:   two kinds would look the same in a paste.
    /// ELI18: Each sort of event has its own short name.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(EventKind.Run, "start"), DataRow(EventKind.Tier, "tier"), DataRow(EventKind.Slow, "speed"), DataRow(EventKind.App, "app")]
    [DataRow(EventKind.Rewind, "rewind"), DataRow(EventKind.Restore, "restore"), DataRow(EventKind.LongSteps, "long steps"), DataRow(EventKind.History, "history")]
    public void BuildDebugStats_EventKind_HasItsWord(EventKind kind, string word)
    {
        // Arrange
        var input = Full() with { Events = [new(NOW, null, kind, "event")] };

        // Act
        var label = DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "events").Rows[0].Label;

        // Assert
        Assert.IsTrue(label.EndsWith($"(no run clock, {word})", StringComparison.Ordinal), label);
    }

    /// <summary>
    /// What:  40 events at most, the newest.
    /// Why:   the report would grow without limit.
    /// ELI18: The list of events has a maximum length.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_SixtyEvents_KeepsTheNewestForty()
    {
        // Arrange
        var input = Full() with { Events = Enumerable.Range(0, 60).Select(n => new LogEvent(NOW + n, null, EventKind.Run, $"e{n}")).ToArray() };

        // Act
        var rows = DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "events").Rows;

        // Assert
        Assert.AreEqual((40, "e59"), (rows.Length, rows[0].Value));
    }

    /// <summary>
    /// What:  a reduced user agent hides the model and the Android version, and no WebGL2 is said.
    /// Why:   the report would guess a phone model.
    /// ELI18: When the browser hides a fact, the report says that it is hidden.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("hardware", "model", "Hidden by the WebView")]
    [DataRow("hardware", "android", "Hidden by the WebView")]
    [DataRow("hardware", "battery", "Not available on this phone")]
    [DataRow("hardware", "arch", "Not reported (needs Client Hints)")]
    [DataRow("software", "webview", "Chromium-based browser 120")]
    [DataRow("software", "webgpu", "No")]
    [DataRow("software", "webgl2", "No: the 3-D view cannot run, the 2-D map is used")]
    [DataRow("software", "gpu", "Not available")]
    [DataRow("canDo", "graphics", "WebGL2 is not available, so the 3-D view cannot run and the 2-D map is used.")]
    public void BuildDebugStats_ReducedUserAgent_SaysWhatIsHidden(string group, string id, string value)
    {
        // Arrange
        var input = Full() with
        {
            Device = DeviceInfo.Now(new DeviceRawNow { UserAgent = UA_REDUCED, Cores = 4, MemoryGb = 3 }, android: true),
            DeviceLater = DeviceInfo.Later(new DeviceRawLater()),
        };

        // Act
        var got = Value(input, group, id);

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  while the slow facts are read, their rows say "Reading...".
    /// Why:   a fact not read yet would look absent.
    /// ELI18: The report says when it still waits for an answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("hardware", "refresh", "Reading...")]
    [DataRow("software", "graphics", "Reading...")]
    [DataRow("canDo", "graphics", "The graphics probe is still running.")]
    public void BuildDebugStats_SlowFactsPending_SaysReading(string group, string id, string value)
    {
        // Arrange
        var input = Full() with { DeviceLater = null };

        // Act
        var got = Value(input, group, id);

        // Assert
        Assert.AreEqual(value, got);
    }

    /// <summary>
    /// What:  the speed test is a fourth row only where the screen has the button, after the other three.
    /// Why:   the row would be missing, or would show where no test can run.
    /// ELI18: The speed measurement has its own line.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void BuildDebugStats_WithASpeedTest_AddsItAsTheFourthRow()
    {
        // Arrange
        var input = Full() with { SpeedTest = new SpeedTestFacts(SpeedTestState.Idle, null) };

        // Act
        var rows = DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "canDo").Rows;

        // Assert
        Assert.AreEqual("speed,memory,graphics,speed-test=Not run yet. Takes about 2 seconds.", $"{string.Join(",", rows.Select(r => r.Id))}={rows[^1].Value}");
    }

    /// <summary>
    /// What:  on a run computed on a computer, the speed test is not offered.
    /// Why:   a measurement of this device would be read as the speed of that run.
    /// ELI18: When another computer does the run, this device is not tested.
    /// </summary>
    [TestMethod]
    [TestCategory("SpeedTest")]
    public void BuildDebugStats_DesktopRun_ReplacesTheSpeedTestRow()
    {
        // Arrange
        var input = Full() with { SpeedTest = new SpeedTestFacts(SpeedTestState.Idle, null), Desktop = new DesktopFacts("Studio PC", "8 cores", "Desktop Studio PC, 8 cores") };

        // Act
        var ids = string.Join(",", DebugStats.BuildDebugStats(input).Groups.Single(g => g.Id == "canDo").Rows.Select(r => r.Id));

        // Assert
        Assert.AreEqual("speed,memory,graphics,speed-test-desktop", ids);
    }

    /// <summary>
    /// What:  the rows of a desktop run name the desktop; a run started again here names this phone.
    /// Why:   desktop speeds would be read as the speeds of this device.
    /// ELI18: The report says which computer did the work.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, "summary", "headline", "On the desktop (Studio PC, 8 cores): Standard (3-D air), computing about 871×")]
    [DataRow(false, "canDo", "speed", "On the desktop the 3-D air step takes about 6.2 ms")]
    [DataRow(false, "choices", "requested", "Auto (decided when the run starts, from a short timing test on the desktop)")]
    [DataRow(false, "run", "engine-where", "WHERE")]
    [DataRow(true, "summary", "headline", "Standard (3-D air), computing about 871×")]
    [DataRow(true, "canDo", "speed", "On this phone the 3-D air step")]
    [DataRow(true, "choices", "requested", "Auto (decided when the run starts, from a short timing test on this phone)")]
    public void BuildDebugStats_DesktopRun_SaysWhichComputer(bool restarted, string group, string id, string start)
    {
        // Arrange
        var input = Full() with { Desktop = new DesktopFacts("Studio PC", "8 cores", "WHERE", Restarted: restarted) };

        // Act
        var got = Value(input, group, id);

        // Assert
        Assert.IsTrue(got.StartsWith(start, StringComparison.Ordinal), got);
    }

    /// <summary>
    /// What:  a run with a finer detail is labelled in the Run group, the one line and the copy.
    /// Why:   a result that is not validated could be taken for a standard run.
    /// ELI18: A finer run is always marked as not validated.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuildDebugStats_FinerDetail_IsLabelledEverywhere()
    {
        // Arrange
        const string label = "Finer grid, results differ, not validated";
        var full = Full();
        var input = full with { Run = full.Run! with { FireCellM = 10, Detail = new RunDetail($"{label} · 10 m cells", label, "Finest level.") } };

        // Act
        var page = DebugStats.BuildDebugStats(input);

        // Assert
        var missing = new (string Name, bool Ok)[]
        {
            ("row", Row(page, "run", "detail").Value == label),
            ("headline", Row(page, "summary", "headline").Value.StartsWith(label, StringComparison.Ordinal)),
            ("run summary", page.Groups.Single(g => g.Id == "run").Summary.Contains("(finer grid, results differ, not validated)")),
            ("first lines", DebugStats.DebugStatsToText(page).Split('\n')[1].EndsWith($"| {label} · 10 m cells", StringComparison.Ordinal)),
        }.Where(x => !x.Ok).Select(x => x.Name).ToArray();
        Assert.AreEqual("", string.Join(", ", missing));
    }

    /// <summary>
    /// What:  the slice recording row in each state.
    /// Why:   the report would not say that nothing is recorded, or why.
    /// ELI18: The report says what the recorder of the air picture does.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("off", null, 0, "Off", null)]
    [DataRow("off", "preset", 0, "Off", "A preset follows the wind and the fire, so it is not recorded")]
    [DataRow("off", "chord", 0, "Off", "The Layers line is not recorded")]
    [DataRow("waiting", null, 0, "Waiting for the simulation to run", null)]
    [DataRow("failed", null, 0, "Stopped", "The recorder met an error and stopped; the slice itself is not affected")]
    [DataRow("recording", null, 42, "42 slices, 2.0 MB of 6.3 MB", "Recorded from 11:30 to 12:40; 3-D air; 48.7 KB a slice")]
    [DataRow("recording", null, 1, "1 slice, 48.7 KB of 6.3 MB", "Recorded from 11:30 to 12:40; 3-D air; 48.7 KB a slice")]
    public void BuildDebugStats_SliceRecording_SaysItsState(string state, string? offFor, int count, string value, string? note)
    {
        // Arrange
        var status = new SliceRecordingStatus { State = state, OffFor = offFor, Count = count, Bytes = count * 48_696, BudgetBytes = 6 * 1048576 };
        var input = Full() with { SliceRecording = new SliceRecordingFacts(status, count > 0 ? "11:30 to 12:40" : null) };

        // Act
        var row = Row(DebugStats.BuildDebugStats(input), "memory", "slice-recording");

        // Assert
        Assert.AreEqual((value, note), (row.Value, row.Note));
    }
}
