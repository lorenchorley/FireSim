// From src/ui/settings.test.ts and src/ui/primitives.test.ts: what the C# screens use of them so far.
using System.Text.Json.Nodes;

namespace Fs.App.Tests;

[TestClass]
public sealed class SettingsTests
{
    private static (SettingsStore Store, Prefs Prefs) Fresh(string? saved = null)
    {
        var memory = new MemoryPreferenceStore();
        if (saved is not null) memory.Set(Prefs.PREFIX + PrefKeys.Settings, saved);
        var prefs = new Prefs(memory);
        return (new SettingsStore(prefs), prefs);
    }

    /// <summary>
    /// What:  only well-formed values of a saved settings object survive.
    /// Why:   a damaged saved value would reach the screens and the engine.
    /// ELI18: The program ignores saved settings that have a wrong type.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("{\"highContrast\":true}", "{\"highContrast\":true}")]
    [DataRow("{\"highContrast\":\"yes\"}", "{}")]
    [DataRow("{\"highContrast\":1}", "{}")]
    [DataRow("{\"theme\":\"pink\"}", "{}")]
    [DataRow("{\"timeStep\":45}", "{}")]
    [DataRow("{\"pauseOnDanger\":true}", "{}")]
    public void Sanitise_SavedValue_KeepsOnlyWellFormedOnes(string saved, string kept)
    {
        // Arrange
        var input = (JsonObject)JsonNode.Parse(saved)!;

        // Act
        var result = SettingsModel.Sanitise(input);

        // Assert
        Assert.AreEqual(kept, result.ToJsonString());
    }

    /// <summary>
    /// What:  a session override such as "?contrast=high" is not saved when another setting changes.
    /// Why:   a link used once would change the user's appearance for good.
    /// ELI18: A value from the address bar applies now. The program does not save it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Init_SessionOverride_IsNotSaved()
    {
        // Arrange
        var (store, prefs) = Fresh();
        store.Init(new JsonObject { ["highContrast"] = true });

        // Act
        store.Set(s => s with { Units = SpeedUnit.Ms });

        // Assert
        Assert.IsFalse((bool)prefs.GetPref(PrefKeys.Settings, new JsonObject())["highContrast"]!);
    }

    /// <summary>
    /// What:  saved settings are loaded.
    /// Why:   every start would show the default appearance.
    /// ELI18: The program reads the settings that you saved before.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Init_SavedSettings_AreLoaded()
    {
        // Arrange
        var (store, _) = Fresh("{\"theme\":\"dark\",\"highContrast\":true}");

        // Act
        store.Init();

        // Assert
        Assert.AreEqual((ThemeSetting.Dark, true), (store.Get().Theme, store.Get().HighContrast));
    }

    /// <summary>
    /// What:  the theme follows the device only when the setting is System.
    /// Why:   a chosen light theme would turn dark at night.
    /// ELI18: "System" copies the device. "Light" and "Dark" do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(ThemeSetting.System, true, "dark")]
    [DataRow(ThemeSetting.System, false, "light")]
    [DataRow(ThemeSetting.Light, true, "light")]
    [DataRow(ThemeSetting.Dark, false, "dark")]
    public void ResolveTheme_SettingAndDevice_GivesTheTheme(ThemeSetting setting, bool systemDark, string expected)
    {
        // Arrange and nothing else: the inputs are the row.

        // Act
        var theme = SettingsModel.ResolveTheme(setting, systemDark);

        // Assert
        Assert.AreEqual(expected, theme);
    }

    /// <summary>
    /// What:  a fraction becomes a CSS percentage between 0% and 100%.
    /// Why:   bars and meters would draw outside their box.
    /// ELI18: The program changes a number from 0 to 1 into a percentage.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0.5, "50%")]
    [DataRow(-1.0, "0%")]
    [DataRow(2.0, "100%")]
    public void Pct_Fraction_IsAClampedPercentage(double fraction, string expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var text = Primitives.Pct(fraction);

        // Assert
        Assert.AreEqual(expected, text);
    }
}
