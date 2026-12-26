// What one session is expected to need in memory, from what the scenario claims. Port of desktop/sessionEstimate.ts. The bytes
// of each part of the engine are those of Fs.Scenario (MemoryModel), the limits of the checkpoints those of Fs.Solver (SimParams).
using System.Text.Json;
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using MemoryPart = Fs.Scenario.MemoryPart;

namespace Fs.Host;

public sealed record SessionSize(double FrameBytes, double FireCells, double ExtentM, double MaxEmbers, double HiResCells = 0);

public readonly record struct SessionVerdict(bool Ok, double Estimate, double Limit);

public static class SessionEstimate
{
    public const double ModelMargin = 2;
    public const double HiResBytesPerCell = 12;
    public const double MinCellM = 1;

    private static readonly double MaxEmbersHigh = SimParams.MaxEmbersByTier(QualityTier.High);

    // The order of the sum: the TypeScript's.
    private static readonly MemoryPart[] Parts = [MemoryPart.Fire, MemoryPart.Explain, MemoryPart.Moisture, MemoryPart.Fuel, MemoryPart.Rasters, MemoryPart.Atmosphere, MemoryPart.Embers];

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
        var columns = MemoryModel.AtmosphereGrid(size.ExtentM, QualityTier.High).Columns;
        var parts = MemoryModel.EngineBytes[QualityTier.High];
        double Of(PartCoeffs c) => c.PerCell * size.FireCells + c.PerColumn * columns + c.PerEmber * size.MaxEmbers + c.Fixed;
        double engine = 0;
        foreach (var part in Parts) engine += Of(parts[part]);
        engine += HiResBytesPerCell * size.HiResCells;
        var cp0 = Of(parts[MemoryPart.Checkpoint]);
        var ring = Math.Min(SimParams.CheckpointMaxBytes, SimParams.CheckpointRing * (cp0 + MemoryModel.RingCheckpointGrowthBytes));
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
