// The C# twin of conformance/node-host.mjs: options as JSON in, "READY {port, token}" and "LOG ..." lines out, "close" on
// stdin. Its fake engine answers as fake-engine.mjs does; "engine": "worker" is the real simulation.
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Fs.Host;
using Fs.Solver.Sim;

if (args is ["measure", var file, var until, var threads])
{
    Measure.Run(file, double.Parse(until, System.Globalization.CultureInfo.InvariantCulture), int.Parse(threads, System.Globalization.CultureInfo.InvariantCulture));
    return;
}

if (args is ["app", var scenario, var shown, var speed, var turns, var cores, .. var webView])
{
    var inv = System.Globalization.CultureInfo.InvariantCulture;
    await AppMemory.Run(scenario, double.Parse(shown, inv), double.Parse(speed, inv), int.Parse(turns, inv), int.Parse(cores, inv), webView.FirstOrDefault());
    return;
}

var options = JsonDocument.Parse(args[0]).RootElement;
var output = new object();
void Say(string line)
{
    lock (output) Console.WriteLine($"LOG {line.Replace("\n", "\\n")}");
}

string Text(string name, string fallback) => options.TryGetProperty(name, out var v) ? v.GetString()! : fallback;
long Number(string name, long fallback) => options.TryGetProperty(name, out var v) ? v.GetInt64() : fallback;
string[] List(string name) => options.TryGetProperty(name, out var v) ? [.. v.EnumerateArray().Select(x => x.GetString()!)] : [];

var openTokens = options.TryGetProperty("openToken", out var open) && open.GetBoolean() ? new OpenTokens() : null;
double? maxSessionBytes = options.TryGetProperty("maxSessionBytes", out var max) ? max.GetDouble() : null;
var rate = options.TryGetProperty("rateLimit", out var r)
    ? new RateLimitOptions(r.TryGetProperty("max", out var m) ? m.GetInt32() : 5, r.TryGetProperty("blockMs", out var b) ? b.GetDouble() : 60_000)
    : null;
// This host is compared with that of the TypeScript, so it shows the same Head fire speed.
var simulation = new SimulationOptions { HeadFire = HeadFireRule.AsInTypeScript, Threads = (int)Number("threads", 0), MinSnapshotWallMs = options.TryGetProperty("minSnapshotWallMs", out var wall) ? wall.GetDouble() : null };
var defaults = new HostOptions { DistDir = "", Code = "XXXXXXXX", Name = "", Engines = _ => throw new InvalidOperationException() };

var host = await HostServer.StartAsync(defaults with
{
    DistDir = Text("distDir", "."),
    Port = (int)Number("port", 0),
    Bind = Text("bind", "127.0.0.1"),
    Code = Text("code", ""),
    Name = Text("name", "conformance"),
    MaxSessions = (int)Number("maxSessions", 2),
    AllowedHosts = List("allowedHosts"),
    AllowedOrigins = List("allowedOrigins"),
    OpenTokens = openTokens,
    RateLimit = rate,
    Log = Say,
    Engines = Text("engine", "fake") == "worker"
        ? WorkerEngines.Create(SimEngineCore.Create(simulation), new EngineOptions { MaxSessionBytes = maxSessionBytes })
        : events => new FakeEngine(events, Say),
    HelloTimeoutMs = (int)Number("helloTimeoutMs", defaults.HelloTimeoutMs),
    PingIntervalMs = (int)Number("pingIntervalMs", defaults.PingIntervalMs),
    DeadAfterMs = (int)Number("deadAfterMs", defaults.DeadAfterMs),
    MinUploadBytesPerSecond = Number("minUploadBytesPerSecond", defaults.MinUploadBytesPerSecond),
    MaxFrameBytes = Number("maxFrameBytes", defaults.MaxFrameBytes),
    MaxHelloBytes = Number("maxHelloBytes", defaults.MaxHelloBytes),
    MaxPending = (int)Number("maxPending", defaults.MaxPending),
    MaxPendingPerAddress = (int)Number("maxPendingPerAddress", defaults.MaxPendingPerAddress),
    MaxBufferedBytes = Number("maxBufferedBytes", defaults.MaxBufferedBytes),
    MaxBufferedMs = (int)Number("maxBufferedMs", defaults.MaxBufferedMs),
    PingsPerSecond = (int)Number("pingsPerSecond", defaults.PingsPerSecond),
    MessagesPerSecond = (int)Number("messagesPerSecond", defaults.MessagesPerSecond),
    HighWaterBytes = Number("highWaterBytes", defaults.HighWaterBytes),
    LowWaterBytes = Number("lowWaterBytes", defaults.LowWaterBytes),
});

Console.WriteLine($"READY {JsonSerializer.Serialize(new Dictionary<string, object?> { ["port"] = host.Port, ["token"] = openTokens?.Issue() })}");
while (Console.ReadLine() is { } line)
{
    if (line == "sessions") Say($"sessions={host.Sessions} pending={host.Pending} engines={host.LiveEngines}");
    if (line == "close") break;
}
await host.CloseAsync();

sealed class FakeEngine(IEngineEvents events, Action<string> say) : IEngineSession
{
    private volatile bool _ended;
    private int _linger;

    public void Receive(byte[] frame)
    {
        JsonElement? message = null;
        try
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(frame);
            message = JsonDocument.Parse(frame.AsMemory(4, (int)length)).RootElement;
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
        }
        var type = message is { ValueKind: JsonValueKind.Object } m && m.TryGetProperty("type", out var t) ? t.GetString() : null;
        int Int(string name, int fallback) => message!.Value.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
        switch (type)
        {
            case "conf:data-please":
                for (var i = 0; i < Int("count", 1); i++)
                {
                    var n = Int("n", 0);
                    Send($"{{\"type\":\"conf:data\",\"data\":{{\"$ta\":\"u8\",\"o\":0,\"n\":{n}}}}}", n);
                }
                break;
            case "conf:linger": _linger = Int("ms", 0); break; // the engine then takes this long to end
            case "conf:fail": events.Failed("The simulation engine stopped: boom"); break;
            case "conf:exit": events.Exited(); break;
            case "conf:note": events.Note("a note\nwith a line break"); break;
            case "conf:busy":
                events.Busy(true);
                _ = Task.Delay(Int("ms", 0)).ContinueWith(_ =>
                {
                    if (!_ended) events.Busy(false);
                });
                break;
            default: Send($"{{\"type\":\"conf:size\",\"bytes\":{frame.Length}}}", 0); break;
        }
    }

    public void Hold(bool on) => say($"engine hold {(on ? "true" : "false")}");

    public async Task TerminateAsync()
    {
        _ended = true;
        if (_linger > 0) await Task.Delay(_linger);
        say("engine terminated");
    }

    private void Send(string header, int body)
    {
        var json = Encoding.UTF8.GetBytes(header);
        var start = (4 + json.Length + 7) / 8 * 8;
        var frame = new byte[start + body];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)json.Length);
        json.CopyTo(frame, 4);
        events.Frame(frame);
    }
}
