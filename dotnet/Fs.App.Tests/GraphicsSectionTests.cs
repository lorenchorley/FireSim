// Settings, Graphics as the page shows it (Fs.App/Screens/GraphicsSection.razor), drawn to HTML without a browser.
using Fs.App.Screens;
using Fs.Map;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace Fs.App.Tests;

[TestClass]
public sealed class GraphicsSectionTests
{
    /// <summary>The page is not there: the first drawing asks nothing of it.</summary>
    private sealed class NoPage : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException(identifier);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => throw new NotSupportedException(identifier);
    }

    private sealed class Services(GraphicsChoice choice) : IServiceProvider
    {
        private readonly Prefs _prefs = new(new MemoryPreferenceStore());

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(Prefs)) return _prefs;
            if (serviceType == typeof(OpenMap)) return new OpenMap();
            if (serviceType == typeof(IJSRuntime)) return new NoPage();
            if (serviceType != typeof(SettingsStore)) return null;
            var settings = new SettingsStore(_prefs);
            settings.Init();
            settings.Set(x => x with { Graphics = choice });
            return settings;
        }
    }

    private static async Task<string> Draw(GraphicsChoice choice)
    {
        await using var renderer = new HtmlRenderer(new Services(choice), NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<GraphicsSection>()).ToHtmlString());
    }

    /// <summary>
    /// What:  every built look that Settings should offer has a control on the page: a switch, a style or "Small extras".
    /// Why:   a look of a new kind could stay without a switch, as the local trees did, and nobody could turn it off.
    /// ELI18: Each look must have a button in Settings. The test looks for each one.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Section_EveryOfferedLook_HasItsControl()
    {
        // Arrange
        var offered = MapLooks.All.Where(l => l.Built && l.Control is LookControl.Switch or LookControl.Part or LookControl.Style or LookControl.Small).ToList();

        // Act
        var html = await Draw(new GraphicsChoice());

        // Assert
        var missing = offered.Where(l => !html.Contains(l.Control switch
        {
            LookControl.Style => $"value=\"{l.Id}\"",
            LookControl.Small => "data-testid=\"look-small\"",
            _ => $"data-testid=\"look-{l.Id}\"",
        }, StringComparison.Ordinal)).Select(l => l.Id);
        Assert.AreEqual("", string.Join(' ', missing));
    }

    /// <summary>
    /// What:  the switch of a part of a switch look is closed while that look is off, and says which look it needs.
    /// Why:   the person could turn on the local trees with no trees to draw them, and see nothing change.
    /// ELI18: The local trees need the trees that burn. Without them you cannot use this button.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public async Task Section_PartOfASwitchThatIsOff_IsClosedWithTheReason()
    {
        // Arrange
        var plain = new GraphicsChoice { Quality = GraphicsQuality.Plain };

        // Act
        var html = await Draw(plain);

        // Assert
        var from = html.IndexOf("data-testid=\"look-k2\"", StringComparison.Ordinal);
        var row = html[from..html.IndexOf("</label>", from, StringComparison.Ordinal)];
        Assert.IsTrue(row.Contains("disabled", StringComparison.Ordinal) && row.Contains("Only with: trees that burn.", StringComparison.Ordinal), row);
    }
}
