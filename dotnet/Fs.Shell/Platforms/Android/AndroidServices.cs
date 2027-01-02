// The services of the phone: the preferences the Capacitor application wrote, the location service, the clipboard, the
// share sheet for a file, the screen kept lit, and how warm the phone is.
using Android.Content;
using Android.OS;
using Fs.App;
using Fs.App.Contracts;

namespace Fs.Shell;

/// <summary>SharedPreferences "CapacitorStorage", the file of @capacitor/preferences.</summary>
public sealed class SharedValues : INativeValues
{
    private readonly ISharedPreferences _values = Android.App.Application.Context.GetSharedPreferences("CapacitorStorage", FileCreationMode.Private)!;

    public IEnumerable<KeyValuePair<string, string>> All()
    {
        foreach (var (key, value) in _values.All!)
            if (value is Java.Lang.String or string) yield return new(key, value.ToString()!);
    }

    public void Put(string key, string value) => _values.Edit()!.PutString(key, value)!.Apply();

    public void Remove(string key) => _values.Edit()!.Remove(key)!.Apply();
}

public sealed class AndroidGps : IPhoneGps
{
    public Task<bool> Allow() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted) status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        // "Restricted" and "Limited": the user gave the approximate place only. It serves; the screen shows its accuracy.
        return status is PermissionStatus.Granted or PermissionStatus.Limited or PermissionStatus.Restricted;
    });

    public Task<GpsReading?> LastKnown() => Ask(() => Geolocation.Default.GetLastKnownLocationAsync());

    public Task<GpsReading?> Current(TimeSpan timeout, CancellationToken cancel) =>
        Ask(() => Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, timeout), cancel));

    private static Task<GpsReading?> Ask(Func<Task<Microsoft.Maui.Devices.Sensors.Location?>> ask) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        try
        {
            var p = await ask();
            return p is null ? null : new GpsReading(p.Latitude, p.Longitude, p.Accuracy ?? 0, p.Course, p.Timestamp);
        }
        catch (PermissionException)
        {
            throw Fs.App.Location.Failed(LocationFailure.Denied, onPhone: true);
        }
        catch (FeatureNotSupportedException)
        {
            throw Fs.App.Location.Failed(LocationFailure.Unsupported, onPhone: true);
        }
        catch (FeatureNotEnabledException)
        {
            throw Fs.App.Location.Failed(LocationFailure.Unavailable, onPhone: true);
        }
    });
}

public sealed class PhoneClipboard : IClipboardReader
{
    public Task<bool> CopyText(string text) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        try
        {
            await Clipboard.Default.SetTextAsync(text);
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The text could not be copied: {e.Message}");
            return false;
        }
    });

    public Task<ClipboardRead> ReadText() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        try
        {
            return Fs.App.Location.FromClipboard(true, await Clipboard.Default.GetTextAsync());
        }
        catch (Exception)
        {
            return Fs.App.Location.FromClipboard(false, null);
        }
    });
}

/// <summary>A file for the user goes to the share sheet: save it, send it. No storage permission is needed.</summary>
public sealed class ShareFileSave : IFileSave
{
    public async Task Save(string fileName, string mimeType, byte[] content)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, Path.GetFileName(fileName));
        await File.WriteAllBytesAsync(file, content);
        await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareFileRequest { Title = fileName, File = new ShareFile(file, mimeType) }));
    }
}

public sealed class KeepScreenOn : IScreenAwake
{
    public void Set(bool on) => MainActivity.KeepLit(on);
}

/// <summary>
/// The thermal status of PowerManager (API 29). Its own words: at "moderate" the use of the phone is "not largely impacted", at
/// "severe" it is. A refused call gives "not known", never an exception.
/// </summary>
public sealed class AndroidWarmth : Java.Lang.Object, IPhoneWarmth, PowerManager.IOnThermalStatusChangedListener
{
    private volatile PhoneWarmth _now = PhoneWarmth.NotKnown;

    public AndroidWarmth()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29)) return;
        try
        {
            if (Android.App.Application.Context.GetSystemService(Context.PowerService) is not PowerManager power) return;
            _now = Of(power.CurrentThermalStatus);
            power.AddThermalStatusListener(this); // for the life of the application; the system calls it on the main thread
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The phone does not say how warm it is: {e.Message}");
        }
    }

    public PhoneWarmth Now => _now;
    public event Action? Changed;

    public void OnThermalStatusChanged(ThermalStatus status)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29)) return;
        var next = Of(status);
        if (next == _now) return;
        _now = next;
        Changed?.Invoke();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    private static PhoneWarmth Of(ThermalStatus status) => status switch
    {
        ThermalStatus.None or ThermalStatus.Light => PhoneWarmth.Cool,
        ThermalStatus.Moderate => PhoneWarmth.Warm,
        _ => PhoneWarmth.Hot,
    };
}
