// src/fire/models/fbi.ts: the fire behaviour index and the danger ratings.
using System.Globalization;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Fire.Models;

public enum FbiTableId
{
    [Wire("forest")] Forest,
    [Wire("grass")] Grass,
    [Wire("shrub")] Shrub,
    [Wire("savanna")] Savanna,
}

public enum FbiMetric
{
    [Wire("intensity")] Intensity,
    [Wire("ros")] Ros,
}

public sealed class FbiTable
{
    public required double[] Breakpoints { get; init; }
    public required double[] Levels { get; init; }
    public required FbiMetric Metric { get; init; }
}

public enum FireDangerRatingName
{
    [Wire("No rating")] NoRating,
    [Wire("Moderate")] Moderate,
    [Wire("High")] High,
    [Wire("Extreme")] Extreme,
    [Wire("Catastrophic")] Catastrophic,
}

public sealed class AfdrsFbiOptions
{
    public int? FuelClass { get; set; }
    public double? Curing { get; set; }
    public double? Rain48 { get; set; }
    public double? HoursSinceRain { get; set; }
    public FbiTablesVariant? FbiTables { get; set; }
    public double? Moisture { get; set; }
}

public sealed class AfdrsFbiResult
{
    public required double Fbi { get; set; }
    public required string Rating { get; set; }
    public required double Intensity { get; set; }
    public required double Ros { get; set; }
    public required double Moisture { get; set; }
    public required double FuelAvailability { get; set; }
    public required double FlameHeight { get; set; }
    public required string Model { get; set; }
    public FbiTableId? Table { get; set; }
    public required double FbiVariant { get; set; }
    public required bool RatingDiffers { get; set; }
}

public static class Fbi
{
    static readonly double[] Six = [0, 6, 12, 24, 50, 100];

    /// <summary>FBI-TG v1.0 (2022, published) tables.</summary>
    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTablesFbitg { get; } = new Dictionary<FbiTableId, FbiTable>
    {
        [FbiTableId.Forest] = new() { Breakpoints = [0, 100, 750, 4000, 10000, 30000], Levels = Six, Metric = FbiMetric.Intensity },
        [FbiTableId.Grass] = new() { Breakpoints = [0, 50, 2000, 9000, 17500, 25000], Levels = Six, Metric = FbiMetric.Intensity },
        [FbiTableId.Shrub] = new() { Breakpoints = [0, 50, 500, 4000, 20000, 40000], Levels = Six, Metric = FbiMetric.Intensity },
        [FbiTableId.Savanna] = new() { Breakpoints = [0, 100, 4000, 17500, 25000], Levels = [0, 6, 12, 50, 100], Metric = FbiMetric.Intensity },
    };

    /// <summary>PyroXL 2024 variant (data behind a switch).</summary>
    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTablesPyroxl2024 { get; } = new Dictionary<FbiTableId, FbiTable>
    {
        [FbiTableId.Forest] = FbiTablesFbitg[FbiTableId.Forest],
        [FbiTableId.Grass] = new() { Breakpoints = [0, 100, 3000, 9000, 17500, 25000], Levels = Six, Metric = FbiMetric.Intensity },
        [FbiTableId.Shrub] = new() { Breakpoints = [0, 1250, 2300, 3800, 7000, 14000], Levels = Six, Metric = FbiMetric.Ros },
        [FbiTableId.Savanna] = new() { Breakpoints = [0, 100, 3000, 9000, 17500, 25000], Levels = Six, Metric = FbiMetric.Intensity },
    };

    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTables(FbiTablesVariant variant) =>
        variant == FbiTablesVariant.Pyroxl2024 ? FbiTablesPyroxl2024 : FbiTablesFbitg;

    public static double FbiFromMetric(double metric, FbiTable table)
    {
        if (!(metric > 0)) return 0;
        double[] bp = table.Breakpoints;
        double[] lv = table.Levels;
        int n = bp.Length - 1;
        if (metric >= bp[n]) return Math.Floor(lv[n] + ((FireModelParams.Fbi.TopFbi - lv[n]) * (metric - bp[n])) / (FireModelParams.Fbi.TopMetric - bp[n]));
        for (int i = 1; i <= n; i++)
        {
            if (metric < bp[i]) return Math.Floor(lv[i - 1] + ((lv[i] - lv[i - 1]) * (metric - bp[i - 1])) / (bp[i] - bp[i - 1]));
        }
        return 0;
    }

    /// <summary>A null <paramref name="family"/> is <c>familyOf(type, fuelClass)</c>.</summary>
    public static FbiTableId? FbiTableFor(FuelType type, int? fuelClass = null, FuelFamily? family = null)
    {
        switch (family ?? FuelRef.FamilyOf(type, fuelClass))
        {
            case FuelFamily.Vesta2:
            case FuelFamily.Pine:
                return FbiTableId.Forest;
            case FuelFamily.Heath:
                return FbiTableId.Shrub;
            case FuelFamily.Grass:
                if (type == FuelType.GrassyWoodland || type == FuelType.Urban || fuelClass == 35 || fuelClass == 48) return FbiTableId.Savanna;
                return FbiTableId.Grass;
            default:
                return null;
        }
    }

    /// <summary>AFDRS rating of an FBI.</summary>
    public static FireDangerRatingName RatingFromFbi(double fbi)
    {
        if (fbi >= 100) return FireDangerRatingName.Catastrophic;
        if (fbi >= 50) return FireDangerRatingName.Extreme;
        if (fbi >= 24) return FireDangerRatingName.High;
        if (fbi >= 12) return FireDangerRatingName.Moderate;
        return FireDangerRatingName.NoRating;
    }

    // Approximate AFDRS palette.
    static string RatingColour(FireDangerRatingName rating) => rating switch
    {
        FireDangerRatingName.Moderate => "#64bf30",
        FireDangerRatingName.High => "#ffd200",
        FireDangerRatingName.Extreme => "#f78100",
        FireDangerRatingName.Catastrophic => "#c8102e",
        _ => "#ffffff",
    };

    /// <summary>Rating and colour of an FBI. "No rating" has a border.</summary>
    public static (FireDangerRatingName Rating, string Colour, string? Border) FireDangerRating(double fbi)
    {
        FireDangerRatingName rating = RatingFromFbi(fbi);
        return (rating, RatingColour(rating), rating == FireDangerRatingName.NoRating ? "#e0e0e0" : null);
    }

    // The TypeScript module-level PINE_SCRATCH; one per thread.
    [ThreadStatic] static PineOut? pineScratch;

    /// <summary>
    /// AFDRS-parity FBI and rating for a fuel type and one weather hour.
    /// <paramref name="lonDeg"/> gives local mean solar time; <paramref name="df"/> drought factor; <paramref name="kbdi"/> Keetch-Byram index.
    /// </summary>
    public static AfdrsFbiResult AfdrsFbi(FuelType fuelType, WeatherHour w, double lonDeg, double df, double kbdi, AfdrsFbiOptions? opts = null)
    {
        opts ??= new AfdrsFbiOptions();
        int? cls = opts.FuelClass;
        FuelFamily family = FuelRef.FamilyOf(fuelType, cls);
        MoistureFamily mf = FuelRef.MoistureFamilyOf(fuelType, cls);
        ModelFuelRow row = FuelRef.FuelRow(fuelType);
        double lmst = Physics.LmstHour(w.Time, lonDeg);
        int month = int.Parse(Physics.LocalDate(w.Time).AsSpan(5, 2), CultureInfo.InvariantCulture);
        double cloudFrac = (w.CloudCover ?? 0) / 100;
        double m = opts.Moisture ?? Models.AfdrsMoisture.AfdrsMoistureFor(mf, w.Temperature, w.RelativeHumidity, lmst, month, cloudFrac, opts.Rain48 ?? 0, opts.HoursSinceRain ?? 48);
        double u10 = 3.6 * w.WindSpeed10;
        FbiTableId? tableId = FbiTableFor(fuelType, cls, family);
        var tables = FbiTables(opts.FbiTables ?? FireModelOptions.GetFireModelOptions().FbiTables);
        double ros = 0;
        double intensity = 0;
        double fh = 0;
        double fa = 1;
        string model = "none";
        switch (family)
        {
            case FuelFamily.Vesta2:
                {
                    fa = Common.FuelAvailabilityAfdrs(df, mf == MoistureFamily.WetForest, kbdi, row.Wrf);
                    ros = Vesta2012.Vesta2012Ros(u10, row.FhsS, row.FhsNs, 100 * row.HNs, m, fa, row.Wrf);
                    fh = Common.FlameHeightVesta(ros, row.HEl);
                    double wf = fa * (Math.Min(row.S, 10) + row.Ns);
                    if (fh > 1) wf += fa * row.El;
                    if (fh > 0.66 * row.HO) wf += 0.5 * fa * row.Canopy;
                    intensity = Common.Byram * wf * ros;
                    model = "Vesta 2012 (AFDRS forest)";
                    break;
                }
            case FuelFamily.Pine:
                {
                    fa = Availability.FuelAvailabilityWet(df, kbdi, row.Wrf);
                    PineOut scratch = pineScratch ??= Pine.CreatePineOut();
                    Pine.PineCore(u10, m, fa, row.S, row.Ns, row.El, row.Canopy, VestaMk2.UnderstoreyHeight(row.FhsEl, row.HEl), row.HEl, row.HO, row.Wrf, df, false, scratch);
                    ros = scratch.Ros;
                    intensity = scratch.Intensity;
                    fh = scratch.FlameHeight;
                    model = "AFDRS pine";
                    break;
                }
            case FuelFamily.Grass:
                {
                    ModelClassOverrides? ov = FuelRef.ClassOverrides(cls);
                    GrassState state = ov?.GrassState ?? row.GrassState ?? Grass.GrassStateFromLoad(row.S + row.Ns);
                    double curing = Math.Max(0, Math.Min(100, (opts.Curing ?? FireModelParams.Afdrs.DefaultCuring) + (ov?.CuringOffset ?? 0)));
                    ros = Grass.GrassRos(u10, m, curing, state, FuelRef.GrassWafFor(fuelType, row.Cover), FireModelParams.Afdrs.EatenOutFbitg);
                    double l = row.S + row.Ns;
                    intensity = Common.Byram * Math.Min(6, Math.Max(1, l)) * ros;
                    fh = Common.FlameHeightGrass(ros, state == GrassState.Natural);
                    model = "CSIRO grassland (AFDRS)";
                    break;
                }
            case FuelFamily.Heath:
                {
                    ros = Heath.HeathRefitRos(u10, m, row.HEl, Heath.HeathWaf(false));
                    intensity = Common.Byram * (row.S + row.Ns + row.El) * ros;
                    fh = Common.FlameHeightShrub(intensity);
                    model = "AFDRS heath (2024)";
                    break;
                }
            default:
                break;
        }
        FbiTablesVariant variant = opts.FbiTables ?? FireModelOptions.GetFireModelOptions().FbiTables;
        var other = FbiTables(variant == FbiTablesVariant.Pyroxl2024 ? FbiTablesVariant.Fbitg : FbiTablesVariant.Pyroxl2024);
        double FbiOn(IReadOnlyDictionary<FbiTableId, FbiTable> t) =>
            tableId is { } id ? FbiFromMetric(t[id].Metric == FbiMetric.Ros ? ros : intensity, t[id]) : 0;
        double fbi = FbiOn(tables);
        double fbiVariant = FbiOn(other);
        FireDangerRatingName rating = RatingFromFbi(fbi);
        return new AfdrsFbiResult
        {
            Fbi = fbi, Rating = Wire<FireDangerRatingName>.Name(rating), Intensity = intensity, Ros = ros, Moisture = m, FuelAvailability = fa, FlameHeight = fh, Model = model,
            Table = tableId, FbiVariant = fbiVariant, RatingDiffers = RatingFromFbi(fbiVariant) != rating,
        };
    }
}
