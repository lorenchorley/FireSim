// src/sim/protocol.ts: the messages between the app and the simulation, and the controller interface.
// The events of SimEvents are the OnReady, OnSnapshot, OnStatus, OnError and OnRewound methods of the controller.
namespace Fs.Solver.Sim;

public enum SimOptionKey
{
    [Wire("coupling")] Coupling,
    [Wire("embers")] Embers,
    [Wire("mountainPhenomena")] MountainPhenomena,
    [Wire("maxEmbers")] MaxEmbers,
    [Wire("snapshotInterval")] SnapshotInterval,
    [Wire("maxStepS")] MaxStepS,
}

/// <summary>The value of a setOption message: <c>number | boolean</c>.</summary>
public readonly record struct SimOptionValue
{
    private SimOptionValue(double number, bool? flag) { Number = number; Flag = flag; }

    public double Number { get; }
    /// <summary>Set when the value is a boolean.</summary>
    public bool? Flag { get; }
    public static implicit operator SimOptionValue(double v) => new(v, null);
    public static implicit operator SimOptionValue(bool v) => new(0, v);
}

/// <summary>A message of the link (<c>WireMessage</c> of the codec).</summary>
public abstract class WireMessage
{
    /// <summary>The <c>type</c> discriminator.</summary>
    public abstract string Type { get; }
}

public abstract class ToWorker : WireMessage
{
    public sealed class Init : ToWorker
    {
        public override string Type => "init";
        public required ScenarioData Scenario { get; set; }
    }

    public sealed class Run : ToWorker
    {
        public override string Type => "run";
        public required double Until { get; set; }
    }

    public sealed class Pause : ToWorker
    {
        public override string Type => "pause";
    }

    public sealed class Ignite : ToWorker
    {
        public override string Type => "ignite";
        public required Ignition Ignition { get; set; }
    }

    public sealed class Edit : ToWorker
    {
        public override string Type => "edit";
        [WireName("edit")] public required ScenarioEdit ScenarioEdit { get; set; }
        /// <summary>Simulation time from which the edit applies (s). Wire name <c>time</c>; <c>ScenarioEdit</c> is <c>edit</c>.</summary>
        public required double Time { get; set; }
    }

    public sealed class RemoveEdit : ToWorker
    {
        public override string Type => "removeEdit";
        public required string Id { get; set; }
    }

    public sealed class RemoveIgnition : ToWorker
    {
        public override string Type => "removeIgnition";
        public required string Id { get; set; }
    }

    public sealed class Explain : ToWorker
    {
        public override string Type => "explain";
        public required double X { get; set; }
        public required double Y { get; set; }
        public required double ReqId { get; set; }
        public double? Time { get; set; }
    }

    public sealed class Rewind : ToWorker
    {
        public override string Type => "rewind";
        public required double Time { get; set; }
    }

    public sealed class SetOption : ToWorker
    {
        public override string Type => "setOption";
        public required SimOptionKey Key { get; set; }
        public required SimOptionValue Value { get; set; }
    }

    public sealed class SetQuality : ToWorker
    {
        public override string Type => "setQuality";
        public required QualityTier Tier { get; set; }
    }
}

public sealed class SimStatus
{
    public required double Time { get; set; }
    public required bool Running { get; set; }
    public required double Speed { get; set; }
    public double? Until { get; set; }
}

public abstract class FromWorker : WireMessage
{
    public sealed class Ready : FromWorker
    {
        public override string Type => "ready";
        public required Insight[] ForecastInsights { get; set; }
    }

    public sealed class Snapshot : FromWorker
    {
        public override string Type => "snapshot";
        [WireName("snapshot")] public required SimSnapshot SimSnapshot { get; set; }
    }

    public sealed class Explain : FromWorker
    {
        public override string Type => "explain";
        public required double ReqId { get; set; }
        public required CellExplanation Explanation { get; set; }
    }

    public sealed class Status : FromWorker
    {
        public override string Type => "status";
        public required double Time { get; set; }
        public required bool Running { get; set; }
        public required double Speed { get; set; }
        public double? Until { get; set; }
    }

    public sealed class Error : FromWorker
    {
        public override string Type => "error";
        public required string Message { get; set; }
    }

    public sealed class Rewound : FromWorker
    {
        public override string Type => "rewound";
        public required double Time { get; set; }
    }
}

public interface ISimController : IDisposable
{
    Task<Insight[]> Init(ScenarioData scenario);
    void Run(double until);
    void Pause();
    void Ignite(Ignition ignition);
    void Edit(ScenarioEdit edit, double time);
    void RemoveEdit(string id);
    void RemoveIgnition(string id);
    void Rewind(double time);
    void SetOption(SimOptionKey key, SimOptionValue value);
    void SetQuality(QualityTier tier);
    Task<CellExplanation> Explain(double x, double y, double? time = null);
    /// <summary>Each On method returns the way to take the callback off.</summary>
    Action OnReady(Action<Insight[]> cb);
    Action OnSnapshot(Action<SimSnapshot> cb);
    Action OnStatus(Action<SimStatus> cb);
    Action OnError(Action<string> cb);
    Action OnRewound(Action<double> cb);
}
