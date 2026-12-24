// src/sim/client.ts: the controllers of the simulation.
namespace Fs.Solver.Sim;

public abstract class ProtocolController : ISimController
{
    protected bool Disposed;

    protected abstract void Send(ToWorker msg);
    protected virtual void Receive(FromWorker msg) => throw new NotImplementedException();
    public virtual Task<Insight[]> Init(ScenarioData scenario) => throw new NotImplementedException();
    public virtual void Run(double until) => throw new NotImplementedException();
    public virtual void Pause() => throw new NotImplementedException();
    public virtual void Ignite(Ignition ignition) => throw new NotImplementedException();
    public virtual void Edit(ScenarioEdit edit, double time) => throw new NotImplementedException();
    public virtual void RemoveEdit(string id) => throw new NotImplementedException();
    public virtual void RemoveIgnition(string id) => throw new NotImplementedException();
    public virtual void Rewind(double time) => throw new NotImplementedException();
    public virtual void SetOption(SimOptionKey key, SimOptionValue value) => throw new NotImplementedException();
    public virtual void SetQuality(QualityTier tier) => throw new NotImplementedException();
    public virtual Task<CellExplanation> Explain(double x, double y, double? time = null) => throw new NotImplementedException();
    public Action OnReady(Action<Insight[]> cb) => throw new NotImplementedException();
    public Action OnSnapshot(Action<SimSnapshot> cb) => throw new NotImplementedException();
    public Action OnStatus(Action<SimStatus> cb) => throw new NotImplementedException();
    public Action OnError(Action<string> cb) => throw new NotImplementedException();
    public Action OnRewound(Action<double> cb) => throw new NotImplementedException();
    public virtual void Dispose() => throw new NotImplementedException();
}

/// <summary>The controller that runs the host in this process.</summary>
public sealed class LocalSimController : ProtocolController
{
    public LocalSimController(SimHostOptions? opts = null) => throw new NotImplementedException();

    public Simulation? Simulation => throw new NotImplementedException();
    protected override void Send(ToWorker msg) => throw new NotImplementedException();
    public override void Dispose() => throw new NotImplementedException();

    /// <summary><c>withoutContext</c>: the scenario without the display-only places context.</summary>
    public static ScenarioData WithoutContext(ScenarioData scenario) => throw new NotImplementedException();
}

/// <summary>The default controller. There is no Web Worker in C#: <see cref="InWorker"/> says whether the host has its own thread.</summary>
public sealed class SimClient : ProtocolController
{
    public SimClient() => throw new NotImplementedException();

    public bool InWorker => throw new NotImplementedException();
    protected override void Send(ToWorker msg) => throw new NotImplementedException();
    public override Task<Insight[]> Init(ScenarioData scenario) => throw new NotImplementedException();
    public override void Dispose() => throw new NotImplementedException();
}
