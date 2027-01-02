// The finer grids in a program that runs them with its own engine (the Windows program): what a run takes from the memory of the
// computer, how long its calculation takes, and the words of the row on Setup. The levels, their label and their hint are those of
// DesktopDetail.cs. The figures were measured on Windows (dotnet/reports/6-host-parity.md, "The finer grids in the Windows program").
using Fs.Scenario;
using Fs.Solver.Core;

namespace Fs.App;

/// <summary>Not enough memory for the level chosen: the sentence, the finest level that has room, and the words of the button for it.</summary>
public sealed record MemoryRefusal(string Sentence, DetailChoice Instead, string Action);

public static class OwnDetail
{
    private const double MIB = 1024 * 1024;
    private const double GIB = 1024 * MIB;
    private const string NB = "\u00a0";

    public const string WHERE = "This program runs the finer grids itself, on this computer.";

    /// <summary>
    /// What a run adds to the program and its page as they are on Setup: a part for every run and a part for each fire cell. Fitted to the peaks
    /// over 6 km: 1,025 MiB with 30 m cells, 1,290 with 20 m and 2,438 with 10 m, of which 309 are there before.
    /// </summary>
    public const double RUN_BYTES = 540 * MIB;
    public const double CELL_BYTES = 4630;

    /// <summary>What the looks of the 3-D map add: the largest difference measured between "Everything" and the plain map (1,419 and 1,064 MiB with 30 m cells over 6 km).</summary>
    public const double LOOKS_BYTES = 355 * MIB;

    /// <summary>What must stay free for Windows and the other programs.</summary>
    public const double SPARE_BYTES = 512 * MIB;

    private static string Inv(FormattableString s) => FormattableString.Invariant(s);
    private static double CellOf(DetailChoice c) => DesktopDetail.LevelCellM(c) ?? ScenarioParams.FireCellM;
    private static string CellWords(DetailChoice c) => c == DetailChoice.Standard ? "the standard detail" : Inv($"{CellOf(c)}{NB}m");

    /// <summary>The memory (bytes) that must be free before a run of this level starts. <paramref name="looks"/>: the 3-D map draws at least one look.</summary>
    public static double MemoryNeeded(DetailChoice level, double extentKm, bool looks)
    {
        var n = extentKm * 1000 / CellOf(level);
        return RUN_BYTES + CELL_BYTES * n * n + (looks ? LOOKS_BYTES : 0) + SPARE_BYTES;
    }

    /// <summary>Null when the run fits in the memory that is free, or when the computer does not say how much that is.</summary>
    public static MemoryRefusal? MemoryRefusalOf(DetailChoice level, double extentKm, bool looks, double? free)
    {
        if (level == DetailChoice.Standard || free is not { } has || MemoryNeeded(level, extentKm, looks) is var need && need <= has) return null;
        var instead = level == DetailChoice.Finest && MemoryNeeded(DetailChoice.Finer, extentKm, looks) <= has ? DetailChoice.Finer : DetailChoice.Standard;
        return new MemoryRefusal(
            Inv($"Not enough free memory for {CellWords(level)} cells over {extentKm}{NB}km: the run needs about {need / GIB:0.0}{NB}GB and this computer has {has / GIB:0.0}{NB}GB free. Close other programs, choose a smaller area, or go on with {CellWords(instead)}."),
            instead, $"Go on with {CellWords(instead)}");
    }

    /// <summary>The word before a run of the standard detail in a computer that is nearly full. It refuses nothing: there is no coarser grid to offer.</summary>
    public static string? NearlyFull(DetailChoice level, double extentKm, bool looks, double? free) =>
        level == DetailChoice.Standard && free is { } has && MemoryNeeded(level, extentKm, looks) is var need && need > has
            ? Inv($"This computer has only {has / GIB:0.0}{NB}GB of free memory and the run needs about {need / GIB:0.0}{NB}GB: it can become slow. Close other programs first.")
            : null;

    // ───────────────────────────── the tiers that are bearable ─────────────────────────────

    /// <summary>
    /// The High 3-D air with a finer level, only where an hour of fire was calculated in well under a minute: with 10 m cells over 3 km (16 s in
    /// the second hour) and with 20 m cells over 6 km (22 s). With 10 m cells over 6 km the second hour took 51 s and later ones take longer.
    /// </summary>
    public static bool HighIsBearable(DetailChoice level, double extentKm) =>
        level == DetailChoice.Standard || extentKm <= 3 || (level == DetailChoice.Finer && extentKm <= 6);

    /// <summary>The tier a run is built with: High where it is bearable, else the standard 3-D air.</summary>
    public static TierRequest? TierFor(DetailChoice level, double extentKm, TierRequest? asked) =>
        asked == TierRequest.High && !HighIsBearable(level, extentKm) ? TierRequest.Standard : asked;

    /// <summary>The sentence under the chips; it says when the High 3-D air of Settings is left out.</summary>
    public static string Hint(DetailChoice level, RunPlan plan)
    {
        var hint = DesktopDetail.LevelHint(level);
        return TierFor(level, plan.ExtentKm, plan.Tier) == plan.Tier ? hint
            : Inv($"{hint} The High 3-D air of Settings is too slow for these cells over {plan.ExtentKm}{NB}km: this run uses the standard 3-D air.");
    }

    // ───────────────────────────── the expected calculation time ─────────────────────────────

    /// <summary>
    /// Seconds of calculation for an hour of fire on the measured computer (the mean of the first two hours of a fire that grows): the
    /// burning edge (more cells in a finer grid), the whole grid, and the air over the area.
    /// </summary>
    private static double MeasuredHourS(double cellM, double extentKm, QualityTier tier)
    {
        var millions = Math.Pow(extentKm * 1000 / cellM, 2) / 1e6;
        var air = tier switch { QualityTier.Fast => 0, QualityTier.High => 1 + 0.6 * extentKm * extentKm, _ => 1 + 0.12 * extentKm * extentKm };
        return 60 / cellM + 16 * millions + air;
    }

    /// <summary>"about 40 s", "about 3 min": as much as an estimate is worth.</summary>
    private static string About(double seconds) =>
        seconds < 10 ? "less than 10 s" : seconds < 90 ? Inv($"about {Math.Round(seconds / 5) * 5}{NB}s") : Inv($"about {Math.Round(seconds / 60)}{NB}min");

    /// <summary>
    /// How long the calculation of a run takes. <paramref name="measured"/> gives the speed of this computer in the last run of a
    /// kind (cell in m, extent in m, tier), null when there was none: then the figures of one measured computer are used, and it says so.
    /// </summary>
    public static string ExpectedTime(RunPlan plan, Func<double, double, QualityTier, double?> measured)
    {
        var tier = plan.Tier switch { TierRequest.Fast => QualityTier.Fast, TierRequest.High => QualityTier.High, _ => QualityTier.Standard };
        var own = measured(plan.CellM, plan.ExtentKm * 1000, tier);
        var seconds = own is { } speed ? plan.Hours * 3600 / speed : plan.Hours * MeasuredHourS(plan.CellM, plan.ExtentKm, tier);
        var from = own is null ? "measured on one computer; this one can be faster or slower" : "measured in your last run of this kind";
        return Inv($"Expected calculation time: {About(seconds)} for {plan.Hours}{NB}h of fire ({from}). A large fire takes longer. You can watch it while it is calculated.");
    }
}
