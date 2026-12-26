// src/sim/remote/detect.ts: is there a FireSim desktop host. One GET of /__firesim/host and a check of the answer.
using System.Text.Json;

namespace Fs.Solver.Sim.Remote;

public sealed class RemoteHostProbe
{
    /// <summary>Always "firesim-desktop-host".</summary>
    public required string App { get; set; }
    public required double Protocol { get; set; }
    public required bool RequiresCode { get; set; }
}

public sealed class RemoteHostInfo
{
    public required string App { get; set; }
    public required double Protocol { get; set; }
    public required string Name { get; set; }
    public required double Cores { get; set; }
    public required string Node { get; set; }
    public required double Sessions { get; set; }
    public required double MaxSessions { get; set; }
}

public sealed class DetectHostOptions
{
    public string? Base { get; set; }
    public HttpMessageHandler? Handler { get; set; }
    public double? TimeoutMs { get; set; }
}

public static class Detect
{
    const string App = "firesim-desktop-host";

    /// <summary>The host's probe, or null on any failure or mismatch. Never throws. There is no page origin: no base, no host.</summary>
    public static async Task<RemoteHostProbe?> DetectHost(DetectHostOptions? o = null)
    {
        o ??= new DetectHostOptions();
        if (o.Base is null) return null;
        var abort = new CancellationTokenSource();
        Task<RemoteHostProbe?> ask = Task.Run(() => Ask(o, abort.Token));
        using var answered = new CancellationTokenSource();
        Task late = Task.Delay(TimeSpan.FromMilliseconds(o.TimeoutMs ?? 800), answered.Token);
        if (await Task.WhenAny(ask, late).ConfigureAwait(false) == ask)
        {
            answered.Cancel();
            return await ask.ConfigureAwait(false);
        }
        abort.Cancel();
        return null;
    }

    static async Task<RemoteHostProbe?> Ask(DetectHostOptions o, CancellationToken abort)
    {
        try
        {
            // A redirect could lead to another origin: not followed, so it is not an answer.
            HttpMessageHandler handler = o.Handler ?? new SocketsHttpHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler, disposeHandler: o.Handler is null);
            string url = o.Base!.EndsWith('/') ? o.Base[..^1] : o.Base;
            using HttpResponseMessage res = await client.GetAsync(url + "/__firesim/host", abort).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return null;
            using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(abort).ConfigureAwait(false));
            JsonElement v = doc.RootElement;
            if (v.ValueKind != JsonValueKind.Object) return null;
            if (!v.TryGetProperty("app", out JsonElement app) || app.ValueKind != JsonValueKind.String || app.GetString() != App) return null;
            if (!v.TryGetProperty("protocol", out JsonElement p) || p.ValueKind != JsonValueKind.Number) return null;
            double protocol = p.GetDouble();
            if (!double.IsFinite(protocol) || Math.Floor(protocol) != protocol || protocol < 1) return null;
            if (!v.TryGetProperty("requiresCode", out JsonElement code) || code.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            return new RemoteHostProbe { App = App, Protocol = protocol, RequiresCode = code.GetBoolean() };
        }
        catch (Exception)
        {
            return null; // a refused connection, not JSON, a bad base: all the same answer
        }
    }
}
