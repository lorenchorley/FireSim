// src/sim/remote/RemoteSimController.ts: the controller of a simulation on the desktop host: the protocol of Protocol.cs,
// one codec frame per message over a WebSocket. A closed or failed link after Connect() is said once, as an 'error'
// event, and the controller disposes itself. Only Connect() rejects.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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
    public RemoteVersionError(int pageProtocol, int hostProtocol)
        : base($"The app and the desktop host do not speak the same version of the link (the app {pageProtocol}, the host {hostProtocol}). Update the app or the host.")
    {
        PageProtocol = pageProtocol;
        HostProtocol = hostProtocol;
    }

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
    /// <summary>The timers of the welcome and of the pings (tests).</summary>
    public TimeProvider? Time { get; set; }
}

public sealed partial class RemoteSimController : ProtocolController
{
    public const int Protocol = Link.LinkProtocol;
    /// <summary>The Origin header of the engine link, for a program that stands where an app of a known origin stood
    /// (the phone application: the host lets it in under "allow the app" only). Null: none is sent.</summary>
    public static string? Origin { get; set; }
    const int Open = 1;
    const double WelcomeTimeoutMs = 10_000;
    const double PingEveryMs = 5_000;

    /// <summary>One thing at a time: the socket's events and the caller's calls.</summary>
    readonly object _link = new();
    ISocketLike? _socket;
    TimeProvider _time = TimeProvider.System;
    ITimer? _pingTimer;
    double? _rtt;
    bool _erroredOnce;
    string? _lastError;
    string? _sessionId;
    RemoteHostInfo? _hostInfo;
    string? _closedReason;
    readonly List<Action<string>> _closeListeners = [];

    /// <summary>The host's id of this session (after Connect).</summary>
    public string? Session => _sessionId;

    /// <summary>What the host said of itself in its welcome, after Connect.</summary>
    public RemoteHostInfo? Info => _hostInfo;

    /// <summary>The last measured round trip of the link (ms), or null before the first answer.</summary>
    public double? RttMs() => _rtt;

    static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>
    /// cb(reason) once when the link ends for any reason of its own; Dispose() is not such a reason. Registered after the
    /// link has ended, it is called at once (later, on the thread pool). Returns the way to take cb off again.
    /// </summary>
    public Action OnClosed(Action<string> cb)
    {
        lock (_link)
        {
            if (_closedReason is { } reason)
            {
                bool live = true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (Volatile.Read(ref live)) cb(reason);
                });
                return () => Volatile.Write(ref live, false);
            }
            if (!_closeListeners.Contains(cb)) _closeListeners.Add(cb);
        }
        return () =>
        {
            lock (_link) _closeListeners.Remove(cb);
        };
    }

    /// <summary>
    /// Open the socket, say hello with the pairing code, wait for the welcome (10 s). Fails with
    /// <see cref="RemoteAuthError"/> when the code is refused and with <see cref="RemoteVersionError"/> when the host speaks
    /// another version of the link.
    /// </summary>
    public Task Connect(RemoteConnectOptions o)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool settled = false;
        ITimer? timer = null;
        lock (_link)
        {
            _time = o.Time ?? TimeProvider.System;
            ISocketLike ws;
            try
            {
                ws = o.SocketFactory is { } factory ? factory(o.Url) : new ClientSocket(o.Url);
            }
            catch (Exception)
            {
                done.SetException(new InvalidOperationException("Could not reach the desktop."));
                return done.Task;
            }
            _socket = ws;
            bool Settle()
            {
                if (settled) return false;
                settled = true;
                timer?.Dispose();
                return true;
            }
            void Refuse(Exception e)
            {
                if (Settle()) done.TrySetException(e);
                DisposeSocket(1000);
            }
            timer = _time.CreateTimer(_ =>
            {
                lock (_link)
                {
                    if (!settled) Refuse(new InvalidOperationException("The desktop did not answer."));
                }
            }, null, TimeSpan.FromMilliseconds(WelcomeTimeoutMs), Timeout.InfiniteTimeSpan);
            ws.OnOpen = () =>
            {
                lock (_link) ws.Send(HelloText(o.Code));
            };
            ws.OnError = () =>
            {
                lock (_link)
                {
                    if (!settled) Refuse(new InvalidOperationException("Could not reach the desktop."));
                    else LinkClosed(1006); // a socket that fails after the welcome is a link that has ended
                }
            };
            ws.OnClose = (code, reason) =>
            {
                lock (_link)
                {
                    if (!settled)
                    {
                        _socket = null;
                        if (Settle()) done.TrySetException(Refusal(code, reason));
                    }
                    else LinkClosed(code);
                }
            };
            ws.OnMessage = data =>
            {
                lock (_link)
                {
                    if (!settled)
                    {
                        Welcome? welcome = data is string text ? ParseWelcome(text) : null;
                        if (welcome is null)
                        {
                            Refuse(new InvalidOperationException("The desktop sent something unexpected."));
                            return;
                        }
                        if (welcome.Info is null)
                        {
                            Refuse(new RemoteVersionError(Protocol, FsConv.ToInt32(welcome.Version)));
                            return;
                        }
                        _sessionId = welcome.Session;
                        _hostInfo = welcome.Info;
                        if (Settle()) done.TrySetResult();
                        StartPing();
                        return;
                    }
                    OnFrame(data);
                }
            };
            (ws as ClientSocket)?.Start();
        }
        return done.Task;
    }

    static string HelloText(string code)
    {
        var b = new StringBuilder("{\"type\":\"hello\",\"protocol\":").Append(Protocol).Append(",\"code\":");
        JsText.Quote(b, code);
        return b.Append('}').ToString();
    }

    protected override void Send(ToWorker msg)
    {
        lock (_link)
        {
            ISocketLike? ws = _socket;
            if (Disposed || ws is null || ws.ReadyState != Open) return;
            try
            {
                // The places context is display only and large: it stays on this device, as SimClient leaves it.
                ToWorker sent = msg is ToWorker.Init init ? new ToWorker.Init { Scenario = LocalSimController.WithoutContext(init.Scenario) } : msg;
                ws.Send(Codec.EncodeMessage(sent));
            }
            catch (Exception)
            {
                Fail("The desktop connection could not send a message.");
            }
        }
    }

    void OnFrame(object data)
    {
        if (Disposed || data is not byte[] bytes) return;
        try
        {
            WireMessage msg = Codec.DecodeMessage(bytes);
            if (msg is WireControl.Pong pong) _rtt = Math.Max(0, Now() - pong.T);
            else if (msg is FromWorker from) Receive(from);
        }
        catch (Exception)
        {
            Fail("The desktop sent a message this page could not read.");
        }
    }

    void StartPing()
    {
        void Ping()
        {
            lock (_link)
            {
                ISocketLike? ws = _socket;
                if (!Disposed && ws is not null && ws.ReadyState == Open) ws.Send(Codec.EncodeMessage(new WireControl.Ping { T = Now() }));
            }
        }
        Ping();
        TimeSpan every = TimeSpan.FromMilliseconds(PingEveryMs);
        _pingTimer = _time.CreateTimer(_ => Ping(), null, every, every);
    }

    /// <summary>The socket closed after the welcome and not by Dispose().</summary>
    void LinkClosed(int code)
    {
        _socket = null;
        // The host reports why a session failed in an 'error' message just before it closes with 1011: that is the one error.
        if (code == Link.Close.Failed && _erroredOnce) End(_lastError ?? "The desktop connection closed.", false);
        else Fail("The desktop connection closed.");
    }

    /// <summary>Say so once (waiting calls fail with the same sentence), then let go of the socket.</summary>
    void Fail(string message)
    {
        if (Disposed) return;
        End(message, true);
    }

    /// <summary>The link is over: tell the listeners once, say it as an 'error' event if asked, and let go.</summary>
    void End(string reason, bool asError)
    {
        if (Disposed || _closedReason is not null) return;
        _closedReason = reason; // first: a listener that asks to be told, during the 'error' event, is told at once
        Action<string>[] listeners = [.. _closeListeners];
        _closeListeners.Clear();
        if (asError) Receive(new FromWorker.Error { Message = reason });
        Dispose();
        foreach (Action<string> cb in listeners)
        {
            try
            {
                cb(reason);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[FireSim] desktop link listener failed: {e}");
            }
        }
    }

    protected override void Receive(FromWorker msg)
    {
        if (msg is FromWorker.Error error)
        {
            _erroredOnce = true;
            _lastError = error.Message;
        }
        base.Receive(msg);
    }

    void DisposeSocket(int code)
    {
        _pingTimer?.Dispose();
        _pingTimer = null;
        ISocketLike? ws = _socket;
        _socket = null;
        if (ws is null) return;
        ws.OnOpen = null;
        ws.OnMessage = null;
        ws.OnClose = null;
        ws.OnError = null;
        try
        {
            ws.Close(code);
        }
        catch (Exception)
        {
            // already closed
        }
    }

    /// <summary>Let go of the link. The caller's own doing, not an end of the link: no OnClosed call.</summary>
    public override void Dispose()
    {
        lock (_link)
        {
            _closeListeners.Clear();
            DisposeSocket(1000);
            base.Dispose();
        }
    }

    /// <summary>The welcome of this version, or the number of another version (Info null).</summary>
    sealed record Welcome(string Session, RemoteHostInfo? Info, double Version);

    static Welcome? ParseWelcome(string text)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement v = doc.RootElement;
            if (v.ValueKind != JsonValueKind.Object || Text(v, "type") != "welcome") return null;
            double? protocol = Number(v, "protocol");
            if (protocol is double other && other != Protocol) return new Welcome("", null, other);
            if (protocol != Protocol) return null;
            string? session = Text(v, "session"), name = Text(v, "name"), node = Text(v, "node");
            double? cores = Count(v, "cores"), sessions = Count(v, "sessions"), maxSessions = Count(v, "maxSessions");
            if (session is null || name is null || node is null || cores is null || sessions is null || maxSessions is null) return null;
            return new Welcome(session, new RemoteHostInfo
            {
                App = "firesim-desktop-host",
                Protocol = Protocol,
                Name = name.Length > 64 ? name[..64] : name,
                Cores = cores.Value,
                Node = node.Length > 32 ? node[..32] : node,
                Sessions = sessions.Value,
                MaxSessions = maxSessions.Value,
            }, Protocol);
        }
        catch (Exception)
        {
            return null;
        }
    }

    static string? Text(JsonElement v, string key) => v.TryGetProperty(key, out JsonElement x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;

    static double? Number(JsonElement v, string key) => v.TryGetProperty(key, out JsonElement x) && x.ValueKind == JsonValueKind.Number ? x.GetDouble() : null;

    static double? Count(JsonElement v, string key) =>
        Number(v, key) is double d && double.IsFinite(d) && Math.Floor(d) == d && d >= 0 ? d : null;

    static Exception Refusal(int code, string? reason)
    {
        if (code == Link.Close.WrongCode) return new RemoteAuthError("That code was not right.", RemoteAuthReason.WrongCode);
        if (code == Link.Close.RateLimited) return new RemoteAuthError("Too many wrong codes from this device. Try again in a minute.", RemoteAuthReason.RateLimited);
        if (code == Link.Close.NoSession) return new InvalidOperationException("The desktop has no free session.");
        // The host that refused the hello for its version says its own in the reason ("protocol 3").
        if (code == Link.Close.BadProtocol && VersionReason().Match(reason ?? "") is { Success: true } m)
            return new RemoteVersionError(Protocol, int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        return new InvalidOperationException("Could not reach the desktop.");
    }

    [GeneratedRegex(@"^protocol ([0-9]{1,4})\z")]
    private static partial Regex VersionReason();
}
