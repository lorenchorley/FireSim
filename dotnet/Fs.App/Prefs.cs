// Saved preferences as JSON values under "firesim." keys. From src/ui/prefs.ts. Never throws.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.App;

public static class PrefKeys
{
    public const string Notice = "noticeAccepted";
    public const string Settings = "settings";
    public const string Setup = "lastSetup";
    /// <summary>Seconds of fire a second of calculation made, by kind of run (OwnSpeeds).</summary>
    public const string OwnSpeeds = "ownSpeeds";
}

public sealed class Prefs(IPreferenceStore store)
{
    public const string PREFIX = "firesim.";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public T GetPref<T>(string key, T fallback)
    {
        try
        {
            var raw = store.Get(PREFIX + key);
            return raw is null ? fallback : JsonSerializer.Deserialize<T>(raw, Json) ?? fallback;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return fallback;
        }
    }

    public void SetPref<T>(string key, T value) => store.Set(PREFIX + key, JsonSerializer.Serialize(value, Json));

    /// <summary>Forget a preference: its key is gone (the TypeScript's setPref with null).</summary>
    public void RemovePref(string key) => store.Remove(PREFIX + key);
}

/// <summary>Preferences kept in memory only (tests, and the fallback when the device storage is unavailable).</summary>
public class MemoryPreferenceStore : IPreferenceStore
{
    protected Dictionary<string, string> Values { get; } = [];

    public virtual Task Load() => Task.CompletedTask;
    public virtual string? Get(string key) => Values.GetValueOrDefault(key);
    public virtual void Set(string key, string value) => Values[key] = value;
    public virtual void Remove(string key) => Values.Remove(key);
}
