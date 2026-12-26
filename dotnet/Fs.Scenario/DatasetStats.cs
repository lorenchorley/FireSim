// src/scenario/datasetStats.ts: statistics of the finished grids and series, for the data set records.
using System.Text.RegularExpressions;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario;

/// <summary>Fixed-width histogram: values beyond the ends are counted in the end bins.</summary>
public sealed class Hist(double lo, double width, int bins)
{
    public double Lo { get; } = lo;
    public double Width { get; } = width;
    public int Bins { get; } = bins;
    public uint[] Counts { get; } = new uint[bins];
    public double Total { get; private set; }
    public double Min { get; private set; } = double.PositiveInfinity;
    public double Max { get; private set; } = double.NegativeInfinity;
    public double Sum { get; private set; }

    public void Add(double v)
    {
        if (!double.IsFinite(v)) return;
        double b = Math.Floor((v - Lo) / Width);
        if (b < 0) b = 0;
        else if (b >= Bins) b = Bins - 1;
        Counts[FsConv.ToInt32(b)]++;
        Total++;
        Sum += v;
        if (v < Min) Min = v;
        if (v > Max) Max = v;
    }

    public double Mean => Total != 0 ? Sum / Total : double.NaN;

    /// <summary>p in [0, 1]; linear inside the bin, kept within the observed values.</summary>
    public double Quantile(double p)
    {
        if (Total == 0) return double.NaN;
        double target = p * Total;
        double acc = 0;
        for (int b = 0; b < Bins; b++)
        {
            double c = Counts[b];
            if (acc + c >= target && c > 0)
            {
                double v = Lo + (b + (target - acc) / c) * Width;
                return Math.Min(Max, Math.Max(Min, v));
            }
            acc += c;
        }
        return Max;
    }

    /// <summary>Share of values above <paramref name="v"/> (exact when v is a bin edge).</summary>
    public double ShareAbove(double v)
    {
        if (Total == 0) return double.NaN;
        double b = Math.Floor((v - Lo) / Width + 1e-9);
        double n = 0;
        for (int i = FsConv.ToInt32(Math.Max(0, b)); i < Bins; i++) n += Counts[i];
        return n / Total;
    }
}

public sealed class BinShareResult
{
    public required double[] Edges { get; set; }
    public required double[] Shares { get; set; }
    public required int Count { get; set; }
}

public sealed class TerrainFacts
{
    public required double MinElevation { get; set; }
    public required double MaxElevation { get; set; }
    public required double MeanElevation { get; set; }
    public required double Relief { get; set; }
    public required double MedianSlopeDeg { get; set; }
    public required double P90SlopeDeg { get; set; }
    public required double MaxSlopeDeg { get; set; }
    public required double ShareSteeper20 { get; set; }
    public required double ShareSteeper25 { get; set; }
    public required double ShareSteeper30 { get; set; }
    public required double MeanCliffFraction { get; set; }
    public required double ShareP90Over45 { get; set; }
    public required double FlatShare { get; set; }
    public required double[] LandformShares { get; set; }
    public double? MedianLocalRelief { get; set; }
    /// <summary>"flat", "undulating", "hilly" or "mountainous".</summary>
    public string? ReliefClass { get; set; }
    public required int Cells { get; set; }
}

public sealed class TerrainStatsOptions
{
    public float[]? LocalRelief { get; set; }
    public double? SeaOrNoDataCells { get; set; }
}

public class StatsResult<F>
{
    public required List<DatasetStat> Stats { get; set; }
    public DatasetDistribution? Distribution { get; set; }
    public required F Facts { get; set; }
}

public sealed class FuelFacts
{
    public required int Cells { get; set; }
    public required double[] TypeShares { get; set; }
    public required double NonFuelShare { get; set; }
    public required double WaterShare { get; set; }
    public required double InferredShare { get; set; }
    public required double MinorityWetShare { get; set; }
    public required double MeanSurfaceHazard { get; set; }
    public required double MeanNearSurfaceHazard { get; set; }
    public required double MeanElevatedHazard { get; set; }
    public required double MeanBarkHazard { get; set; }
    public required double P90SurfaceHazard { get; set; }
    public required double MeanSurfaceLoad { get; set; }
    public required double MaxSurfaceLoad { get; set; }
    public required double MeanCuring { get; set; }
    public required int GrassCells { get; set; }
    public required double MeanCanopyCover { get; set; }
    public required double WrfMin { get; set; }
    public required double WrfMax { get; set; }
    public required double HeavyFuelShare { get; set; }
    public required double StringybarkShare { get; set; }
    public required double PostFireShare { get; set; }
    public required double RoadShare { get; set; }
    public required double CliffShare { get; set; }
}

public sealed class ClassShare
{
    public required string Name { get; set; }
    public required double Share { get; set; }
}

public sealed class VegetationFacts
{
    public required int Cells { get; set; }
    /// <summary>Share of cells filled by inference.</summary>
    public required double InferredShare { get; set; }
    public required double MappedShare { get; set; }
    public required ClassShare[] TopClasses { get; set; }
}

public sealed class CanopyFacts
{
    public required int Cells { get; set; }
    public required double MeasuredShare { get; set; }
    public required double P10 { get; set; }
    public required double P50 { get; set; }
    public required double P90 { get; set; }
    public required double Max { get; set; }
    public required double MeanCover { get; set; }
    public required double ShareOver15 { get; set; }
    public required double ShareOver30 { get; set; }
}

public sealed class FireHistoryFacts
{
    public required int Cells { get; set; }
    public required double NoRecordShare { get; set; }
    public required double MedianYearsSinceFire { get; set; }
    public required double P90YearsSinceFire { get; set; }
    public required double BurntUnder5Share { get; set; }
    public required double BurntUnder10Share { get; set; }
    public required double BurntLast30Share { get; set; }
    public required double WildfireShare { get; set; }
    public required double PrescribedShare { get; set; }
    public required double ShortIntervalShare { get; set; }
    public required int IncludedFires { get; set; }
    public string? LatestFire { get; set; }
    public required string[] ActiveFires { get; set; }
}

public sealed class FireHistoryStatsOptions
{
    public IReadOnlyList<FireHistoryRecord>? Included { get; set; }
    public IReadOnlyList<FireHistoryRecord>? ActiveFires { get; set; }
    public double? RawFeatures { get; set; }
    public double? Skipped { get; set; }
    public double? VerDate { get; set; }
}

public sealed class WeatherFacts
{
    public required int Stamps { get; set; }
    public required double HoursBeforeStart { get; set; }
    public required double HoursAfterStart { get; set; }
    public required double TMin { get; set; }
    public required double TMax { get; set; }
    public required double RhMin { get; set; }
    public required double RhMax { get; set; }
    public required double WindMeanKmh { get; set; }
    public required double WindMaxKmh { get; set; }
    public required double GustMaxKmh { get; set; }
    public required double CloudMean { get; set; }
    public required double RainTotalMm { get; set; }
    public required int PressureLevelHours { get; set; }
    public double? LapseCorrectionM { get; set; }
    public double? PeakFfdi { get; set; }
    public double? PeakFfdiAt { get; set; }
    public required double FirstTime { get; set; }
    public required double LastTime { get; set; }
}

public sealed class HottestDay
{
    public required string Date { get; set; }
    public required double TMax { get; set; }
}

public sealed class DroughtFacts
{
    public double? Kbdi { get; set; }
    public double? Df { get; set; }
    public double? AnnualRainfallMm { get; set; }
    public required int DailyDays { get; set; }
    public required double Rain365Mm { get; set; }
    public required double RainLast20Mm { get; set; }
    public int? DaysSince1mm { get; set; }
    public int? DaysSince10mm { get; set; }
    public HottestDay? HottestDay { get; set; }
}

public sealed class ContextFacts
{
    public required double RoadKm { get; set; }
    public required int RoadCount { get; set; }
    public required OrderedDictionary<string, double> RoadKmByClass { get; set; }
    public required double UnsealedKm { get; set; }
    public required double FireTrailKm { get; set; }
    public required int FireTrailCount { get; set; }
    public required int Homes { get; set; }
    public required int ZoneCount { get; set; }
    public required OrderedDictionary<string, double> ZoneAreaKm2ByKind { get; set; }
    public required double ZoneAreaKm2 { get; set; }
    public required int Places { get; set; }
    public required OrderedDictionary<string, int> PlaceKinds { get; set; }
}

public sealed class ContextStatsResult
{
    public required ContextFacts Facts { get; set; }
    public required List<DatasetStat> Roads { get; set; }
    public required List<DatasetStat> FireTrails { get; set; }
    public required List<DatasetStat> Homes { get; set; }
    public required List<DatasetStat> Zones { get; set; }
    public required List<DatasetStat> Places { get; set; }
}

public sealed class MoistureFacts
{
    public required double Min { get; set; }
    public required double Median { get; set; }
    public required double Max { get; set; }
    public required double Mean { get; set; }
    public required double ShareUnder6 { get; set; }
    public required double ShareOver20 { get; set; }
}

public static partial class DatasetStats
{
    // ---- Building blocks

    static double Round(double v, double d)
    {
        double m = FsMath.Pow(10, d);
        return FsConv.Round(v * m) / m;
    }

    [GeneratedRegex(@"\B(?=([0-9]{3})+(?![0-9]))")]
    private static partial Regex Thousands();

    /// <summary>A number with <paramref name="d"/> decimals and a thin space between the thousands.</summary>
    public static string Num(double v, int d = 0)
    {
        if (!double.IsFinite(v)) return "n/a";
        double r = Round(v, d);
        string[] parts = Js.Fixed(Math.Abs(r), d).Split('.');
        string sign = r < 0 ? "\u2212" : "";
        string f = parts.Length > 1 ? parts[1] : "";
        return $"{sign}{Thousands().Replace(parts[0], "\u2009")}{(f.Length > 0 ? $".{f}" : "")}";
    }

    /// <summary>A stat whose value is the number and its unit.</summary>
    public static DatasetStat Stat(string label, double raw, string unit, int digits = 0, string? hint = null)
    {
        var s = new DatasetStat
        {
            Label = label,
            Value = double.IsFinite(raw) ? $"{Num(raw, digits)}{(unit.Length > 0 ? (unit.StartsWith('°') ? "" : " ") : "")}{unit}".TrimEnd() : "n/a",
            Unit = unit,
        };
        if (double.IsFinite(raw)) s.Raw = Round(raw, Math.Max(digits, 3));
        if (!string.IsNullOrEmpty(hint)) s.Hint = hint;
        return s;
    }

    /// <summary>A share (0-1) as a percentage; the raw value is the percentage.</summary>
    public static DatasetStat ShareStat(string label, double fraction, string? hint = null)
    {
        var s = new DatasetStat { Label = label, Value = Datasets.FormatPercent(fraction), Unit = "%" };
        if (double.IsFinite(fraction)) s.Raw = Round(fraction * 100, 2);
        if (!string.IsNullOrEmpty(hint)) s.Hint = hint;
        return s;
    }

    public static DatasetStat TextStat(string label, string value, string? hint = null) =>
        new() { Label = label, Value = value, Hint = string.IsNullOrEmpty(hint) ? null : hint };

    /// <summary>Shares of the values in equal-width bins from <paramref name="lo"/> to <paramref name="hi"/>.</summary>
    public static BinShareResult BinShares(float[] values, double lo, double hi, int bins, byte[]? mask = null)
    {
        var counts = new double[bins];
        double w = (hi - lo) / bins;
        if (w == 0 || double.IsNaN(w)) w = 1;
        int count = 0;
        for (int k = 0; k < values.Length; k++)
        {
            if (mask != null && mask[k] == 0) continue;
            double v = values[k];
            if (double.IsNaN(v)) continue;
            double b = Math.Floor((v - lo) / w);
            if (b < 0) b = 0;
            else if (b >= bins) b = bins - 1;
            counts[FsConv.ToInt32(b)]++;
            count++;
        }
        var edges = new double[bins + 1];
        for (int i = 0; i <= bins; i++) edges[i] = Round(lo + i * w, 4);
        return new BinShareResult { Edges = edges, Shares = [.. counts.Select(c => count != 0 ? Round(c / count, 5) : 0)], Count = count };
    }

    static double Km(double m) => m / 1000;

    // ---- Terrain

    sealed record TerrainSums(double ZMin, double ZMax, double ZSum, int S20, int S25, int S30, int Flat, int[] Lf, double CliffSum, int P90Over45);

    static TerrainSums AccumulateTerrain(Terrain t, int n, Hist slopeH, Hist? relH, float[]? relief)
    {
        float[] z = t.Elevation, sl = t.SlopeDeg, aspect = t.AspectDeg;
        byte[] landform = t.Landform;
        double zMin = double.PositiveInfinity, zMax = double.NegativeInfinity, zSum = 0;
        int s20 = 0, s25 = 0, s30 = 0, flat = 0;
        var lfCounts = new int[11];
        for (int k = 0; k < n; k++)
        {
            double v = z[k];
            if (v < zMin) zMin = v;
            if (v > zMax) zMax = v;
            zSum += v;
            double s = sl[k];
            slopeH.Add(s);
            if (s > 20) s20++;
            if (s > 25) s25++;
            if (s > 30) s30++;
            if (float.IsNaN(aspect[k])) flat++;
            int c = landform[k];
            if (c < lfCounts.Length) lfCounts[c]++;
        }
        double cliffSum = 0;
        int p90Over45 = 0;
        float[]? cliffFraction = t.CliffFraction, slopeP90 = t.SlopeP90Deg;
        if (cliffFraction != null) for (int k = 0; k < n; k++) cliffSum += cliffFraction[k];
        if (slopeP90 != null) for (int k = 0; k < n; k++) if (slopeP90[k] > 45) p90Over45++;
        if (relH != null && relief != null) for (int k = 0; k < n; k++) relH.Add(relief[k]);
        return new TerrainSums(zMin, zMax, zSum, s20, s25, s30, flat, lfCounts, cliffSum, p90Over45);
    }

    /// <summary>Statistics of the fire-grid terrain (slope percentiles from 0.25 degree bins).</summary>
    public static StatsResult<TerrainFacts> TerrainStats(Terrain t, TerrainStatsOptions? opts = null)
    {
        opts ??= new TerrainStatsOptions();
        int n = t.Grid.Nx * t.Grid.Ny;
        float[] z = t.Elevation;
        var slopeH = new Hist(0, 0.25, 400);
        Hist? relH = opts.LocalRelief != null ? new Hist(0, 5, 400) : null;
        var (zMin, zMax, zSum, s20, s25, s30, flat, lf, cliffSum, p90Over45) = AccumulateTerrain(t, n, slopeH, relH, opts.LocalRelief);
        double? medRelief = relH?.Quantile(0.5);
        string? reliefClass = medRelief is not { } m ? null : m < 30 ? "flat" : m < 90 ? "undulating" : m < 300 ? "hilly" : "mountainous";
        var facts = new TerrainFacts
        {
            MinElevation = zMin,
            MaxElevation = zMax,
            MeanElevation = zSum / n,
            Relief = zMax - zMin,
            MedianSlopeDeg = slopeH.Quantile(0.5),
            P90SlopeDeg = slopeH.Quantile(0.9),
            MaxSlopeDeg = slopeH.Max,
            ShareSteeper20 = (double)s20 / n,
            ShareSteeper25 = (double)s25 / n,
            ShareSteeper30 = (double)s30 / n,
            MeanCliffFraction = t.CliffFraction != null ? cliffSum / n : double.NaN,
            ShareP90Over45 = t.SlopeP90Deg != null ? (double)p90Over45 / n : double.NaN,
            FlatShare = (double)flat / n,
            LandformShares = [.. lf.Select(c => (double)c / n)],
            MedianLocalRelief = medRelief,
            ReliefClass = reliefClass,
            Cells = n,
        };
        var stats = new List<DatasetStat>
        {
            Stat("Lowest ground", zMin, "m"),
            Stat("Highest ground", zMax, "m"),
            Stat("Average height", facts.MeanElevation, "m"),
            Stat("Relief (highest minus lowest)", facts.Relief, "m"),
            Stat("Typical slope (median)", facts.MedianSlopeDeg, "°", 1),
            Stat("Steep slope (90th percentile)", facts.P90SlopeDeg, "°", 1, "Nine tenths of the ground is gentler than this."),
            Stat("Steepest cell", facts.MaxSlopeDeg, "°", 1),
            ShareStat("Ground steeper than 25°", facts.ShareSteeper25, "Fire runs much faster uphill on steep ground."),
            ShareStat("Ground steeper than 30°", facts.ShareSteeper30),
        };
        if (t.CliffFraction != null) stats.Add(ShareStat("Cliff (steeper than 60° at 10 m)", facts.MeanCliffFraction, "Share of 10 m squares; a 30 m cell can hide a cliff."));
        if (t.SlopeP90Deg != null) stats.Add(ShareStat("Cells with very steep ground inside (over 45°)", facts.ShareP90Over45));
        stats.Add(ShareStat("Flat cells (no slope direction)", facts.FlatShare));
        if (medRelief is { } med) stats.Add(TextStat("Relief class (median relief within about 1 km)", $"{reliefClass} ({Num(med)} m)"));
        var top = lf.Select((c, i) => (I: i, Share: (double)c / n)).OrderByDescending(x => x.Share).Take(3).Where(x => x.Share > 0.01).ToList();
        if (top.Count > 0) stats.Add(TextStat("Most common landforms", string.Join(", ", top.Select(x => $"{Analysis.LandformNames[x.I].ToLowerInvariant()} {Datasets.FormatPercent(x.Share)}"))));
        if (opts.SeaOrNoDataCells is { } sea && sea > 0) stats.Add(Stat("Sea-level or no-data points", sea, "", 0, "Set to 0 m; the model needs a real surface."));
        BinShareResult h = BinShares(z, zMin, zMax + 1e-6, 10);
        return new StatsResult<TerrainFacts>
        {
            Stats = stats,
            Distribution = new DatasetDistribution { Kind = DistributionKind.Histogram, Title = "Ground height", Unit = "m", Values = h.Shares, Edges = h.Edges, Count = h.Count },
            Facts = facts,
        };
    }

    // ---- Fuel, vegetation, canopy

    static byte[]? CellContext(FuelMap f) => (f as FuelMapExt)?.CellContext;

    sealed class FuelSums
    {
        public readonly int[] Types = new int[13];
        public double SH, NsH, EH, BH, LoadSum, LoadMax, CurSum, CoverSum, WMin = double.PositiveInfinity, WMax = double.NegativeInfinity;
        public int CurN, Inferred, Minority, Heavy, Stringy, Post, Road, Cliff;
    }

    static FuelSums AccumulateFuel(FuelMap f, byte[]? ctx, Hist hazH)
    {
        int n = f.Grid.Nx * f.Grid.Ny;
        var a = new FuelSums();
        float[]? wrf = f.Wrf;
        ushort[]? flags = f.Flags;
        for (int k = 0; k < n; k++)
        {
            a.Types[f.Type[k]]++;
            double sh = f.SurfaceHazard[k];
            a.SH += sh;
            hazH.Add(sh);
            a.NsH += f.NearSurfaceHazard[k];
            a.EH += f.ElevatedHazard[k];
            a.BH += f.BarkHazard[k];
            double ld = f.SurfaceLoad[k];
            a.LoadSum += ld;
            if (ld > a.LoadMax) a.LoadMax = ld;
            double cu = f.Curing[k];
            if (cu > 0)
            {
                a.CurSum += cu;
                a.CurN++;
            }
            a.CoverSum += f.CanopyCover[k];
            if (wrf != null)
            {
                double w = wrf[k];
                if (w < a.WMin) a.WMin = w;
                if (w > a.WMax) a.WMax = w;
            }
            if (flags != null)
            {
                int fl = flags[k];
                if ((fl & (int)FuelFlag.InferredVegetation) != 0) a.Inferred++;
                if ((fl & (int)FuelFlag.HeavyFuel) != 0) a.Heavy++;
                if ((fl & (int)FuelFlag.Stringybark) != 0) a.Stringy++;
                if ((fl & (int)FuelFlag.PostFire) != 0) a.Post++;
                if ((fl & (int)FuelFlag.Road) != 0) a.Road++;
                if ((fl & (int)FuelFlag.Cliff) != 0) a.Cliff++;
                if ((fl & (int)FuelFlag.WetGullyMinority) != 0) a.Minority++;
            }
            else if (ctx != null)
            {
                if ((ctx[k] & FuelMapExt.CtxInferred) != 0) a.Inferred++;
                if ((ctx[k] & FuelMapExt.CtxMinorityWet) != 0) a.Minority++;
            }
        }
        return a;
    }

    /// <summary>Statistics of the derived fuel map.</summary>
    public static StatsResult<FuelFacts> FuelStats(FuelMap f)
    {
        int n = f.Grid.Nx * f.Grid.Ny;
        byte[]? ctx = CellContext(f);
        var hazH = new Hist(0, 0.05, 80);
        FuelSums a = AccumulateFuel(f, ctx, hazH);
        int[] types = a.Types;
        var facts = new FuelFacts
        {
            Cells = n,
            TypeShares = [.. types.Select(c => (double)c / n)],
            NonFuelShare = (double)types[(int)FuelType.NonFuel] / n,
            WaterShare = (double)types[(int)FuelType.Water] / n,
            InferredShare = (double)a.Inferred / n,
            MinorityWetShare = (double)a.Minority / n,
            MeanSurfaceHazard = a.SH / n,
            MeanNearSurfaceHazard = a.NsH / n,
            MeanElevatedHazard = a.EH / n,
            MeanBarkHazard = a.BH / n,
            P90SurfaceHazard = hazH.Quantile(0.9),
            MeanSurfaceLoad = a.LoadSum / n,
            MaxSurfaceLoad = a.LoadMax,
            MeanCuring = a.CurN != 0 ? a.CurSum / a.CurN : double.NaN,
            GrassCells = a.CurN,
            MeanCanopyCover = a.CoverSum / n,
            WrfMin = a.WMin,
            WrfMax = a.WMax,
            HeavyFuelShare = (double)a.Heavy / n,
            StringybarkShare = (double)a.Stringy / n,
            PostFireShare = (double)a.Post / n,
            RoadShare = (double)a.Road / n,
            CliffShare = (double)a.Cliff / n,
        };
        var ranked = types.Select((c, i) => (I: i, Share: (double)c / n)).Where(x => x.Share > 0).OrderByDescending(x => x.Share).ToList();
        var stats = ranked.Take(4).Select(x => ShareStat(Catalogue.FuelTypes[x.I].Name, x.Share)).ToList();
        if (ranked.Count > 4) stats.Add(ShareStat("All other fuel types", ranked.Skip(4).Aggregate(0.0, (s, x) => s + x.Share)));
        stats.AddRange(
        [
            // Litter, near-surface and shrub hazard run 1 low to 4 extreme; bark has its own scale, 0 low to 4 extreme.
            Stat("Litter fuel hazard, average (0 to 4)", facts.MeanSurfaceHazard, "", 2, "Overall Fuel Hazard Assessment Guide scale: 1 low, 2 moderate, 3 high, 3.5 very high, 4 extreme."),
            Stat("Near-surface fuel hazard, average", facts.MeanNearSurfaceHazard, "", 2),
            Stat("Understorey (shrub) fuel hazard, average", facts.MeanElevatedHazard, "", 2),
            Stat("Bark hazard, average", facts.MeanBarkHazard, "", 2, "Bark has its own scale: 0 low, 1 moderate, 2 high, 3 very high, 4 extreme."),
            Stat("Litter load, average", facts.MeanSurfaceLoad, "t/ha", 1),
            Stat("Litter load, heaviest cell", facts.MaxSurfaceLoad, "t/ha", 1),
        ]);
        if (a.CurN != 0) stats.Add(Stat("Grass curing, average over grassy cells", facts.MeanCuring, "%", 0, "How much of the grass has dried off."));
        stats.Add(ShareStat("Tree canopy cover, average", facts.MeanCanopyCover));
        if (double.IsFinite(a.WMin)) stats.Add(TextStat("Wind reduction inside the fuel (open wind / wind at the flames)", $"{Num(a.WMin, 1)} to {Num(a.WMax, 1)}"));
        stats.AddRange(
        [
            ShareStat("Heavy fuel (flag)", facts.HeavyFuelShare),
            ShareStat("Stringybark (flag)", facts.StringybarkShare, "Stringybark throws embers a long way."),
            ShareStat("Recently burnt (flag)", facts.PostFireShare),
            ShareStat("Road or fire-break cells (flag)", facts.RoadShare),
            ShareStat("Cliff cells (flag)", facts.CliffShare),
        ]);
        return new StatsResult<FuelFacts>
        {
            Stats = stats,
            Distribution = new DatasetDistribution
            {
                Kind = DistributionKind.Categorical,
                Title = "Fuel types",
                Values = [.. ranked.Select(x => Round(x.Share, 5))],
                Labels = [.. ranked.Select(x => Catalogue.FuelTypes[x.I].Name)],
                Colours = [.. ranked.Select(x => Catalogue.FuelTypes[x.I].Colour)],
                Count = n,
            },
            Facts = facts,
        };
    }

    static (int[] ByClass, int Inferred) AccumulateClasses(int n, byte[] cls, ushort[]? flags, byte[]? ctx)
    {
        var byClass = new int[256];
        int inferred = 0;
        for (int k = 0; k < n; k++)
        {
            bool inf = flags != null ? (flags[k] & (int)FuelFlag.InferredVegetation) != 0 : ctx != null && (ctx[k] & FuelMapExt.CtxInferred) != 0;
            if (inf)
            {
                inferred++;
                continue;
            }
            byClass[cls[k]]++;
        }
        return (byClass, inferred);
    }

    /// <summary>Vegetation classes of the mapped cells, and the share filled by inference.</summary>
    public static StatsResult<VegetationFacts> VegetationStats(FuelMap f)
    {
        int n = f.Grid.Nx * f.Grid.Ny;
        var (byClass, inferred) = AccumulateClasses(n, f.FuelClass ?? f.Type, f.Flags, CellContext(f));
        var ranked = Enumerable.Range(0, 256).Where(c => byClass[c] != 0).Select(c => (C: c, Share: (double)byClass[c] / n)).OrderByDescending(x => x.Share).ToList();
        static string NameOf(int c) => c < Catalogue.FuelClasses.Count ? Catalogue.FuelClasses[c].Name : $"Class {Js.Str(c)}";
        var top = ranked.Take(5).ToList();
        var facts = new VegetationFacts
        {
            Cells = n,
            InferredShare = (double)inferred / n,
            MappedShare = ranked.Aggregate(0.0, (s, x) => s + x.Share),
            TopClasses = [.. top.Select(x => new ClassShare { Name = NameOf(x.C), Share = x.Share })],
        };
        var stats = top.Select(x => ShareStat(NameOf(x.C), x.Share)).ToList();
        bool others = ranked.Count > top.Count;
        double otherShare = ranked.Skip(top.Count).Aggregate(0.0, (s, x) => s + x.Share);
        if (others) stats.Add(ShareStat("All other mapped classes", otherShare));
        stats.Add(ShareStat("Filled in by the app (no map data)", facts.InferredShare, "Fuel type guessed from terrain and canopy where the vegetation map has nothing."));
        var labels = top.Select(x => NameOf(x.C)).ToList();
        var values = top.Select(x => Round(x.Share, 5)).ToList();
        if (others)
        {
            labels.Add("Other mapped classes");
            values.Add(Round(otherShare, 5));
        }
        if (inferred != 0)
        {
            labels.Add("Inferred");
            values.Add(Round((double)inferred / n, 5));
        }
        return new StatsResult<VegetationFacts>
        {
            Stats = stats,
            Distribution = new DatasetDistribution { Kind = DistributionKind.Categorical, Title = "Vegetation classes", Values = [.. values], Labels = [.. labels], Count = n },
            Facts = facts,
        };
    }

    static (double Cover, int Valid, int[] Counts) AccumulateCanopy(FuelMap f, int n, byte[]? ctx, Hist h, double[] edges)
    {
        float[] height = f.CanopyHeight, coverArr = f.CanopyCover;
        int bands = edges.Length - 1;
        var counts = new int[bands];
        double cover = 0;
        int valid = 0;
        for (int k = 0; k < n; k++)
        {
            if (ctx != null && (ctx[k] & FuelMapExt.CtxChmValid) == 0) continue;
            valid++;
            double v = height[k];
            h.Add(v);
            cover += coverArr[k];
            int b = bands - 1;
            for (int i = 0; i < bands; i++)
            {
                if (v < edges[i + 1])
                {
                    b = i;
                    break;
                }
            }
            counts[b]++;
        }
        return (cover, valid, counts);
    }

    /// <summary>Canopy height and cover on the cells the canopy map measured.</summary>
    public static StatsResult<CanopyFacts> CanopyStats(FuelMap f)
    {
        int n = f.Grid.Nx * f.Grid.Ny;
        byte[]? ctx = CellContext(f);
        var h = new Hist(0, 0.5, 200);
        double[] edges = [0, 2, 5, 10, 15, 20, 30, 45];
        var (cover, valid, counts) = AccumulateCanopy(f, n, ctx, h, edges);
        var facts = new CanopyFacts
        {
            Cells = n,
            MeasuredShare = ctx != null ? (double)valid / n : double.NaN,
            P10 = h.Quantile(0.1),
            P50 = h.Quantile(0.5),
            P90 = h.Quantile(0.9),
            Max = h.Max,
            MeanCover = valid != 0 ? cover / valid : double.NaN,
            ShareOver15 = h.ShareAbove(15),
            ShareOver30 = h.ShareAbove(30),
        };
        var stats = new List<DatasetStat>();
        if (ctx != null) stats.Add(ShareStat("Cells with canopy-map values", facts.MeasuredShare, "The rest use the typical height of their vegetation type."));
        if (valid != 0)
        {
            stats.AddRange(
            [
                Stat("Canopy height, typical (median)", facts.P50, "m", 1),
                Stat("Canopy height, tall trees (90th percentile)", facts.P90, "m", 1),
                Stat("Canopy height, tallest", facts.Max, "m", 1),
                ShareStat("Tree cover, average of cells with canopy-map values", facts.MeanCover),
                ShareStat("Cells with trees over 15 m", facts.ShareOver15),
                ShareStat("Cells with trees over 30 m", facts.ShareOver30),
            ]);
        }
        int total = counts.Sum();
        return new StatsResult<CanopyFacts>
        {
            Stats = stats,
            Distribution = total != 0 ? new DatasetDistribution { Kind = DistributionKind.Histogram, Title = "Canopy height", Unit = "m", Values = [.. counts.Select(c => Round((double)c / total, 5))], Edges = edges, Count = total } : null,
            Facts = facts,
        };
    }

    // ---- Fire history

    static (int None, int U5, int U10, int Wild, int Presc, int C30, int Tfi) AccumulateHistory(FuelMap f, int n, Hist h)
    {
        int none = 0, u5 = 0, u10 = 0, wild = 0, presc = 0, c30 = 0, tfi = 0;
        byte[]? count30 = f.FireCount30, countTfi = f.FireCountTfi;
        for (int k = 0; k < n; k++)
        {
            double t = f.TimeSinceFire[k];
            if (double.IsNaN(t))
            {
                none++;
                continue;
            }
            h.Add(t);
            if (t < 5) u5++;
            if (t < 10) u10++;
            int kind = f.LastFireKind[k];
            if (kind == (int)FireHistoryKind.Wildfire) wild++;
            else if (kind == (int)FireHistoryKind.PrescribedBurn || kind == 3) presc++;
            if (count30 != null && count30[k] > 0) c30++;
            if (countTfi != null && countTfi[k] > 0) tfi++;
        }
        return (none, u5, u10, wild, presc, c30, tfi);
    }

    /// <summary>Time-since-fire statistics (0.25 year bins).</summary>
    public static StatsResult<FireHistoryFacts> FireHistoryStats(FuelMap f, FireHistoryStatsOptions? opts = null)
    {
        opts ??= new FireHistoryStatsOptions();
        int n = f.Grid.Nx * f.Grid.Ny;
        var h = new Hist(0, 0.25, 800);
        var (none, u5, u10, wild, presc, c30, tfi) = AccumulateHistory(f, n, h);
        IReadOnlyList<FireHistoryRecord> included = opts.Included ?? [];
        double latest = double.NegativeInfinity;
        foreach (FireHistoryRecord r in included) latest = Math.Max(latest, r.EndTime ?? r.StartTime);
        string[] active = [.. (opts.ActiveFires ?? []).Select(r => r.Name ?? r.Label).Where(x => !string.IsNullOrEmpty(x))];
        var facts = new FireHistoryFacts
        {
            Cells = n,
            NoRecordShare = (double)none / n,
            MedianYearsSinceFire = h.Quantile(0.5),
            P90YearsSinceFire = h.Quantile(0.9),
            BurntUnder5Share = (double)u5 / n,
            BurntUnder10Share = (double)u10 / n,
            BurntLast30Share = (double)c30 / n,
            WildfireShare = (double)wild / n,
            PrescribedShare = (double)presc / n,
            ShortIntervalShare = (double)tfi / n,
            IncludedFires = included.Count,
            LatestFire = double.IsFinite(latest) ? Js.IsoDay(latest) : null,
            ActiveFires = active,
        };
        var stats = new List<DatasetStat> { ShareStat("Cells with no fire on record", facts.NoRecordShare, "The model assumes fuel has built up to its steady state there.") };
        if (h.Total != 0)
        {
            stats.AddRange(
            [
                Stat("Typical time since the last fire (median)", facts.MedianYearsSinceFire, "years", 1),
                Stat("Long unburnt (90th percentile)", facts.P90YearsSinceFire, "years", 1),
                ShareStat("Burnt in the last 5 years", facts.BurntUnder5Share),
                ShareStat("Burnt in the last 10 years", facts.BurntUnder10Share),
                ShareStat("Last fire was a wildfire", facts.WildfireShare),
                ShareStat("Last fire was a prescribed burn", facts.PrescribedShare),
                ShareStat("Burnt again within the minimum fire interval", facts.ShortIntervalShare, "Repeat fires closer together than the vegetation tolerates."),
            ]);
        }
        if (opts.RawFeatures is { } raw) stats.Add(Stat("Fire polygons in the data", raw, "", 0));
        stats.Add(Stat("Fire outlines used in the model", facts.IncludedFires, "", 0, "A fire mapped in several pieces counts once per piece; fires after the start, or still burning at it, are not counted."));
        if (facts.LatestFire != null) stats.Add(TextStat("Most recent fire in the area", facts.LatestFire));
        if (opts.Skipped is { } skipped && skipped != 0) stats.Add(Stat("Records skipped (no shape or season)", skipped, ""));
        if (opts.VerDate is { } ver && ver != 0 && !double.IsNaN(ver)) stats.Add(TextStat("Data current to", Js.IsoDay(ver)));
        stats.Add(TextStat("Fires burning at the start", active.Length > 0 ? string.Join(", ", active) : "none"));
        double[] edges = [0, 2, 5, 10, 20, 40, 100];
        var counts = new int[edges.Length - 1];
        for (int k = 0; k < n; k++)
        {
            double t = f.TimeSinceFire[k];
            if (double.IsNaN(t)) continue;
            int b = edges.Length - 2;
            for (int i = 0; i < edges.Length - 1; i++)
            {
                if (t < edges[i + 1])
                {
                    b = i;
                    break;
                }
            }
            counts[b]++;
        }
        return new StatsResult<FireHistoryFacts>
        {
            Stats = stats,
            Distribution = h.Total != 0 ? new DatasetDistribution { Kind = DistributionKind.Histogram, Title = "Years since the last fire (cells with a record)", Unit = "years", Values = [.. counts.Select(c => Round(c / h.Total, 5))], Edges = edges, Count = h.Total } : null,
            Facts = facts,
        };
    }

    // ---- Weather and drought

    /// <summary>Statistics of a weather series over the simulated window.</summary>
    public static StatsResult<WeatherFacts> WeatherStats(WeatherSeries series, double t0, double durationS, double? terrainMedianElevation = null)
    {
        double end = t0 + durationS * 1000;
        WeatherHour[] hs = series.Hours;
        int during = 0, plHours = 0, cN = 0;
        double tMin = double.PositiveInfinity, tMax = double.NegativeInfinity, rhMin = double.PositiveInfinity, rhMax = double.NegativeInfinity;
        double wSum = 0, wMax = 0, gMax = 0, cSum = 0, rain = 0, peak = double.NegativeInfinity, peakAt = 0;
        double? df = series.DroughtFactor;
        foreach (WeatherHour h in hs)
        {
            if (h.PressureLevels is { Length: > 0 }) plHours++;
            if (h.Time < t0) continue;
            if (h.Time > end) continue;
            during++;
            if (h.Temperature < tMin) tMin = h.Temperature;
            if (h.Temperature > tMax) tMax = h.Temperature;
            if (h.RelativeHumidity < rhMin) rhMin = h.RelativeHumidity;
            if (h.RelativeHumidity > rhMax) rhMax = h.RelativeHumidity;
            wSum += h.WindSpeed10;
            if (h.WindSpeed10 > wMax) wMax = h.WindSpeed10;
            double g = h.WindGust10 ?? h.WindSpeed10;
            if (g > gMax) gMax = g;
            if (h.CloudCover is { } cloud)
            {
                cSum += cloud;
                cN++;
            }
            if (h.Precipitation is { } p && p != 0 && !double.IsNaN(p)) rain += p;
            if (df is { } d && double.IsFinite(d))
            {
                double fi = Mcarthur.Ffdi(h.Temperature, h.RelativeHumidity, h.WindSpeed10 * 3.6, d);
                if (fi > peak)
                {
                    peak = fi;
                    peakAt = h.Time;
                }
            }
        }
        if (during == 0)
        {
            // No stamp inside the window (should not happen): describe all of it.
            foreach (WeatherHour h in hs)
            {
                tMin = Math.Min(tMin, h.Temperature);
                tMax = Math.Max(tMax, h.Temperature);
                rhMin = Math.Min(rhMin, h.RelativeHumidity);
                rhMax = Math.Max(rhMax, h.RelativeHumidity);
                wSum += h.WindSpeed10;
                wMax = Math.Max(wMax, h.WindSpeed10);
                gMax = Math.Max(gMax, h.WindGust10 ?? h.WindSpeed10);
            }
        }
        int nWin = during != 0 ? during : hs.Length;
        double? lapse = terrainMedianElevation is { } median && series.SourceElevation is { } source ? source - median : null;
        double first = hs.Length > 0 ? hs[0].Time : t0;
        double last = hs.Length > 0 ? hs[^1].Time : t0;
        var facts = new WeatherFacts
        {
            Stamps = hs.Length,
            HoursBeforeStart = Math.Max(0, (t0 - first) / 3.6e6),
            HoursAfterStart = Math.Max(0, (last - t0) / 3.6e6),
            TMin = tMin,
            TMax = tMax,
            RhMin = rhMin,
            RhMax = rhMax,
            WindMeanKmh = wSum / Math.Max(1, nWin) * 3.6,
            WindMaxKmh = wMax * 3.6,
            GustMaxKmh = gMax * 3.6,
            CloudMean = cN != 0 ? cSum / cN : double.NaN,
            RainTotalMm = rain,
            PressureLevelHours = plHours,
            LapseCorrectionM = lapse,
            PeakFfdi = double.IsFinite(peak) ? peak : null,
            PeakFfdiAt = double.IsFinite(peak) ? peakAt : null,
            FirstTime = hs.Length > 0 ? hs[0].Time : double.NaN,
            LastTime = hs.Length > 0 ? hs[^1].Time : double.NaN,
        };
        var stats = new List<DatasetStat>
        {
            TextStat("Temperature during the run", $"{Num(tMin)} to {Num(tMax)} °C"),
            TextStat("Relative humidity during the run", $"{Num(rhMin)} to {Num(rhMax)} %"),
            Stat("Wind at 10 m, average", facts.WindMeanKmh, "km/h"),
            Stat("Wind at 10 m, strongest hour", facts.WindMaxKmh, "km/h"),
            Stat("Gusts, strongest", facts.GustMaxKmh, "km/h"),
        };
        if (cN != 0) stats.Add(Stat("Cloud cover, average", facts.CloudMean, "%"));
        stats.Add(Stat("Rain during the run", facts.RainTotalMm, "mm", 1));
        if (facts.PeakFfdi is { } peakFfdi) stats.Add(Stat("Peak fire danger index (FFDI)", peakFfdi, "", 0, "McArthur Forest Fire Danger Index in the hour of the run when it was highest, from that hour's temperature, humidity and wind and the drought factor."));
        stats.AddRange(
        [
            Stat("Weather before the start (fuel moisture spin-up)", facts.HoursBeforeStart, "h"),
            Stat("Weather after the start", facts.HoursAfterStart, "h"),
            Stat("Stamps with upper-air (pressure level) data", plHours, ""),
        ]);
        if (lapse is { } l && Math.Abs(l) >= 1 && series.Kind is WeatherSourceKind.Forecast or WeatherSourceKind.Historical)
            stats.Add(Stat(l >= 0 ? "Weather grid point is higher than the terrain (median) by" : "Weather grid point is lower than the terrain (median) by", Math.Abs(l), "m", 0, "Temperatures are corrected for this height difference."));
        return new StatsResult<WeatherFacts> { Stats = stats, Facts = facts };
    }

    /// <summary>Drought inputs: KBDI, drought factor, rainfall totals and the days since rain.</summary>
    public static StatsResult<DroughtFacts> DroughtStats(WeatherSeries series)
    {
        DailyWeather[] daily = series.Daily ?? [];
        double rain = 0;
        HottestDay? hot = null;
        int? since1 = null, since10 = null;
        for (int i = daily.Length - 1; i >= 0; i--)
        {
            DailyWeather d = daily[i];
            int daysAgo = daily.Length - i;
            rain += d.Rain > 0 ? d.Rain : 0;
            if (since1 == null && d.Rain >= 1) since1 = daysAgo;
            if (since10 == null && d.Rain >= 10) since10 = daysAgo;
            if (double.IsFinite(d.TMax) && (hot == null || d.TMax > hot.TMax)) hot = new HottestDay { Date = d.Date, TMax = d.TMax };
        }
        double last20 = (series.RainLast20 ?? []).Aggregate(0.0, (s, v) => s + (v > 0 ? v : 0));
        var facts = new DroughtFacts
        {
            Kbdi = series.Kbdi,
            Df = series.DroughtFactor,
            AnnualRainfallMm = series.AnnualRainfall,
            DailyDays = daily.Length,
            Rain365Mm = rain,
            RainLast20Mm = last20,
            DaysSince1mm = since1,
            DaysSince10mm = since10,
            HottestDay = hot,
        };
        var stats = new List<DatasetStat>();
        if (facts.Kbdi is { } kbdi) stats.Add(Stat("Keetch-Byram Drought Index (0 wet to 203 driest)", kbdi, "", 0, "How dry the deep soil and litter are after months of weather."));
        if (facts.Df is { } df) stats.Add(Stat("Drought factor (0 to 10)", df, "", 1, "Feeds the McArthur fire danger index."));
        if (facts.AnnualRainfallMm is { } annual) stats.Add(Stat("Usual yearly rainfall", annual, "mm"));
        if (daily.Length > 0)
        {
            stats.AddRange(
            [
                Stat("Days of rain and temperature history", daily.Length, "days"),
                Stat("Rain over that history", rain, "mm"),
                Stat("Rain in the last 20 days", last20, "mm", 1),
            ]);
            if (since1 is { } a) stats.Add(Stat("Days since 1 mm or more of rain", a, "days"));
            if (since10 is { } b) stats.Add(Stat("Days since 10 mm or more of rain", b, "days"));
            if (hot != null) stats.Add(TextStat("Hottest day in the history", $"{Num(hot.TMax, 1)} °C on {hot.Date}"));
        }
        return new StatsResult<DroughtFacts> { Stats = stats, Facts = facts };
    }

    // ---- Context layers

    static readonly (string Title, RoadClass[] Classes)[] RoadGroups =
    [
        ("Highways and main roads", [RoadClass.Motorway, RoadClass.Primary, RoadClass.Arterial]),
        ("Local roads", [RoadClass.Subarterial, RoadClass.Distributor, RoadClass.Local, RoadClass.Service]),
        ("Tracks and paths", [RoadClass.Track, RoadClass.Path]),
    ];

    /// <summary>Signed shoelace area of a ring [x0, y0, x1, y1, ...].</summary>
    static double RingArea(float[] r)
    {
        double a = 0;
        int n = r.Length >> 1;
        for (int i = 0, j = n - 1; i < n; j = i++) a += (double)r[2 * j] * r[2 * i + 1] - (double)r[2 * i] * r[2 * j + 1];
        return a / 2;
    }

    /// <summary>Length of the part of a polyline inside the square |x| &lt;= h, |y| &lt;= h.</summary>
    public static double LengthInsideSquare(float[] xy, double h)
    {
        double total = 0;
        int n = xy.Length >> 1;
        Span<double> p = stackalloc double[4];
        Span<double> q = stackalloc double[4];
        for (int i = 1; i < n; i++)
        {
            double x0 = xy[2 * i - 2], y0 = xy[2 * i - 1];
            double dx = xy[2 * i] - x0, dy = xy[2 * i + 1] - y0;
            double t0 = 0, t1 = 1;
            p[0] = -dx;
            p[1] = dx;
            p[2] = -dy;
            p[3] = dy;
            q[0] = x0 + h;
            q[1] = h - x0;
            q[2] = y0 + h;
            q[3] = h - y0;
            bool inside = true;
            for (int k = 0; k < 4; k++)
            {
                if (p[k] == 0)
                {
                    if (q[k] < 0) inside = false;
                }
                else
                {
                    double r = q[k] / p[k];
                    if (p[k] < 0) t0 = Math.Max(t0, r);
                    else t1 = Math.Min(t1, r);
                }
            }
            if (inside && t1 > t0) total += (t1 - t0) * FsMath.Hypot(dx, dy);
        }
        return total;
    }

    /// <summary>Area of a ring inside the square |x| &lt;= h, |y| &lt;= h.</summary>
    public static double RingAreaInsideSquare(float[] ring, double h)
    {
        var pts = new List<(double X, double Y)>();
        for (int i = 0; i + 1 < ring.Length; i += 2) pts.Add((ring[i], ring[i + 1]));
        void Clip(Func<(double X, double Y), bool> inside, Func<(double X, double Y), (double X, double Y), (double X, double Y)> cut)
        {
            var o = new List<(double X, double Y)>();
            for (int i = 0; i < pts.Count; i++)
            {
                (double X, double Y) a = pts[i];
                (double X, double Y) b = pts[(i + 1) % pts.Count];
                if (inside(a))
                {
                    o.Add(a);
                    if (!inside(b)) o.Add(cut(a, b));
                }
                else if (inside(b)) o.Add(cut(a, b));
            }
            pts = o;
        }
        Func<(double X, double Y), (double X, double Y), (double X, double Y)> AtX(double x) => (a, b) => (x, a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X));
        Func<(double X, double Y), (double X, double Y), (double X, double Y)> AtY(double y) => (a, b) => (a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y), y);
        Clip(p => p.X >= -h, AtX(-h));
        if (pts.Count > 0) Clip(p => p.X <= h, AtX(h));
        if (pts.Count > 0) Clip(p => p.Y >= -h, AtY(-h));
        if (pts.Count > 0) Clip(p => p.Y <= h, AtY(h));
        double area = 0;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++) area += pts[j].X * pts[i].Y - pts[i].X * pts[j].Y;
        return area / 2;
    }

    static readonly Dictionary<string, string> PlaceTitles = new(StringComparer.Ordinal)
    {
        ["region"] = "Regions", ["city"] = "Cities", ["town"] = "Towns", ["village"] = "Villages", ["locality"] = "Localities", ["suburb"] = "Suburbs",
    };

    static readonly Dictionary<string, string> ZoneTitles = new(StringComparer.Ordinal)
    {
        ["residential"] = "Residential",
        ["village"] = "Village",
        ["envLiving"] = "Environmental living",
        ["ruralSmall"] = "Small rural lots",
        ["commercial"] = "Commercial",
        ["industrial"] = "Industrial",
        ["tourist"] = "Tourist",
    };

    /// <summary>Counts, lengths and areas of the context layers; with <paramref name="halfM"/> only inside the model area.</summary>
    public static ContextStatsResult ContextStats(ContextLayers c, double? halfM = null)
    {
        double? h = halfM is { } given && given > 0 ? given : null;
        double LengthIn(float[] xy, double whole) => h is { } half ? LengthInsideSquare(xy, half) : whole;
        var byClass = new OrderedDictionary<string, double>(StringComparer.Ordinal);
        double roadM = 0, unsealed = 0;
        int roadCount = 0;
        foreach (RoadLine r in c.Roads)
        {
            double len = LengthIn(r.Xy, r.LengthM);
            if (!(len > 0)) continue;
            roadCount++;
            string cls = Wire<RoadClass>.Name(r.Cls);
            byClass[cls] = byClass.GetValueOrDefault(cls) + len;
            roadM += len;
            if (r.Surface is 2 or 3) unsealed += len;
        }
        double trailM = 0;
        int trailCount = 0;
        foreach (FireTrailLine t in c.FireTrails)
        {
            double len = LengthIn(t.Xy, t.LengthM);
            if (!(len > 0)) continue;
            trailCount++;
            trailM += len;
        }
        var zoneArea = new OrderedDictionary<string, double>(StringComparer.Ordinal);
        double zoneTotal = 0;
        int zoneCount = 0;
        foreach (ZonePolygon z in c.Zones)
        {
            double a = 0;
            for (int i = 0; i < z.Rings.Length; i++)
            {
                double ra = Math.Abs(h is { } half ? RingAreaInsideSquare(z.Rings[i], half) : RingArea(z.Rings[i]));
                a += i == 0 ? ra : -ra;
            }
            a = Math.Max(0, a) / 1e6;
            if (!(a > 0)) continue;
            zoneCount++;
            string kind = Wire<ZoneKind>.Name(z.Kind);
            zoneArea[kind] = zoneArea.GetValueOrDefault(kind) + a;
            zoneTotal += a;
        }
        var kinds = new OrderedDictionary<string, int>(StringComparer.Ordinal);
        int placeCount = 0;
        foreach (PlaceLabel p in c.Places)
        {
            if (h is { } half && (Math.Abs(p.X) > half || Math.Abs(p.Y) > half)) continue;
            placeCount++;
            string kind = Wire<PlaceKind>.Name(p.Kind);
            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
        }
        int homes = c.Homes.Length >> 1;
        if (h is { } within)
        {
            homes = 0;
            for (int i = 0; i + 1 < c.Homes.Length; i += 2)
                if (Math.Abs(c.Homes[i]) <= within && Math.Abs(c.Homes[i + 1]) <= within) homes++;
        }
        var kmByClass = new OrderedDictionary<string, double>(StringComparer.Ordinal);
        foreach (var (k, v) in byClass) kmByClass[k] = Km(v);
        var facts = new ContextFacts
        {
            RoadKm = Km(roadM),
            RoadCount = roadCount,
            RoadKmByClass = kmByClass,
            UnsealedKm = Km(unsealed),
            FireTrailKm = Km(trailM),
            FireTrailCount = trailCount,
            Homes = homes,
            ZoneCount = zoneCount,
            ZoneAreaKm2ByKind = zoneArea,
            ZoneAreaKm2 = zoneTotal,
            Places = placeCount,
            PlaceKinds = kinds,
        };
        string? scope = h == null ? null : "Inside the model area only: the loaded map reaches a little further. A road that crosses the edge counts once and only the part inside is measured.";
        var roads = new List<DatasetStat> { Stat("Road and track segments", roadCount, "", 0, scope), Stat("Total length", facts.RoadKm, "km", 1) };
        foreach (var g in RoadGroups)
        {
            double len = g.Classes.Aggregate(0.0, (s, k) => s + byClass.GetValueOrDefault(Wire<RoadClass>.Name(k)));
            if (len > 0) roads.Add(Stat(g.Title, Km(len), "km", 1));
        }
        roads.Add(Stat("Unsealed (dirt) roads and tracks", facts.UnsealedKm, "km", 1));
        var fireTrails = new List<DatasetStat> { Stat("Fire trails", trailCount, "", 0, scope), Stat("Total length", facts.FireTrailKm, "km", 1, "Trails the Rural Fire Service classifies for firefighting access.") };
        var homesStats = new List<DatasetStat> { Stat("Home address points", homes, "", 0, $"One point per address; a block of units shares a point.{(h == null ? "" : " Inside the model area only.")}") };
        var zones = new List<DatasetStat> { Stat("Zones", zoneCount, "", 0, scope), Stat("Total area", facts.ZoneAreaKm2, "km²", 2) };
        foreach (var (k, v) in zoneArea.OrderByDescending(x => x.Value)) zones.Add(Stat(ZoneTitles.GetValueOrDefault(k) ?? k, v, "km²", 2));
        var places = new List<DatasetStat> { Stat("Place names", placeCount, "", 0, h == null ? null : "Inside the model area only.") };
        foreach (var (k, v) in kinds.OrderByDescending(x => x.Value)) places.Add(Stat(PlaceTitles.GetValueOrDefault(k) ?? $"{char.ToUpperInvariant(k[0])}{k[1..]}", v, ""));
        return new ContextStatsResult { Facts = facts, Roads = roads, FireTrails = fireTrails, Homes = homesStats, Zones = zones, Places = places };
    }

    // ---- Fuel moisture at the start

    /// <summary>Litter moisture (%) of the first snapshot.</summary>
    public static StatsResult<MoistureFacts> MoistureStats(float[] moisture)
    {
        var h = new Hist(0, 0.25, 480);
        int u6 = 0, o20 = 0;
        int n = moisture.Length;
        for (int k = 0; k < n; k++)
        {
            double m = moisture[k];
            h.Add(m);
            if (m < 6) u6++;
            if (m > 20) o20++;
        }
        var facts = new MoistureFacts { Min = h.Min, Median = h.Quantile(0.5), Max = h.Max, Mean = h.Mean, ShareUnder6 = (double)u6 / n, ShareOver20 = (double)o20 / n };
        var stats = new List<DatasetStat>
        {
            TextStat("Litter moisture range at the start", $"{Num(facts.Min, 1)} to {Num(facts.Max, 1)} %"),
            Stat("Litter moisture, median", facts.Median, "%", 1),
            ShareStat("Cells drier than 6 % (embers catch easily)", facts.ShareUnder6),
            ShareStat("Cells wetter than 20 % (fire struggles)", facts.ShareOver20),
        };
        return new StatsResult<MoistureFacts> { Stats = stats, Facts = facts };
    }
}
