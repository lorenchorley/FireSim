// src/data/demoSites.ts: the bundled demonstration sites of the NSW ranges.
namespace Fs.Scenario.Data;

public sealed class DemoSite
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Region { get; init; }
    public required LatLon Centre { get; init; }
    public required string Teaching { get; init; }
}

public static class DemoSites
{
    /// <summary>DEMO_EXTENT_M: side (m) of the bundled terrain of a site.</summary>
    public const double DemoExtentM = 9000;
    /// <summary>DEMO_TILE_ZOOM.</summary>
    public const int DemoTileZoom = 13;

    /// <summary>DEMO_SITES.</summary>
    public static IReadOnlyList<DemoSite> All { get; } =
    [
        new() { Id = "katoomba", Name = "Katoomba – Narrow Neck & Megalong escarpment", Region = "Blue Mountains", Centre = new() { Lat = -33.715, Lon = 150.285 },
            Teaching = "Sandstone plateau with 300 m cliffs dropping into the Megalong and Jamison valleys: ridge-top heath, wet gullies, lee-slope spotting." },
        new() { Id = "grose", Name = "Blackheath – Grose Valley", Region = "Blue Mountains", Centre = new() { Lat = -33.62, Lon = 150.33 },
            Teaching = "Deep gorge with steep north- and south-facing walls: aspect-driven fuel moisture, valley wind channelling, cross-valley spotting." },
        new() { Id = "tomah", Name = "Mount Tomah", Region = "Blue Mountains", Centre = new() { Lat = -33.53, Lon = 150.425 },
            Teaching = "Basalt-capped ridge on Bells Line of Road: tall wet forest on the high ground, rainforest in the steep gullies, dry forest and heath on the rest, all inside the 2019/20 Gospers Mountain fire perimeter." },
        new() { Id = "kanangra", Name = "Kanangra Walls", Region = "Kanangra-Boyd", Centre = new() { Lat = -33.99, Lon = 150.12 },
            Teaching = "Plateau edges and deep dissected valleys: fire running up gullies and chutes, lateral spread on lee slopes." },
        new() { Id = "thredbo", Name = "Thredbo Valley", Region = "Snowy Mountains", Centre = new() { Lat = -36.5, Lon = 148.3 },
            Teaching = "Long alpine valley: katabatic drainage winds at night, thermal belts, grass/heath above snow-gum woodland." },
        new() { Id = "gospers", Name = "Gospers Mountain", Region = "Wollemi", Centre = new() { Lat = -32.98, Lon = 150.6 },
            Teaching = "Remote dissected sandstone country where the 2019 Gospers Mountain mega-fire started." },
        new() { Id = "budawangs", Name = "Pigeon House Mountain", Region = "Budawangs", Centre = new() { Lat = -35.35, Lon = 150.27 },
            Teaching = "Isolated peak and escarpment: ridge speed-up, saddles, downslope winds on the coastal fall." },
        new() { Id = "barrington", Name = "Barrington Tops escarpment", Region = "Barrington Tops", Centre = new() { Lat = -32.06, Lon = 151.47 },
            Teaching = "High plateau with wet forest and steep escarpment slopes: moist gullies that stop fires and dry ridges that carry them." },
        new() { Id = "warrumbungles", Name = "Warrumbungle Range", Region = "Warrumbungles", Centre = new() { Lat = -31.28, Lon = 149.02 },
            Teaching = "Volcanic spires and grassy woodland valleys (2013 Wambelong fire): fast grass runs, chimneys, pyroconvection." },
    ];
}
