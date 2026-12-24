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
    public static int RecordOrder(SimRecord a, SimRecord b) => throw new NotImplementedException();
    public static (FuelEdit[] Fuel, WindEdit[] Wind, WindDirectionEdit[] WindDirection) ActiveEdits(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied)
        => throw new NotImplementedException();
    public static int[] FuelSequence(IReadOnlyDictionary<int, SimRecord> records, IReadOnlyList<int> applied) => throw new NotImplementedException();
    public static bool SameSequence(IReadOnlyList<int> a, IReadOnlyList<int> b) => throw new NotImplementedException();
}
