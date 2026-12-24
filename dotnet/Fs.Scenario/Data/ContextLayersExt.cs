// src/data/contextLayers.ts: the version-1 file of roads, fire trails, homes, zones and place names, and its projection.
using System.Text.Json.Serialization;

namespace Fs.Scenario.Data;

public sealed class ContextFileRoad
{
    [JsonPropertyName("c")] public required RoadClass C { get; set; }
    [JsonPropertyName("s")] public required int S { get; set; }
    [JsonPropertyName("n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? N { get; set; }
    [JsonPropertyName("p")] public required int[] P { get; set; }
}

public sealed class ContextFileTrail
{
    [JsonPropertyName("p")] public required int[] P { get; set; }
}

public sealed class ContextFileZone
{
    [JsonPropertyName("z")] public required string Z { get; set; }
    [JsonPropertyName("k")] public required ZoneKind K { get; set; }
    [JsonPropertyName("n")] public required string N { get; set; }
    [JsonPropertyName("r")] public required int[][] R { get; set; }
}

public sealed class ContextFilePlace
{
    [JsonPropertyName("n")] public required string N { get; set; }
    [JsonPropertyName("k")] public required PlaceKind K { get; set; }
    [JsonPropertyName("x")] public required double X { get; set; }
    [JsonPropertyName("y")] public required double Y { get; set; }
}

/// <summary>ContextFileV1. Write and read it with <see cref="ContextLayersExt.ToJson"/> and <see cref="ContextLayersExt.FromJson"/>.</summary>
public sealed class ContextFileV1
{
    public required int Version { get; set; }
    public required string Id { get; set; }
    public required string Fetched { get; set; }
    public required double[] Bbox { get; set; }
    public required ContextSource[] Sources { get; set; }
    public required ContextFileRoad[] Roads { get; set; }
    public required ContextFileTrail[] FireTrails { get; set; }
    public required ContextFileZone[] Zones { get; set; }
    public required int[] Homes { get; set; }
    public required ContextFilePlace[] Places { get; set; }
}

public static class ContextLayersExt
{
    public static (float[] Xy, double LengthM) DecodeLine(IReadOnlyList<int> p, LocalProjection proj) => throw new NotImplementedException();
    public static ContextLayers DecodeContext(ContextFileV1 file, LatLon origin, ContextOrigin from = ContextOrigin.Bundled) => throw new NotImplementedException();
    public static string? DemoSiteCovering(LatLon centre, double extentM) => throw new NotImplementedException();
    public static Task<ContextLayers?> LoadBundledContext(string siteId, LatLon origin, CancellationToken signal = default) => throw new NotImplementedException();
    public static Dictionary<RoadClass, double> RoadLengthByClass(ContextLayers c) => throw new NotImplementedException();
    /// <summary><c>JSON.stringify(file)</c>.</summary>
    public static string ToJson(ContextFileV1 file) => throw new NotImplementedException();
    /// <summary>null when the text is not a context file.</summary>
    public static ContextFileV1? FromJson(string json) => throw new NotImplementedException();
}
