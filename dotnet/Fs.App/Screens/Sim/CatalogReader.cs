// The catalog of the run as it is now: asked from the map only when what it depends on changes.
namespace Fs.App.Screens.Sim;

public sealed class CatalogReader(MapPanelContext ctx)
{
    private (CatalogFacts Facts, LayerCatalogData Data)? _last;

    /// <summary>A fire exists once one is marked, or the run shows burnt ground.</summary>
    public static bool FireMarked(PanelRun run) => run.Ignitions.Count > 0 || (run.Snapshot?.Stats?.BurntAreaHa ?? 0) > 0;

    /// <summary>hasFire null: a fire is marked (the Layers panel's rule).</summary>
    public CatalogFacts Facts(bool hasImagery, bool? hasFire = null)
    {
        var run = ctx.Run.Get();
        var atm = run.Snapshot?.Atmosphere;
        var cell = atm?.Grid?.CellSize;
        return new CatalogFacts
        {
            HasFire = hasFire ?? FireMarked(run),
            Has3dAtmosphere = AirFacts.Kind(atm) == AirKind.Prognostic,
            HasAirWind = AirFacts.HasAirWind(atm),
            HasImagery = hasImagery,
            AtmosphereCellSize = cell,
            // The fast mode's air is the diagnosed wind: what is drawn for the smoke and the wind differs.
            Atmosphere3d = atm is null ? null : AirFacts.Kind(atm) == AirKind.Prognostic,
        };
    }

    public async ValueTask<LayerCatalogData> Read(CatalogFacts facts)
    {
        if (_last is { } l && l.Facts == facts) return l.Data;
        var data = SafetyWords.Apply(await ctx.Map.Catalog(facts));
        _last = (facts, data);
        return data;
    }
}
