// How fast this computer calculated, by kind of run: the number behind the expected calculation time that Setup says for the
// finer grids. Only a program that runs those grids itself keeps it (IOwnFinerGrids).
using Fs.Solver.Core;

namespace Fs.App;

public sealed class OwnSpeeds(Prefs prefs, Contracts.IOwnFinerGrids? own = null)
{
    /// <summary>A run says something about the next one after this much fire (s).</summary>
    public const double LeastFireS = 1800;

    private static string Key(double cellM, double extentM, QualityTier tier) => FormattableString.Invariant($"{cellM}-{extentM / 1000}-{tier}").ToLowerInvariant();

    /// <summary>Seconds of fire that one second of calculation made in the last run of this kind; null when there was none.</summary>
    public double? Of(double cellM, double extentM, QualityTier tier) =>
        prefs.GetPref<Dictionary<string, double>>(PrefKeys.OwnSpeeds, []).TryGetValue(Key(cellM, extentM, tier), out var v) && v > 0 ? v : null;

    /// <summary>Keep the speed of a run: its mean, once it has computed enough fire.</summary>
    public void Keep(ScenarioData scenario, SimSnapshot? newest)
    {
        if (own is null || newest is not { Time: >= LeastFireS, Engine: { } e }) return;
        var mean = e.Perf?.Speed.Mean ?? e.Run.SimSecondsPerWallSecond ?? 0;
        if (!(mean > 0)) return;
        var all = new Dictionary<string, double>(prefs.GetPref<Dictionary<string, double>>(PrefKeys.OwnSpeeds, []));
        all[Key(scenario.Options.FireCellSize, scenario.Extent, e.Tier)] = Math.Round(mean, 1);
        prefs.SetPref(PrefKeys.OwnSpeeds, all);
    }
}
