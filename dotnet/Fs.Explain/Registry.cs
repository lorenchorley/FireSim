// src/explain/registry.ts: the one card registry (spec §10.1–§10.2, D33), one rule per InsightKind.
using Fs.Explain.Rules;

namespace Fs.Explain;

public static class Registry
{
    /// <summary>Every InsightKind, in the order of the contract (also the engine's deterministic rule order).</summary>
    public static readonly IReadOnlyList<InsightKind> InsightKinds = Array.AsReadOnly(Enum.GetValues<InsightKind>());

    public static readonly IReadOnlyDictionary<InsightKind, InsightRule> InsightRules = Build();

    /// <summary>Rules in registry order.</summary>
    public static readonly IReadOnlyList<InsightRule> RuleList = Array.AsReadOnly(InsightKinds.Select(k => InsightRules[k]).ToArray());

    static Dictionary<InsightKind, InsightRule> Build()
    {
        var reg = new Dictionary<InsightKind, InsightRule>();
        foreach (InsightRule r in TerrainRules.Rules.Concat(FireRules.Rules).Concat(WeatherRules.Rules).Concat(GeneralRules.Rules))
        {
            if (!reg.TryAdd(r.Kind, r)) throw new InvalidOperationException($"duplicate insight rule {r.Kind}");
        }
        foreach (InsightKind k in Enum.GetValues<InsightKind>())
        {
            if (!reg.ContainsKey(k)) throw new InvalidOperationException($"missing insight rule {k}");
        }
        return reg;
    }
}
