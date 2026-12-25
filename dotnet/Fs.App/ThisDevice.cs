namespace Fs.App;

/// <summary>What the texts call the device that the person holds or sits at: "this phone". A shell sets it at its start, before the first screen.</summary>
public static class ThisDevice
{
    public static string Noun { get; set; } = "phone";
    public static string Title => $"{char.ToUpperInvariant(Noun[0])}{Noun[1..]}";
}
