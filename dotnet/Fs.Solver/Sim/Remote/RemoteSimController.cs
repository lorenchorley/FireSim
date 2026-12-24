// src/sim/remote/RemoteSimController.ts: the controller of a simulation on the desktop host.
namespace Fs.Solver.Sim.Remote;

public enum RemoteAuthReason
{
    [Wire("wrong-code")] WrongCode,
    [Wire("rate-limited")] RateLimited,
}

public sealed class RemoteAuthError : Exception
{
    public RemoteAuthError(string message, RemoteAuthReason reason = RemoteAuthReason.WrongCode) : base(message) => Reason = reason;

    public RemoteAuthReason Reason { get; }
}

public sealed class RemoteVersionError : Exception
{
    public RemoteVersionError(int pageProtocol, int hostProtocol) => throw new NotImplementedException();

    public int PageProtocol { get; }
    public int HostProtocol { get; }
}

/// <summary>The part of a WebSocket the controller uses.</summary>
public interface ISocketLike
{
    int ReadyState { get; }
    Action? OnOpen { get; set; }
    /// <summary>The data is a byte[] or a string.</summary>
    Action<object>? OnMessage { get; set; }
    Action<int, string?>? OnClose { get; set; }
    Action? OnError { get; set; }
    void Send(string data);
    void Send(byte[] data);
    void Close(int? code = null, string? reason = null);
}

public sealed class RemoteConnectOptions
{
    public required string Url { get; set; }
    public required string Code { get; set; }
    public Func<string, ISocketLike>? SocketFactory { get; set; }
}

public sealed class RemoteSimController : ProtocolController
{
    public const int Protocol = Link.LinkProtocol;

    public string? Session => throw new NotImplementedException();
    public RemoteHostInfo? Info => throw new NotImplementedException();
    public double? RttMs() => throw new NotImplementedException();
    public Action OnClosed(Action<string> cb) => throw new NotImplementedException();
    public Task Connect(RemoteConnectOptions o) => throw new NotImplementedException();
    protected override void Send(ToWorker msg) => throw new NotImplementedException();
    protected override void Receive(FromWorker msg) => throw new NotImplementedException();
    public override void Dispose() => throw new NotImplementedException();
}
