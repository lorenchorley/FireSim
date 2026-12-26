// The preferences of the phone. Native key/value storage holds them; the web view gets a copy, which boot.js reads before
// the first paint. Keys and values are those of the Capacitor application (src/ui/prefs.ts), so an update keeps them.
using Fs.App;
using Fs.App.Contracts;

namespace Fs.Shell;

/// <summary>The native storage (SharedPreferences "CapacitorStorage" on Android).</summary>
public interface INativeValues
{
    IEnumerable<KeyValuePair<string, string>> All();
    void Put(string key, string value);
    void Remove(string key);
}

public sealed class PhonePreferenceStore(INativeValues values, Func<string, string, Task> copyToPage) : MemoryPreferenceStore
{
    public override async Task Load()
    {
        foreach (var (key, value) in Read())
        {
            if (!key.StartsWith(Prefs.PREFIX, StringComparison.Ordinal)) continue;
            Values[key] = value;
            await copyToPage(key, value);
        }
    }

    public override void Set(string key, string value)
    {
        base.Set(key, value);
        _ = copyToPage(key, value);
        try
        {
            values.Put(key, value);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The preferences could not be saved: {e.Message}"); // kept in memory
        }
    }

    public override void Remove(string key)
    {
        base.Remove(key);
        try
        {
            values.Remove(key);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The preferences could not be saved: {e.Message}"); // removed from memory
        }
    }

    // A storage that cannot be read must not stop the start: the defaults are used.
    private List<KeyValuePair<string, string>> Read()
    {
        try
        {
            return [.. values.All()];
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"The preferences could not be read, the defaults are used: {e.Message}");
            return [];
        }
    }
}
