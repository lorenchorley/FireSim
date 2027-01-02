// The seams between the screens and everything outside them (src/ui/modules.ts and the browser APIs src/ui uses).
// A shell (Windows, Android, test web host) replaces one by registering its own before AddFireSimApp.
namespace Fs.App.Contracts;

public interface IScenarioBuilder
{
    Task<ScenarioData> BuildScenario(ScenarioRequest request, Action<BuildProgress> onProgress, CancellationToken cancel = default);
}

/// <summary>Makes the controller of one run.</summary>
public interface ISimControllerFactory
{
    ISimController CreateController();

    /// <summary>A controller that runs on this device even when another computer is configured.</summary>
    ISimController CreateLocalController();
}

/// <summary>The engine and builder of a session; "?mock=1" asks for the mock ones.</summary>
public sealed record Services(IScenarioBuilder Builder, ISimControllerFactory Controllers, string ScenarioSource, string SimSource);

public interface IServiceSource
{
    Services Resolve(bool mock);
}

/// <summary>Key/value storage of the device (localStorage in the web view). Load is called once before the first Get.</summary>
public interface IPreferenceStore
{
    Task Load();
    string? Get(string key);
    void Set(string key, string value);
    void Remove(string key);
}

/// <summary>Keeps the screen of the device lit while a run goes on. A shell of a phone registers one.</summary>
public interface IScreenAwake
{
    void Set(bool on);
}

/// <summary>How warm the phone is. NotKnown: this device does not say.</summary>
public enum PhoneWarmth { NotKnown, Cool, Warm, Hot }

/// <summary>The warmth of the phone, as its system reports it. The shell of a phone registers one; elsewhere it is not known.</summary>
public interface IPhoneWarmth
{
    PhoneWarmth Now { get; }
    /// <summary>May come on any thread.</summary>
    event Action? Changed;
}

public sealed class UnknownWarmth : IPhoneWarmth
{
    public PhoneWarmth Now => PhoneWarmth.NotKnown;
    public event Action? Changed { add { } remove { } }
}

/// <summary>
/// This program runs the finer grids (20 m and 10 m cells) with its own engine. Only the Windows program registers one: a phone and a
/// web page keep their limits.
/// </summary>
public interface IOwnFinerGrids
{
    /// <summary>Memory (bytes) that a run can have now; null when the computer does not say.</summary>
    double? FreeMemory();
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => TimeProvider.System.GetUtcNow();
}

/// <summary>Hand a file to the user (download in a browser, save dialog or share sheet in a shell).</summary>
public interface IFileSave
{
    Task Save(string fileName, string mimeType, byte[] content);
}

public sealed record GeoFix(double Lat, double Lon, double AccuracyM, double? Heading);

public interface ILocationProvider
{
    /// <summary>null when the device gives no position (refused, unavailable, timeout).</summary>
    Task<GeoFix?> GetPosition(CancellationToken cancel = default);
}

public interface IClipboard
{
    Task<bool> CopyText(string text);
}

/// <summary>Writes a value of the protocol's shape as one binary frame (the format of src/sim/remote/codec.ts).</summary>
public interface IFrameEncoder
{
    byte[] Encode(object value);
}
