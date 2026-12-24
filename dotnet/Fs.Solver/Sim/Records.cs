// src/sim/records.ts: the recorded user actions of a run.
namespace Fs.Solver.Sim;

public abstract class RecordBody
{
    public sealed class Ignite : RecordBody
    {
        public required Ignition Ignition { get; set; }
    }

    public sealed class Edit : RecordBody
    {
        [WireName("edit")] public required ScenarioEdit ScenarioEdit { get; set; }
    }

    public sealed class RemoveEdit : RecordBody
    {
        public required string Id { get; set; }
    }

    public sealed class Option : RecordBody
    {
        public required SimOptionKey Key { get; set; }
        public required SimOptionValue Value { get; set; }
    }

    public sealed class Quality : RecordBody
    {
        public required QualityTier Tier { get; set; }
    }
}

public sealed class SimRecord
{
    public required int Seq { get; set; }
    public required double Time { get; set; }
    public required RecordBody Body { get; set; }
}

public static class Records
{
    /// <summary>(time, seq) order.</summary>
    public static int RecordOrder(SimRecord a, SimRecord b)
    {
        double d = a.Time - b.Time;
        return d > 0 ? 1 : d < 0 ? -1 : a.Seq - b.Seq;
    }

    /// <summary>
    /// Active edits after applying <paramref name="applied"/> (record seqs in application order): an edit replaces an
    /// active edit with the same id (moving to the end), a removal drops it.
    /// </summary>
    public static (FuelEdit[] Fuel, WindEdit[] Wind, WindDirectionEdit[] WindDirection) ActiveEdits(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied)
    {
        var list = new List<ScenarioEdit>();
        foreach (int seq in applied)
        {
            if (!records.TryGetValue(seq, out SimRecord? r)) continue;
            if (r.Body is RecordBody.Edit edit)
            {
                int i = list.FindIndex(e => e.Id == edit.ScenarioEdit.Id);
                if (i >= 0) list.RemoveAt(i);
                list.Add(edit.ScenarioEdit);
            }
            else if (r.Body is RecordBody.RemoveEdit remove)
            {
                int i = list.FindIndex(e => e.Id == remove.Id);
                if (i >= 0) list.RemoveAt(i);
            }
        }
        return ([.. list.OfType<FuelEdit>()], [.. list.OfType<WindEdit>()], [.. list.OfType<WindDirectionEdit>()]);
    }

    /// <summary>The seqs of records that change the fuel map (fuel edits and their removals), in application order.</summary>
    public static int[] FuelSequence(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied)
    {
        var @out = new List<int>();
        var fuelIds = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (int seq in applied)
        {
            if (!records.TryGetValue(seq, out SimRecord? r)) continue;
            if (r.Body is RecordBody.Edit edit)
            {
                bool fuel = edit.ScenarioEdit is FuelEdit;
                fuelIds[edit.ScenarioEdit.Id] = fuel;
                if (fuel) @out.Add(seq);
            }
            else if (r.Body is RecordBody.RemoveEdit remove && fuelIds.GetValueOrDefault(remove.Id)) @out.Add(seq);
        }
        return [.. @out];
    }

    public static bool SameSequence(IReadOnlyList<int> a, IReadOnlyList<int> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i] != b[i]) return false;
        return true;
    }
}
