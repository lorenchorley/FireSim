// The series of typed or belt-kit weather: the "weather series" cases of src/ui/logic.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class WeatherSeriesTests
{
    private static readonly double Start = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static WeatherSeries WithChange() => WeatherSeriesHelpers.ManualSeries(
        new ManualWeatherInput(new LatLon { Lat = -33.7, Lon = 150.3 }, Start, 6, 33, 15, 36, 315)
        {
            DroughtFactor = 9,
            Change = new ManualChange(Start + 3 * 3600_000, 45, 225, 24, 45),
        });

    /// <summary>
    /// What:  the entered values hold until the change, then the new wind and humidity apply.
    /// Why:   the fire would get another weather than the one typed.
    /// ELI18: The typed weather stays, and the wind change arrives at its time.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(1, 315, 10, 33, 15)]
    [DataRow(4, 225, 12.5, 24, 45)]
    public void ManualSeries_WithChange_HoldsThenChanges(int hour, double direction, double speed, double temperature, double humidity)
    {
        // Arrange
        var series = WithChange();

        // Act
        var w = WeatherSeriesHelpers.WeatherAt(series, Start + hour * 3600_000);

        // Assert
        Assert.AreEqual(direction, w.WindDir10, 1e-6);
        Assert.AreEqual(speed, w.WindSpeed10, 1e-6);
        Assert.AreEqual(temperature, w.Temperature, 1e-6);
        Assert.AreEqual(humidity, w.RelativeHumidity, 1e-6);
    }

    /// <summary>
    /// What:  a manual series is marked manual, keeps the drought factor and shows one wind change.
    /// Why:   the timeline would miss the change, or the danger rating its drought input.
    /// ELI18: The series remembers what the person typed.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ManualSeries_WithChange_KeepsKindDroughtAndOneChange()
    {
        // Arrange and nothing else.

        // Act
        var series = WithChange();

        // Assert
        Assert.AreEqual((WeatherSourceKind.Manual, 9.0), (series.Kind, series.DroughtFactor));
        Assert.HasCount(1, WeatherCalc.DetectWindChanges(series.Hours));
    }

    /// <summary>
    /// What:  the wind direction between two records is taken as a vector, across north.
    /// Why:   halfway between 350° and 10° would read as 180°, the opposite wind.
    /// ELI18: A wind near north stays near north.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void WeatherAt_DirectionsAroundNorth_StaysNearNorth()
    {
        // Arrange
        var series = WeatherSeriesHelpers.ManualSeries(new ManualWeatherInput(new LatLon { Lat = 0, Lon = 0 }, Start, 2, 20, 50, 20, 350));
        series.Hours[2].WindDir10 = 10;

        // Act
        var mid = WeatherSeriesHelpers.WeatherAt(series, (series.Hours[1].Time + series.Hours[2].Time) / 2);

        // Assert
        Assert.IsTrue(mid.WindDir10 is < 5 or > 355, $"{mid.WindDir10}");
    }
}
