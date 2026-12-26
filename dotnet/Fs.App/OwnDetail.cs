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

    /// <summary>What a run adds to the program and its page while Setup is on the screen: a part for every run and a part for each fire cell.</summary>
    public const double RUN_BYTES = 395 * MIB;
    public const double CELL_BYTES = 4460;

    /// <summary>What must stay free for Windows and the other programs.</summary>
    public const double SPARE_BYTES = 512 * MIB;

    private static string Inv(FormattableString s) => FormattableString.Invariant(s);
    private static double CellOf(DetailChoice c) => DesktopDetail.LevelCellM(c) ?? ScenarioParams.FireCellM;
    private static string CellWords(DetailChoice c) => c == DetailChoice.Standard ? "the standard detail" : Inv($"{CellOf(c)}{NB}m");

    /// <summary>The memory (bytes) that must be free before a run of this level starts.</summary>
    public static double MemoryNeeded(DetailChoice level, double extentKm)
    {
        var n = extentKm * 1000 / CellOf(level);
        return RUN_BYTES + CELL_BYTES * n * n + SPARE_BYTES;
    }

    /// <summary>Null when the run fits in the memory that is free, or when the computer does not say how much that is.</summary>
    public static MemoryRefusal? MemoryRefusalOf(DetailChoice level, double extentKm, double? free)
    {
        if (level == DetailChoice.Standard || free is not { } has || MemoryNeeded(level, extentKm) is var need && need <= has) return null;
        var instead = level == DetailChoice.Finest && MemoryNeeded(DetailChoice.Finer, extentKm) <= has ? DetailChoice.Finer : DetailChoice.Standard;
        return new MemoryRefusal(
            Inv($"Not enough free memory for {CellWords(level)} cells over {extentKm}{NB}km: the run needs about {need / GIB:0.0}{NB}GB and this computer has {has / GIB:0.0}{NB}GB free. Close other programs, choose a smaller area, or go on with {CellWords(instead)}."),
            instead, $"Go on with {CellWords(instead)}");
    }

    // ───────────────────────────── the expected calculation time ─────────────────────────────

    /// <summary>Seconds of calculation for an hour of fire on the measured computer: a part for every run and a part for each million fire cells.</summary>
    private static double MeasuredHourS(double cellM, double extentKm, QualityTier tier)
    {
        var millions = Math.Pow(extentKm * 1000 / cellM, 2) / 1e6;
        return tier switch
        {
            QualityTier.Fast => 0.3 + 6.5 * millions,
            QualityTier.High => 10 + 10 * millions,
            _ => 4 + 7 * millions,
        };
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
        return Inv($"Expected calculation time: {About(seconds)} for {plan.Hours}{NB}h of fire ({from}). You can watch the fire while it is calculated.");
    }
}
