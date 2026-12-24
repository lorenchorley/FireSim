// src/fire/models/fbi.ts: the fire behaviour index and the danger ratings.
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
    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTablesFbitg => throw new NotImplementedException();
    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTablesPyroxl2024 => throw new NotImplementedException();
    public static IReadOnlyDictionary<FbiTableId, FbiTable> FbiTables(FbiTablesVariant variant) => throw new NotImplementedException();
    public static double FbiFromMetric(double metric, FbiTable table) => throw new NotImplementedException();
    /// <summary>A null <paramref name="family"/> is <c>familyOf(type, fuelClass)</c>.</summary>
    public static FbiTableId? FbiTableFor(FuelType type, int? fuelClass = null, FuelFamily? family = null) => throw new NotImplementedException();
    public static FireDangerRatingName RatingFromFbi(double fbi) => throw new NotImplementedException();
    public static (FireDangerRatingName Rating, string Colour, string? Border) FireDangerRating(double fbi) => throw new NotImplementedException();
    public static AfdrsFbiResult AfdrsFbi(FuelType fuelType, WeatherHour w, double lonDeg, double df, double kbdi, AfdrsFbiOptions? opts = null) => throw new NotImplementedException();
}
