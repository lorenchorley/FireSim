// What a place is (NSW or not, which bundled site has data for it) and the Paste button's clipboard read:
// src/ui/location.test.ts.
namespace Fs.App.Tests;

[TestClass]
public sealed class LocationTests
{
    private static LatLon At(double lat, double lon) => new() { Lat = lat, Lon = lon };

    private sealed class Clipboard(Func<Task<ClipboardRead>> read) : IClipboardReader
    {
        public Task<bool> CopyText(string text) => Task.FromResult(true);

        public Task<ClipboardRead> ReadText() => read();
    }

    private sealed class WriteOnlyClipboard : IClipboard
    {
        public Task<bool> CopyText(string text) => Task.FromResult(true);
    }

    /// <summary>
    /// What:  a place says whether it is in NSW and which bundled site holds it well inside.
    /// Why:   the screen would offer offline data for a place that has none, or hide that it has some.
    /// ELI18: The program knows if a point is near one of its stored areas.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(-33.5447, 150.4097, true, "tomah")]
    [DataRow(-33.715, 150.285, true, "katoomba")]
    [DataRow(-31.95, 141.5, true, null)]
    [DataRow(-37.81, 144.96, false, null)]
    public void DescribePlace_Position_SaysNswAndNearSite(double lat, double lon, bool inNsw, string? site)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var d = Location.DescribePlace(At(lat, lon));

        // Assert
        Assert.AreEqual((inNsw, site), (d.InNsw, d.NearDemo?.Id));
    }

    /// <summary>
    /// What:  a latitude typed without its minus sign is spotted.
    /// Why:   the person would be told "outside NSW" with no help to correct it.
    /// ELI18: The program asks about a missing minus sign only when the sign makes sense.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(33.5447, 150.4097, true)]
    [DataRow(40.7, -74, false)]
    [DataRow(-33.5447, 150.4097, false)]
    public void DescribePlace_NorthernLatitude_HintsSouth(double lat, double lon, bool hint)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var d = Location.DescribePlace(At(lat, lon));

        // Assert
        Assert.AreEqual(hint, d.SouthHint);
    }

    /// <summary>
    /// What:  a GPS fix says NSW, the near site and that more than 50 m of accuracy is poor.
    /// Why:   a rough fix in a gorge would pass for a good one.
    /// ELI18: The program warns when the phone does not know the position well.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(80, true)]
    [DataRow(10, false)]
    public void DescribeFix_Accuracy_SaysPoorAbove50Metres(double accuracy, bool poor)
    {
        // Arrange
        var katoomba = At(-33.715, 150.285);

        // Act
        var d = Location.DescribeFix(katoomba, accuracy);

        // Assert
        Assert.AreEqual((true, poor, "katoomba"), (d.InNsw, d.Poor, d.NearDemo?.Id));
    }

    /// <summary>
    /// What:  clipboard text is returned, and an empty clipboard is said to be empty.
    /// Why:   the Paste button would put nothing in the box without a word.
    /// ELI18: The Paste button gives the text, or says that there is no text.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, "https://maps.app.goo.gl/AbCdEf123", true, "")]
    [DataRow(true, "  ", false, "empty")]
    [DataRow(true, null, false, "empty")]
    [DataRow(false, null, false, "blocked")]
    public void FromClipboard_Answer_GivesTextOrReason(bool allowed, string? text, bool ok, string reason)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var r = Location.FromClipboard(allowed, text);

        // Assert
        Assert.AreEqual((ok, ok ? text : "", reason), (r.Ok, r.Text, r.Reason));
    }

    /// <summary>
    /// What:  a refused clipboard, or a device with no clipboard read, says to touch and hold the box.
    /// Why:   the button would fail in silence on phones that refuse the read.
    /// ELI18: When the phone says no, the program says how to paste by hand.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("throws")]
    [DataRow("no read")]
    public async Task ReadClipboardText_Refused_SaysTouchAndHold(string kind)
    {
        // Arrange
        IClipboard clipboard = kind == "throws" ? new Clipboard(() => throw new InvalidOperationException("Read permission denied.")) : new WriteOnlyClipboard();

        // Act
        var r = await Location.ReadClipboardText(clipboard);

        // Assert
        Assert.AreEqual((false, "blocked"), (r.Ok, r.Reason));
        Assert.Contains("ouch and hold the box", r.Message);
    }
}
