namespace Fs.App;

/// <summary>What the texts call the device that the person holds or sits at: "this phone". A shell sets it at its start, before the first screen.</summary>
public static class ThisDevice
{
    public static string Noun { get; set; } = "phone";
    public static string Title => $"{char.ToUpperInvariant(Noun[0])}{Noun[1..]}";

    /// <summary>A text that speaks of the hand: <paramref name="touch"/> for fingers, <paramref name="mouse"/> on a computer.</summary>
    public static string Say(string touch, string mouse) => Noun == "computer" ? mouse : touch;
    public static string Tap => Say("tap", "click");
    public static string TapTitle => Say("Tap", "Click");
}
