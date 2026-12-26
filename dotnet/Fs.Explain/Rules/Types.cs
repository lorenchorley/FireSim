// src/explain/rules/types.ts: the contract of an insight rule (spec §10.1), one per InsightKind.
namespace Fs.Explain.Rules;

public delegate List<Candidate> DetectFn(CycleContext ctx);

public sealed record InsightRule
{
    public required InsightKind Kind { get; init; }
    /// <summary>"P0", "P1" or "P2".</summary>
    public required string Priority { get; init; }
    /// <summary>Cycles with score ≥ 1 before the card is shown (default 2).</summary>
    public required double Persistence { get; init; }
    /// <summary>Cool-down (s) after the card turns off (default 900).</summary>
    public required double Cooldown { get; init; }
    /// <summary>[H] kind-level duplicate suppression radius (m); 0 = keys only.</summary>
    public required double DedupRadiusM { get; init; }
    /// <summary>The detector on a prepared context.</summary>
    public required DetectFn Detector { get; init; }
    public required Func<Candidate, CardText> Render { get; init; }
    /// <summary>Called when a candidate of this rule is shown (daily cards record their day).</summary>
    public Action<Candidate, EngineMemory>? OnShown { get; init; }

    /// <summary>Accepts the engine's shared per-cycle context; with the view alone it builds a stand-alone one.</summary>
    public List<Candidate> Detect(SimStateView s, CycleContext? ctx = null) => Detector(ctx ?? Context.StandaloneContext(s));
}

public static class Types
{
    public static int SevRank(InsightSeverity s) => s == InsightSeverity.Danger ? 2 : s == InsightSeverity.Watch ? 1 : 0;

    /// <summary>Build a rule from a context-based detector.</summary>
    public static InsightRule MakeRule(
        InsightKind kind, DetectFn detect, string priority = "P0", double persistence = Params.Engine.Persistence,
        double cooldown = Params.Engine.CooldownS, double dedupRadiusM = Params.Engine.DedupRadiusM,
        Action<Candidate, EngineMemory>? onShown = null) => new()
    {
        Kind = kind,
        Priority = priority,
        Persistence = persistence,
        Cooldown = cooldown,
        DedupRadiusM = dedupRadiusM,
        Detector = detect,
        Render = c => Text.CardTexts[kind](c),
        OnShown = onShown,
    };

    /// <summary>Candidate helper.</summary>
    public static Candidate Cand(string key, double x, double y, double score, InsightSeverity severity, Values values) =>
        new() { Key = key, X = x, Y = y, Score = score, Severity = severity, Values = values };

    /// <summary>Keep, per key, the candidate with the higher severity (then score).</summary>
    public static List<Candidate> MergeByKey(IEnumerable<Candidate> list)
    {
        var m = new OrderedDictionary<string, Candidate>(StringComparer.Ordinal);
        foreach (var c in list)
        {
            if (!m.TryGetValue(c.Key, out var o) || SevRank(c.Severity) > SevRank(o.Severity) || (c.Severity == o.Severity && c.Score > o.Score)) m[c.Key] = c;
        }
        return [.. m.Values];
    }
}
