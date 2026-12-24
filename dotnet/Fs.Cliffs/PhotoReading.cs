// What a reader (a language model, or a person) says about a photo, and the strict form of its answer. Coordinates in the answer are whole numbers from
// 0 to 1000 across and down the picture. One wrong field refuses the whole answer.
using System.Text.Json;

namespace Fs.Cliffs;

public enum RegionKind { Rock, Plants, Water, Sky, NotCliff }

/// <summary>Coordinates from 0 to 1 across and down the photo.</summary>
public sealed record ReadRegion(RegionKind Kind, (double U, double V)[] Outline, double Confidence)
{
    public bool Contains(double u, double v)
    {
        bool inside = false;
        for (int i = 0, j = Outline.Length - 1; i < Outline.Length; j = i++)
        {
            var (a, b) = (Outline[i], Outline[j]);
            if (a.V > v != b.V > v && u < (b.U - a.U) * (v - a.V) / (b.V - a.V) + a.U) inside = !inside;
        }
        return inside;
    }
}

public sealed record ReadLine((double U, double V)[] Points, double Confidence)
{
    /// <summary>Row of the line in a column, or null outside its ends.</summary>
    public double? RowAt(double u) => At(u, false);
    public double? ColumnAt(double v) => At(v, true);

    double? At(double t, bool swap)
    {
        for (int i = 1; i < Points.Length; i++)
        {
            var (a, b) = swap ? ((Points[i - 1].V, Points[i - 1].U), (Points[i].V, Points[i].U)) : (Points[i - 1], Points[i]);
            if (Math.Min(a.Item1, b.Item1) <= t && t <= Math.Max(a.Item1, b.Item1) && a.Item1 != b.Item1) return a.Item2 + (b.Item2 - a.Item2) * (t - a.Item1) / (b.Item1 - a.Item1);
        }
        return null;
    }
}

public sealed record PhotoReading(string Reader, IReadOnlyList<ReadRegion> Regions, IReadOnlyList<ReadLine> Ledges, IReadOnlyList<ReadLine> Overhangs, IReadOnlyList<ReadLine> Cracks, string RockKind, double Confidence)
{
    public const int MaxAnswerBytes = 200_000;
    static readonly string[] RockKinds = ["sandstone", "limestone", "granite", "basalt", "shale", "conglomerate", "other", "unknown"];

    /// <summary>Water before plants before rock: the thing in front wins. Nothing named, or not a cliff: unknown.</summary>
    public SurfaceKind KindAt(double u, double v)
    {
        var kind = SurfaceKind.Unknown;
        foreach (var r in Regions)
        {
            var k = r.Kind switch { RegionKind.Rock => SurfaceKind.Rock, RegionKind.Plants or RegionKind.NotCliff => SurfaceKind.Plants, RegionKind.Water => SurfaceKind.Water, _ => SurfaceKind.Unknown };
            if (k > kind && r.Contains(u, v)) kind = k;
        }
        return kind;
    }

    const string LineSchema = """{"type":"array","maxItems":24,"items":{"type":"object","additionalProperties":false,"required":["points","confidence"],"properties":{"points":{"$ref":"#/$defs/line"},"confidence":{"type":"number","minimum":0,"maximum":1}}}}""";

    /// <summary>The form of the answer, as a JSON schema.</summary>
    public const string Schema = """{"type":"object","additionalProperties":false,"required":["regions","ledges","overhangs","cracks","rockKind","confidence"],"properties":{"regions":{"type":"array","maxItems":30,"items":{"type":"object","additionalProperties":false,"required":["kind","outline","confidence"],"properties":{"kind":{"enum":["rock","plants","water","sky","notCliff"]},"outline":{"type":"array","minItems":3,"maxItems":60,"items":{"$ref":"#/$defs/point"}},"confidence":{"type":"number","minimum":0,"maximum":1}}}},"ledges":"""
        + LineSchema + ""","overhangs":""" + LineSchema + ""","cracks":""" + LineSchema
        + ""","rockKind":{"enum":["sandstone","limestone","granite","basalt","shale","conglomerate","other","unknown"]},"confidence":{"type":"number","minimum":0,"maximum":1}},"$defs":{"point":{"type":"array","minItems":2,"maxItems":2,"items":{"type":"integer","minimum":0,"maximum":1000}},"line":{"type":"array","minItems":2,"maxItems":40,"items":{"$ref":"#/$defs/point"}}}}""";

    /// <summary>Checks every field. Throws <see cref="CliffException"/> on anything that is not in the form.</summary>
    public static PhotoReading Parse(string json, string reader)
    {
        if (json.Length > MaxAnswerBytes) throw Bad("it is too long");
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, new() { MaxDepth = 8, AllowDuplicateProperties = false }); }
        catch (JsonException) { throw Bad("it is not JSON"); }
        using (doc)
        {
            var o = Fields(doc.RootElement, "regions", "ledges", "overhangs", "cracks", "rockKind", "confidence");
            var regions = new List<ReadRegion>();
            foreach (var e in Items(o[0], 0, 30))
            {
                var f = Fields(e, "kind", "outline", "confidence");
                var kind = Text(f[0]) switch { "rock" => RegionKind.Rock, "plants" => RegionKind.Plants, "water" => RegionKind.Water, "sky" => RegionKind.Sky, "notCliff" => RegionKind.NotCliff, _ => throw Bad("a kind of region is not known") };
                regions.Add(new(kind, Points(f[1], 3, 60), Share(f[2])));
            }
            string rock = Text(o[4]);
            if (!RockKinds.Contains(rock)) throw Bad("the kind of rock is not known");
            return new(reader, regions, Lines(o[1]), Lines(o[2]), Lines(o[3]), rock, Share(o[5]));
        }
    }

    static CliffException Bad(string why) => new($"The answer about the photo was refused: {why}.");

    static JsonElement[] Fields(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) throw Bad("a part has the wrong form");
        var o = new JsonElement[names.Length];
        int n = 0;
        foreach (var p in e.EnumerateObject())
        {
            int i = Array.IndexOf(names, p.Name);
            if (i < 0) throw Bad("it has a field that was not asked for");
            o[i] = p.Value; n++;
        }
        return n == names.Length ? o : throw Bad("a field is missing");
    }

    static IEnumerable<JsonElement> Items(JsonElement e, int least, int most) =>
        e.ValueKind == JsonValueKind.Array && e.GetArrayLength() >= least && e.GetArrayLength() <= most ? e.EnumerateArray() : throw Bad("a list has the wrong form or length");

    static string Text(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Bad("a word is missing");

    static double Share(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double v) && v is >= 0 and <= 1 ? v : throw Bad("a confidence is not between 0 and 1");

    static (double, double)[] Points(JsonElement e, int least, int most) => [.. Items(e, least, most).Select(p =>
    {
        var c = Items(p, 2, 2).Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) && i is >= 0 and <= 1000 ? i / 1000.0 : throw Bad("a point is outside the picture")).ToArray();
        return (c[0], c[1]);
    })];

    static List<ReadLine> Lines(JsonElement e) => [.. Items(e, 0, 24).Select(l => { var f = Fields(l, "points", "confidence"); return new ReadLine(Points(f[0], 2, 40), Share(f[1])); })];
}
