// The map's attribution line: the credits of the data sets drawn on screen now. From src/ui/screens/sim/mapCredits.ts.
namespace Fs.App.Screens.Sim;

public sealed record MapCredit(string Text, IReadOnlyList<string> Parts, IReadOnlyList<string> Ids);

public static class MapCredits
{
    private static string[] OverlayData(OverlayKind k) => k switch
    {
        OverlayKind.Elevation or OverlayKind.Slope or OverlayKind.Aspect or OverlayKind.Landform or OverlayKind.Insolation => ["terrain"],
        OverlayKind.CanopyHeight or OverlayKind.CanopyCover => ["canopy-height"],
        OverlayKind.FuelType or OverlayKind.FuelLoad or OverlayKind.ElevatedHazard or OverlayKind.ElevatedHeight or OverlayKind.SurfaceHazard
            or OverlayKind.NearSurfaceHazard or OverlayKind.BarkHazard or OverlayKind.GrassCuring => ["vegetation-svtm"],
        OverlayKind.TimeSinceFire or OverlayKind.FireHistoryKind => ["fire-history"],
        OverlayKind.HomeDensity => ["homes"],
        OverlayKind.RoadAccess => ["roads", "fire-trails"],
        _ => [],
    };

    /// <summary>A heat map shown "on its own" hides the photo and the trees, so they are not credited then.</summary>
    public static MapCredit Of(IReadOnlyList<DatasetRecord>? datasets, LayerState layers, bool hasImagery, bool hasContext, string? imageryAttribution = null)
    {
        var solo = layers.SoloHeat && layers.Overlay != OverlayKind.None;
        var parts = new List<string>();
        var ids = new List<string>();

        void Add(string text, string id)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!ids.Contains(id)) ids.Add(id);
            if (!parts.Contains(text)) parts.Add(text);
        }

        if (layers.Imagery && hasImagery && !solo)
        {
            var photo = datasets is null ? "" : Datasets.ImageryCredit(datasets);
            Add(photo != "" ? photo : imageryAttribution is null ? "" : $"Aerial photo {imageryAttribution}", "imagery");
        }

        if (datasets is null || datasets.Count == 0) return new MapCredit(string.Join(" · ", parts), parts, ids);
        var want = new List<string>();
        if (hasContext)
        {
            if (layers.Roads) want.Add("roads");
            if (layers.FireTrails) want.Add("fire-trails");
            if (layers.Homes) want.Add("homes");
            if (layers.Zones) want.Add("zones");
            if (layers.PlaceNames) want.Add("place-names");
        }

        foreach (var id in OverlayData(layers.Overlay))
            if (!want.Contains(id)) want.Add(id);
        if (layers.Vegetation && !solo) want.AddRange(["vegetation-svtm", "canopy-height"]);
        want.Add("terrain"); // the 3-D ground is always drawn
        foreach (var id in want)
            foreach (var line in Datasets.CreditLines(datasets, [id])) Add(line, id);
        return new MapCredit(string.Join(" · ", parts), parts, ids);
    }
}
