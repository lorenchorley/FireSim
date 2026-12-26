// The bars, the age of the web view and the screen kept lit.
namespace Fs.Shell.Tests;

[TestClass]
public sealed class LookTests
{
    private sealed class Screen : IScreenAwake
    {
        public List<bool> Said { get; } = [];
        public void Set(bool on) => Said.Add(on);
    }

    private static SessionState State() => new() { Options = new WhatIfOptions(1, true, true) };

    /// <summary>
    /// What:  the colours behind the bars for the four looks, as THEME_CHROME of src/ui/settings.ts has them.
    /// Why:   the amber strip would end at a white status bar, or icons would be white on white.
    /// ELI18: The top and bottom of the phone screen have the colours of the theme.
    /// </summary>
    [TestMethod]
    [TestCategory("Appearance")]
    [DataRow(ThemeSetting.Light, false, "#fbbc04", "#ffffff", true)]
    [DataRow(ThemeSetting.Dark, false, "#e0a100", "#303134", false)]
    [DataRow(ThemeSetting.Light, true, "#fbbc04", "#ffffff", true)]
    [DataRow(ThemeSetting.Dark, true, "#e0a100", "#121314", false)]
    public void Of_Theme_GivesItsBarColours(ThemeSetting theme, bool contrast, string status, string navigation, bool darkNavigationIcons)
    {
        // Arrange
        var settings = new Settings { Theme = theme, HighContrast = contrast };
        // Act
        var bars = BarColours.Of(settings, systemDark: false);
        // Assert
        Assert.AreEqual((BarColours.Argb(status), BarColours.Argb(navigation), true, darkNavigationIcons),
            (bars.StatusBar, bars.NavigationBar, bars.DarkStatusIcons, bars.DarkNavigationIcons));
    }

    /// <summary>
    /// What:  only a web view that says it is older than the minimum of capacitor.config.ts is warned about.
    /// Why:   a person with an old phone would see a half-working screen without a reason.
    /// ELI18: The program tells the user to update an old part of Android.
    /// </summary>
    [TestMethod]
    [TestCategory("Appearance")]
    [DataRow("107.0.5304.141", true)]
    [DataRow("108.0.5359.79", false)]
    [DataRow(null, false)]
    public void IsTooOld_Version_FollowsTheMinimum(string? version, bool expected)
    {
        // Arrange
        var minimum = Repo.Read("capacitor.config.ts").Contains($"minWebViewVersion: {WebViewVersion.MINIMUM},");
        // Act
        var old = WebViewVersion.IsTooOld(version);
        // Assert
        Assert.IsTrue(minimum, "capacitor.config.ts has another minimum");
        Assert.AreEqual(expected, old);
    }

    /// <summary>
    /// What:  the screen is kept lit while the run plays, and let go when it stops.
    /// Why:   the phone would go dark in the middle of a run, or stay lit and empty its battery.
    /// ELI18: The screen stays on while the fire moves. After that, the phone can turn it off.
    /// </summary>
    [TestMethod]
    [TestCategory("Appearance")]
    public void ScreenAwake_RunPlaysAndStops_IsOnThenOff()
    {
        // Arrange
        var run = new Store<SessionState>(State());
        var screen = new Screen();
        using var awake = new ScreenAwake(run, screen);
        // Act
        run.Set(s => s with { Playing = true });
        run.Set(s => s with { ViewTime = 60 });
        run.Set(s => s with { Playing = false });
        // Assert
        CollectionAssert.AreEqual(new[] { true, false }, screen.Said);
    }

    /// <summary>
    /// What:  leaving a run that plays lets the screen go.
    /// Why:   the Setup screen would keep the phone lit for ever.
    /// ELI18: The user closes the simulation. The phone can turn the screen off again.
    /// </summary>
    [TestMethod]
    [TestCategory("Appearance")]
    public void Dispose_WhileThePlaying_LetsTheScreenGo()
    {
        // Arrange
        var screen = new Screen();
        var awake = new ScreenAwake(new Store<SessionState>(State() with { Computing = true }), screen);
        // Act
        awake.Dispose();
        // Assert
        CollectionAssert.AreEqual(new[] { true, false }, screen.Said);
    }
}
