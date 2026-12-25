// The command line of the Windows program. Without arguments: the data folder of the user, the normal start page.
namespace Fs.Desktop;

public sealed record Options
{
    public const string Usage = """
        FireSim.exe [options]

          --data=FOLDER     keep preferences, downloads and the web view's files here
                            (default: FireSim in the user's local application data)
          --query=TEXT      parameters of the start page, for example  theme=dark&debug=1
          --size=WxH        size of the window, in pixels of the screen (the size is then not remembered)
          --help            this text
        """;

    public required string DataFolder { get; init; }
    public string Query { get; init; } = "";
    public Size? Size { get; init; }
    public bool Help { get; init; }

    /// <summary>Throws <see cref="ArgumentException"/> for an option that is not known.</summary>
    public static Options Parse(IReadOnlyList<string> args)
    {
        var o = new Options { DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FireSim") };
        foreach (var arg in args)
        {
            var eq = arg.IndexOf('=');
            var (name, value) = eq < 0 ? (arg, "") : (arg[..eq], arg[(eq + 1)..]);
            o = name switch
            {
                "--data" when value.Length > 0 => o with { DataFolder = Path.GetFullPath(value) },
                "--query" => o with { Query = value.TrimStart('?') },
                "--size" => o with { Size = ParseSize(value) },
                "--help" or "-h" or "/?" => o with { Help = true },
                _ => throw new ArgumentException($"Unknown option: {arg}"),
            };
        }

        return o;
    }

    private static Size ParseSize(string value)
    {
        var parts = value.Split('x');
        if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w is >= 300 and <= 10000 && h is >= 300 and <= 10000)
            return new Size(w, h);
        throw new ArgumentException($"--size needs a width and a height, such as 1280x800, not \"{value}\"");
    }
}
