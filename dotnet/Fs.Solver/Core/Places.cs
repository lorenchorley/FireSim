// src/core/places.ts: roads, fire trails, zones, homes and place names around the area.
namespace Fs.Solver.Core;

public enum RoadClass
{
    [Wire("motorway")] Motorway,
    [Wire("primary")] Primary,
    [Wire("arterial")] Arterial,
    [Wire("subarterial")] Subarterial,
    [Wire("distributor")] Distributor,
    [Wire("local")] Local,
    [Wire("service")] Service,
    [Wire("track")] Track,
    [Wire("path")] Path,
}

public sealed class RoadLine
{
    public required RoadClass Cls { get; set; }
    /// <summary>0..3.</summary>
    public required int Surface { get; set; }
    public string? Name { get; set; }
    public required float[] Xy { get; set; }
    public required double LengthM { get; set; }
}

public sealed class FireTrailLine
{
    public required float[] Xy { get; set; }
    public required double LengthM { get; set; }
}

public enum ZoneKind
{
    [Wire("residential")] Residential,
    [Wire("village")] Village,
    [Wire("envLiving")] EnvLiving,
    [Wire("ruralSmall")] RuralSmall,
    [Wire("commercial")] Commercial,
    [Wire("industrial")] Industrial,
    [Wire("tourist")] Tourist,
}

public sealed class ZonePolygon
{
    public required string Code { get; set; }
    public required ZoneKind Kind { get; set; }
    public required string Name { get; set; }
    public required float[][] Rings { get; set; }
}

public enum PlaceKind
{
    [Wire("region")] Region,
    [Wire("city")] City,
    [Wire("town")] Town,
    [Wire("village")] Village,
    [Wire("locality")] Locality,
    [Wire("suburb")] Suburb,
}

public sealed class PlaceLabel
{
    public required string Name { get; set; }
    public required PlaceKind Kind { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
}

public enum ContextSourceId
{
    [Wire("roads")] Roads,
    [Wire("fireTrails")] FireTrails,
    [Wire("homes")] Homes,
    [Wire("zones")] Zones,
    [Wire("places")] Places,
}

public sealed class ContextSource
{
    public required ContextSourceId Id { get; set; }
    public required string Title { get; set; }
    public required string Provider { get; set; }
    public required string Layer { get; set; }
    public required string Url { get; set; }
    public required string Licence { get; set; }
    public required string Attribution { get; set; }
    public required string Fetched { get; set; }
}

public enum ContextOrigin
{
    [Wire("bundled")] Bundled,
    [Wire("live")] Live,
    [Wire("cache")] Cache,
    [Wire("area-pack")] AreaPack,
}

public sealed class ContextLayers
{
    public required RoadLine[] Roads { get; set; }
    public required FireTrailLine[] FireTrails { get; set; }
    public required ZonePolygon[] Zones { get; set; }
    public required float[] Homes { get; set; }
    public required PlaceLabel[] Places { get; set; }
    public required ContextSource[] Sources { get; set; }
    public required ContextOrigin Origin { get; set; }
    public required string Fetched { get; set; }
    public required LatLon ProjectionOrigin { get; set; }
    public ContextLayers Copy() => (ContextLayers)MemberwiseClone();
}

public static class Places
{
    /// <summary>EMPTY_CONTEXT.</summary>
    public static ContextLayers EmptyContext(LatLon projectionOrigin) => new()
    {
        Roads = [],
        FireTrails = [],
        Zones = [],
        Homes = [],
        Places = [],
        Sources = [],
        Origin = ContextOrigin.Bundled,
        Fetched = "",
        ProjectionOrigin = projectionOrigin,
    };
}
