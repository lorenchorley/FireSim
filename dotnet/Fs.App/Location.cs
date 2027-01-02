// "Use my location" and the clipboard Paste button of the Setup screen. From src/ui/location.ts.
// In steep country a fix can be slow and poor: 30 s and high accuracy are asked, and the accuracy is always shown.
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record LocationFix(LatLon Position, double Accuracy, double? Heading, double Time, string Source);

public enum LocationFailure { Denied, Unavailable, Timeout, Unsupported }

public sealed class LocationError(string message, LocationFailure reason) : Exception(message)
{
    public LocationFailure Reason { get; } = reason;
}

/// <summary>A location provider that says why it gives no fix (throws <see cref="LocationError"/>).</summary>
public interface ILocationFixer : ILocationProvider
{
    Task<LocationFix> GetFix(CancellationToken cancel = default);
}

/// <summary>A clipboard that can also be read. Read only when the person presses Paste.</summary>
public interface IClipboardReader : IClipboard
{
    Task<ClipboardRead> ReadText();
}

/// <summary>What reading the clipboard gave: the text, or why not ("empty", "blocked") with what to say.</summary>
public sealed record ClipboardRead(bool Ok, string Text = "", string Reason = "", string Message = "");

public sealed record PlaceDescription(bool InNsw, DemoSite? NearDemo, double NearDemoDistance, bool SouthHint);

public sealed record FixDescription(bool InNsw, bool Poor, DemoSite? NearDemo, double NearDemoDistance);

public static class Location
{
    public const string UNSUPPORTED = "This device has no location service. Pick a demo site or enter coordinates.";
    public const string DENIED = "Location permission was denied. Pick a demo site or enter coordinates.";
    public const string DENIED_ON_PHONE = "Location permission was denied. You can allow it in the phone settings, or pick a demo site or enter coordinates.";
    public const string TIMEOUT = "No GPS fix within 30 s (common in gorges). Try again in the open, or enter coordinates.";
    public const string UNAVAILABLE = "Location is unavailable right now. Pick a demo site or enter coordinates.";
    public const string FALLBACK = "Location unavailable. Pick a demo site or enter coordinates.";

    public static LocationError Failed(LocationFailure reason, bool onPhone = false) => new(reason switch
    {
        LocationFailure.Denied => onPhone ? DENIED_ON_PHONE : DENIED,
        LocationFailure.Timeout => TIMEOUT,
        LocationFailure.Unsupported => UNSUPPORTED,
        _ => UNAVAILABLE,
    }, reason);

    /// <summary>The current position; throws <see cref="LocationError"/> (the caller then offers manual entry).</summary>
    public static async Task<LocationFix> GetLocation(ILocationProvider provider, double now, CancellationToken cancel = default)
    {
        if (provider is ILocationFixer fixer) return await fixer.GetFix(cancel);
        var fix = await provider.GetPosition(cancel);
        if (fix is null) throw new LocationError(FALLBACK, LocationFailure.Unavailable);
        return new LocationFix(new LatLon { Lat = fix.Lat, Lon = fix.Lon }, fix.AccuracyM, fix.Heading, now, "device");
    }

    /// <summary>
    /// Inside NSW or not, and the demo site whose bundled 9 km square holds the position well inside. <c>SouthHint</c>: the
    /// position is in NSW or the ACT once its latitude is made negative ("33.7, 150.3" typed without the minus sign).
    /// </summary>
    public static PlaceDescription DescribePlace(LatLon p)
    {
        DemoSite? nearDemo = null;
        var best = double.PositiveInfinity;
        foreach (var s in DemoSites.All)
        {
            var d = Geo.Haversine(p, s.Centre);
            if (d < best)
            {
                best = d;
                nearDemo = s;
            }
        }

        var covers = best < DemoSites.DemoExtentM / 2 - 1500;
        var inNsw = Nsw.IsInNsw(p);
        return new(inNsw, covers ? nearDemo : null, best, p.Lat > 0 && Nsw.IsInNswOrAct(new LatLon { Lat = -p.Lat, Lon = p.Lon }));
    }

    public static FixDescription DescribeFix(LatLon p, double accuracy)
    {
        var d = DescribePlace(p);
        return new(d.InNsw, accuracy > 50, d.NearDemo, d.NearDemoDistance);
    }

    public static ClipboardRead BLOCKED => new(false, Reason: "blocked",
        Message: $"The {ThisDevice.Noun} did not let the app read the clipboard. {ThisDevice.Say("Touch and hold the box, then choose Paste", "Click in the box, then press Ctrl+V")}.");

    public static readonly ClipboardRead EMPTY = new(false, Reason: "empty",
        Message: "The clipboard is empty. Copy a link in Google Maps first (Share, then Copy).");

    /// <summary>What the clipboard answered: not allowed, nothing in it, or its text.</summary>
    public static ClipboardRead FromClipboard(bool allowed, string? text) =>
        !allowed ? BLOCKED : string.IsNullOrWhiteSpace(text) ? EMPTY : new ClipboardRead(true, text);

    /// <summary>The text for the Paste button. Never throws: a missing or refused clipboard says how to paste by hand.</summary>
    public static async Task<ClipboardRead> ReadClipboardText(IClipboard clipboard)
    {
        if (clipboard is not IClipboardReader reader) return BLOCKED;
        try
        {
            return await reader.ReadText();
        }
        catch (Exception)
        {
            return BLOCKED;
        }
    }
}
