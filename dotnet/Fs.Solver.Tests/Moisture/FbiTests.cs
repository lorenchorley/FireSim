// The Fire Behaviour Index, carried over from src/fire/models/fbi.test.ts. The parity path calls lane P3.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class FbiTests
{
    const double Lon = 150.3;

    static WeatherHour Hour(double lmst, double t, double td, double wind) => new()
    {
        Time = DateTimeOffset.Parse("2026-12-20T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds() + (lmst - Lon / 15) * 3.6e6,
        Temperature = t, RelativeHumidity = Physics.RhFromTd(t, td), DewPoint = td, WindSpeed10 = wind, WindDir10 = 315, CloudCover = 0,
    };

    /// <summary>
    /// What:  the index of the forest table at seven intensities.
    /// Why:   the index is the number on the official fire danger sign.
    /// ELI18: A stronger fire gives a larger number.
    /// </summary>
    [TestMethod]
    [DataRow(5000, 28)]
    [DataRow(99, 5)]
    [DataRow(100, 6)]
    [DataRow(15000, 62)]
    [DataRow(30000, 100)]
    [DataRow(40000, 116)]
    [DataRow(90000, 200)]
    [DataRow(150000, 300)]
    [DataRow(0, 0)]
    [TestCategory("FireModels")]
    public void FbiFromMetric_ForestTable_GivesTheIndexOfTheSpec(double intensity, double expected)
    {
        // Arrange
        // Act
        double got = Fbi.FbiFromMetric(intensity, Fbi.FbiTablesFbitg[FbiTableId.Forest]);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the index of the grass, shrub and savanna tables, and of the 2024 grass variant.
    /// Why:   each vegetation has its own table.
    /// ELI18: Grass, shrubs and woodland each have their own scale.
    /// </summary>
    [TestMethod]
    [DataRow(FbiTableId.Grass, false, 2500, 12)]
    [DataRow(FbiTableId.Grass, false, 25000, 100)]
    [DataRow(FbiTableId.Grass, false, -5, 0)]
    [DataRow(FbiTableId.Shrub, false, 3000, 20)]
    [DataRow(FbiTableId.Savanna, false, 2000, 8)]
    [DataRow(FbiTableId.Savanna, false, 10000, 28)]
    [DataRow(FbiTableId.Savanna, false, 20000, 66)]
    [DataRow(FbiTableId.Grass, true, 2500, 10)]
    [TestCategory("FireModels")]
    public void FbiFromMetric_OtherTables_GiveTheIndexOfTheSpec(FbiTableId table, bool variant2024, double metric, double expected)
    {
        // Arrange
        var tables = variant2024 ? Fbi.FbiTablesPyroxl2024 : Fbi.FbiTablesFbitg;

        // Act
        double got = Fbi.FbiFromMetric(metric, tables[table]);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the shrub table of the 2024 variant reads the rate of spread.
    /// Why:   reading the intensity with this table would give a wrong index.
    /// ELI18: One table uses the speed of the fire, not its power.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FbiTablesPyroxl2024_Shrub_UsesTheRateOfSpread()
    {
        // Arrange
        var table = Fbi.FbiTablesPyroxl2024[FbiTableId.Shrub];

        // Act
        FbiMetric got = table.Metric;

        // Assert
        Assert.AreEqual(FbiMetric.Ros, got);
    }

    /// <summary>
    /// What:  the index never goes down when the metric goes up, in every table.
    /// Why:   a wrong breakpoint would show less danger for a stronger fire.
    /// ELI18: A stronger fire never gives a smaller number.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FbiFromMetric_RisingMetric_NeverDecreasesInAnyTable()
    {
        // Arrange
        var tables = Fbi.FbiTablesFbitg.Values.Concat(Fbi.FbiTablesPyroxl2024.Values);
        int drops = 0;

        // Act
        foreach (FbiTable table in tables)
        {
            double previous = 0;
            for (int m = 0; m < 120000; m += 37)
            {
                double f = Fbi.FbiFromMetric(m, table);
                if (f < previous) drops++;
                previous = f;
            }
        }

        // Assert
        Assert.AreEqual(0, drops);
    }

    /// <summary>
    /// What:  the rating name at the limits of the index.
    /// Why:   the name is what the public reads.
    /// ELI18: Each range of numbers has one word.
    /// </summary>
    [TestMethod]
    [DataRow(0, FireDangerRatingName.NoRating)]
    [DataRow(11, FireDangerRatingName.NoRating)]
    [DataRow(12, FireDangerRatingName.Moderate)]
    [DataRow(23, FireDangerRatingName.Moderate)]
    [DataRow(24, FireDangerRatingName.High)]
    [DataRow(49, FireDangerRatingName.High)]
    [DataRow(50, FireDangerRatingName.Extreme)]
    [DataRow(99, FireDangerRatingName.Extreme)]
    [DataRow(100, FireDangerRatingName.Catastrophic)]
    [DataRow(250, FireDangerRatingName.Catastrophic)]
    [TestCategory("FireModels")]
    public void RatingFromFbi_Limits_GiveTheAfdrsName(double fbi, FireDangerRatingName expected)
    {
        // Arrange
        // Act
        FireDangerRatingName got = Fbi.RatingFromFbi(fbi);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the colour and border of a rating.
    /// Why:   the white "No rating" needs a border to be visible.
    /// ELI18: Each word has one colour.
    /// </summary>
    [TestMethod]
    [DataRow(5, "#ffffff", "#e0e0e0")]
    [DataRow(60, "#f78100", null)]
    [TestCategory("FireModels")]
    public void FireDangerRating_Index_GivesTheColour(double fbi, string colour, string? border)
    {
        // Arrange
        // Act
        var got = Fbi.FireDangerRating(fbi);

        // Assert
        Assert.AreEqual(colour, got.Colour);
        Assert.AreEqual(border, got.Border);
    }

    /// <summary>
    /// What:  which table each fuel type and class uses.
    /// Why:   a wrong table gives a wrong rating for one vegetation.
    /// ELI18: Each fuel uses one scale.
    /// </summary>
    [TestMethod]
    [DataRow(FuelType.DryForestShrubby, null, FbiTableId.Forest)]
    [DataRow(FuelType.PinePlantation, null, FbiTableId.Forest)]
    [DataRow(FuelType.Grassland, null, FbiTableId.Grass)]
    [DataRow(FuelType.GrassyWoodland, null, FbiTableId.Savanna)]
    [DataRow(FuelType.Urban, null, FbiTableId.Savanna)]
    [DataRow(FuelType.AlpineHeathGrass, 35, FbiTableId.Savanna)]
    [DataRow(FuelType.Grassland, 48, FbiTableId.Savanna)]
    [DataRow(FuelType.AlpineHeathGrass, 39, FbiTableId.Grass)]
    [DataRow(FuelType.AlpineHeathGrass, null, FbiTableId.Shrub)]
    [DataRow(FuelType.Heath, null, FbiTableId.Shrub)]
    [DataRow(FuelType.NonFuel, null, null)]
    [TestCategory("FireModels")]
    public void FbiTableFor_FuelAndClass_SelectsTheTable(FuelType type, int? fuelClass, FbiTableId? expected)
    {
        // Arrange
        // Act
        FbiTableId? got = Fbi.FbiTableFor(type, fuelClass);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the parity index of a dry forest for four weather hours.
    /// Why:   these are the reference days of the specification.
    /// ELI18: For four known days, the app gives the known fire danger number.
    /// </summary>
    [TestMethod]
    [DataRow(15, 36, 2, 11, 9, 75)]
    [DataRow(15, 42, -3, 15, 10, 109)]
    [DataRow(15, 20, 7.7, 4, 6, 12)]
    [DataRow(21, 21, 6, 2, 7, 7)]
    [TestCategory("FireModels")]
    public void AfdrsFbi_DryForestReferenceHours_GiveTheIndex(double lmst, double t, double td, double wind, double df, double expected)
    {
        // Arrange
        WeatherHour w = Hour(lmst, t, td, wind);

        // Act
        var got = Fbi.AfdrsFbi(FuelType.DryForestShrubby, w, Lon, df, 50);

        // Assert
        Assert.AreEqual(expected, got.Fbi);
    }

    /// <summary>
    /// What:  the grass, heath, pine and water fuels run their own parity model.
    /// Why:   one missing branch would show no danger for that vegetation.
    /// ELI18: Grass, shrubs and pine each get a number. Water gets zero.
    /// </summary>
    [TestMethod]
    [DataRow(FuelType.Grassland, FbiTableId.Grass, 21, 1000000)]
    [DataRow(FuelType.Heath, FbiTableId.Shrub, 25, 1000000)]
    [DataRow(FuelType.PinePlantation, FbiTableId.Forest, 1, 1000000)]
    [DataRow(FuelType.Water, null, 0, 0)]
    [TestCategory("FireModels")]
    public void AfdrsFbi_EachFamily_RunsItsParityModel(FuelType type, FbiTableId? table, double min, double max)
    {
        // Arrange
        WeatherHour w = Hour(15, 36, 2, 11);

        // Act
        var got = Fbi.AfdrsFbi(type, w, Lon, 9, type == FuelType.PinePlantation ? 150 : 50);

        // Assert
        Assert.AreEqual(table, got.Table);
        Assert.IsGreaterThanOrEqualTo(min, got.Fbi);
        Assert.IsLessThanOrEqualTo(max, got.Fbi);
    }

    /// <summary>
    /// What:  a replaced moisture function changes the index, and null restores the default.
    /// Why:   the explanation module substitutes the moisture; a kept substitute would falsify every later result.
    /// ELI18: A test function can replace the moisture formula. Then the normal formula comes back.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    [DoNotParallelize]
    public void SetAfdrsMoistureProvider_ThenNull_RestoresTheDefault()
    {
        // Arrange
        WeatherHour w = Hour(15, 36, 2, 11);
        double wet, restored;

        // Act
        AfdrsMoisture.SetAfdrsMoistureProvider((_, _, _, _, _, _, _, _) => 30);
        try
        {
            wet = Fbi.AfdrsFbi(FuelType.DryForestShrubby, w, Lon, 9, 50).Fbi;
        }
        finally
        {
            AfdrsMoisture.SetAfdrsMoistureProvider(null);
        }
        restored = Fbi.AfdrsFbi(FuelType.DryForestShrubby, w, Lon, 9, 50).Fbi;

        // Assert
        Assert.AreEqual(0, wet);
        Assert.AreEqual(75, restored);
    }
}
