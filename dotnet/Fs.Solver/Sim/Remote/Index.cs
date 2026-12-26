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
    /// <summary><c>http://host:port/</c> to <c>ws://host:port/__firesim/engine</c> (and <c>https:</c> to <c>wss:</c>).</summary>
    static string EngineUrl(string hostBase)
    {
        var u = new Uri($"{(hostBase.EndsWith('/') ? hostBase[..^1] : hostBase)}/__firesim/engine");
        var b = new UriBuilder(u) { Scheme = u.Scheme == Uri.UriSchemeHttps ? Uri.UriSchemeWss : Uri.UriSchemeWs, Port = u.IsDefaultPort ? -1 : u.Port };
        return b.Uri.AbsoluteUri;
    }

    public static async Task<RemoteConnection> ConnectRemote(ConnectRemoteOptions o)
    {
        if (o.Probe is { } probe && probe.Protocol != RemoteSimController.Protocol)
            throw new RemoteVersionError(RemoteSimController.Protocol, FsConv.ToInt32(probe.Protocol));
        var controller = new RemoteSimController();
        await controller.Connect(new RemoteConnectOptions { Url = EngineUrl(o.Base), Code = o.Code, SocketFactory = o.SocketFactory }).ConfigureAwait(false);
        return new RemoteConnection
        {
            Controller = controller,
            Info = controller.Info!,
            RttMs = controller.RttMs,
            OnClosed = controller.OnClosed,
            Close = controller.Dispose,
        };
    }
}
