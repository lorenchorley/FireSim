// The controller the screens drive a simulation with. From src/sim/protocol.ts (SimController, SimEvents, SimOptionKey).
namespace Fs.App.Contracts;

public enum SimOptionKey { Coupling, Embers, MountainPhenomena, MaxEmbers, SnapshotInterval, MaxStepS }

/// <summary>Speed is simulated seconds per wall-clock second; Until is the time the current run heads for.</summary>
public sealed record SimStatus(double Time, bool Running, double Speed, double? Until = null);

/// <summary>Events are raised on any thread: a screen goes through InvokeAsync before it renders.</summary>
public interface ISimController : IDisposable
{
    event Action<IReadOnlyList<Insight>>? Ready;
    event Action<SimSnapshot>? Snapshot;
    event Action<SimStatus>? Status;
    event Action<string>? Error;
    event Action<double>? Rewound;

    Task<IReadOnlyList<Insight>> Init(ScenarioData scenario);
    void Run(double until);
    void Pause();
    void Ignite(Ignition ignition);
    void Edit(ScenarioEdit edit, double time);
    void RemoveEdit(string id);
    void RemoveIgnition(string id);
    void Rewind(double time);
    /// <summary>Embers and MountainPhenomena take 0 or 1.</summary>
    void SetOption(SimOptionKey key, double value);
    void SetQuality(QualityTier tier);
    Task<CellExplanation> Explain(double x, double y, double? time = null);
}
