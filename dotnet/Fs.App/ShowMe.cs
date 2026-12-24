// "Show me" on an insight card: the layers that make its mechanism visible. From src/ui/showMe.ts.
using Fs.App.Screens.Sim;

namespace Fs.App;

/// <summary>Partial&lt;LayerState&gt;: only what is not null changes.</summary>
public sealed record LayerPatch
{
    public OverlayKind? Overlay { get; init; }
    public WindParticles? Wind { get; init; }
    public CrossSection? CrossSection { get; init; }
    public bool? Smoke { get; init; }
    public bool? Embers { get; init; }

    public bool IsEmpty => Overlay is null && Wind is null && CrossSection is null && Smoke is null && Embers is null;

    public LayerState Apply(LayerState s) => s with
    {
        Overlay = Overlay ?? s.Overlay,
        Wind = Wind ?? s.Wind,
        CrossSection = CrossSection ?? s.CrossSection,
        Smoke = Smoke ?? s.Smoke,
        Embers = Embers ?? s.Embers,
    };
}

public static class ShowMe
{
    private static readonly Dictionary<string, OverlayKind> OverlayOf = new()
    {
        ["slope"] = OverlayKind.Slope, ["spread"] = OverlayKind.Arrival, ["sun"] = OverlayKind.Insolation, ["moisture"] = OverlayKind.Moisture,
        ["fuel"] = OverlayKind.FuelLoad, ["history"] = OverlayKind.TimeSinceFire, ["intensity"] = OverlayKind.Intensity, ["embers"] = OverlayKind.Landing,
        ["trench"] = OverlayKind.Trench, ["attach"] = OverlayKind.Attach, ["vls"] = OverlayKind.Vls, ["dmz"] = OverlayKind.Dmz, ["debris"] = OverlayKind.Driver,
    };

    private static LayerPatch ByKind(InsightKind kind) => kind switch
    {
        InsightKind.UpslopeRun or InsightKind.EruptiveSlope or InsightKind.GullyChimney or InsightKind.RidgeCrest => new() { Overlay = OverlayKind.Slope },
        InsightKind.MoistGully or InsightKind.AspectDryFuel => new() { Overlay = OverlayKind.Moisture },
        InsightKind.Spotting or InsightKind.SpotFire or InsightKind.MassSpotting => new() { Embers = true },
        InsightKind.WindChange => new() { Wind = WindParticles.Surface },
        InsightKind.DeadManZone => new() { Overlay = OverlayKind.Arrival, Wind = WindParticles.Surface },
        InsightKind.PlumeDominated or InsightKind.FireInducedWind => new() { Wind = WindParticles.Volume },
        InsightKind.RecentBurn => new() { Overlay = OverlayKind.TimeSinceFire },
        InsightKind.HeavyFuel => new() { Overlay = OverlayKind.FuelLoad },
        InsightKind.CrownFire => new() { Overlay = OverlayKind.Intensity },
        _ => new(),
    };

    /// <param name="windToDeg">The direction the wind blows towards at the card's time.</param>
    public static LayerPatch ShowMePatch(Insight insight, double windToDeg)
    {
        var ids = insight.ShowLayers;
        if (ids is null || ids.Length == 0) return ByKind(insight.Kind);
        var patch = new LayerPatch();
        CrossSection Section(double azimuth) => new() { Enabled = true, Azimuth = azimuth, Centre = (insight.X, insight.Y), Field = "theta" };
        foreach (var id in ids)
        {
            if (OverlayOf.TryGetValue(id, out var overlay) && patch.Overlay is null) patch = patch with { Overlay = overlay };
            switch (id)
            {
                case "wind":
                    if (patch.Wind != WindParticles.Volume) patch = patch with { Wind = WindParticles.Surface };
                    break;
                case "plume":
                    patch = patch with { Wind = WindParticles.Volume, CrossSection = Section(windToDeg) };
                    break;
                case "temperature":
                    patch = patch with { CrossSection = Section(patch.CrossSection?.Azimuth ?? windToDeg) };
                    break;
                case "smoke":
                    patch = patch with { Smoke = true };
                    break;
                case "embers":
                    patch = patch with { Embers = true };
                    break;
            }
        }

        return patch;
    }
}
