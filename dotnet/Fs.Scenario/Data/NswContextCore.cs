// src/data/nswContextCore.ts: which NSW layers are queried, how features are classified and packed into the context file.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum ContextQueryId
{
    [Wire("roads")] Roads,
    [Wire("fireTrails")] FireTrails,
    [Wire("homes")] Homes,
    [Wire("zones")] Zones,
    [Wire("places")] Places,
    [Wire("suburbs")] Suburbs,
}

public sealed record ContextQuery(ContextQueryId Id, ServiceId Service, string Path, string OutFields, string Where, double Offset, int Chunk, double TimeoutMs);

public sealed class EsriGeometry
{
    public double? X { get; set; }
    public double? Y { get; set; }
    public double[][][]? Paths { get; set; }
    public double[][][]? Rings { get; set; }
}

public sealed class EsriFeature
{
    public Dictionary<string, JsonElement> Attributes { get; set; } = [];
    public EsriGeometry? Geometry { get; set; }
}

/// <summary>Partial&lt;Record&lt;ContextQueryId, EsriFeature[]&gt;&gt;.</summary>
public sealed class ContextFeatures : Dictionary<ContextQueryId, IReadOnlyList<EsriFeature>>;

/// <summary>An envelope is a double[] of west, south, east, north (degrees), the TypeScript <c>BBox</c> tuple.</summary>
public static partial class NswContextCore
{
    public const string NswSpatialBase = "https://portal.spatial.nsw.gov.au";
    public const string NswPlanningBase = "https://mapprod3.environment.nsw.gov.au";
    public const double ContextMarginM = 400;
    public const double ContextQ = 1e5;

    private const string Ss = "/server/rest/services";
    private const string Plan = "/arcgis/rest/services/ePlanning/Planning_Portal_Principal_Planning/MapServer";

    // Time-outs measured on the live services (nswContextCore.ts): the portal stalls on one request in three and answers
    // at once when asked again; the zoning server needs 4-10 s.
    public static IReadOnlyDictionary<ContextQueryId, ContextQuery> ContextQueries { get; } = new OrderedDictionary<ContextQueryId, ContextQuery>
    {
        [ContextQueryId.Roads] = new(ContextQueryId.Roads, ServiceId.NswSpatial, $"{Ss}/NSW_Transport_Theme/FeatureServer/5",
            "roadnamebase,roadnametype,roadnamesuffix,functionhierarchy,surface,roadontype,operationalstatus", "operationalstatus=1", 0.00002, 400, 10_000),
        [ContextQueryId.FireTrails] = new(ContextQueryId.FireTrails, ServiceId.NswSpatial, $"{Ss}/NSW_Transport_Theme/FeatureServer/9", "objectid", "1=1", 0.00002, 400, 10_000),
        [ContextQueryId.Homes] = new(ContextQueryId.Homes, ServiceId.NswSpatial, $"{Ss}/NSW_Geocoded_Addressing_Theme/FeatureServer/1", "rid", "1=1", 0, 800, 10_000),
        [ContextQueryId.Zones] = new(ContextQueryId.Zones, ServiceId.NswEnv, $"{Plan}/19", "SYM_CODE,LAY_CLASS,LGA_NAME", "1=1", 0.00005, 100, 20_000),
        [ContextQueryId.Places] = new(ContextQueryId.Places, ServiceId.NswSpatial, $"{Ss}/NSW_Features_of_Interest_Category/FeatureServer/1", "generalname,placetype", "1=1", 0, 400, 10_000),
        [ContextQueryId.Suburbs] = new(ContextQueryId.Suburbs, ServiceId.NswSpatial, $"{Ss}/NSW_Administrative_Boundaries_Theme/FeatureServer/2", "suburbname", "1=1", 0.0005, 50, 10_000),
    };

    public static IReadOnlyList<ContextQueryId> ContextQueryIds { get; } =
        [ContextQueryId.Roads, ContextQueryId.FireTrails, ContextQueryId.Homes, ContextQueryId.Zones, ContextQueryId.Places, ContextQueryId.Suburbs];

    /// <summary>ROAD_CLASS: the NSW "function hierarchy" of a road segment.</summary>
    public static IReadOnlyDictionary<int, RoadClass> RoadClasses { get; } = new Dictionary<int, RoadClass>
    {
        [1] = RoadClass.Motorway, [2] = RoadClass.Primary, [3] = RoadClass.Arterial, [4] = RoadClass.Subarterial, [5] = RoadClass.Distributor,
        [6] = RoadClass.Local, [7] = RoadClass.Service, [8] = RoadClass.Track, [9] = RoadClass.Path, [10] = RoadClass.Local, [11] = RoadClass.Service,
    };

    // 0 unknown, 1 sealed, 2 unsealed, 3 unsealed, four-wheel drive only.
    private static readonly Dictionary<int, int> surfaces = new() { [0] = 0, [1] = 1, [2] = 2, [3] = 3, [4] = 3 };

    private static readonly Dictionary<int, PlaceKind> placeKinds = new()
    {
        [1] = PlaceKind.Region, [2] = PlaceKind.City, [3] = PlaceKind.Town, [4] = PlaceKind.Village, [5] = PlaceKind.Locality, [6] = PlaceKind.Suburb,
    };

    public static string ContextLayerUrl(ContextQuery q) => (q.Service == ServiceId.NswEnv ? NswPlanningBase : NswSpatialBase) + q.Path;

    public static ContextSourceId SourceOfQuery(ContextQueryId id) => id switch
    {
        ContextQueryId.Roads => ContextSourceId.Roads,
        ContextQueryId.FireTrails => ContextSourceId.FireTrails,
        ContextQueryId.Homes => ContextSourceId.Homes,
        ContextQueryId.Zones => ContextSourceId.Zones,
        _ => ContextSourceId.Places,
    };

    public static double[] ContextBBox(double lat, double lon, double extentM, double marginM = ContextMarginM)
    {
        double dLat = (extentM / 2 + marginM) / 111195;
        double dLon = dLat / FsMath.Cos((lat * Math.PI) / 180);
        return [lon - dLon, lat - dLat, lon + dLon, lat + dLat];
    }

    public static string EnvelopeParam(double[] b) => string.Join(',', b.Select(v => JsFormat.ToFixed(v, 6)));

    public static OrderedDictionary<string, string> IdsQueryForm(ContextQuery q, double[] bbox) => new()
    {
        ["geometry"] = EnvelopeParam(bbox),
        ["geometryType"] = "esriGeometryEnvelope",
        ["inSR"] = "4326",
        ["spatialRel"] = "esriSpatialRelIntersects",
        ["where"] = q.Where,
        ["returnIdsOnly"] = "true",
        ["f"] = "json",
    };

    public static OrderedDictionary<string, string> FeaturesQueryForm(ContextQuery q, IReadOnlyList<long> ids) => new()
    {
        ["objectIds"] = string.Join(',', ids.Select(i => i.ToString(CultureInfo.InvariantCulture))),
        ["outFields"] = q.OutFields,
        ["returnGeometry"] = "true",
        ["outSR"] = "4326",
        ["maxAllowableOffset"] = q.Offset.ToString("0.###########", CultureInfo.InvariantCulture),
        ["geometryPrecision"] = "5",
        ["f"] = "json",
    };

    // The key a value has when JavaScript uses it to look up a table: 1 and "1" find the same entry.
    private static int? TableKey(object? v)
    {
        double? n = v switch
        {
            JsonElement { ValueKind: JsonValueKind.Number } e => e.GetDouble(),
            JsonElement { ValueKind: JsonValueKind.String } e => CanonicalInteger(e.GetString()!),
            string s => CanonicalInteger(s),
            double d => d,
            float f => f,
            int i => i,
            long l => l,
            _ => null,
        };
        return n is double x && x == Math.Floor(x) && x >= int.MinValue && x <= int.MaxValue ? FsConv.ToInt32(x) : null;
    }

    private static double? CanonicalInteger(string s) =>
        int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int i) && i.ToString(CultureInfo.InvariantCulture) == s ? i : null;

    public static RoadClass RoadClassOf(object? functionHierarchy) =>
        TableKey(functionHierarchy) is int k && RoadClasses.TryGetValue(k, out var c) ? c : RoadClass.Local;

    public static int SurfaceOf(object? surface) => TableKey(surface) is int k && surfaces.TryGetValue(k, out int s) ? s : 0;

    // ECMAScript gives \b the ASCII meaning it has in the TypeScript.
    [GeneratedRegex(@"\b([a-z])", RegexOptions.ECMAScript)]
    private static partial Regex WordStart();

    [GeneratedRegex(@"\bMc([a-z])", RegexOptions.ECMAScript)]
    private static partial Regex McName();

    private static bool Letter(char c) => c is >= 'a' and <= 'z';

    public static string TitleCase(string s)
    {
        string lower = s.ToLowerInvariant();
        string capitals = WordStart().Replace(lower, m =>
        {
            int at = m.Index;
            if (at > 0 && lower[at - 1] == '\'')
            {
                // A capital after an apostrophe only in a one-letter prefix (O'Grady), never in a possessive.
                bool prefix = at >= 2 && Letter(lower[at - 2]) && (at == 2 || !Letter(lower[at - 3]));
                if (!prefix) return m.Value;
            }
            return m.Value.ToUpperInvariant();
        });
        return McName().Replace(capitals, m => $"Mc{m.Groups[1].Value.ToUpperInvariant()}");
    }

    // The text of an attribute that JavaScript holds true, or null.
    private static string? Truthy(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() is { Length: > 0 } s ? s : null,
        JsonValueKind.Number => v.GetDouble() is var n && n != 0 ? Text(v) : null,
        JsonValueKind.True => "true",
        _ => null,
    };

    // String(value ?? '') for the values a JSON attribute can have.
    private static string Text(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Number => v.GetDouble().ToString(CultureInfo.InvariantCulture),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => v.GetRawText(),
    };

    private static string Attribute(IReadOnlyDictionary<string, JsonElement> a, string name) => a.TryGetValue(name, out var v) ? Text(v) : "";

    public static string? RoadName(IReadOnlyDictionary<string, JsonElement> a)
    {
        string? Part(string name) => a.TryGetValue(name, out var v) ? Truthy(v) : null;
        if (Part("roadnamebase") == null) return null;
        return TitleCase(string.Join(' ', new[] { Part("roadnamebase"), Part("roadnametype"), Part("roadnamesuffix") }.Where(p => p != null)));
    }

    public static ZoneKind? ZoneKindOf(string code)
    {
        if (Regex.IsMatch(code, @"^R[1-5]\z")) return ZoneKind.Residential;
        if (code == "RU5") return ZoneKind.Village;
        if (code == "C4") return ZoneKind.EnvLiving;
        if (Regex.IsMatch(code, @"^RU[46]\z")) return ZoneKind.RuralSmall;
        if (Regex.IsMatch(code, @"^(B[0-9]|E1|E2|MU1)\z")) return ZoneKind.Commercial;
        if (Regex.IsMatch(code, @"^(IN[0-9]|E3|E4|E5)\z")) return ZoneKind.Industrial;
        if (code == "SP3") return ZoneKind.Tourist;
        return null;
    }

    public static PlaceKind PlaceKindOf(object? placetype) => TableKey(placetype) is int k && placeKinds.TryGetValue(k, out var p) ? p : PlaceKind.Locality;

    private static int Qi(double v) => FsConv.ToInt32(FsConv.Round(v * ContextQ));

    public static int[] EncodeLine(IReadOnlyList<double[]> points)
    {
        var output = new List<int>();
        int px = 0, py = 0;
        for (int i = 0; i < points.Count; i++)
        {
            int x = Qi(points[i][0]);
            int y = Qi(points[i][1]);
            if (i == 0)
            {
                output.Add(x);
                output.Add(y);
            }
            else if (x != px || y != py)
            {
                output.Add(x - px);
                output.Add(y - py);
            }
            px = x;
            py = y;
        }
        return [.. output];
    }

    public static (double X, double Y) RingCentroid(IReadOnlyList<double[]> ring)
    {
        double a = 0, cx = 0, cy = 0;
        for (int i = 0, n = ring.Count; i < n; i++)
        {
            double x0 = ring[i][0], y0 = ring[i][1];
            double x1 = ring[(i + 1) % n][0], y1 = ring[(i + 1) % n][1];
            double f = x0 * y1 - x1 * y0;
            a += f;
            cx += (x0 + x1) * f;
            cy += (y0 + y1) * f;
        }
        a *= 0.5;
        return Math.Abs(a) < 1e-12 ? (ring[0][0], ring[0][1]) : (cx / (6 * a), cy / (6 * a));
    }

    public static double[] SuburbLabelBox(double[] b)
    {
        double dLon = (b[2] - b[0]) / 2;
        double dLat = (b[3] - b[1]) / 2;
        return [b[0] + dLon * 0.15, b[1] + dLat * 0.15, b[2] - dLon * 0.15, b[3] - dLat * 0.15];
    }

    public static ContextSource[] ContextSources(string fetched)
    {
        ContextSource Meta(ContextSourceId id, string title, string layer, ContextQueryId query, string attribution) => new()
        {
            Id = id,
            Title = title,
            Provider = attribution.Replace("© ", "", StringComparison.Ordinal),
            Layer = layer,
            Url = ContextLayerUrl(ContextQueries[query]),
            Licence = "CC BY 4.0",
            Attribution = attribution,
            Fetched = fetched,
        };
        const string spatial = "© Spatial Services NSW";
        return
        [
            Meta(ContextSourceId.Roads, "Roads and tracks", "NSW_Transport_Theme / RoadSegment", ContextQueryId.Roads, spatial),
            Meta(ContextSourceId.FireTrails, "Classified fire trails", "NSW_Transport_Theme / ClassifiedFireTrail", ContextQueryId.FireTrails, spatial),
            Meta(ContextSourceId.Homes, "Home addresses", "NSW_Geocoded_Addressing_Theme / AddressPoint", ContextQueryId.Homes, spatial),
            Meta(ContextSourceId.Zones, "Land zoning (residential and built-up zones)", "ePlanning Land Zoning Map", ContextQueryId.Zones, "© State of NSW and Department of Planning, Housing and Infrastructure"),
            Meta(ContextSourceId.Places, "Place and suburb names", "NSW Features of Interest PlacePoint; Administrative Boundaries Suburb", ContextQueryId.Places, spatial),
        ];
    }

    private static double Fixed5(double v) => double.Parse(JsFormat.ToFixed(v, 5), CultureInfo.InvariantCulture);

    /// <summary>Raw features to a version-1 file; a query that is not in <paramref name="features"/> leaves its layer empty.</summary>
    public static ContextFileV1 BuildContextFile(string id, double[] bbox, string fetched, ContextFeatures features)
    {
        IReadOnlyList<EsriFeature> Of(ContextQueryId q) => features.TryGetValue(q, out var list) ? list : [];

        var roads = new List<ContextFileRoad>();
        foreach (var f in Of(ContextQueryId.Roads))
        {
            var a = f.Attributes;
            if (a.TryGetValue("roadontype", out var on) && on.ValueKind == JsonValueKind.Number && on.GetDouble() == 3) continue; // in a tunnel
            var c = RoadClassOf(a.TryGetValue("functionhierarchy", out var fh) ? fh : null);
            foreach (var path in f.Geometry?.Paths ?? [])
            {
                if (path.Length < 2) continue;
                var p = EncodeLine(path);
                if (p.Length < 4) continue;
                string? name = RoadName(a);
                roads.Add(new ContextFileRoad { C = c, S = SurfaceOf(a.TryGetValue("surface", out var s) ? s : null), P = p, N = string.IsNullOrEmpty(name) ? null : name });
            }
        }

        var trails = new List<ContextFileTrail>();
        foreach (var f in Of(ContextQueryId.FireTrails))
            foreach (var path in f.Geometry?.Paths ?? [])
                if (path.Length > 1) trails.Add(new ContextFileTrail { P = EncodeLine(path) });

        var seen = new HashSet<(int, int)>();
        var points = new List<double[]>();
        foreach (var f in Of(ContextQueryId.Homes))
        {
            if (f.Geometry?.X is not double x || f.Geometry.Y is not double y) continue;
            if (!seen.Add((Qi(x), Qi(y)))) continue; // the units of one building share a point
            points.Add([x, y]);
        }
        var homes = EncodeLine(points.OrderBy(p => Qi(p[1])).ThenBy(p => Qi(p[0])).ToList());

        var zones = new List<ContextFileZone>();
        foreach (var f in Of(ContextQueryId.Zones))
        {
            string code = Attribute(f.Attributes, "SYM_CODE");
            if (ZoneKindOf(code) is not ZoneKind kind) continue;
            var rings = (f.Geometry?.Rings ?? []).Select(r => EncodeLine(r)).Where(r => r.Length >= 6).ToArray();
            if (rings.Length > 0) zones.Add(new ContextFileZone { Z = code, K = kind, N = Attribute(f.Attributes, "LAY_CLASS"), R = rings });
        }

        string NameOf(EsriFeature f, string attribute) =>
            f.Attributes.TryGetValue(attribute, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } raw ? TitleCase(raw) : "";

        var places = new List<ContextFilePlace>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in Of(ContextQueryId.Places))
        {
            string n = NameOf(f, "generalname");
            if (n.Length == 0 || f.Geometry?.X is not double x || f.Geometry.Y is not double y || names.Contains(n)) continue;
            names.Add(n);
            places.Add(new ContextFilePlace { N = n, K = PlaceKindOf(f.Attributes.TryGetValue("placetype", out var t) ? t : null), X = Fixed5(x), Y = Fixed5(y) });
        }
        var box = SuburbLabelBox(bbox);
        foreach (var f in Of(ContextQueryId.Suburbs))
        {
            string n = NameOf(f, "suburbname");
            var rings = f.Geometry?.Rings ?? [];
            if (n.Length == 0 || rings.Length == 0 || names.Contains(n)) continue;
            var biggest = rings.Aggregate((a, b) => b.Length > a.Length ? b : a);
            var (x, y) = RingCentroid(biggest);
            if (!(x >= box[0] && x <= box[2] && y >= box[1] && y <= box[3])) continue; // a label only where it is seen
            names.Add(n);
            places.Add(new ContextFilePlace { N = n, K = PlaceKind.Suburb, X = Fixed5(x), Y = Fixed5(y) });
        }

        return new ContextFileV1
        {
            Version = 1,
            Id = id,
            Fetched = fetched,
            Bbox = bbox.Select(Fixed5).ToArray(),
            Sources = ContextSources(fetched),
            Roads = [.. roads],
            FireTrails = [.. trails],
            Zones = [.. zones],
            Homes = homes,
            Places = [.. places],
        };
    }
}
