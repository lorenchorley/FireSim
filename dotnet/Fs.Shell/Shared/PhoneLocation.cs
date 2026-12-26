// "Use my location" on the phone's own location service, with the rules of src/ui/location.ts: the permission is asked at
// that moment only, a fix up to 30 s old is taken, else one is awaited for 30 s at high accuracy.
using Fs.App;
using Fs.App.Contracts;
using Fs.Solver.Core;

namespace Fs.Shell;

public sealed record GpsReading(double Lat, double Lon, double AccuracyM, double? Heading, DateTimeOffset Time);

/// <summary>What the phone's location service does. Both reads throw <see cref="LocationError"/> when it cannot answer.</summary>
public interface IPhoneGps
{
    /// <summary>Ask the user, when not already allowed. False: refused.</summary>
    Task<bool> Allow();
    Task<GpsReading?> LastKnown();
    /// <summary>Null when no fix came in time.</summary>
    Task<GpsReading?> Current(TimeSpan timeout, CancellationToken cancel);
}

public sealed class PhoneLocation(IPhoneGps gps, IClock clock) : ILocationFixer
{
    public static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MAXIMUM_AGE = TimeSpan.FromSeconds(30);

    public async Task<LocationFix> GetFix(CancellationToken cancel = default)
    {
        try
        {
            if (!await gps.Allow()) throw Location.Failed(LocationFailure.Denied, onPhone: true);
            var last = await Last();
            var fix = last is not null && clock.UtcNow - last.Time <= MAXIMUM_AGE ? last : await gps.Current(TIMEOUT, cancel);
            if (fix is null) throw Location.Failed(LocationFailure.Timeout, onPhone: true);
            return new LocationFix(new LatLon { Lat = fix.Lat, Lon = fix.Lon }, fix.AccuracyM, fix.Heading, fix.Time.ToUnixTimeMilliseconds(), "device");
        }
        catch (Exception e) when (e is not LocationError and not OperationCanceledException)
        {
            Console.Error.WriteLine($"The location service failed: {e}");
            throw Location.Failed(LocationFailure.Unavailable, onPhone: true);
        }
    }

    public async Task<GeoFix?> GetPosition(CancellationToken cancel = default)
    {
        try
        {
            var f = await GetFix(cancel);
            return new GeoFix(f.Position.Lat, f.Position.Lon, f.Accuracy, f.Heading);
        }
        catch (LocationError)
        {
            return null;
        }
    }

    // The last known place is a shortcut only: without one the current place is asked.
    private async Task<GpsReading?> Last()
    {
        try
        {
            return await gps.LastKnown();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
