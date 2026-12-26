// What a browser test sets in this host, because the screens run here and not in the page: the answers of Google to a short
// link (no request leaves the computer), a saved area, and a store that refuses to delete. Test host only.
using System.Collections.Concurrent;
using Fs.App;
using Fs.Scenario.Data;
using Fs.Solver.Core;
using Microsoft.AspNetCore.Components;

namespace Fs.Web;

/// <summary>One answer: for the address that starts with <see cref="Match"/>. With a Location the status is 302, else 200.</summary>
public sealed record ShortLinkAnswer(string Match, string? Location = null, int? Status = null, string? Body = null, int DelayMs = 0);

/// <summary>The answers given for a page, and the addresses it asked for.</summary>
public sealed class ShortLinkScript(ShortLinkAnswer[] answers) : IShortLinkTransport
{
    public static ConcurrentDictionary<string, ShortLinkScript> Known { get; } = new();
    public ConcurrentQueue<string> Asked { get; } = new();

    /// <summary>The script that the address of the page names (?links=ID). Null, as in a web page, without one.</summary>
    public static IShortLinkTransport? For(NavigationManager navigation) =>
        AppQuery(navigation.Uri).TryGetValue("links", out var id) && Known.TryGetValue(id.ToString(), out var script) ? script : null;

    private static Dictionary<string, Microsoft.Extensions.Primitives.StringValues> AppQuery(string uri) =>
        Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(uri).Query);

    public async Task<ShortLinkResponse> Get(string url, CancellationToken cancel)
    {
        Asked.Enqueue(url);
        var answer = answers.FirstOrDefault(a => url.StartsWith(a.Match, StringComparison.Ordinal)) ?? throw new HttpRequestException("No answer is set for this address.");
        await Task.Delay(answer.DelayMs, cancel);
        var headers = new Dictionary<string, string>();
        if (answer.Location is not null) headers["location"] = answer.Location;
        return new ShortLinkResponse(answer.Status ?? (answer.Location is null ? 200 : 302), headers, System.Text.Encoding.UTF8.GetBytes(answer.Body ?? ""));
    }
}

/// <summary>The store of the application. When <see cref="Refuses"/> is set it deletes nothing, as a full or damaged phone.</summary>
public sealed class TestStore(IKV inner) : IKV
{
    public bool Refuses { get; set; }
    public Task<T?> Get<T>(string key) => inner.Get<T>(key);
    public Task Put(string key, object value) => inner.Put(key, value);
    public Task Del(string key) => Refuses ? Task.FromException(new IOException("The phone refused")) : inner.Del(key);
    public Task<List<string>> Keys(string prefix = "") => inner.Keys(prefix);
    public Task<List<KVSize>?> Sizes(string prefix = "") => inner.Sizes(prefix);
}

public static class TestDoors
{
    private const string Area = "e2e-area";
    private static readonly string[] Items = ["dem10", "canopy", "vegetation", "fireHistory", "context", "weather", "daily"];

    public static void MapTestDoors(this WebApplication app, TestStore store)
    {
        app.MapPost("/test/links/{id}", (string id, ShortLinkAnswer[] answers) => { ShortLinkScript.Known[id] = new ShortLinkScript(answers); });
        app.MapGet("/test/links/{id}", (string id) => ShortLinkScript.Known[id].Asked.ToArray());
        app.MapPost("/test/area", () => Cache.SaveAreaPack(new AreaPack
        {
            Id = Area, Name = "E2E test area", Centre = new LatLon { Lat = -33.7, Lon = 149.86 }, Extent = 12_000,
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Items = Items.ToDictionary(n => n, _ => (object)new byte[100_000]),
        }, store));
        app.MapDelete("/test/area", async () => { await Cache.DeleteAreaPack(Area, store); });
        app.MapGet("/test/area", async () => new
        {
            meta = (await store.Keys($"pack/meta/{Area}")).Count == 1,
            items = (await store.Keys($"pack/item/{Area}/")).Count,
        });
        app.MapGet("/test/keys", () => store.Keys());
        app.MapPost("/test/weather-copy", () => store.Put("openmeteo/e2e-seed", new byte[40_000])); // a stored weather download, for the Clear button
        app.MapPost("/test/refuse/{on:bool}", (bool on) => { store.Refuses = on; });
    }
}
