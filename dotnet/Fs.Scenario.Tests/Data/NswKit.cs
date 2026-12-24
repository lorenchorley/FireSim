// src/data/nswContextTesting.ts: a false ArcGIS server that replays the answers recorded in tests/fixtures/nsw-context.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

/// <summary>A number is an HTTP status; ArcGisError is a 200 answer with an error body; Stall never answers.</summary>
internal static class Fail
{
    public const int Network = -1, Stall = -2, ArcGisError = -3;
}

internal sealed record ArcGisCall(ContextQueryId Layer, bool Ids, long[] ObjectIds, Dictionary<string, string> Form, Call Request);

internal sealed class FakeNsw
{
    public static readonly double[] Bbox = [150.2738, -33.6437, 150.2954, -33.6257];
    public static readonly LatLon Centre = new() { Lat = -33.6347, Lon = 150.2846 };
    public const string Fetched = "2026-09-29";
    public static readonly double Now = new DateTimeOffset(2026, 9, 29, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public Dictionary<ContextQueryId, int> Multiply { get; init; } = [];
    /// <summary>The first requests of a layer fail in this order; later ones succeed.</summary>
    public Dictionary<ContextQueryId, Queue<int>> Plan { get; init; } = [];
    public Dictionary<ContextQueryId, int> Always { get; init; } = [];
    public int LatencyMs { get; init; }
    public Dictionary<ContextQueryId, int> SlowMs { get; init; } = [];
    public bool Hang { get; init; }

    private readonly List<ArcGisCall> calls = [];
    private readonly Dictionary<ContextQueryId, (List<long> Ids, Dictionary<long, string> Features)> served = [];

    public FakeHandler Handler { get; }
    public List<ArcGisCall> Calls
    {
        get { lock (calls) return [.. calls]; }
    }

    public FakeNsw() => Handler = new FakeHandler(Answer);

    public static string OidField(ContextQueryId id) => id switch
    {
        ContextQueryId.Homes or ContextQueryId.Suburbs => "rid",
        ContextQueryId.Zones => "OBJECTID",
        _ => "objectid",
    };

    private static string Folder => Path.Combine(Kit.RepoRoot, "tests", "fixtures", "nsw-context");

    private static string Name(ContextQueryId id) => char.ToLowerInvariant(id.ToString()[0]) + id.ToString()[1..];

    private static JsonArray Recorded(ContextQueryId id) => JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, $"{Name(id)}.features.json")))!["features"]!.AsArray();

    /// <summary>The recorded raw features of every layer, as BuildContextFile takes them.</summary>
    public static ContextFeatures Features()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var features = new ContextFeatures();
        foreach (var id in NswContextCore.ContextQueryIds) features[id] = Recorded(id).Select(f => f!.Deserialize<EsriFeature>(options)!).ToList();
        return features;
    }

    public static string Json(ContextFileV1 file) => JsonSerializer.Serialize(file, ContextLayersExt.FileOptions);

    public static ContextFileV1 RecordedFile() => NswContextCore.BuildContextFile("live", Bbox, Fetched, Features());

    private (List<long> Ids, Dictionary<long, string> Features) Served(ContextQueryId id)
    {
        lock (served)
        {
            if (served.TryGetValue(id, out var s)) return s;
            string oid = OidField(id);
            var idsBody = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, $"{Name(id)}.ids.json")))!;
            var listed = idsBody["objectIds"]?.AsArray().Select(v => v!.GetValue<long>()).ToList() ?? [];
            var byOid = Recorded(id).ToDictionary(f => f!["attributes"]![oid]!.GetValue<long>(), f => f!);
            var ids = new List<long>();
            var features = new Dictionary<long, string>();
            for (int k = 0; k < Math.Max(1, Multiply.GetValueOrDefault(id, 1)); k++)
                foreach (long first in listed)
                {
                    if (!byOid.TryGetValue(first, out var f)) continue; // listed, but no feature was returned for it
                    long nid = first + k * 100_000_000L;
                    ids.Add(nid);
                    var copy = f.DeepClone();
                    copy["attributes"]![oid] = nid;
                    features[nid] = copy.ToJsonString();
                }
            return served[id] = (ids, features);
        }
    }

    private static HttpResponseMessage Ok(string json) => Reply.Response(Encoding.UTF8.GetBytes(json), 200, ("Content-Type", "application/json"));

    private async Task<HttpResponseMessage> Answer(Call request, int n, CancellationToken signal)
    {
        var layer = NswContextCore.ContextQueryIds.Where(id => request.Url == $"{NswContextCore.ContextLayerUrl(NswContextCore.ContextQueries[id])}/query").ToList();
        if (layer.Count != 1) throw new HttpRequestException($"fetch failed (no route): {request.Url}");
        var id = layer[0];
        var form = (request.Body ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0].Replace('+', ' ')), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        var objectIds = form.GetValueOrDefault("objectIds", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray();
        bool idsQuery = form.GetValueOrDefault("returnIdsOnly") == "true";
        int failure = 0;
        lock (calls)
        {
            calls.Add(new ArcGisCall(id, idsQuery, objectIds, form, request));
        }

        if (Hang) await Task.Delay(Timeout.Infinite, signal);
        int delay = LatencyMs + SlowMs.GetValueOrDefault(id);
        if (delay > 0) await Task.Delay(delay, signal);

        lock (Plan)
        {
            if (Plan.TryGetValue(id, out var queue) && queue.Count > 0) failure = queue.Dequeue();
            else if (Always.TryGetValue(id, out int every)) failure = every;
        }
        if (failure == Fail.Network) throw new HttpRequestException("fetch failed");
        if (failure == Fail.Stall) await Task.Delay(Timeout.Infinite, signal);
        if (failure == Fail.ArcGisError) return Ok("{\"error\":{\"code\":500,\"message\":\"Error performing query operation\",\"details\":[]}}");
        if (failure > 0) return Reply.Text($"{{\"error\":{{\"code\":{failure},\"message\":\"test failure\"}}}}", failure)();

        var s = Served(id);
        if (idsQuery) return Ok($"{{\"objectIdFieldName\":\"{OidField(id)}\",\"objectIds\":{(s.Ids.Count > 0 ? $"[{string.Join(',', s.Ids)}]" : "null")}}}");
        return Ok($"{{\"features\":[{string.Join(',', objectIds.Where(s.Features.ContainsKey).Select(o => s.Features[o]))}]}}");
    }
}
