// The URL parameters of the app (src/main.ts): mock, theme, contrast, notice, debug; "scene" is added for the port.
namespace Fs.App;

public sealed record AppParams
{
    public bool Mock { get; init; }
    /// <summary>"light", "dark" or null.</summary>
    public string? Theme { get; init; }
    public bool HighContrast { get; init; }
    public bool Notice { get; init; }
    public bool Debug { get; init; }
    /// <summary>"3d" or "2d" chooses the map. Without it the demo engine has the 2-D map and the real one the 3-D map.</summary>
    public string? Scene { get; init; }

    /// <summary>"computer" or "phone": which of the two picture sections Settings shows. Without it, what the shell says of itself.</summary>
    public string? Device { get; init; }

    public bool OnComputer => Device is null ? ThisDevice.Noun == "computer" : Device == "computer";

    public string MapKind => Scene is "2d" or "3d" ? Scene : Mock ? "2d" : "3d";

    public static AppParams Parse(string url)
    {
        var values = new Dictionary<string, string>();
        var start = url.IndexOf('?');
        var query = start < 0 ? "" : url[(start + 1)..].Split('#')[0];
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = Uri.UnescapeDataString(eq < 0 ? part : part[..eq]);
            values.TryAdd(key, eq < 0 ? "" : Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' ')));
        }

        var theme = values.GetValueOrDefault("theme");
        return new AppParams
        {
            Mock = values.GetValueOrDefault("mock") is "1" or "true",
            Theme = theme is "light" or "dark" ? theme : null,
            HighContrast = values.GetValueOrDefault("contrast") == "high",
            Notice = values.ContainsKey("notice"),
            Debug = values.ContainsKey("debug"),
            Scene = values.GetValueOrDefault("scene"),
            Device = values.GetValueOrDefault("device") is "computer" or "phone" ? values["device"] : null,
        };
    }
}
