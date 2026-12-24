// The words of an insight card. From src/ui/screens/sim/insightCard.ts.
namespace Fs.App.Screens.Sim;

public static class InsightCardWords
{
    public static readonly IReadOnlyDictionary<InsightConfidence, (string Label, string About)> CONFIDENCE_LABELS = new Dictionary<InsightConfidence, (string, string)>
    {
        // Not "the model computes it": the spread rates are fitted formulas, and in the fast mode the air effects are estimates.
        [InsightConfidence.Physics] = ("Well established", "A well-documented effect in research and fire observations. The model uses fitted formulas or estimates for it, not a simulation of the physics."),
        [InsightConfidence.RuleOfThumb] = ("Rule of thumb", "Field experience and case studies; the model flags where it applies."),
        [InsightConfidence.ModelEstimate] = ("Model estimate", "The model’s best estimate; real fires can differ a lot."),
        [InsightConfidence.SubGrid] = ("Below model detail", "Smaller than the model grid, so the model can’t see this precisely."),
    };

    public static readonly IReadOnlyDictionary<InsightKind, string> INSIGHT_KIND_LABELS = new Dictionary<InsightKind, string>
    {
        [InsightKind.UpslopeRun] = "Uphill run",
        [InsightKind.DownslopeBacking] = "Backing downhill",
        [InsightKind.GullyChimney] = "Gully chimney",
        [InsightKind.EruptiveSlope] = "Sudden uphill surge",
        [InsightKind.RidgeCrest] = "Ridge top",
        [InsightKind.LeeSlopeEddy] = "Wind eddy behind a ridge",
        [InsightKind.VorticityLateralSpread] = "Sideways run (VLS)",
        [InsightKind.SaddleChannelling] = "Wind through a saddle",
        [InsightKind.ValleyChannelling] = "Wind along a valley",
        [InsightKind.RidgeSpeedUp] = "Faster wind on the ridge",
        [InsightKind.Spotting] = "Embers ahead",
        [InsightKind.SpotFire] = "Spot fire",
        [InsightKind.MassSpotting] = "Ember shower",
        [InsightKind.JunctionZone] = "Fires joining",
        [InsightKind.WindChange] = "Wind change",
        [InsightKind.DeadManZone] = "Dead man zone",
        [InsightKind.PlumeDominated] = "Smoke column in charge",
        [InsightKind.PyroconvectionRisk] = "Fire thunderstorm risk",
        [InsightKind.FireInducedWind] = "Wind made by the fire",
        [InsightKind.AnabaticWind] = "Upslope breeze",
        [InsightKind.KatabaticWind] = "Downslope night breeze",
        [InsightKind.ThermalBelt] = "Warm night belt",
        [InsightKind.InversionBreak] = "Inversion lifting",
        [InsightKind.AspectDryFuel] = "Sun-dried slope",
        [InsightKind.MoistGully] = "Damp gully",
        [InsightKind.HeavyFuel] = "Heavy fuel",
        [InsightKind.RecentBurn] = "Recently burnt",
        [InsightKind.CrownFire] = "Crown fire",
        [InsightKind.HighDrought] = "Very dry year",
        [InsightKind.NightSlowdown] = "Night slow-down",
        [InsightKind.AfternoonPeak] = "Afternoon peak",
        [InsightKind.FuelBreakBreached] = "Break crossed",
        [InsightKind.RollingDebris] = "Rolling logs",
        [InsightKind.General] = "Fire behaviour",
    };

    public static string KindLabel(InsightKind kind) => INSIGHT_KIND_LABELS.TryGetValue(kind, out var l) ? l : INSIGHT_KIND_LABELS[InsightKind.General];

    /// <summary>The kind as the map sends it ("upslope-run").</summary>
    public static string KindLabel(string wire) =>
        KindLabel(Enum.TryParse<InsightKind>(wire.Replace("-", ""), true, out var k) ? k : InsightKind.General);

    public static string SeverityIcon(InsightSeverity s) => s == InsightSeverity.Danger ? "danger" : s == InsightSeverity.Watch ? "warning" : "info";

    /// <summary>"upslope-run": the data-kind of the card.</summary>
    public static string KindWord(InsightKind kind) =>
        string.Concat(kind.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
