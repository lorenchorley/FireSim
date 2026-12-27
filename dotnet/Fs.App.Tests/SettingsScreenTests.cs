// The parts of Settings & About that must not be typed in: src/ui/settingsScreen.test.ts.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class SettingsScreenTests
{
    private static Attribution By(string start) => Content.ATTRIBUTIONS.First(a => a.Name.StartsWith(start, StringComparison.Ordinal));

    /// <summary>
    /// What:  every attribution link is a provider or licence page of the record kit, over https with no query.
    /// Why:   a request address, with what it asks, could end on the clipboard of the person.
    /// ELI18: The links in About are the public pages of the sources.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void AttributionLinks_EveryLink_IsAKnownPage()
    {
        // Arrange
        var known = Regex.Matches(Repo.Read("src/scenario/recordKit.ts"), "url: '(https://[^']+)'").Select(m => m.Groups[1].Value).ToHashSet();

        // Act
        var links = Content.ATTRIBUTIONS.SelectMany(SettingsScreenModel.AttributionLinks).Select(l => l.Url).ToList();

        // Assert
        Assert.IsNotEmpty(links);
        Assert.IsEmpty(links.Where(u => !known.Contains(u) || !Regex.IsMatch(u, "^https://[^?#]+$")).ToList());
    }

    /// <summary>
    /// What:  the sources get their own provider page and licence page.
    /// Why:   a source would be credited to another body.
    /// ELI18: Each source has the right two links.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("Open-Meteo", "https://open-meteo.com/", "https://open-meteo.com/en/license")]
    [DataRow("NSW Spatial Services (elevation)", "https://www.spatial.nsw.gov.au/", "https://creativecommons.org/licenses/by/4.0/")]
    [DataRow("SRTM", "https://registry.opendata.aws/terrain-tiles/", "https://github.com/tilezen/joerd/blob/master/docs/attribution.md")]
    public void AttributionLinks_Source_GivesProviderAndLicence(string name, string provider, string licence)
    {
        // Arrange
        var source = By(name);

        // Act
        var links = SettingsScreenModel.AttributionLinks(source).Select(l => l.Url).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { provider, licence }, links);
    }

    /// <summary>
    /// What:  the National Parks source links to the National Parks page first.
    /// Why:   the parks data would be credited to the whole department.
    /// ELI18: The parks source has the parks link.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void AttributionLinks_NationalParks_GivesTheParksPageFirst()
    {
        // Arrange
        var source = By("NSW National Parks");

        // Act
        var links = SettingsScreenModel.AttributionLinks(source);

        // Assert
        Assert.AreEqual("https://www.nationalparks.nsw.gov.au/", links[0].Url);
    }

    /// <summary>
    /// What:  the performance hint names the ember limits of the profiles, the 20 m rule and the 2-D wind.
    /// Why:   the hint would keep old numbers after a change of the profiles.
    /// ELI18: The text about speed shows the numbers that the program really uses.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PerformanceHint_Profiles_NamesTheirNumbers()
    {
        // Arrange
        static string N(PerformanceMode m) => SettingsModel.PerformanceProfileOf(m).MaxEmbers.ToString("#,##0", CultureInfo.InvariantCulture);
        string[] expected = [N(PerformanceMode.Battery), N(PerformanceMode.Quality), "20 m cells for areas up to 6 km", "simple 2-D wind"];

        // Act
        var hint = SettingsScreenModel.PerformanceHint();

        // Assert
        Assert.IsEmpty(expected.Where(e => !hint.Contains(e, StringComparison.Ordinal)).ToList(), hint);
    }

    /// <summary>
    /// What:  the picture quality hint says what each choice does, that the picture lowers itself, and when it applies.
    /// Why:   the person would choose High without knowing the cost.
    /// ELI18: The text explains the picture choices.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("Auto picks from this computer's cores and memory; Detail also asks for High.")]
    [DataRow("High draws more terrain and trees and needs more memory")]
    [DataRow("lowers its resolution by itself if the frame rate stays under 30")]
    [DataRow("Applies to the next model you build.")]
    public void PictureQualityHint_Text_Says(string part)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var hint = SettingsScreenModel.PICTURE_QUALITY_HINT;

        // Assert
        Assert.Contains(part, hint);
    }

    /// <summary>
    /// What:  High, or Auto under Detail, on a phone guessed Low gets a warning with the numbers of the phone.
    /// Why:   the app could close on a weak phone without any warning before.
    /// ELI18: A weak phone gets a warning before it draws the high picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(PictureQuality.High, PerformanceMode.Auto, 4.0, 3.0, "(4 cores, 3 GB)")]
    [DataRow(PictureQuality.High, PerformanceMode.Battery, 2.0, 1.0, "(2 cores, 1 GB)")]
    [DataRow(PictureQuality.Auto, PerformanceMode.Quality, 4.0, 3.0, "(4 cores, 3 GB)")]
    [DataRow(PictureQuality.High, PerformanceMode.Auto, 1.0, 0.5, "(1 core, 0.5 GB)")]
    [DataRow(PictureQuality.High, PerformanceMode.Auto, null, null, "(cores not reported, memory not reported)")]
    public void PictureQualityNote_HighOnALowPhone_Warns(PictureQuality quality, PerformanceMode performance, double? cores, double? memory, string numbers)
    {
        // Arrange
        var phone = new PhoneGuess("low", cores, memory);

        // Act
        var note = SettingsScreenModel.PictureQualityNote(quality, performance, phone);

        // Assert
        Assert.AreEqual($"This phone looks like a Low device {numbers}. High may run slowly or close the app.", note);
    }

    /// <summary>
    /// What:  there is no warning for other picture choices, nor for High on a Medium or High phone.
    /// Why:   a warning that is always there is no longer read.
    /// ELI18: No warning when there is no risk.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(PictureQuality.Auto, PerformanceMode.Auto, "low")]
    [DataRow(PictureQuality.Auto, PerformanceMode.Battery, "low")]
    [DataRow(PictureQuality.Low, PerformanceMode.Quality, "low")]
    [DataRow(PictureQuality.Medium, PerformanceMode.Quality, "low")]
    [DataRow(PictureQuality.High, PerformanceMode.Auto, "medium")]
    [DataRow(PictureQuality.High, PerformanceMode.Quality, "high")]
    public void PictureQualityNote_NoRisk_SaysNothing(PictureQuality quality, PerformanceMode performance, string tier)
    {
        // Arrange
        var phone = new PhoneGuess(tier, 6, 4);

        // Act
        var note = SettingsScreenModel.PictureQualityNote(quality, performance, phone);

        // Assert
        Assert.IsNull(note);
    }

    /// <summary>
    /// What:  the version of About is the version of package.json.
    /// Why:   About and the Android package would give two numbers.
    /// ELI18: The version number has one source.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void AppVersion_Build_IsThePackageVersion()
    {
        // Arrange
        using var package = JsonDocument.Parse(Repo.Read("package.json"));

        // Act
        var version = BuildInfo.APP_VERSION;

        // Assert
        Assert.AreEqual(package.RootElement.GetProperty("version").GetString(), version);
    }

    /// <summary>
    /// What:  the version text of a trial version has its number and its day; a normal version has the number of the version only.
    /// Why:   a report of a fault from a trial could not be told from one of the released program.
    /// ELI18: A beta says that it is a beta, and from which day it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("1", "2026-12-27", " beta 1, 27 December 2026")]
    [DataRow("2", "", " beta 2")]
    [DataRow(null, null, "")]
    public void VersionText_BetaNumberAndDay_SaysBetaOnlyForABeta(string? number, string? day, string added)
    {
        // Arrange
        var beta = BuildInfo.BetaText(number, day);

        // Act
        var text = BuildInfo.VersionText(beta);

        // Assert
        Assert.AreEqual(BuildInfo.APP_VERSION + added, text);
    }

    /// <summary>
    /// What:  the build id of a web bundle is the hash in the file name, and "development" on a development build.
    /// Why:   a report of a fault could not be tied to a build.
    /// ELI18: The program reads its build number from the file name.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("https://localhost/assets/index-BX3k9aQz.js", false, "BX3k9aQz")]
    [DataRow("capacitor://localhost/assets/settings-a1B2c3D4.js?v=1", false, "a1B2c3D4")]
    [DataRow("https://localhost/assets/index-Ab-Cd_Ef.js", false, "Ab-Cd_Ef")]
    [DataRow("http://localhost:5173/src/ui/buildInfo.ts", false, "development")]
    [DataRow("https://x/assets/index-BX3k9aQz.js", true, "development")]
    public void BuildId_BundleAddress_GivesTheHash(string url, bool dev, string id)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = BuildInfo.BuildId(url, dev);

        // Assert
        Assert.AreEqual(id, actual);
    }
}
