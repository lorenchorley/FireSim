// src/sim/engineInfo.ts: the texts and figures of the engine panel.
// The class is EngineInfoText: Core has the EngineInfo type.
namespace Fs.Solver.Sim;

using Fs.Solver.Fuel;

public sealed class AutoTuneDecision
{
    public required double StepMs { get; set; }
    [WireNull] public double? WarmupMeanMs { get; set; }
    public required double PredictedS { get; set; }
    public required double BudgetS { get; set; }
    public required QualityTier Chosen { get; set; }
}

/// <summary>The part of SIM_PARAMS that autoTuneDecision reads.</summary>
public sealed class AutoTuneParams
{
    public int AutoTuneWarmupSteps { get; set; } = SimParams.AutoTuneWarmupSteps;
    public double AutoTuneOverhead { get; set; } = SimParams.AutoTuneOverhead;
    public double AutoTuneStepS { get; set; } = SimParams.AutoTuneStepS;
    public double AutoTuneBudgetS { get; set; } = SimParams.AutoTuneBudgetS;
    public double AutoTuneBudgetRefS { get; set; } = SimParams.AutoTuneBudgetRefS;
    public double AutoTuneMinBudgetS { get; set; } = SimParams.AutoTuneMinBudgetS;
}

public static class EngineInfoText
{
    public const double FastTierStepS = 10;
    public const double MemoryRefreshWallMs = 30000;

    const string Nb = "\u00a0"; // no-break space between a number and its unit

    static readonly FuelFamily[] FamilyOrder = [FuelFamily.Vesta2, FuelFamily.Grass, FuelFamily.Heath, FuelFamily.Pine];

    public static string SpreadModelName(FuelFamily family, HeathModel heathModel) => family switch
    {
        FuelFamily.Vesta2 => "Vesta Mk2",
        FuelFamily.Grass => "CSIRO grassland",
        FuelFamily.Heath => heathModel == HeathModel.V1 ? "AFDRS heath v1.0" : "AFDRS heath (2024 refit)",
        FuelFamily.Pine => "Pine plantation (Vesta Mk2 surface fire + crown fraction burnt)",
        _ => "No spread (non-fuel)",
    };

    public static SpreadModelUse[] SpreadModelUse(byte[] type, byte[]? fuelClass, HeathModel heathModel)
    {
        var counts = new Dictionary<FuelFamily, int>();
        var memo = new Dictionary<int, FuelFamily>();
        int burnable = 0;
        for (int k = 0; k < type.Length; k++)
        {
            int t = type[k];
            int classId = fuelClass is null ? t : fuelClass[k];
            int key = classId * 256 + t;
            if (!memo.TryGetValue(key, out FuelFamily fam))
            {
                fam = Catalogue.ResolveClass((int)Catalogue.ResolveClass(classId).Id == t ? classId : t).Family;
                memo[key] = fam;
            }
            if (fam == FuelFamily.None) continue;
            burnable++;
            counts[fam] = counts.GetValueOrDefault(fam) + 1;
        }
        var @out = new List<SpreadModelUse>();
        foreach (FuelFamily family in FamilyOrder)
        {
            int cells = counts.GetValueOrDefault(family);
            if (cells > 0) @out.Add(new SpreadModelUse { Family = family, Model = SpreadModelName(family, heathModel), Cells = cells, Share = (double)cells / burnable });
        }
        return @out.OrderByDescending(u => u.Cells).ToArray(); // stable: equal counts keep the family order
    }

    /// <summary>Median spacing (s) of the weather series stamps.</summary>
    public static double MedianStampS(WeatherSeries series)
    {
        WeatherHour[] h = series.Hours;
        if (h.Length < 2) return 3600;
        var d = new List<double>();
        for (int i = 1; i < h.Length; i++)
        {
            double s = (h[i].Time - h[i - 1].Time) / 1000;
            if (s > 0 && double.IsFinite(s)) d.Add(s);
        }
        if (d.Count == 0) return 3600;
        d.Sort();
        return d[d.Count / 2];
    }

    static string TierWords(QualityTier tier) => tier switch
    {
        QualityTier.Fast => "the fast tier (no time-stepped 3-D air flow)",
        QualityTier.Standard => "the standard 3-D atmosphere",
        _ => "the high-quality 3-D atmosphere",
    };

    static string Round(double v, int d = 0) => double.IsFinite(v) ? JsFixed.ToFixed(v, d) : "?";

    public static AutoTuneDecision AutoTuneDecision(double[] stepTimesMs, double durationS, AutoTuneParams? P = null)
    {
        P ??= new AutoTuneParams();
        int n = stepTimesMs.Length;
        int warm = Math.Min(P.AutoTuneWarmupSteps, Math.Max(0, n - 1));
        double warmSum = 0;
        for (int i = 0; i < warm; i++) warmSum += stepTimesMs[i];
        var steady = new double[n - warm];
        for (int i = warm; i < n; i++) steady[i - warm] = stepTimesMs[i];
        Array.Sort(steady);
        int m = steady.Length >> 1;
        double stepMs = steady.Length == 0 ? 0 : steady.Length % 2 != 0 ? steady[m] : (steady[m - 1] + steady[m]) / 2;
        double predictedS = P.AutoTuneOverhead * stepMs * (durationS / P.AutoTuneStepS) / 1000;
        double budgetS = Math.Max(P.AutoTuneMinBudgetS, P.AutoTuneBudgetS * durationS / P.AutoTuneBudgetRefS);
        return new AutoTuneDecision
        {
            StepMs = stepMs,
            WarmupMeanMs = warm > 0 ? warmSum / warm : null,
            PredictedS = predictedS,
            BudgetS = budgetS,
            Chosen = predictedS <= budgetS ? QualityTier.Standard : QualityTier.Fast,
        };
    }

    public static string FormatWallDuration(double s)
    {
        if (!double.IsFinite(s) || s < 0) return "?";
        return s < 120 ? JsText.Number(FsConv.Round(s)) + Nb + "s" : FormatSimTime(s);
    }

    static string LimitWords(double budgetS)
    {
        bool exact = budgetS < 120 || Math.Abs(budgetS / 60 - FsConv.Round(budgetS / 60)) < 0.05;
        return (exact ? "" : "about ") + FormatWallDuration(budgetS);
    }

    static string StepWords(double ms) => Round(ms, ms < 10 ? 1 : 0) + Nb + "ms";

    public static string TierReasonText(QualityTier tier, TierCause cause, EngineAutoTune? autoTune, double? changedAt, double durationS)
    {
        EngineAutoTune? a = autoTune;
        switch (cause)
        {
            case TierCause.AutoTune:
            {
                if (a is null) return $"Auto: {TierWords(tier)}.";
                string when = FormatWallDuration(a.PredictedS);
                if (a.Chosen == QualityTier.Fast)
                    return $"Fast surface-wind model: the detailed 3-D air would take about {when} to compute this run here "
                        + $"(about {StepWords(a.StepMs)} per air step), longer than the limit of {LimitWords(a.BudgetS)} for a run this long. "
                        + "Switch in Settings, Performance, or Layers, Use the 3-D atmosphere.";
                double times = a.PredictedS > 0 ? durationS / a.PredictedS : 0;
                string real = times > 0 ? $" (about {Round(times, times < 10 ? 1 : 0)}{Nb}times real time)" : "";
                return $"Detailed 3-D air: each air step takes about {StepWords(a.StepMs)}, so this run should compute in about {when}{real}. "
                    + "It can fall behind when you play faster than that; the timeline will say so.";
            }
            case TierCause.AutoPending:
                return "Auto: the 3-D atmosphere is being timed during its spin-up; it stays unless a whole run would take longer than the time limit.";
            case TierCause.AutoDefault:
                return $"Auto without a timing sample: {TierWords(tier)}.";
            case TierCause.Changed:
                return $"Changed during the run: {TierWords(tier)} from {FormatSimTime(changedAt ?? 0)} of simulated time (the engine re-ran from the checkpoint there).";
            default:
                return $"Asked for when the run started: {TierWords(tier)}.";
        }
    }

    /// <summary>The "Recent events" line for the Auto decision.</summary>
    public static string AutoTuneEventText(AutoTuneDecision d) => d.Chosen == QualityTier.Fast
        ? $"Auto chose the fast model: the 3-D air would take about {FormatWallDuration(d.PredictedS)}, over the limit of {LimitWords(d.BudgetS)}."
        : $"Auto kept the detailed 3-D air: about {StepWords(d.StepMs)} per air step.";

    public static string FormatSimTime(double s)
    {
        double m = Math.Max(0, FsConv.Round(s / 60));
        double h = Math.Floor(m / 60);
        double mm = m % 60;
        if (h > 0) return JsText.Number(h) + Nb + "h" + (mm != 0 && !double.IsNaN(mm) ? $" {JsText.Number(mm)}{Nb}min" : "");
        return JsText.Number(mm) + Nb + "min";
    }

    static readonly (SimMemoryPart Part, string Name)[] MemoryOrder =
    [
        (SimMemoryPart.Scenario, "scenario"), (SimMemoryPart.Fuel, "fuel"), (SimMemoryPart.Fire, "fire"), (SimMemoryPart.Moisture, "moisture"),
        (SimMemoryPart.Atmosphere, "atmosphere"), (SimMemoryPart.Embers, "embers"), (SimMemoryPart.Explain, "explain"),
        (SimMemoryPart.Checkpoints, "checkpoints"), (SimMemoryPart.Rasters, "rasters"),
    ];

    public static EngineMemoryInfo EngineMemory(SimMemoryReport report, double measuredAt)
    {
        double total = report.TotalBytes;
        MemoryPart[] parts = MemoryOrder.Select(o => new MemoryPart { Name = o.Name, Bytes = report.Parts.GetValueOrDefault(o.Part) }).ToArray();
        return new EngineMemoryInfo { MeasuredAt = measuredAt, Parts = parts, TotalBytes = total };
    }
}
