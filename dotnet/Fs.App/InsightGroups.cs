// One card per kind of insight, the "pause on danger" gate and the count of new cards. From src/ui/insightGroups.ts.
namespace Fs.App;

public sealed class InsightGroup
{
    public required InsightKind Kind { get; init; }
    /// <summary>The newest instance of the most severe level seen.</summary>
    public required Insight Lead { get; set; }
    public int Count { get; set; }
    public double First { get; set; }
    public double Last { get; set; }
}

public static class InsightGroups
{
    private static int Rank(InsightSeverity s) => s == InsightSeverity.Danger ? 2 : s == InsightSeverity.Watch ? 1 : 0;

    /// <summary>Group insights by kind; groups sorted newest activity first.</summary>
    public static List<InsightGroup> GroupInsights(IEnumerable<Insight> list)
    {
        var by = new Dictionary<InsightKind, InsightGroup>();
        var order = new List<InsightGroup>();
        foreach (var i in list)
        {
            if (!by.TryGetValue(i.Kind, out var g))
            {
                by[i.Kind] = g = new InsightGroup { Kind = i.Kind, Lead = i, Count = 1, First = i.Time, Last = i.Time };
                order.Add(g);
                continue;
            }

            g.Count++;
            g.First = Math.Min(g.First, i.Time);
            g.Last = Math.Max(g.Last, i.Time);
            var r = Rank(i.Severity) - Rank(g.Lead.Severity);
            if (r > 0 || (r == 0 && i.Time >= g.Lead.Time)) g.Lead = i;
        }

        // OrderBy is stable, like the sort of the TypeScript: ties keep the order of first appearance.
        return order.OrderByDescending(g => g.Last).ThenByDescending(g => Rank(g.Lead.Severity)).ToList();
    }
}

/// <summary>Which newly revealed Danger cards trigger the opt-in reactions.</summary>
public sealed class DangerGate(double gapS = 3600)
{
    private readonly Dictionary<InsightKind, double> _notified = [];
    private readonly Dictionary<InsightKind, double> _paused = [];

    public (bool Notify, bool Pause) Decide(Insight i)
    {
        if (i.Severity != InsightSeverity.Danger) return (false, false);
        var notify = !_notified.TryGetValue(i.Kind, out var last) || i.Time - last >= gapS || i.Time < last;
        if (notify) _notified[i.Kind] = i.Time;
        var pause = !_paused.ContainsKey(i.Kind);
        if (pause) _paused[i.Kind] = i.Time;
        return (notify, pause);
    }

    /// <summary>Forget decisions made for insights after <paramref name="t"/> (the run was rewound).</summary>
    public void Reset(double t)
    {
        foreach (var m in new[] { _notified, _paused })
            foreach (var k in m.Where(p => p.Value > t).Select(p => p.Key).ToList()) m.Remove(k);
    }
}

/// <summary>Revealed cards the user has not looked at since the Insights tab was last open.</summary>
public sealed class UnseenTracker
{
    private List<(string Id, InsightKind Kind, double Time, bool Danger)> _entries = [];
    private readonly HashSet<string> _ids = [];

    public bool Add(Insight i)
    {
        if (!_ids.Add(i.Id)) return false;
        _entries.Add((i.Id, i.Kind, i.Time, i.Severity == InsightSeverity.Danger));
        if (_entries.Count > 5000)
        {
            var n = _entries.Count - 5000;
            foreach (var d in _entries.Take(n)) _ids.Remove(d.Id);
            _entries.RemoveRange(0, n);
        }

        return true;
    }

    public int Count(double viewTime = double.PositiveInfinity) => _entries.Where(e => e.Time <= viewTime + 1).Select(e => e.Kind).Distinct().Count();

    public int DangerCount(double viewTime = double.PositiveInfinity) => _entries.Where(e => e.Danger && e.Time <= viewTime + 1).Select(e => e.Kind).Distinct().Count();

    public void MarkSeen()
    {
        _entries = [];
        _ids.Clear();
    }

    public void Reset(double t)
    {
        _entries = _entries.Where(e => e.Time <= t).ToList();
        _ids.Clear();
        foreach (var e in _entries) _ids.Add(e.Id);
    }
}
