// The preferences of the phone (Fs.Shell/Shared/PhonePreferenceStore.cs), with a stand-in for SharedPreferences.
namespace Fs.Shell.Tests;

[TestClass]
public sealed class PreferenceTests
{
    private sealed class Native : INativeValues
    {
        public Dictionary<string, string> Kept { get; } = [];
        public bool Broken { get; init; }
        public IEnumerable<KeyValuePair<string, string>> All() => Broken ? throw new IOException("no storage") : Kept;
        public void Put(string key, string value) => Kept[key] = value;
        public void Remove(string key) => Kept.Remove(key);
    }

    private static (PhonePreferenceStore Store, Dictionary<string, string> Page) Make(Native native)
    {
        var page = new Dictionary<string, string>();
        return (new PhonePreferenceStore(native, (k, v) =>
        {
            page[k] = v;
            return Task.CompletedTask;
        }), page);
    }

    /// <summary>
    /// What:  the settings that the Capacitor application wrote are the settings of this application.
    /// Why:   after the update the phone would forget the theme, the safety notice and the address of the desktop.
    /// ELI18: The new program reads what the old program saved.
    /// </summary>
    [TestMethod]
    [TestCategory("Preferences")]
    public async Task Load_ValuesOfTheCapacitorApplication_AreTheSettings()
    {
        // Arrange
        var native = new Native();
        native.Kept["firesim.settings"] = """{"theme":"dark","highContrast":true}""";
        native.Kept["firesim.noticeAccepted"] = "1";
        var (store, _) = Make(native);
        // Act
        await store.Load();
        var prefs = new Prefs(store);
        var settings = new SettingsStore(prefs);
        settings.Init();
        // Assert
        Assert.AreEqual((ThemeSetting.Dark, true, 1), (settings.Get().Theme, settings.Get().HighContrast, prefs.GetPref(PrefKeys.Notice, 0)));
    }

    /// <summary>
    /// What:  a value that is read at the start is also given to the page.
    /// Why:   boot.js would paint the light theme first, then turn dark.
    /// ELI18: The screen starts in the correct colours.
    /// </summary>
    [TestMethod]
    [TestCategory("Preferences")]
    public async Task Load_StoredValue_IsCopiedToThePage()
    {
        // Arrange
        var native = new Native();
        native.Kept["firesim.settings"] = "{}";
        native.Kept["another.app"] = "x";
        var (store, page) = Make(native);
        // Act
        await store.Load();
        // Assert
        Assert.AreEqual("firesim.settings", string.Join(',', page.Keys));
    }

    /// <summary>
    /// What:  a changed value goes to the native storage.
    /// Why:   Android may empty the storage of the web view; the settings would be lost.
    /// ELI18: The phone saves the setting in a safe place.
    /// </summary>
    [TestMethod]
    [TestCategory("Preferences")]
    public void Set_Value_IsWrittenToTheNativeStorage()
    {
        // Arrange
        var native = new Native();
        var (store, _) = Make(native);
        // Act
        store.Set("firesim.settings", "{}");
        // Assert
        Assert.AreEqual("{}", native.Kept["firesim.settings"]);
    }

    /// <summary>
    /// What:  a removed value leaves the native storage.
    /// Why:   after Reset layers the old choices would come back at the next start of the phone.
    /// ELI18: A setting that you delete stays deleted.
    /// </summary>
    [TestMethod]
    [TestCategory("Preferences")]
    public void Remove_StoredValue_IsRemovedFromTheNativeStorage()
    {
        // Arrange
        var native = new Native();
        var (store, _) = Make(native);
        store.Set("firesim.layers", "{}");
        // Act
        store.Remove("firesim.layers");
        // Assert
        Assert.IsFalse(native.Kept.ContainsKey("firesim.layers"));
    }

    /// <summary>
    /// What:  a storage that cannot be read gives no values and no error.
    /// Why:   the application would stay on "Loading FireSim" for ever.
    /// ELI18: A fault in the memory of the phone does not stop the program.
    /// </summary>
    [TestMethod]
    [TestCategory("Preferences")]
    public async Task Load_UnreadableStorage_StartsWithoutValues()
    {
        // Arrange
        var (store, _) = Make(new Native { Broken = true });
        // Act
        await store.Load();
        // Assert
        Assert.IsNull(store.Get("firesim.settings"));
    }
}
