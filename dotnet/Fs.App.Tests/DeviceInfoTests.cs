// From src/ui/deviceInfo.test.ts: what the browser's answers mean. The reading of the browser (stubbed in the TypeScript
// tests) is wwwroot/js/device.js, which these tests do not reach.
namespace Fs.App.Tests;

[TestClass]
public sealed class DeviceInfoTests
{
    private const string UaReduced = "Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36";
    private const string UaWebview = "Mozilla/5.0 (Linux; Android 13; Pixel 7 Build/TQ3A.230901.001; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/120.0.6099.144 Mobile Safari/537.36";
    private const string UaSamsung = "Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/121.0.6167.101 Mobile Safari/537.36";
    private const string UaDesktop = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly HighHints Hints = new("Pixel 7", "13.0.0", "arm", "64", ["Android WebView 120.0.6099.144", "Chromium 120.0.6099.144"]);

    /// What:  the model, Android version, Chromium version and WebView mark read from four kinds of user agent.
    /// Why:   the statistics screen would name a wrong phone, or a placeholder as a model.
    /// ELI18: The app reads the phone name from the text the browser gives. A hidden name stays hidden.
    [TestMethod]
    [TestCategory("Device")]
    [DataRow(UaWebview, "Pixel 7", "13", "120.0.6099.144", true, false)]
    [DataRow(UaSamsung, "SM-S918B", "14", "121.0.6167.101", false, false)]
    [DataRow(UaReduced, null, null, "120", false, true)]
    [DataRow("", null, null, null, false, false)]
    public void ParseUserAgent_Text_ReadsOnlyWhatIsSaid(string ua, string? model, string? android, string? chromium, bool webview, bool reduced)
    {
        // Arrange

        // Act
        var facts = DeviceInfo.ParseUserAgent(ua);

        // Assert
        Assert.AreEqual(new UaFacts(model, android, chromium, webview, reduced), facts);
    }

    /// What:  the API level of each Android release, and no level for an unknown one.
    /// Why:   a wrong level would mislead a bug report.
    /// ELI18: Each Android version has a number. The app finds it.
    [TestMethod]
    [TestCategory("Device")]
    [DataRow("8", 26)]
    [DataRow("8.1", 27)]
    [DataRow("9", 28)]
    [DataRow("10", 29)]
    [DataRow("11", 30)]
    [DataRow("12", 31)]
    [DataRow("12.1", 32)]
    [DataRow("13", 33)]
    [DataRow("16", 36)]
    [DataRow(null, null)]
    [DataRow("x", null)]
    [DataRow("99", null)]
    public void ApiLevelOf_Release_GivesTheLevel(string? version, int? level)
    {
        // Arrange

        // Act
        var found = DeviceInfo.ApiLevelOf(version);

        // Assert
        Assert.AreEqual(level, found);
    }

    /// What:  the maker of the model names the list knows, and none for others.
    /// Why:   a guessed maker would be shown as a fact.
    /// ELI18: The app names the maker only when it knows the model name.
    [TestMethod]
    [TestCategory("Device")]
    [DataRow("Pixel 7", "Google")]
    [DataRow("SM-S918B", "Samsung")]
    [DataRow("Redmi Note 12", "Xiaomi")]
    [DataRow("moto g(60)", "Motorola")]
    [DataRow("K2000", null)]
    [DataRow(null, null)]
    public void MakerOf_Model_NamesOnlyKnownMakers(string? model, string? maker)
    {
        // Arrange

        // Act
        var found = DeviceInfo.MakerOf(model);

        // Assert
        Assert.AreEqual(maker, found);
    }

    /// What:  with a reduced user agent, the Client Hints give the phone, the Android version and the full WebView version.
    /// Why:   the screen would say "hidden" for facts the phone does give.
    /// ELI18: When the first text hides the name, the app asks in a second way.
    [TestMethod]
    [TestCategory("Device")]
    public void PhoneIdentity_ReducedAgentWithHints_UsesTheHints()
    {
        // Arrange
        var now = DeviceInfo.Now(new DeviceRawNow { UserAgent = UaReduced, HintsPresent = true, HintPlatform = "Android" });

        // Act
        var who = DeviceInfo.PhoneIdentity(now, new DeviceLater { Hints = Hints });

        // Assert
        Assert.AreEqual(new PhoneIdentity("Pixel 7", "Google", "client hints", "13", 33, "client hints", "120.0.6099.144", true), who);
    }

    /// What:  with a reduced user agent and no hints, the model and version are "hidden".
    /// Why:   a placeholder ("K", "10") would be shown as the phone.
    /// ELI18: If the phone does not tell, the app says that the value is hidden.
    [TestMethod]
    [TestCategory("Device")]
    public void PhoneIdentity_ReducedAgentNoHints_SaysHidden()
    {
        // Arrange
        var now = DeviceInfo.Now(new DeviceRawNow { UserAgent = UaReduced });

        // Act
        var who = DeviceInfo.PhoneIdentity(now, null);

        // Assert
        Assert.AreEqual(new PhoneIdentity(null, null, "hidden", null, null, "hidden", "120", false), who);
    }

    /// What:  a desktop platform version in the hints is not read as an Android version.
    /// Why:   a computer would be reported as an Android phone.
    /// ELI18: The version of a computer system is not an Android version.
    [TestMethod]
    [TestCategory("Device")]
    public void PhoneIdentity_DesktopHints_GiveNoAndroidVersion()
    {
        // Arrange
        var now = DeviceInfo.Now(new DeviceRawNow { UserAgent = UaDesktop, HintPlatform = "Windows" });

        // Act
        var who = DeviceInfo.PhoneIdentity(now, new DeviceLater { Hints = Hints with { Model = null, PlatformVersion = "15.0.0" } });

        // Assert
        Assert.IsNull(who.AndroidVersion);
    }

    /// What:  zero and not-a-number answers of the browser give no value.
    /// Why:   "0 cores" or "NaN GB" would appear on the screen.
    /// ELI18: A useless number is not shown.
    [TestMethod]
    [TestCategory("Device")]
    public void Now_ZeroOrNaN_GivesNoValue()
    {
        // Arrange
        var raw = new DeviceRawNow { Cores = 0, MemoryGb = double.NaN, PixelRatio = 0 };

        // Act
        var now = DeviceInfo.Now(raw);

        // Assert
        Assert.AreEqual((null, null, null), (now.Cores, now.MemoryGb, now.PixelRatio));
    }

    /// What:  the placeholder brand of the Client Hints is left out.
    /// Why:   "Not A Brand 8" would be listed as a browser.
    /// ELI18: The browser adds a false name on purpose. The app removes it.
    [TestMethod]
    [TestCategory("Device")]
    public void Now_PlaceholderBrand_IsLeftOut()
    {
        // Arrange
        var raw = new DeviceRawNow { Brands = [new("Not_A Brand", "8"), new("Android WebView", "120")] };

        // Act
        var now = DeviceInfo.Now(raw);

        // Assert
        CollectionAssert.AreEqual(new[] { "Android WebView 120" }, now.Brands);
    }

    /// What:  a battery answer that is not a number, and a storage answer of zeros, are dropped.
    /// Why:   nonsense numbers would be shown as readings.
    /// ELI18: A wrong answer from the phone is thrown away.
    [TestMethod]
    [TestCategory("Device")]
    public void CleanBatteryAndStorage_Nonsense_GiveNothing()
    {
        // Arrange
        var battery = new RawBattery(double.NaN, false);
        var storage = new RawStorage(0, 0);

        // Act
        var read = (DeviceInfo.CleanBattery(battery), DeviceInfo.CleanStorage(storage));

        // Assert
        Assert.AreEqual(((Battery?)null, (StorageUse?)null), read);
    }

    /// What:  the refresh rate is the median of the frame intervals, so one slow frame does not move it.
    /// Why:   one slow frame would report a wrong screen rate.
    /// ELI18: The app times many frames and takes the middle value.
    [TestMethod]
    [TestCategory("Device")]
    [DataRow(16.7, 16.7, 60.0)]
    [DataRow(16.7, 50.0, 60.0)]
    [DataRow(11.1, 11.1, 90.0)]
    [DataRow(8.33, 8.33, 120.0)]
    public void RefreshHz_FrameTimes_UsesTheMedian(double usual, double fourth, double hz)
    {
        // Arrange
        var times = new double[31];
        for (var i = 1; i < times.Length; i++) times[i] = times[i - 1] + (i % 4 == 0 ? fourth : usual);

        // Act
        var found = DeviceInfo.RefreshHz(times);

        // Assert
        Assert.AreEqual(hz, found);
    }
}
