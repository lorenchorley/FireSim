// src/sim/records.ts: the recorded user actions of a run, applied in (time, insertion) order.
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
    public static int RecordOrder(SimRecord a, SimRecord b)
    {
        double d = a.Time - b.Time;
        if (d < 0) return -1;
        if (d > 0) return 1;
        return a.Seq.CompareTo(b.Seq);
    }

    public static (FuelEdit[] Fuel, WindEdit[] Wind, WindDirectionEdit[] WindDirection) ActiveEdits(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied)
    {
        var list = new List<ScenarioEdit>();
        for (int a = 0; a < applied.Count; a++)
        {
            if (!records.TryGetValue(applied[a], out SimRecord? r)) continue;
            if (r.Body is RecordBody.Edit e)
            {
                int i = list.FindIndex(x => x.Id == e.ScenarioEdit.Id);
                if (i >= 0) list.RemoveAt(i);
                list.Add(e.ScenarioEdit);
            }
            else if (r.Body is RecordBody.RemoveEdit rm)
            {
                int i = list.FindIndex(x => x.Id == rm.Id);
                if (i >= 0) list.RemoveAt(i);
            }
        }
        var fuel = new List<FuelEdit>();
        var wind = new List<WindEdit>();
        var windDirection = new List<WindDirectionEdit>();
        foreach (ScenarioEdit e in list)
        {
            if (e is FuelEdit f) fuel.Add(f);
            else if (e is WindEdit w) wind.Add(w);
            else windDirection.Add((WindDirectionEdit)e);
        }
        return (fuel.ToArray(), wind.ToArray(), windDirection.ToArray());
    }

    public static int[] FuelSequence(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied)
    {
        var @out = new List<int>();
        var isFuel = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (int a = 0; a < applied.Count; a++)
        {
            int seq = applied[a];
            if (!records.TryGetValue(seq, out SimRecord? r)) continue;
            if (r.Body is RecordBody.Edit e)
            {
                isFuel[e.ScenarioEdit.Id] = e.ScenarioEdit is FuelEdit;
                if (e.ScenarioEdit is FuelEdit) @out.Add(seq);
            }
            else if (r.Body is RecordBody.RemoveEdit rm && isFuel.TryGetValue(rm.Id, out bool fuel) && fuel) @out.Add(seq);
        }
        return @out.ToArray();
    }

    public static bool SameSequence(IReadOnlyList<int> a, IReadOnlyList<int> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i] != b[i]) return false;
        return true;
    }
}
