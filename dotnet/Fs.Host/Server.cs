// The desktop host: serves the built app, answers /__firesim/host, and runs one engine session per WebSocket at
// /__firesim/engine (protocol 2: a text hello with the pairing code, then binary codec frames). Port of desktop/server.ts.
// Nothing here logs or returns the code, a scenario or an environment variable.
using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Fs.Host;

public sealed record HostOptions
{
    /// <summary>The built app (the folder with index.html).</summary>
    public required string DistDir { get; init; }
    /// <summary>0 picks a free port.</summary>
    public int Port { get; init; }
    /// <summary>The IP address to listen on.</summary>
    public string Bind { get; init; } = "127.0.0.1";
    /// <summary>The pairing code (8 to 32 letters and digits).</summary>
    public required string Code { get; init; }
    public required string Name { get; init; }
    public int MaxSessions { get; init; } = 1;
    /// <summary>The names (lower case) besides an IP address and localhost: a Host header that is anything else gets 421.</summary>
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];
    /// <summary>The origins, besides the host's own page, that may open the engine link and read /__firesim/host.</summary>
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];
    /// <summary>--open: the one-use links of /__firesim/open. Without it that path is not the host's.</summary>
    public OpenTokens? OpenTokens { get; init; }
    public required EngineFactory Engines { get; init; }
    public Action<string>? Log { get; init; }
    public int HelloTimeoutMs { get; init; } = 5000;
    public int PingIntervalMs { get; init; } = 20_000;
    public int DeadAfterMs { get; init; } = 60_000;
    public long MinUploadBytesPerSecond { get; init; } = 16 * 1024;
    public long MaxFrameBytes { get; init; } = 128 * 1024 * 1024;
    public long MaxHelloBytes { get; init; } = 4096;
    public int MaxPending { get; init; } = 16;
    public int MaxPendingPerAddress { get; init; } = 4;
    public long MaxBufferedBytes { get; init; } = 64 * 1024 * 1024;
    public int MaxBufferedMs { get; init; } = 10_000;
    public int PingsPerSecond { get; init; } = 20;
    public int MessagesPerSecond { get; init; } = 1000;
    public long HighWaterBytes { get; init; } = HostServer.DefaultHighWaterBytes;
    public long LowWaterBytes { get; init; } = HostServer.DefaultLowWaterBytes;
    public RateLimitOptions? RateLimit { get; init; }
    public Func<double>? Now { get; init; }
}

/// <summary>Close codes of the link (src/sim/remote/wire.ts).</summary>
public static class Close
{
    public const int Normal = 1000;
    public const int Away = 1001;
    public const int Policy = 1008;
    public const int Failed = 1011;
    public const int BadHello = 4400;
    public const int WrongCode = 4401;
    public const int BadProtocol = 4426;
    public const int RateLimited = 4429;
    public const int NoSession = 4503;
}

public sealed partial class HostServer : IAsyncDisposable
{
    public const int Protocol = 2;
    public const string EnginePath = "/__firesim/engine";
    public const string HostPath = "/__firesim/host";
    /// <summary>The engine is held back above this many unsent bytes and let go below the low mark.</summary>
    public const long DefaultHighWaterBytes = 8 * 1024 * 1024;
    public const long DefaultLowWaterBytes = 4 * 1024 * 1024;

    private static readonly byte[] Probe = """{"app":"firesim-desktop-host","protocol":2,"requiresCode":true}"""u8.ToArray();

    private sealed class Session
    {
        public required string Id;
        public required Link Link;
        public IEngineSession? Engine;
        public long BytesRead;
        public double LastSeen;
        public bool Held;
        public bool WasHeld;
        public double? OverSince;
        /// <summary>Set while the engine is behind and no more frames are read.</summary>
        public TaskCompletionSource? Paused;
        public required FixedWindowCounter Pings;
        public required FixedWindowCounter Messages;
        public int Notes;
        public bool Closing;
    }

    private sealed class Events(HostServer host, Session s) : IEngineEvents
    {
        public void Frame(byte[] bytes)
        {
            lock (host._sync) host.SendFrame(s, bytes);
        }

        public void Note(string text)
        {
            lock (host._sync)
                if (s.Notes++ < 3) host._log($"session {s.Id}: {Cut(Printable(text), 120)}");
        }

        public void Busy(bool on)
        {
            lock (host._sync)
            {
                if (s.Closing || (s.Paused is not null) == on) return;
                // Not read, the frames wait in the client: the connection holds it back, and nothing is lost.
                if (on) s.Paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                else
                {
                    s.LastSeen = host._now(); // it could not be heard
                    s.Paused!.TrySetResult();
                    s.Paused = null;
                }
            }
        }

        public void Failed(string message)
        {
            lock (host._sync)
            {
                if (s.Closing) return;
                host.SendFrame(s, FrameCodec.Error(message)); // tell the page why, in its own protocol
                host.End(s, Fs.Host.Close.Failed, "engine stopped");
            }
        }

        public void Exited()
        {
            lock (host._sync)
                if (!s.Closing) host.End(s, Fs.Host.Close.Failed, "engine stopped");
        }
    }

    private readonly HostOptions _o;
    private readonly string _code;
    private readonly Action<string> _log;
    private readonly Func<double> _now;
    private readonly Lock _sync = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private readonly HashSet<Link> _pending = [];
    private readonly Dictionary<string, int> _pendingBy = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refusedHosts = new(StringComparer.Ordinal);
    private readonly RateLimiter _limiter;
    private readonly LogLimiter _refusals = new();
    private readonly List<Task> _ended = [];
    private readonly CancellationTokenSource _timers = new();
    private int _waiting;
    private int _liveEngines;
    private bool _closed;
    private Task? _closing;
    private WebApplication? _app;

    public int Port { get; private set; }

    /// <summary>Sessions running now (and those being ended).</summary>
    public int Sessions
    {
        get
        {
            lock (_sync) return _sessions.Count;
        }
    }

    /// <summary>Connections that have not said hello yet.</summary>
    public int Pending
    {
        get
        {
            lock (_sync) return _pending.Count;
        }
    }

    public int LiveEngines
    {
        get
        {
            lock (_sync) return _liveEngines;
        }
    }

    private HostServer(HostOptions o)
    {
        _o = o;
        _code = Security.NormaliseCode(o.Code) ?? throw new ArgumentException("The pairing code must be 8 to 32 letters and digits.");
        _log = o.Log ?? (line => Console.WriteLine($"{DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)} {line}"));
        _now = o.Now ?? Clock.NowMs;
        _limiter = new RateLimiter(o.RateLimit);
    }

    /// <summary>Listen. Throws what Kestrel throws when it cannot (the address in use, not this computer's, ...).</summary>
    public static async Task<HostServer> StartAsync(HostOptions options)
    {
        var host = new HostServer(options);
        // The empty builder reads no configuration file, no environment variable and no argument: nothing but this code says
        // where the host listens, and nothing logs a request.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Services.AddSingleton<IHostLifetime, CallerLifetime>();
        builder.WebHost.UseKestrelCore().ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(5); // Node's default (Kestrel: 130 s)
            k.Limits.MaxRequestHeadersTotalSize = 16 * 1024; // Node's default (Kestrel: 32 KB)
            k.Limits.MaxRequestBodySize = 0; // nothing here takes a body
            k.Listen(IPAddress.Parse(options.Bind), options.Port, listen => listen.Protocols = HttpProtocols.Http1);
        });
        var app = builder.Build();
        app.Run(host.Handle);
        try
        {
            await app.StartAsync();
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        host._app = app;
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        host.Port = int.Parse(address[(address.LastIndexOf(':') + 1)..].TrimEnd('/'), CultureInfo.InvariantCulture);
        _ = host.Heartbeat();
        _ = host.Watch();
        return host;
    }

    // The program that starts the host stops it: no signal is taken here.
    private sealed class CallerLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    public Task CloseAsync()
    {
        lock (_sync) return _closing ??= Stop();
    }

    public async ValueTask DisposeAsync() => await CloseAsync();

    private async Task Stop()
    {
        Task[] ended;
        lock (_sync)
        {
            _closed = true;
            _timers.Cancel();
            foreach (var link in _pending) link.Terminate();
            foreach (var s in _sessions.Values.ToArray()) End(s, Fs.Host.Close.Away, "host stopping");
            ended = [.. _ended];
        }
        await Task.Yield();
        await Task.WhenAll(ended); // the host answers until the engines are gone
        if (_app is null) return;
        using var limit = new CancellationTokenSource(2500);
        await _app.StopAsync(limit.Token);
        await _app.DisposeAsync();
    }

    // ── requests ──────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task Handle(HttpContext ctx)
    {
        var target = ctx.Features.Get<IHttpRequestFeature>()!.RawTarget;
        var upgrade = ctx.Features.Get<IHttpUpgradeFeature>();
        if (upgrade is { IsUpgradableRequest: true } && ctx.Request.Headers.Upgrade.Count > 0)
        {
            await Upgrade(ctx, upgrade, target);
            return;
        }
        try
        {
            await Http(ctx, target);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (!ctx.Response.HasStarted)
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.ContentType = "text/plain";
            }
            else ctx.Abort();
        }
    }

    private static string? Header(HttpContext ctx, string name) =>
        ctx.Request.Headers.TryGetValue(name, out var v) && v.Count > 0 ? string.Join(", ", v.ToArray()) : null;

    /// <summary>A Host header that is not one of this computer's names: said once per name, and 421.</summary>
    private bool HostRefused(HttpContext ctx)
    {
        var host = Header(ctx, "Host");
        if (Security.HostAllowed(host, _o.AllowedHosts)) return false;
        var shown = Cut(Printable(host ?? "(none)"), 80);
        lock (_sync)
            if (_refusedHosts.Count < 32 && _refusedHosts.Add(shown))
                _log($"refused {AddressOf(ctx)}: the Host header \"{shown}\" is not a name of this computer (--allow-host NAME adds one)");
        return true;
    }

    private static string AddressOf(HttpContext ctx) => Security.AddressKey(ctx.Connection.RemoteIpAddress?.ToString());

    /// <summary>An answer without a body after which the connection closes.</summary>
    private static void Refuse(HttpContext ctx, int status)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentLength = 0;
        ctx.Response.Headers.Connection = "close";
        ctx.Response.Headers.CacheControl = "no-store";
    }

    private async Task Http(HttpContext ctx, string target)
    {
        if (HostRefused(ctx))
        {
            Refuse(ctx, 421);
            return;
        }
        var method = ctx.Request.Method;
        var path = target.Split('?')[0];
        var response = ctx.Response;
        if (path == HostPath)
        {
            // A listed origin may read this from another origin: its own origin back, never "*", never with credentials.
            var listed = Security.ListedOrigin(Header(ctx, "Origin"), _o.AllowedOrigins);
            response.Headers.Vary = "Origin";
            if (method == "OPTIONS" && listed is not null)
            {
                response.StatusCode = 204;
                response.Headers.AccessControlAllowOrigin = listed;
                response.Headers.AccessControlAllowMethods = "GET, HEAD, OPTIONS";
                response.Headers.AccessControlAllowHeaders = "Cache-Control, Pragma";
                response.Headers.AccessControlMaxAge = "600";
                if (Header(ctx, "Access-Control-Request-Private-Network") == "true") response.Headers["Access-Control-Allow-Private-Network"] = "true";
                response.Headers.CacheControl = "no-store";
                return;
            }
            if (method is not ("GET" or "HEAD"))
            {
                response.StatusCode = 405;
                response.Headers.Allow = "GET, HEAD";
                return;
            }
            // Exactly these fields: not the code, the computer's name, its cores, a version, a load, a path.
            if (listed is not null) response.Headers.AccessControlAllowOrigin = listed;
            response.ContentType = "application/json; charset=utf-8";
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            response.ContentLength = Probe.Length;
            if (method != "HEAD") await response.Body.WriteAsync(Probe, ctx.RequestAborted);
            return;
        }
        if (path == OpenTokens.Path && _o.OpenTokens is not null)
        {
            // Only a GET spends the token, and the answer is never kept.
            response.Headers.CacheControl = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.Headers.XContentTypeOptions = "nosniff";
            if (method != "GET")
            {
                response.StatusCode = 405;
                response.Headers.Allow = "GET";
                return;
            }
            if (_o.OpenTokens.Redeem(Query(target, "t")))
            {
                _log("opened the page for the browser this host started (one-use link used)");
                response.StatusCode = 302;
                response.Headers.Location = $"/#code={_code}";
                response.ContentLength = 0;
                return;
            }
            var text = "This link was used already or has run out. Open the address the host printed."u8.ToArray();
            response.StatusCode = 410;
            response.ContentType = "text/plain; charset=utf-8";
            response.ContentLength = text.Length;
            await response.Body.WriteAsync(text, ctx.RequestAborted);
            return;
        }
        await StaticFiles.Serve(_o.DistDir, ctx, target);
    }

    /// <summary>The first parameter of this name, as URLSearchParams reads it.</summary>
    private static string? Query(string target, string name)
    {
        var start = target.IndexOf('?');
        if (start < 0) return null;
        var query = target[(start + 1)..].Split('#')[0];
        foreach (var pair in query.Split('&'))
        {
            if (pair.Length == 0) continue;
            var eq = pair.IndexOf('=');
            if (Decode(eq < 0 ? pair : pair[..eq]) == name) return eq < 0 ? "" : Decode(pair[(eq + 1)..]);
        }
        return null;

        static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
    }

    // ── the upgrade ───────────────────────────────────────────────────────────────────────────────────────────────

    private async Task Upgrade(HttpContext ctx, IHttpUpgradeFeature upgrade, string target)
    {
        if (HostRefused(ctx))
        {
            Refuse(ctx, 421);
            return;
        }
        var pathname = StaticFiles.Pathname(target);
        if (pathname is null)
        {
            Refuse(ctx, 400);
            return;
        }
        if (pathname != EnginePath)
        {
            Refuse(ctx, 404);
            return;
        }
        var address = AddressOf(ctx);
        if (!Security.OriginAllowed(Header(ctx, "Origin"), Header(ctx, "Host"), _o.AllowedOrigins))
        {
            lock (_sync) LogRefusal($"refused {address}: a page from another origin");
            Refuse(ctx, 403);
            return;
        }
        var key = Security.LimitKey(address);
        lock (_sync)
        {
            if (_closed || _waiting >= _o.MaxPending || _pendingBy.GetValueOrDefault(key) >= _o.MaxPendingPerAddress)
            {
                Refuse(ctx, 503);
                return;
            }
            _waiting++;
            _pendingBy[key] = _pendingBy.GetValueOrDefault(key) + 1;
        }
        var forgotten = false;
        Link? link = null;
        // The slot of a connection that waits is given back once: at its first message, at its end or when its time is up.
        void Forget()
        {
            lock (_sync)
            {
                if (link is not null) _pending.Remove(link);
                if (forgotten) return;
                forgotten = true;
                _waiting--;
                var n = _pendingBy.GetValueOrDefault(key) - 1;
                if (n > 0) _pendingBy[key] = n;
                else _pendingBy.Remove(key);
            }
        }
        try
        {
            link = await Accept(ctx, upgrade, address);
            if (link is null) return;
            lock (_sync)
            {
                if (_closed) link.Terminate();
                else _pending.Add(link);
            }
            var gone = link;
            link.Stream.TooBig = () =>
            {
                Forget();
                gone.Close(1009);
                gone.KillAfter(1000);
            };
            await Serve(link, key, Forget);
        }
        finally
        {
            Forget();
            if (link is not null) await link.Finish();
        }
    }

    /// <summary>The handshake of RFC 6455 with the checks of the `ws` package; null when the request was refused.</summary>
    private async Task<Link?> Accept(HttpContext ctx, IHttpUpgradeFeature upgrade, string address)
    {
        if (ctx.Request.Method != "GET")
        {
            Refuse(ctx, 405);
            return null;
        }
        var version = Header(ctx, "Sec-WebSocket-Version");
        var key = Header(ctx, "Sec-WebSocket-Key");
        if (!string.Equals(Header(ctx, "Upgrade"), "websocket", StringComparison.OrdinalIgnoreCase) || key is null || !KeyPattern().IsMatch(key))
        {
            Refuse(ctx, 400);
            return null;
        }
        if (version is not ("13" or "8"))
        {
            Refuse(ctx, 400);
            ctx.Response.Headers.SecWebSocketVersion = "13, 8";
            return null;
        }
        string? protocol = null;
        if (Header(ctx, "Sec-WebSocket-Protocol") is { } offered)
        {
            var names = offered.Split(',').Select(x => x.Trim(' ', '\t')).ToArray();
            if (names.Any(n => !TokenPattern().IsMatch(n)) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            {
                Refuse(ctx, 400);
                return null;
            }
            protocol = names[0]; // `ws` takes the first one offered
            ctx.Response.Headers.SecWebSocketProtocol = protocol;
        }
        ctx.Response.Headers.Upgrade = "websocket";
        ctx.Response.Headers.SecWebSocketAccept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        // A slow link must not be cut by Kestrel's own rate limits: the heartbeat decides.
        if (ctx.Features.Get<IHttpMinRequestBodyDataRateFeature>() is { } up) up.MinDataRate = null;
        if (ctx.Features.Get<IHttpMinResponseDataRateFeature>() is { } down) down.MinDataRate = null;
        var stream = new FrameLimitStream(await upgrade.UpgradeAsync(), _o.MaxHelloBytes);
        var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions
        {
            IsServer = true,
            SubProtocol = protocol,
            KeepAliveInterval = TimeSpan.FromMilliseconds(_o.PingIntervalMs),
            // With a timeout the framework sends pings (without one, only pongs). It is never reached: the heartbeat decides
            // when a session is dead.
            KeepAliveTimeout = TimeSpan.FromDays(20),
        });
        return new Link(ctx, socket, stream, address);
    }

    // ── a connection ──────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A connection is a stranger until a good hello; then it is a session.</summary>
    private async Task Serve(Link link, string key, Action forget)
    {
        var first = link.Receive();
        using (var timer = new CancellationTokenSource())
        {
            if (await Task.WhenAny(first, Task.Delay(_o.HelloTimeoutMs, timer.Token)) != first)
            {
                lock (_sync) LogRefusal($"refused {link.Address}: no hello in time");
                // The slot is given back now, not when the peer answers the close.
                forget();
                link.Close(Fs.Host.Close.BadHello, "no hello");
                link.KillAfter(1000);
                if ((await first).Kind == ReadKind.Message) await link.ReceiveToEnd();
                return;
            }
            timer.Cancel();
        }
        var message = await first;
        forget();
        if (message.Kind != ReadKind.Message)
        {
            if (message.Kind == ReadKind.Close) link.Close(message.Code);
            link.KillAfter(1000);
            return;
        }
        Session? session = null;
        lock (_sync)
        {
            if (!link.Open) return;
            var refusal = CheckHello(message, key);
            if (refusal is var (code, reason, line))
            {
                LogRefusal($"refused {link.Address}: {line}");
                link.Close(code, reason);
                link.KillAfter(1000);
            }
            else session = Start(link);
        }
        if (session is null) await link.ReceiveToEnd();
        else await Run(session);
    }

    private (int Code, string Reason, string Log)? CheckHello(Read message, string key)
    {
        var t = _now();
        if (_limiter.IsBlocked(key, t)) return (Fs.Host.Close.RateLimited, "too many wrong codes", "too many wrong codes, refused for a while");
        var bad = (Fs.Host.Close.BadHello, "bad hello", "a first frame that is not a hello");
        if (!message.Text) return bad;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(message.Data, new JsonDocumentOptions { MaxDepth = int.MaxValue });
        }
        catch (JsonException)
        {
            return bad;
        }
        using (document)
        {
            var hello = document.RootElement;
            if (hello.ValueKind != JsonValueKind.Object
                || !hello.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || !type.ValueEquals("hello")
                || !hello.TryGetProperty("protocol", out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetDouble(out var protocol) || !double.IsFinite(protocol) || Math.Floor(protocol) != protocol
                || !hello.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.String)
                return bad;
            // Another version of the link says nothing of the code, so it is not a wrong code.
            if (protocol != Protocol)
            {
                var written = protocol == 0 ? "0" : Math.Abs(protocol) < 1e21 ? protocol.ToString("F0", CultureInfo.InvariantCulture) : protocol.ToString("R", CultureInfo.InvariantCulture);
                var shown = Cut(new string([.. written.Where(c => char.IsAsciiDigit(c) || c == '-')]), 6);
                return (Fs.Host.Close.BadProtocol, $"protocol {Protocol}", $"a hello of protocol {shown} (this host speaks {Protocol})");
            }
            string? given;
            try
            {
                given = code.GetString();
            }
            catch (InvalidOperationException)
            {
                given = null; // a lone surrogate
            }
            if (!Security.CodesMatch(given, _code))
                return (Fs.Host.Close.WrongCode, "wrong code", _limiter.RecordFailure(key, t) ? "wrong code (that address is now refused for a while)" : "wrong code");
        }
        _limiter.RecordSuccess(key, t);
        if (_sessions.Count >= _o.MaxSessions) return (Fs.Host.Close.NoSession, "no free session", "no free session");
        return null;
    }

    /// <summary>The code was right and there is a free slot: welcome, and start the session's engine. Under the lock.</summary>
    private Session? Start(Link link)
    {
        link.Stream.Limit = _o.MaxFrameBytes; // frames may be large from here on
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        var s = new Session
        {
            Id = id,
            Link = link,
            BytesRead = link.Stream.BytesRead,
            LastSeen = _now(),
            Pings = new FixedWindowCounter(_o.PingsPerSecond),
            Messages = new FixedWindowCounter(_o.MessagesPerSecond),
        };
        _sessions[id] = s;
        // What the host is, said now that the code was right (/__firesim/host does not say it). "node" is the field the page
        // shows as the version of what runs the simulation.
        var welcome = new MemoryStream();
        using (var w = new Utf8JsonWriter(welcome, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteString("type", "welcome");
            w.WriteString("session", id);
            w.WriteNumber("protocol", Protocol);
            w.WriteString("name", _o.Name);
            w.WriteNumber("cores", Environment.ProcessorCount);
            w.WriteString("node", $".NET {Environment.Version}");
            w.WriteNumber("sessions", _sessions.Count);
            w.WriteNumber("maxSessions", _o.MaxSessions);
            w.WriteEndObject();
        }
        link.Send(welcome.ToArray(), true);
        try
        {
            _liveEngines++;
            s.Engine = _o.Engines(new Events(this, s));
        }
        catch (Exception)
        {
            _liveEngines--;
            _log($"close {link.Address} session {id}: the engine could not be started");
            _sessions.Remove(id);
            s.Closing = true;
            link.Close(Fs.Host.Close.Failed, "host error");
            link.KillAfter(2000);
            return null;
        }
        link.Sent = () =>
        {
            lock (_sync) Relieve(s);
        };
        link.Stream.Pong = () =>
        {
            lock (_sync) s.LastSeen = _now();
        };
        link.Stream.TooBig = () =>
        {
            link.Close(1009);
            lock (_sync) End(s, Fs.Host.Close.Failed, "socket error");
        };
        _log($"connect {link.Address} session {id} ({_sessions.Count} of {_o.MaxSessions})");
        return s;
    }

    private async Task Run(Session s)
    {
        while (true)
        {
            Task? paused;
            lock (_sync) paused = s.Paused?.Task;
            if (paused is not null)
            {
                try
                {
                    await paused.WaitAsync(s.Link.Dead);
                }
                catch (OperationCanceledException)
                {
                    lock (_sync) End(s, 1006, "closed by the client");
                    return;
                }
            }
            var message = await s.Link.Receive();
            if (message.Kind != ReadKind.Message)
            {
                if (message.Kind == ReadKind.Close) s.Link.Close(message.Code); // the echo of the peer's code
                lock (_sync)
                {
                    if (message.Kind == ReadKind.Broken) End(s, Fs.Host.Close.Failed, "socket error");
                    else End(s, message.Code, "closed by the client");
                }
                return;
            }
            byte[]? forEngine = null;
            lock (_sync)
            {
                if (!s.Closing) forEngine = OnMessage(s, message);
            }
            if (forEngine is not null) s.Engine!.Receive(forEngine);
        }
    }

    /// <summary>One message of a session, under the lock; what the engine is to get, or null.</summary>
    private byte[]? OnMessage(Session s, Read message)
    {
        var t = _now();
        s.LastSeen = t;
        if (s.Messages.Exceeded(t))
        {
            _log($"session {s.Id}: more than {_o.MessagesPerSecond} messages in a second");
            End(s, Fs.Host.Close.Policy, "too many messages");
            return null;
        }
        if (message.Text)
        {
            End(s, Fs.Host.Close.BadHello, "binary frames only");
            return null;
        }
        return message.Data.Length <= 512 && AnswerPing(s, message.Data, t) ? null : message.Data;
    }

    /// <summary>A ping of the page (it measures the link with it) is answered here, not by the engine.</summary>
    private bool AnswerPing(Session s, byte[] bytes, double t)
    {
        using var frame = FrameCodec.Read(bytes, out _);
        if (frame is null || frame.Type != "ping") return false; // the engine says what is wrong with it
        if (s.Pings.Exceeded(t))
        {
            _log($"session {s.Id}: more than {_o.PingsPerSecond} pings in a second");
            End(s, Fs.Host.Close.Policy, "too many pings");
            return true;
        }
        SendFrame(s, FrameCodec.Pong(frame));
        return true;
    }

    private void SendFrame(Session s, byte[] bytes)
    {
        if (s.Closing || !s.Link.Open) return;
        s.Link.Send(bytes);
        if (s.Held || s.Link.Buffered <= _o.HighWaterBytes) return;
        s.Held = true;
        if (!s.WasHeld) _log($"slow link {s.Link.Address} session {s.Id}: the run is held back while the link catches up");
        s.WasHeld = true;
        s.Engine?.Hold(true);
    }

    private void Relieve(Session s)
    {
        if (!s.Held || s.Closing || s.Link.Buffered >= _o.LowWaterBytes) return;
        s.Held = false;
        s.Engine?.Hold(false);
    }

    /// <summary>Close the socket, stop the engine, free the slot. Once only, under the lock.</summary>
    private void End(Session s, int code, string reason)
    {
        if (s.Closing) return;
        s.Closing = true;
        _log($"close {s.Link.Address} session {s.Id} ({code})");
        s.Paused?.TrySetResult(); // the closing handshake has to be read
        s.Paused = null;
        // A client that does not finish the closing handshake does not hold the socket for long.
        s.Link.KillAfter(2000);
        s.Link.Close(Sendable(code), reason);
        var terminated = s.Engine?.TerminateAsync() ?? Task.CompletedTask;
        _ended.RemoveAll(x => x.IsCompleted);
        _ended.Add(terminated.ContinueWith(
            _ =>
            {
                lock (_sync)
                {
                    _sessions.Remove(s.Id);
                    _liveEngines--;
                }
            },
            CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default));
    }

    // Only these close codes may be sent; anything else (1005, 1006) is a plain close.
    private static int Sendable(int code) => code is 1000 or 1001 or 1008 or 1011 or (>= 4000 and <= 4999) ? code : Fs.Host.Close.Normal;

    // ── timers ────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task Heartbeat()
    {
        var minUploadPerPing = _o.MinUploadBytesPerSecond * (double)_o.PingIntervalMs / 1000;
        await Every(_o.PingIntervalMs, t =>
        {
            SayLeftOut(t);
            foreach (var s in _sessions.Values)
            {
                if (s.Closing) continue;
                var read = s.Link.Stream.BytesRead;
                if (read - s.BytesRead >= minUploadPerPing) s.LastSeen = t;
                s.BytesRead = read;
                if (t - s.LastSeen > _o.DeadAfterMs) s.Link.Terminate();
            }
        });
    }

    /// <summary>A session with too much waiting to be sent for too long is not keeping up and is not going to.</summary>
    private Task Watch() => Every(Math.Max(20, Math.Min(1000, _o.MaxBufferedMs / 2)), t =>
    {
        foreach (var s in _sessions.Values.ToArray())
        {
            if (s.Closing) continue;
            if (s.Link.Buffered <= _o.MaxBufferedBytes)
            {
                s.OverSince = null;
                continue;
            }
            s.OverSince ??= t;
            if (t - s.OverSince <= _o.MaxBufferedMs) continue;
            _log($"session {s.Id}: more than {_o.MaxBufferedBytes} bytes waited to be sent for over {_o.MaxBufferedMs} ms");
            End(s, Fs.Host.Close.Policy, "link too slow");
        }
    });

    private async Task Every(int ms, Action<double> tick)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(ms));
        try
        {
            while (await timer.WaitForNextTickAsync(_timers.Token))
                lock (_sync) tick(_now());
        }
        catch (OperationCanceledException)
        {
        }
    }

    // ── the log ───────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A line about a refused connection: anyone who reaches the port can cause one, so only so many are written.</summary>
    private void LogRefusal(string line)
    {
        var t = _now();
        SayLeftOut(t);
        if (_refusals.Allow(t)) _log(line);
    }

    private void SayLeftOut(double t)
    {
        var n = _refusals.LeftOut(t);
        if (n > 0) _log($"refused {n} more connection{(n == 1 ? "" : "s")} (not listed)");
    }

    private static string Printable(string s) => new([.. s.Select(c => c is >= ' ' and <= '~' ? c : '?')]);

    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;

    [GeneratedRegex(@"^[+/0-9A-Za-z]{22}==\z")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^[!#$%&'*+\-.^_`|~0-9A-Za-z]+\z")]
    private static partial Regex TokenPattern();
}
