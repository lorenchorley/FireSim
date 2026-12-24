// src/data/contextLayers.ts: the version-1 file of roads, fire trails, homes, zones and place names, and its projection.
// Coordinates in the file are integers of 1e-5 degree, delta coded as x0, y0, dx1, dy1, ... (x = longitude).
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fs.Solver;

namespace Fs.Scenario.Data;

public sealed class ContextFileRoad
{
    [JsonPropertyName("c")] public required RoadClass C { get; set; }
    [JsonPropertyName("s")] public required int S { get; set; }
    [JsonPropertyName("p")] public required int[] P { get; set; }
    // After P: the TypeScript adds the name to the finished road.
    [JsonPropertyName("n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? N { get; set; }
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
    private const double Q = 1e5;

    private sealed class WireConverter<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && Wire<T>.TryParse(reader.GetString()!, out var v) ? v : throw new JsonException($"not a {typeof(T).Name}");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(Wire<T>.Name(value));
    }

    internal static readonly JsonSerializerOptions FileOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // As JSON.stringify: letters outside ASCII are written as they are.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new WireConverter<RoadClass>(), new WireConverter<ZoneKind>(), new WireConverter<PlaceKind>(), new WireConverter<ContextSourceId>() },
    };

    /// <summary>A delta-coded line in local metres (x0, y0, x1, y1, ...) and its length.</summary>
    public static (float[] Xy, double LengthM) DecodeLine(IReadOnlyList<int> p, LocalProjection proj)
    {
        int n = p.Count >> 1;
        var xy = new float[n * 2];
        double X = 0, Y = 0, len = 0, px = 0, py = 0;
        for (int i = 0; i < n; i++)
        {
            X += p[2 * i];
            Y += p[2 * i + 1];
            var (x, y) = proj.ToLocal(new LatLon { Lat = Y / Q, Lon = X / Q });
            xy[2 * i] = (float)x;
            xy[2 * i + 1] = (float)y;
            if (i > 0) len += FsMath.Hypot(x - px, y - py);
            px = x;
            py = y;
        }
        return (xy, len);
    }

    public static ContextLayers DecodeContext(ContextFileV1 file, LatLon origin, ContextOrigin from = ContextOrigin.Bundled)
    {
        if (file.Version != 1) throw new InvalidDataException($"context.json: unsupported version {file.Version}");
        var proj = new LocalProjection(origin);
        var roads = file.Roads.Select(r =>
        {
            var (xy, lengthM) = DecodeLine(r.P, proj);
            var line = new RoadLine { Cls = r.C, Surface = r.S >= 0 && r.S <= 3 ? r.S : 0, Xy = xy, LengthM = lengthM };
            if (!string.IsNullOrEmpty(r.N)) line.Name = r.N;
            return line;
        }).ToArray();
        var fireTrails = file.FireTrails.Select(t =>
        {
            var (xy, lengthM) = DecodeLine(t.P, proj);
            return new FireTrailLine { Xy = xy, LengthM = lengthM };
        }).ToArray();
        var zones = file.Zones.Select(z => new ZonePolygon { Code = z.Z, Kind = z.K, Name = z.N, Rings = z.R.Select(ring => DecodeLine(ring, proj).Xy).ToArray() }).ToArray();
        var homes = DecodeLine(file.Homes, proj).Xy;
        var places = file.Places.Select(p =>
        {
            var (x, y) = proj.ToLocal(new LatLon { Lat = p.Y, Lon = p.X });
            return new PlaceLabel { Name = p.N, Kind = p.K, X = x, Y = y };
        }).ToArray();
        return new ContextLayers
        {
            Roads = roads, FireTrails = fireTrails, Zones = zones, Homes = homes, Places = places,
            Sources = file.Sources, Origin = from, Fetched = file.Fetched, ProjectionOrigin = origin.Copy(),
        };
    }

    /// <summary>The bundled site whose 9 km square (with its margin) holds the whole square at the centre.</summary>
    public static string? DemoSiteCovering(LatLon centre, double extentM)
    {
        foreach (var s in DemoSites.All)
        {
            var proj = new LocalProjection(s.Centre);
            var (x, y) = proj.ToLocal(centre);
            double half = DemoSites.DemoExtentM / 2 + 300 - extentM / 2;
            if (Math.Abs(x) <= half && Math.Abs(y) <= half) return s.Id;
        }
        return null;
    }

    public static async Task<ContextLayers?> LoadBundledContext(string siteId, LatLon origin, CancellationToken signal = default)
    {
        var bytes = await Assets.LoadAsset($"demo/{siteId}/context.json", signal).ConfigureAwait(false);
        var file = bytes == null ? null : FromJson(System.Text.Encoding.UTF8.GetString(bytes));
        return file == null || file.Version != 1 ? null : DecodeContext(file, origin);
    }

    public static Dictionary<RoadClass, double> RoadLengthByClass(ContextLayers c)
    {
        var lengths = Enum.GetValues<RoadClass>().ToDictionary(k => k, _ => 0.0);
        foreach (var r in c.Roads) lengths[r.Cls] += r.LengthM;
        return lengths;
    }

    /// <summary><c>JSON.stringify(file)</c>.</summary>
    public static string ToJson(ContextFileV1 file) => JsonSerializer.Serialize(file, FileOptions);

    /// <summary>null when the text is not a context file.</summary>
    public static ContextFileV1? FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ContextFileV1>(json.AsSpan().TrimStart('\uFEFF'), FileOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
