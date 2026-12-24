// The colours of the keys of the air views: the same values as Fs.Map/bridge/air/airColours.ts, which draws with them.
namespace Fs.App.Analysis;

public static class AirColours
{
    public const string Sinking = "#8f5bff";
    public const string Level = "#dfe7ee";
    public const string Rising = "#12d6b8";

    /// <summary>Section: strong sinking to strong rising.</summary>
    public static readonly string[] Section = ["#5b2a9d", "#a98fd6", "#eef1f4", "#6fc4bb", "#00695f"];

    /// <summary>Run B much earlier to much later; for wind, much stronger to much weaker in run B.</summary>
    public static readonly string[] Difference = ["#12467f", "#6fa3d0", "#f3f3ef", "#b99a6b", "#5f3d10"];

    public const string Both = "#6fa3d0";
    public const string OnlyLight = "#ffffff";
    public const string OnlyDark = "#2b3036";
}
