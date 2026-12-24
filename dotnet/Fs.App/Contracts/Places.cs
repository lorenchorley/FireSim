// Roads, fire trails, homes, zones and place names, in local metres. From src/core/places.ts.
using System.Text.Json.Serialization;

namespace Fs.App.Contracts;

public sealed record RoadLine(string Cls, int Surface, float[] Xy, double LengthM, string? Name = null);

public sealed record FireTrailLine(float[] Xy, double LengthM);

public sealed record ZonePolygon(string Code, string Kind, string Name, IReadOnlyList<float[]> Rings);

public sealed record PlaceLabel(string Name, string Kind, double X, double Y);

public sealed record ContextSource(string Id, string Title, string Provider, string Layer, string Url, string Licence, string Attribution, string Fetched);

public sealed record ContextLayers
{
    public IReadOnlyList<RoadLine> Roads { get; init; } = [];
    public IReadOnlyList<FireTrailLine> FireTrails { get; init; } = [];
    public IReadOnlyList<ZonePolygon> Zones { get; init; } = [];
    public float[] Homes { get; init; } = [];
    public IReadOnlyList<PlaceLabel> Places { get; init; } = [];
    public IReadOnlyList<ContextSource> Sources { get; init; } = [];
    /// <summary>"bundled", "live", "cache" or "area-pack".</summary>
    public string Origin { get; init; } = "bundled";
    public string Fetched { get; init; } = "";
    public required LatLon ProjectionOrigin { get; init; }
}
