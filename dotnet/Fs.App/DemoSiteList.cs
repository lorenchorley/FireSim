// The demo sites of the Setup screen. From src/data/demoSites.ts. A copy until Fs.Scenario.Data.DemoSites is ported and
// referenced by this project: then delete this file.
namespace Fs.App;

public sealed record SetupDemoSite(string Id, string Name, string Region, double Lat, double Lon, string Teaching)
{
    public LatLon Centre => new() { Lat = Lat, Lon = Lon };
}

public static class DemoSiteList
{
    /// <summary>Side length (m) of the terrain bundled for each demo site.</summary>
    public const double DEMO_EXTENT_M = 9000;

    public static readonly IReadOnlyList<SetupDemoSite> DEMO_SITES =
    [
        new("katoomba", "Katoomba – Narrow Neck & Megalong escarpment", "Blue Mountains", -33.715, 150.285,
            "Sandstone plateau with 300 m cliffs dropping into the Megalong and Jamison valleys: ridge-top heath, wet gullies, lee-slope spotting."),
        new("grose", "Blackheath – Grose Valley", "Blue Mountains", -33.62, 150.33,
            "Deep gorge with steep north- and south-facing walls: aspect-driven fuel moisture, valley wind channelling, cross-valley spotting."),
        new("tomah", "Mount Tomah", "Blue Mountains", -33.53, 150.425,
            "Basalt-capped ridge on Bells Line of Road: tall wet forest on the high ground, rainforest in the steep gullies, dry forest and heath on the rest, all inside the 2019/20 Gospers Mountain fire perimeter."),
        new("kanangra", "Kanangra Walls", "Kanangra-Boyd", -33.99, 150.12,
            "Plateau edges and deep dissected valleys: fire running up gullies and chutes, lateral spread on lee slopes."),
        new("thredbo", "Thredbo Valley", "Snowy Mountains", -36.5, 148.3,
            "Long alpine valley: katabatic drainage winds at night, thermal belts, grass/heath above snow-gum woodland."),
        new("gospers", "Gospers Mountain", "Wollemi", -32.98, 150.6,
            "Remote dissected sandstone country where the 2019 Gospers Mountain mega-fire started."),
        new("budawangs", "Pigeon House Mountain", "Budawangs", -35.35, 150.27,
            "Isolated peak and escarpment: ridge speed-up, saddles, downslope winds on the coastal fall."),
        new("barrington", "Barrington Tops escarpment", "Barrington Tops", -32.06, 151.47,
            "High plateau with wet forest and steep escarpment slopes: moist gullies that stop fires and dry ridges that carry them."),
        new("warrumbungles", "Warrumbungle Range", "Warrumbungles", -31.28, 149.02,
            "Volcanic spires and grassy woodland valleys (2013 Wambelong fire): fast grass runs, chimneys, pyroconvection."),
    ];
}
