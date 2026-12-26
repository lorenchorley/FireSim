// What the screens take from the page (history, storage, position, clipboard, files), through wwwroot/js/app.js.
// The defaults for a web view; a shell registers its own implementation of a seam before AddFireSimApp.
using System.Text.Json;
using Microsoft.JSInterop;

namespace Fs.App;

public sealed class Page(IJSRuntime js) : IAsyncDisposable
{
    public const string Script = "./_content/Fs.App/js/app.js";

    private Task<IJSObjectReference>? _module;

    public Task<IJSObjectReference> Module() => _module ??= js.InvokeAsync<IJSObjectReference>("import", Script).AsTask();

    public async Task Invoke(string name, params object?[] args)
    {
        try
        {
            await (await Module()).InvokeVoidAsync(name, args);
        }
        catch (JSDisconnectedException)
        {
            // The page is gone; there is nothing left to tell.
        }
    }

    public async Task<T> Invoke<T>(string name, params object?[] args) => await (await Module()).InvokeAsync<T>(name, args);

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try
        {
            await (await _module).DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
    }
}

public sealed class PageHistory(Page page) : IBackHistory
{
    public void PushState() => _ = page.Invoke("pushGuard");
    public void Back() => _ = page.Invoke("historyBack");
}

/// <summary>localStorage: read once at start, written through.</summary>
public sealed class BrowserPreferenceStore(Page page) : MemoryPreferenceStore
{
    public override async Task Load()
    {
        foreach (var (key, value) in await page.Invoke<Dictionary<string, string>>("loadPrefs", Prefs.PREFIX)) Values[key] = value;
    }

    public override void Set(string key, string value)
    {
        base.Set(key, value);
        _ = page.Invoke("setPref", key, value);
    }

    public override void Remove(string key)
    {
        base.Remove(key);
        _ = page.Invoke("removePref", key);
    }
}

public sealed class BrowserLocation(Page page) : ILocationFixer
{
    public async Task<GeoFix?> GetPosition(CancellationToken cancel = default) => await page.Invoke<GeoFix?>("position");

    private sealed record Answer(string? Failure, double Lat, double Lon, double AccuracyM, double? Heading, double Time);

    /// <summary>navigator.geolocation with the 30 s and the reasons of src/ui/location.ts.</summary>
    public async Task<LocationFix> GetFix(CancellationToken cancel = default)
    {
        var a = await page.Invoke<Answer>("fix");
        if (a.Failure is { } why) throw Location.Failed(Enum.Parse<LocationFailure>(why, ignoreCase: true));
        return new LocationFix(new LatLon { Lat = a.Lat, Lon = a.Lon }, a.AccuracyM, a.Heading, a.Time, "browser");
    }
}

public sealed class BrowserClipboard(Page page) : IClipboardReader
{
    public Task<bool> CopyText(string text) => page.Invoke<bool>("copyText", text);

    private sealed record Answer(bool Ok, string? Text);

    public async Task<ClipboardRead> ReadText()
    {
        var a = await page.Invoke<Answer>("readText");
        return Location.FromClipboard(a.Ok, a.Text);
    }
}

public sealed class BrowserFileSave(Page page) : IFileSave
{
    public async Task Save(string fileName, string mimeType, byte[] content)
    {
        using var stream = new DotNetStreamReference(new MemoryStream(content));
        await page.Invoke("saveFile", fileName, mimeType, stream);
    }
}
