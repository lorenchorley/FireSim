// src/sim/host.ts: the message loop that runs the simulation in chunks.
// snapshotTransferables has no C# equivalent (no buffer transfer between threads is needed).
namespace Fs.Solver.Sim;

public interface IHostPort
{
    void Post(FromWorker msg);
}

public sealed class SimHostOptions
{
    /// <summary>Yield and call the action later.</summary>
    public Action<Action>? Schedule { get; set; }
    /// <summary>Wall clock (ms).</summary>
    public Func<double>? Clock { get; set; }
    public bool? Transfer { get; set; }
    /// <summary>Extra Simulation options. Its hooks and clock are replaced by the host.</summary>
    public SimulationOptions? Simulation { get; set; }
    public double? ChunkMs { get; set; }
}

public sealed class SimHost
{
    public SimHost(IHostPort port, SimHostOptions? o = null) => throw new NotImplementedException();

    public Simulation? Simulation => throw new NotImplementedException();
    public void Dispose() => throw new NotImplementedException();
    public void Handle(ToWorker msg) => throw new NotImplementedException();
}
