// src/scenario/feeds.ts: the live incident, fire danger and satellite hotspot feeds. Context only, never an ignition.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class FireDangerDistrict
{
    public required string Name { get; set; }
    public double? RegionNumber { get; set; }
    public required string[] Councils { get; set; }
    public required string DangerLevelToday { get; set; }
    public string? DangerLevelTomorrow { get; set; }
    public required bool FireBanToday { get; set; }
    public bool? FireBanTomorrow { get; set; }
}

public sealed class Hotspot
{
    public required string Id { get; set; }
    public required LatLon Location { get; set; }
    /// <summary>Unix ms of the observation.</summary>
    public required double Time { get; set; }
    /// <summary>Fire radiative power (MW) when given.</summary>
    public double? Power { get; set; }
    /// <summary>0-100.</summary>
    public double? Confidence { get; set; }
    public required string Satellite { get; set; }
    /// <summary>Hours since the observation at the feed time.</summary>
    public double? HoursSince { get; set; }
}

public sealed class LiveContext
{
    public required List<Incident> Incidents { get; set; }
    public required List<Hotspot> Hotspots { get; set; }
    public FireDangerDistrict? District { get; set; }
    public string? OfficialRating { get; set; }
    public required List<string> Warnings { get; set; }
}

public sealed class LiveContextRequest
{
    public required LatLon Centre { get; set; }
    public string? DemoSiteId { get; set; }
    public string? Council { get; set; }
    public string? DistrictHint { get; set; }
    public double? RadiusM { get; set; }
    public CancellationToken Signal { get; set; }
}

public static partial class Feeds
{
    public const string DeaWfs = "https://hotspots.dea.ga.gov.au/geoserver/public/wfs";

    // ---- RFS major incidents

    [GeneratedRegex(@"^\s*([0-9]{1,2})/([0-9]{1,2})/([0-9]{4})\s+([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?\s*(AM|PM)?\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PubDate();

    /// <summary>'dd/mm/yyyy h:mm:ss AM|PM' in Sydney civil time, as unix ms (NaN when malformed).</summary>
    public static double ParseRfsPubDate(string? s)
    {
        Match m = PubDate().Match(s ?? "");
        if (!m.Success) return double.NaN;
        static int Part(Group g) => g.Success ? int.Parse(g.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
        int h = Part(m.Groups[4]);
        string? ap = m.Groups[7].Success ? m.Groups[7].Value.ToUpperInvariant() : null;
        if (ap == "PM" && h < 12) h += 12;
        if (ap == "AM" && h == 12) h = 0;
        return Time.CivilToUtc(Part(m.Groups[3]), Part(m.Groups[2]), Part(m.Groups[1]), h, Part(m.Groups[5]), Part(m.Groups[6]), ScenarioParams.Timezone);
    }

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Break();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Markup();

    /// <summary>"KEY: value &lt;br /&gt;KEY: value" as a record of upper-case keys.</summary>
    public static Dictionary<string, string> ParseRfsDescription(string? desc)
    {
        var record = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in Break().Split(desc ?? ""))
        {
            int i = part.IndexOf(':', StringComparison.Ordinal);
            if (i <= 0) continue;
            string k = part[..i].Trim().ToUpperInvariant();
            string v = Markup().Replace(part[(i + 1)..], "").Trim();
            if (k.Length > 0) record[k] = v;
        }
        return record;
    }

    /// <summary><c>o.name</c>: null is undefined or a JSON null.</summary>
    static JsonElement? Prop(JsonElement? o, string name) =>
        o is { ValueKind: JsonValueKind.Object } x && x.TryGetProperty(name, out JsonElement v) && v.ValueKind != JsonValueKind.Null ? v : null;

    static IEnumerable<JsonElement> Items(JsonElement? a) => a is { ValueKind: JsonValueKind.Array } x ? x.EnumerateArray() : [];

    static double CoordinateAt(JsonElement c, int i) =>
        c.ValueKind == JsonValueKind.Array && c.GetArrayLength() > i ? Js.Number((JsonElement?)c[i]) : double.NaN;

    static (double X, double Y) Pair(JsonElement c) => (CoordinateAt(c, 0), CoordinateAt(c, 1));

    static void Collect(JsonElement? g, List<(double X, double Y)> points, List<(double X, double Y)[]> rings)
    {
        if (g is not { ValueKind: JsonValueKind.Object } geometry) return;
        JsonElement? type = Prop(geometry, "type");
        if (type is not { ValueKind: JsonValueKind.String } t) return;
        JsonElement? coordinates = Prop(geometry, "coordinates");
        switch (t.GetString())
        {
            case "Point":
                if (coordinates is { ValueKind: JsonValueKind.Array } point) points.Add(Pair(point));
                break;
            case "MultiPoint":
                foreach (JsonElement c in Items(coordinates)) points.Add(Pair(c));
                break;
            case "Polygon":
                foreach (JsonElement r in Items(coordinates)) rings.Add([.. r.EnumerateArray().Select(Pair)]);
                break;
            case "MultiPolygon":
                foreach (JsonElement poly in Items(coordinates))
                    foreach (JsonElement r in poly.EnumerateArray()) rings.Add([.. r.EnumerateArray().Select(Pair)]);
                break;
            case "GeometryCollection":
                foreach (JsonElement s in Items(Prop(geometry, "geometries"))) Collect(s, points, rings);
                break;
        }
    }

    static string? Text(JsonElement? v) => v is { } x ? Js.Str(x) : null;

    [GeneratedRegex(@"([0-9.,]+)\s*ha", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hectares();

    /// <summary>The incidents of the RFS majorIncidents collection (features without a location are skipped).</summary>
    public static List<Incident> ParseMajorIncidents(JsonElement? json)
    {
        var incidents = new List<Incident>();
        if (Prop(json, "features") is not { ValueKind: JsonValueKind.Array } features) return incidents;
        foreach (JsonElement f in features.EnumerateArray())
        {
            JsonElement? p = Prop(f, "properties");
            var points = new List<(double X, double Y)>();
            var rings = new List<(double X, double Y)[]>();
            Collect(Prop(f, "geometry"), points, rings);
            (double X, double Y)? loc = points.Count > 0 ? points[0] : null;
            if (loc == null && rings.Count > 0)
            {
                // Centroid of the first ring's vertices.
                (double X, double Y)[] r = rings[0];
                loc = (r.Aggregate(0.0, (s, c) => s + c.X) / r.Length, r.Aggregate(0.0, (s, c) => s + c.Y) / r.Length);
            }
            if (loc is not { } at || !double.IsFinite(at.X) || !double.IsFinite(at.Y)) continue;
            Dictionary<string, string> d = ParseRfsDescription(Text(Prop(p, "description")) ?? "");
            string guid = Text(Prop(p, "guid") ?? Prop(p, "link")) ?? $"{Text(Prop(p, "title")) ?? "undefined"}-{Text(Prop(p, "pubDate")) ?? "undefined"}";
            var inc = new Incident
            {
                Id = guid.Split('/').LastOrDefault(x => x.Length > 0) ?? guid,
                Title = Text(Prop(p, "title")) ?? d.GetValueOrDefault("LOCATION") ?? "Incident",
                AlertLevel = Text(Prop(p, "category")) ?? d.GetValueOrDefault("ALERT LEVEL") ?? "Not Applicable",
                Status = d.GetValueOrDefault("STATUS") ?? "",
                Updated = ParseRfsPubDate(Text(Prop(p, "pubDate")) ?? ""),
                Location = new LatLon { Lat = at.Y, Lon = at.X },
            };
            Match size = Hectares().Match(d.GetValueOrDefault("SIZE") ?? "");
            if (size.Success) inc.SizeHa = Js.Number(size.Groups[1].Value.Replace(",", "", StringComparison.Ordinal));
            if (rings.Count > 0) inc.Rings = [.. rings];
            string? council = d.GetValueOrDefault("COUNCIL AREA");
            string desc = string.Join(" · ", new[] { d.GetValueOrDefault("TYPE"), !string.IsNullOrEmpty(council) ? $"Council: {council}" : "", d.GetValueOrDefault("RESPONSIBLE AGENCY") ?? "" }.Where(x => !string.IsNullOrEmpty(x)));
            if (desc.Length > 0) inc.Description = desc;
            incidents.Add(inc);
        }
        return incidents;
    }

    /// <summary>Incidents within <paramref name="radiusM"/> of the centre, nearest first.</summary>
    public static List<Incident> IncidentsNear(IReadOnlyList<Incident> list, LatLon centre, double radiusM = ScenarioParams.ContextRadiusM) =>
        [.. list.Select(i => (i, d: Geo.Haversine(centre, i.Location))).Where(x => x.d <= radiusM).OrderBy(x => x.d).Select(x => x.i)];

    /// <summary>Incident rings in local metres about an origin.</summary>
    public static (double X, double Y)[][] IncidentRingsLocal(Incident inc, LatLon origin)
    {
        var p = new LocalProjection(origin);
        return [.. (inc.Rings ?? []).Select(r => r.Select(c => p.ToLocal(new LatLon { Lat = c.Y, Lon = c.X })).ToArray())];
    }

    // ---- RFS fire danger ratings and fire bans

    [GeneratedRegex(@"<!\[CDATA\[([\s\S]*?)\]\]>")]
    private static partial Regex Cdata();

    static string DecodeXml(string s) => Cdata().Replace(s, "$1")
        .Replace("&lt;", "<", StringComparison.Ordinal)
        .Replace("&gt;", ">", StringComparison.Ordinal)
        .Replace("&quot;", "\"", StringComparison.Ordinal)
        .Replace("&apos;", "'", StringComparison.Ordinal)
        .Replace("&amp;", "&", StringComparison.Ordinal)
        .Trim();

    static string? Tag(string block, string name)
    {
        Match m = Regex.Match(block, $@"<{name}\b[^>]*>([\s\S]*?)</{name}>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return m.Success ? DecodeXml(m.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"<District\b[^>]*>([\s\S]*?)</District>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex District();

    [GeneratedRegex(@"^y(es)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Yes();

    /// <summary>fdrToban.xml (read with patterns: the document is flat and machine-made).</summary>
    public static List<FireDangerDistrict> ParseFdrToban(string? xml)
    {
        var districts = new List<FireDangerDistrict>();
        foreach (Match m in District().Matches(xml ?? ""))
        {
            string b = m.Groups[1].Value;
            string? name = Tag(b, "Name");
            if (string.IsNullOrEmpty(name)) continue;
            static bool IsYes(string? v) => Yes().IsMatch(v ?? "");
            var d = new FireDangerDistrict
            {
                Name = name,
                Councils = [.. (Tag(b, "Councils") ?? "").Split(';').Select(c => c.Trim()).Where(c => c.Length > 0)],
                DangerLevelToday = Tag(b, "DangerLevelToday") ?? "",
                FireBanToday = IsYes(Tag(b, "FireBanToday")),
            };
            double rn = Js.Number(Tag(b, "RegionNumber"));
            if (double.IsFinite(rn)) d.RegionNumber = rn;
            string? tm = Tag(b, "DangerLevelTomorrow");
            if (tm != null) d.DangerLevelTomorrow = tm;
            string? bt = Tag(b, "FireBanTomorrow");
            if (bt != null) d.FireBanTomorrow = IsYes(bt);
            districts.Add(d);
        }
        return districts;
    }

    static string Norm(string s) => string.Concat(s.ToLowerInvariant().Where(c => c is >= 'a' and <= 'z'));

    /// <summary>The district whose councils hold <paramref name="council"/>, else the one named like the hint.</summary>
    public static FireDangerDistrict? DistrictFor(IReadOnlyList<FireDangerDistrict> districts, string? council = null, string? nameHint = null)
    {
        if (!string.IsNullOrEmpty(council))
        {
            string c = Norm(council);
            FireDangerDistrict? hit = districts.FirstOrDefault(d => d.Councils.Any(x => Norm(x) == c))
                ?? districts.FirstOrDefault(d => d.Councils.Any(x => Norm(x).Contains(c, StringComparison.Ordinal) || c.Contains(Norm(x), StringComparison.Ordinal)));
            if (hit != null) return hit;
        }
        if (!string.IsNullOrEmpty(nameHint))
        {
            string h = Norm(nameHint);
            return districts.FirstOrDefault(d => Norm(d.Name) == h)
                ?? districts.FirstOrDefault(d => Norm(d.Name).Contains(h, StringComparison.Ordinal) || h.Contains(Norm(d.Name), StringComparison.Ordinal));
        }
        return null;
    }

    /// <summary>Councils of the demo sites, for the official-rating chip.</summary>
    public static readonly IReadOnlyDictionary<string, string> DemoSiteCouncils = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["katoomba"] = "Blue Mountains",
        ["grose"] = "Blue Mountains",
        ["tomah"] = "Blue Mountains",
        ["kanangra"] = "Oberon",
        ["thredbo"] = "Snowy Monaro",
        ["gospers"] = "Lithgow",
        ["budawangs"] = "Shoalhaven",
        ["barrington"] = "Mid-Coast",
        ["warrumbungles"] = "Warrumbungle",
    };

    /// <summary>"Official rating today: ...", or null.</summary>
    public static string? OfficialRatingChip(FireDangerDistrict? d)
    {
        if (d == null || string.IsNullOrEmpty(d.DangerLevelToday)) return null;
        string level = d.DangerLevelToday[..1] + d.DangerLevelToday[1..].ToLowerInvariant();
        return $"Official rating today: {level}{(d.FireBanToday ? " · Total Fire Ban" : "")} ({d.Name})";
    }

    // ---- DEA hotspots

    /// <summary>WFS GetFeature address for the hotspots of a box (west, south, east, north).</summary>
    public static string HotspotsUrl(double[] bbox, double maxFeatures = ScenarioParams.HotspotsMaxFeatures)
    {
        string b = string.Join(",", bbox.Select(v => Js.Fixed(v, 4)));
        return $"{DeaWfs}?service=WFS&version=1.1.0&request=GetFeature&typeName=public:hotspots_three_days&outputFormat=application/json&maxFeatures={Js.Str(maxFeatures)}&bbox={b},EPSG:4326";
    }

    public static List<Hotspot> ParseHotspots(JsonElement? json)
    {
        var hotspots = new List<Hotspot>();
        if (Prop(json, "features") is not { ValueKind: JsonValueKind.Array } features) return hotspots;
        foreach (JsonElement f in features.EnumerateArray())
        {
            JsonElement? p = Prop(f, "properties");
            var pts = new List<(double X, double Y)>();
            Collect(Prop(f, "geometry"), pts, []);
            // Number(null) is 0: a property given as null is not the missing one.
            JsonElement? Raw(string name) => p is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out JsonElement v) ? v : null;
            double lon = pts.Count > 0 ? pts[0].X : Js.Number(Raw("longitude"));
            double lat = pts.Count > 0 ? pts[0].Y : Js.Number(Raw("latitude"));
            if (!double.IsFinite(lat) || !double.IsFinite(lon)) continue;
            double time = Js.DateParse(Text(Prop(p, "datetime") ?? Prop(p, "start_dt")) ?? "");
            var h = new Hotspot
            {
                Id = Text(Prop(f, "id") ?? Prop(p, "id")) ?? $"{Js.Str(lat)},{Js.Str(lon)},{Js.Str(time)}",
                Location = new LatLon { Lat = lat, Lon = lon },
                Time = time,
                Satellite = Text(Prop(p, "satellite")) ?? "unknown",
            };
            double? Num(string k) => Prop(p, k) is { ValueKind: JsonValueKind.Number } n && double.IsFinite(n.GetDouble()) ? n.GetDouble() : null;
            h.Power = Num("power");
            h.Confidence = Num("confidence");
            h.HoursSince = Num("hours_since_hotspot");
            hotspots.Add(h);
        }
        return hotspots;
    }

    // ---- Fetching

    /// <summary>GET directly, else by the routed address (development proxy, native).</summary>
    static async Task<T> DirectThenRouted<T>(string abs, string routed, Func<string, RequestOptions, Task<T>> get, CancellationToken signal)
    {
        try
        {
            return await get(abs, new RequestOptions { Route = false, Signal = signal });
        }
        catch (Exception e) when (!signal.IsCancellationRequested && e is not (NotImplementedException or HttpError { Kind: HttpErrorKind.Aborted }) && routed != abs)
        {
            return await get(routed, new RequestOptions { Route = false, Signal = signal });
        }
    }

    public static async Task<List<Incident>> FetchMajorIncidents(CancellationToken signal = default)
    {
        const string path = "/feeds/majorIncidents.json";
        return ParseMajorIncidents(await DirectThenRouted(Http.Services[ServiceId.Rfs].Base + path, Http.ServiceUrl(ServiceId.Rfs, path), Http.FetchJson<JsonElement>, signal));
    }

    public static async Task<List<FireDangerDistrict>> FetchFdrToban(CancellationToken signal = default)
    {
        const string path = "/feeds/fdrToban.xml";
        return ParseFdrToban(await DirectThenRouted(Http.Services[ServiceId.Rfs].Base + path, Http.ServiceUrl(ServiceId.Rfs, path), Http.FetchText, signal));
    }

    public static async Task<List<Hotspot>> FetchHotspots(LatLon centre, double radiusM = ScenarioParams.ContextRadiusM, CancellationToken signal = default)
    {
        var p = new LocalProjection(centre);
        LatLon sw = p.ToLatLon(-radiusM, -radiusM);
        LatLon ne = p.ToLatLon(radiusM, radiusM);
        return ParseHotspots(await Http.FetchJson<JsonElement>(HotspotsUrl([sw.Lon, sw.Lat, ne.Lon, ne.Lat]), new RequestOptions { Signal = signal }));
    }

    /// <summary>Incidents, hotspots and official rating of a place. A failed feed adds a warning.</summary>
    public static async Task<LiveContext> LoadLiveContext(LiveContextRequest o)
    {
        var warnings = new List<string>();
        double radius = o.RadiusM ?? ScenarioParams.ContextRadiusM;
        async Task<T> Guard<T>(string label, Func<Task<T>> f, T fallback)
        {
            try
            {
                return await f();
            }
            catch (Exception e) when (!o.Signal.IsCancellationRequested && e is not NotImplementedException)
            {
                lock (warnings) warnings.Add($"{label} unavailable ({e.Message}).");
                return fallback;
            }
        }
        var inc = Guard("RFS incidents", () => FetchMajorIncidents(o.Signal), []);
        var hot = Guard("Satellite hotspots", () => FetchHotspots(o.Centre, radius, o.Signal), []);
        var fdr = Guard("RFS fire danger ratings", () => FetchFdrToban(o.Signal), []);
        await Task.WhenAll(inc, hot, fdr);
        string? council = o.Council ?? (!string.IsNullOrEmpty(o.DemoSiteId) ? DemoSiteCouncils.GetValueOrDefault(o.DemoSiteId) : null);
        FireDangerDistrict? district = DistrictFor(await fdr, council, o.DistrictHint);
        return new LiveContext
        {
            Incidents = IncidentsNear(await inc, o.Centre, radius),
            Hotspots = await hot,
            District = district,
            OfficialRating = OfficialRatingChip(district),
            Warnings = warnings,
        };
    }
}
