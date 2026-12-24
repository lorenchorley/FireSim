// src/sim/remote/index.ts: connect to a desktop host.
namespace Fs.Solver.Sim.Remote;

public sealed class RemoteConnection
{
    public required ISimController Controller { get; set; }
    public required RemoteHostInfo Info { get; set; }
    public required Func<double?> RttMs { get; set; }
    public required Func<Action<string>, Action> OnClosed { get; set; }
    public required Action Close { get; set; }
}

public sealed class ConnectRemoteOptions
{
    public required string Base { get; set; }
    public required string Code { get; set; }
    public RemoteHostProbe? Probe { get; set; }
    public Func<string, ISocketLike>? SocketFactory { get; set; }
}

public static class Remote
{
    public static Task<RemoteConnection> ConnectRemote(ConnectRemoteOptions o) => throw new NotImplementedException();
}
