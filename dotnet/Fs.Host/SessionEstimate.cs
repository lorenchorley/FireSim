// What one session is expected to need in memory, from what the scenario claims. Port of desktop/sessionEstimate.ts, with the
// constants it takes from src/scenario/memoryModel.ts (atmosphereGrid, ENGINE_BYTES.high) and src/sim/params.ts.
using System.Text.Json;

namespace Fs.Host;

public sealed record SessionSize(double FrameBytes, double FireCells, double ExtentM, double MaxEmbers, double HiResCells = 0);

public readonly record struct SessionVerdict(bool Ok, double Estimate, double Limit);

public static class SessionEstimate
{
    public const double ModelMargin = 2;
    public const double HiResBytesPerCell = 12;
    public const double MinCellM = 1;

    private const double MaxEmbersHigh = 4000; // SIM_PARAMS.maxEmbersByTier.high
    private const double CheckpointRing = 8;
    private const double CheckpointMaxBytes = 80e6;
    private const double RingCheckpointGrowthBytes = 400_000;

    private readonly record struct Part(double PerCell, double PerColumn = 0, double Fixed = 0, double PerEmber = 0);

    // ENGINE_BYTES.high
    private static readonly Part[] Engine =
    [
        new(548.4, 0, 57_000), // fire
        new(105.4, 60), // explain
        new(121, 0, 8016), // moisture
        new(158), // fuel
        new(35.1, 0, 33), // rasters
        new(259.7, 14_230.5, 70_100), // atmosphere
        new(37, 20.6, 37_800, 107), // embers
    ];
    private static readonly Part Checkpoint = new(95.1, 1094.6, 6800);

    /// <summary>A value of the decoded message: null is JavaScript's undefined.</summary>
    private static JsonElement? Get(JsonElement? of, string name) =>
        of is { ValueKind: JsonValueKind.Object } o && !IsPlaceholder(o) && o.TryGetProperty(name, out var v) ? v : null;

    private static bool IsPlaceholder(JsonElement o) => o.TryGetProperty("$num", out _) || o.TryGetProperty("$ta", out _);

    /// <summary><c>typeof x === 'object' &amp;&amp; x !== null</c>.</summary>
    private static bool IsObject(JsonElement? x) =>
        x is { ValueKind: JsonValueKind.Array } || (x is { ValueKind: JsonValueKind.Object } o && (o.TryGetProperty("$ta", out _) || !o.TryGetProperty("$num", out _)));

    /// <summary>Absent is 0, a positive finite number is itself, anything else that is there is Infinity.</summary>
    private static double Claim(JsonElement? x)
    {
        if (x is not { } v) return 0;
        // A $num placeholder is NaN, an infinity or -0: none is a positive finite number.
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out var d) || !double.IsFinite(d) || d <= 0) return double.PositiveInfinity;
        return d;
    }

    private static double Times(double a, double b) => double.IsPositiveInfinity(a) || double.IsPositiveInfinity(b) ? double.PositiveInfinity : a * b;

    private static (double Cells, double Span) GridClaim(JsonElement? grid)
    {
        if (!IsObject(grid)) return (0, 0);
        var side = Math.Max(Claim(Get(grid, "nx")), Claim(Get(grid, "ny")));
        var size = Get(grid, "cellSize");
        var cell = Claim(size);
        return (Times(side, side), size is not null && cell < MinCellM ? double.PositiveInfinity : Times(side, cell));
    }

    private static double HiResClaim(JsonElement? hi)
    {
        if (hi is not { } h || h.ValueKind == JsonValueKind.Null) return 0;
        if (!IsObject(hi)) return double.PositiveInfinity;
        var grid = Get(hi, "grid");
        var cells = IsObject(grid) ? Times(Claim(Get(grid, "nx")), Claim(Get(grid, "ny"))) : 0;
        var e = Get(hi, "elevation");
        var length = e is { ValueKind: JsonValueKind.Object } a && a.TryGetProperty("$ta", out _) && a.TryGetProperty("n", out var n) ? n.GetDouble() : -1;
        return cells > 0 && cells == length ? cells : double.PositiveInfinity;
    }

    /// <summary>The size a decoded <c>init</c> scenario claims; what is not a scenario counts as nothing.</summary>
    public static SessionSize SizeOfScenario(double frameBytes, JsonElement? scenario)
    {
        var s = IsObject(scenario) ? scenario : null;
        var terrain = GridClaim(Get(Get(s, "terrain"), "grid"));
        var fuel = GridClaim(Get(Get(s, "fuel"), "grid"));
        var claimed = Claim(Get(Get(s, "options"), "maxEmbers"));
        return new SessionSize(
            double.IsFinite(frameBytes) && frameBytes > 0 ? frameBytes : 0,
            Math.Max(terrain.Cells, fuel.Cells),
            Math.Max(Claim(Get(s, "extent")), Math.Max(terrain.Span, fuel.Span)),
            Math.Max(MaxEmbersHigh, Math.Floor(claimed)),
            HiResClaim(Get(s, "terrainHiRes")));
    }

    public static double EstimateSessionBytes(SessionSize size)
    {
        if (!double.IsFinite(size.FrameBytes) || !double.IsFinite(size.FireCells) || !double.IsFinite(size.ExtentM) || !double.IsFinite(size.MaxEmbers) || !double.IsFinite(size.HiResCells))
            return double.PositiveInfinity;
        // atmosphereGrid(extent, 'high')
        var cellM = Math.Min(270, Math.Max(100, size.ExtentM / 60));
        var n = Math.Max(1, Math.Floor(size.ExtentM / cellM + 0.5));
        var columns = n * n;
        double Of(Part c) => c.PerCell * size.FireCells + c.PerColumn * columns + c.PerEmber * size.MaxEmbers + c.Fixed;
        double engine = 0;
        foreach (var part in Engine) engine += Of(part);
        engine += HiResBytesPerCell * size.HiResCells;
        var cp0 = Of(Checkpoint);
        var ring = Math.Min(CheckpointMaxBytes, CheckpointRing * (cp0 + RingCheckpointGrowthBytes));
        return Math.Floor(ModelMargin * (engine + cp0 + ring) + 2 * size.FrameBytes + 0.5);
    }

    /// <summary>No limit (null): always.</summary>
    public static SessionVerdict CheckSize(SessionSize size, double? limitBytes)
    {
        var estimate = EstimateSessionBytes(size);
        var limit = limitBytes ?? double.PositiveInfinity;
        return new SessionVerdict(estimate <= limit, estimate, limit);
    }

    public static SessionVerdict CheckSession(double frameBytes, JsonElement? scenario, double? limitBytes) => CheckSize(SizeOfScenario(frameBytes, scenario), limitBytes);

    /// <summary>The size of a running session after <c>setOption('maxEmbers', value)</c>.</summary>
    public static SessionSize WithMaxEmbers(SessionSize size, JsonElement? value) =>
        size with { MaxEmbers = Math.Max(MaxEmbersHigh, Math.Floor(value is null ? double.PositiveInfinity : Claim(value))) };
}
