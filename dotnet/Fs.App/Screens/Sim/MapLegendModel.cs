// What is coloured on the map now. From src/ui/screens/sim/mapLegend.ts (currentMapLegend and currentLegend of layersPanel.ts).
namespace Fs.App.Screens.Sim;

public static class MapLegendModel
{
    /// <summary>Classes listed on the card; the rest are in the Layers panel.</summary>
    public const int MaxClasses = 4;

    public static LegendRequest Request(MapPanelContext ctx)
    {
        var s = ctx.Layers.Get();
        var run = ctx.Run.Get();
        var t = ctx.Scenario.Terrain;
        return new LegendRequest
        {
            ArrivalMaxSeconds = Math.Max(1800, run.ViewTime),
            IsochroneMinutes = s.IsochroneMinutes,
            ElevationRange = double.IsFinite(t.MinElevation) && double.IsFinite(t.MaxElevation) ? [t.MinElevation, t.MaxElevation] : null,
            WindHeight = WindMapWords.HeightNow(s, run.Snapshot),
            WindNoData = WindMapWords.NoDataNow(s, run.Snapshot),
        };
    }

    /// <summary>The legend of the heat map on show: the renderer's with the teaching text, else the screens' own; null for none.</summary>
    public static async ValueTask<Legend?> Overlay(MapPanelContext ctx, string overlay) =>
        overlay == "none" ? null : Legends.OverlayLegend(overlay, await ctx.Map.OverlayLegend(overlay, Request(ctx)));

    /// <summary>The heat map, else the coded trees, else the section, else the arrows and flow lines, else the streaks.</summary>
    public static async ValueTask<Legend?> Current(MapPanelContext ctx)
    {
        var s = ctx.Layers.Get();
        if (s.Overlay != OverlayKind.None) return await Overlay(ctx, s.OverlayWord);
        if (s.Vegetation && s.CanopyStyle == "coded" && await ctx.Map.CanopyLegend() is { } coded) return Legends.FromExternalLegend(coded, null);
        var run = ctx.Run.Get();
        if (s.CrossSection.Enabled)
        {
            var colour = await ctx.Map.SectionColour(s.CrossSection.Field);
            var section = colour is null ? await ctx.Map.SceneLegend("crossSection") : await ctx.Map.SceneLegend("slice", colour.Field, colour.Kind);
            if (section is not null) return Legends.FromExternalLegend(section, null);
        }

        // At eye level nothing of the arrows is drawn (the control says so), so their card is not shown for them there.
        if (s.WindGlyphs && run.ViewMode != "ground"
            && await ctx.Map.SceneLegend("windGlyphs", GlyphWords.LegendHeightWords(WindMapWords.HeightNow(s, run.Snapshot))) is { } glyphs)
            return Legends.FromExternalLegend(glyphs, null);
        if (s.Wind != WindParticles.Off && await ctx.Map.SceneLegend("wind", s.WindWord) is { } streaks) return Legends.FromExternalLegend(streaks, null);
        return null;
    }

    /// <summary>What changes the legend: it is worked out again only when this changes. The arrival ramp grows every 30 simulated minutes.</summary>
    public static string Key(LayerState s, PanelRun run, SectionColour? section) => string.Join('|',
        s.OverlayWord + (s.Overlay == OverlayKind.WindSpeed && WindMapWords.NoDataNow(s, run.Snapshot) ? "|nodata" : ""),
        s.IsochroneMinutes,
        s.Overlay == OverlayKind.Arrival ? Math.Floor(run.ViewTime / 1800) : "",
        s.CrossSection.Enabled,
        section is null ? "" : $"{section.Field}.{section.Kind}",
        s.WindWord,
        s.WindGlyphs ? $"{WindMapWords.HeightNow(s, run.Snapshot)}.{run.ViewMode == "ground"}" : "",
        s.Vegetation,
        s.CanopyStyle,
        s.CanopyCode);
}
