// Fixed texts of the screens. From src/ui/content.ts: the safety notice only so far (presets, replays, help, glossary and
// attributions come with the Setup and Settings screens).
namespace Fs.App;

public sealed record SafetyNoticeText(string Title, string Lead, IReadOnlyList<string> Points, string Accept);

public static class Content
{
    /// <summary>Bump when the safety notice wording changes, so users see and accept it again.</summary>
    public const int NOTICE_VERSION = 1;

    public static readonly SafetyNoticeText SAFETY_NOTICE = new(
        "Training aid only",
        "FireSim is an education tool for learning how bushfires behave in mountain country.",
        [
            "It is not an operational prediction. Do not use it to make decisions on a fireground.",
            "Always follow your Incident Controller, your Crew Leader and NSW RFS procedures.",
            "Models are simplified and can be wrong — especially on steep slopes, in gullies and in extreme weather, where real fires are often faster than any model.",
            "LACES first: Lookouts, Awareness, Communications, Escape routes, Safety refuges.",
        ],
        "I understand — training use only");
}
