// A run starts from the device's defaults plus the remembered layer choices (restoreLayerPrefs and viewHasImagery,
// src/ui/screens/sim/layersPrefs.ts). The simulation screen calls Restore once, when the map is ready.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fs.App.Screens.Sim;

public static class LayersRestore
{
    /// <summary>Is there an aerial photo under this view? (The 3-D view knows; else the scenario's imagery record; else the current switch.)</summary>
    public static bool HasImagery(MapPanelContext ctx, PanelFacts facts)
    {
        if (facts.HasImagery is { } v) return v;
        if (ctx.Scenario.Datasets?.FirstOrDefault(d => d.Id == "imagery") is { } rec) return rec.Status is DatasetStatus.Used or DatasetStatus.Partial;
        return ctx.Layers.Get().Imagery;
    }

    public static async Task Restore(MapPanelContext ctx)
    {
        var prefs = ctx.LayerPrefs.Load();
        var facts = await ctx.Map.Facts();
        var hasImagery = HasImagery(ctx, facts);
        var defaults = LayersPrefs.Defaults(ctx.Settings.Get().Performance, facts.RenderQuality, hasImagery, ctx.StartLayers());
        var reader = new CatalogReader(ctx);
        var catalog = await reader.Read(reader.Facts(hasImagery));
        var cur = ctx.Layers.Get();
        var patch = LayersPrefs.RestorePatch(prefs, catalog, hasImagery);
        if (patch.WindSway is null && defaults.WindSway != cur.WindSway) patch = patch with { WindSway = defaults.WindSway };
        patch = Differing(patch, cur);
        if (!patch.IsEmpty) await ctx.ApplyLayers(patch);
        if (prefs.PlainGround is { } plain && facts.PlainGround is not null) await ctx.Map.SetPlainGround(plain);
        if (prefs.NightLook is { } look && facts.NightLook is not null) await ctx.Map.SetNightLook(look);
    }

    /// <summary>The keys of a patch that would change something.</summary>
    public static LayerChange Differing(LayerChange patch, LayerState cur)
    {
        var wanted = JsonSerializer.SerializeToNode(patch, Prefs.Json)!.AsObject();
        var now = JsonSerializer.SerializeToNode(LayerChange.Of(cur), Prefs.Json)!.AsObject();
        var left = new JsonObject();
        foreach (var (key, value) in wanted)
            if (!JsonNode.DeepEquals(value, now[key])) left[key] = value?.DeepClone();
        return left.Deserialize<LayerChange>(Prefs.Json)!;
    }
}
