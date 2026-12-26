// The civil time of New South Wales (CivilTime). The expected values are those of Node 22 (Intl, IANA data).
using System.Globalization;
using Fs.Solver.Core;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class CivilTimeTests
{
    private static double Ms(string utc) => DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    /// <summary>
    /// What:  the last second before each unusual change of the clock, and the change itself, have the offsets of the IANA data.
    /// Why:   the time zone of Windows is one hour off in these years, so times on cards and days of data would be wrong there.
    /// ELI18: The clock in Sydney changes two times each year. In some years the day was different. The program knows these days.
    /// </summary>
    [TestMethod]
    [TestCategory("Core")]
    [DataRow("1916-12-31T16:00:00Z", 600, 660, DisplayName = "the first summer time")]
    [DataRow("1942-03-28T16:00:00Z", 660, 600, DisplayName = "the war")]
    [DataRow("1972-02-26T16:00:00Z", 660, 600, DisplayName = "end in February")]
    [DataRow("1982-04-03T16:00:00Z", 660, 600, DisplayName = "late end in 1982")]
    [DataRow("1995-03-04T16:00:00Z", 660, 600, DisplayName = "last end on the first Sunday of March")]
    [DataRow("2000-08-26T16:00:00Z", 600, 660, DisplayName = "early start for the Olympic Games")]
    [DataRow("2006-04-01T16:00:00Z", 660, 600, DisplayName = "late end for the Commonwealth Games")]
    [DataRow("2007-10-27T16:00:00Z", 600, 660, DisplayName = "last start of the old rule")]
    [DataRow("2008-04-05T16:00:00Z", 660, 600, DisplayName = "first end of the rule of today")]
    [DataRow("2026-10-03T16:00:00Z", 600, 660, DisplayName = "start in 2026")]
    [DataRow("2029-03-31T16:00:00Z", 660, 600, DisplayName = "a first Sunday that is 1 April")]
    public void OffsetMinutes_ChangeOfTheClock_IsThatOfTheIanaData(string change, int before, int after)
    {
        // Arrange
        var ms = Ms(change);

        // Act
        var offsets = (CivilTime.OffsetMinutes(ms - 1000), CivilTime.OffsetMinutes(ms));

        // Assert
        Assert.AreEqual(((double?)before, (double?)after), offsets);
    }

    /// <summary>
    /// What:  the day of a data set, 13:30 UTC in September 2000, is the next day in Sydney.
    /// Why:   with the winter offset the day would be one day early.
    /// ELI18: It is evening in the UTC day. In Sydney it is after midnight, so the date is one day later.
    /// </summary>
    [TestMethod]
    [TestCategory("Core")]
    public void LocalDay_SpringOf2000_UsesTheEarlySummerTime()
    {
        // Arrange
        var ms = Ms("2000-09-15T13:30:00Z");

        // Act
        var day = Datasets.LocalDay(ms);

        // Assert
        Assert.AreEqual("2000-09-16", day);
    }
}
