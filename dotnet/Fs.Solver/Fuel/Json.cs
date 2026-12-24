// Reads of parsed JSON with the outcome a JavaScript property read would have, for history.ts and svtm.ts. No TypeScript file.
using System.Text.Json;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

internal static class Json
{
    /// <summary><c>o?.[name]</c>: an element of kind Undefined when there is no such property.</summary>
    internal static JsonElement Get(JsonElement o, string name) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out JsonElement v) ? v : default;

    internal static bool IsNullish(JsonElement v) => v.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;

    internal static bool Truthy(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.True => true,
        JsonValueKind.String => v.GetString()!.Length > 0,
        JsonValueKind.Number => v.GetDouble() != 0,
        _ => false,
    };

    /// <summary>A finite number, else null.</summary>
    internal static double? Num(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && double.IsFinite(d) ? d : null;

    /// <summary>A string with something left after trim, trimmed; else null.</summary>
    internal static string? Str(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String) return null;
        string s = JsRules.Trim(v.GetString()!);
        return s.Length > 0 ? s : null;
    }

    /// <summary><c>g.type === 'Polygon' ? [g.coordinates] : g.type === 'MultiPolygon' ? g.coordinates : []</c>.</summary>
    internal static List<JsonElement> Polygons(JsonElement geometry)
    {
        JsonElement coordinates = Get(geometry, "coordinates");
        JsonElement type = Get(geometry, "type");
        string? name = type.ValueKind == JsonValueKind.String ? type.GetString() : null;
        var parts = new List<JsonElement>();
        if (name == "Polygon") parts.Add(coordinates);
        else if (name == "MultiPolygon" && coordinates.ValueKind == JsonValueKind.Array)
            foreach (JsonElement p in coordinates.EnumerateArray()) parts.Add(p);
        return parts;
    }

    /// <summary>
    /// The rings of at least 4 points of one polygon part, or null when the part or its outer ring is unusable.
    /// </summary>
    internal static (double X, double Y)[][]? Rings(JsonElement poly)
    {
        if (poly.ValueKind != JsonValueKind.Array || poly.GetArrayLength() == 0) return null;
        JsonElement outer = poly[0];
        if (outer.ValueKind != JsonValueKind.Array || outer.GetArrayLength() < 4) return null;
        var rings = new List<(double X, double Y)[]>();
        foreach (JsonElement r in poly.EnumerateArray())
        {
            if (r.ValueKind != JsonValueKind.Array || r.GetArrayLength() < 4) continue;
            var ring = new (double X, double Y)[r.GetArrayLength()];
            int i = 0;
            foreach (JsonElement point in r.EnumerateArray()) ring[i++] = (Coordinate(point, 0), Coordinate(point, 1));
            rings.Add(ring);
        }
        return rings.ToArray();
    }

    /// <summary><c>point[index]</c> as the arithmetic of the projection would take it.</summary>
    static double Coordinate(JsonElement point, int index)
    {
        if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() <= index) return JsRules.NaN;
        JsonElement v = point[index];
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String => JsRules.Number(v.GetString()!),
            JsonValueKind.True => 1,
            JsonValueKind.False or JsonValueKind.Null => 0,
            _ => JsRules.NaN,
        };
    }
}
