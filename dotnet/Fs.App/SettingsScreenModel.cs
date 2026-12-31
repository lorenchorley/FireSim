// The texts of the Settings screen that are worked out, not typed in: the links of the attributions, the performance hint
// and the warning under Picture quality. From src/ui/screens/settings.ts, src/render/qualityGuess.ts and the link tables of
// Fs.Scenario (RecordKit.cs).
using System.Globalization;
using System.Text.RegularExpressions;
using Licences = Fs.Scenario.Licences;
using Providers = Fs.Scenario.Providers;
using ScenarioParams = Fs.Scenario.ScenarioParams;

namespace Fs.App;

public sealed record AttributionLink(string Label, string Url);

/// <summary>This phone's cores and memory (GB); null when the browser does not say.</summary>
public sealed record DeviceFacts(double? Cores, double? MemoryGb);

/// <summary>The tier ("low", "medium", "high") Auto would pick, and the numbers it used.</summary>
public sealed record PhoneGuess(string Tier, double? Cores, double? MemoryGb);

public static partial class SettingsScreenModel
{
    public const string CC_BY_4_URL = "https://creativecommons.org/licenses/by/4.0/";

    public static readonly IReadOnlyDictionary<string, string> PROVIDER_URLS = new Dictionary<string, string>
    {
        ["spatial"] = Providers.Spatial.Url!,
        ["dccceew"] = Providers.Dccceew.Url!,
        ["npws"] = Providers.Npws.Url!,
        ["planning"] = Providers.Planning.Url!,
        ["awsTerrain"] = Providers.AwsTerrain.Url!,
        ["meta"] = Providers.Meta.Url!,
        ["openMeteo"] = Providers.OpenMeteo.Url!,
    };

    public static readonly IReadOnlyDictionary<string, string> LICENCE_URLS = new Dictionary<string, string>
    {
        ["ccBy"] = Licences.CcBy.Url!,
        ["publicDomain"] = Licences.PublicDomain.Url!,
        ["openMeteo"] = Licences.OpenMeteo.Url!,
    };

    public static IReadOnlyList<AttributionLink> AttributionLinks(Attribution a)
    {
        var output = new List<AttributionLink>();
        void Add(string label, string url)
        {
            if (!output.Any(l => l.Url == url)) output.Add(new AttributionLink(label, url));
        }

        var n = $"{a.Name} {a.Provider}";
        bool Has(string pattern) => Regex.IsMatch(n, pattern);
        var openMeteo = a.Name.StartsWith("Open-Meteo", StringComparison.Ordinal);
        if (Has("Spatial Services")) Add("Provider", PROVIDER_URLS["spatial"]);
        else if (Has("SVTM|Climate Change, Energy") && !Has("National Parks")) Add("Provider", PROVIDER_URLS["dccceew"]);
        else if (Has("National Parks")) Add("Provider", PROVIDER_URLS["npws"]);
        else if (Has("Planning")) Add("Provider", PROVIDER_URLS["planning"]);
        else if (Has("Terrain Tiles|SRTM")) Add("Provider", PROVIDER_URLS["awsTerrain"]);
        else if (Has("World Resources Institute")) Add("Provider", PROVIDER_URLS["meta"]);
        else if (openMeteo) Add("Provider", PROVIDER_URLS["openMeteo"]);
        if (openMeteo) Add("Licence", LICENCE_URLS["openMeteo"]);
        else if (Has("Terrain Tiles|SRTM")) Add("Licence", LICENCE_URLS["publicDomain"]);
        else if (a.Licence.Contains("CC BY 4.0", StringComparison.Ordinal)) Add("Licence", CC_BY_4_URL);
        return output;
    }

    /// <summary>What "Detail of the land" does. Only a computer has this row.</summary>
    public const string PICTURE_QUALITY_HINT =
        "Auto picks from this computer's cores and memory; Detail also asks for High. High draws more terrain and trees and needs more memory; the picture still lowers its resolution by itself if the frame rate stays under 30, unless you switch that off. Applies to the next model you build.";

    /// <summary>High at 8 or more cores and 6 GB or more, Low at 4 or fewer cores or 3 GB or less; a missing value counts as 4.</summary>
    public static PhoneGuess GuessPhone(DeviceFacts f)
    {
        var cores = f.Cores ?? 4;
        var mem = f.MemoryGb ?? 4;
        var tier = cores >= 8 && mem >= 6 ? "high" : cores <= 4 || mem <= 3 ? "low" : "medium";
        return new PhoneGuess(tier, f.Cores, f.MemoryGb);
    }

    /// <summary>The line under Picture quality when the picture would be High on a phone guessed Low, else null.</summary>
    public static string? PictureQualityNote(PictureQuality pictureQuality, PerformanceMode performance, PhoneGuess phone, string? noun = null)
    {
        if (SettingsModel.ResolveRenderQuality(pictureQuality, performance) != "high" || phone.Tier != "low") return null;
        static string N(double v) => v.ToString(CultureInfo.InvariantCulture);
        var cores = phone.Cores is { } c ? $"{N(c)} {(c == 1 ? "core" : "cores")}" : "cores not reported";
        var memory = phone.MemoryGb is { } m ? $"{N(m)} GB" : "memory not reported";
        return $"This {noun ?? ThisDevice.Noun} looks like a Low device ({cores}, {memory}). High may run slowly or close the app.";
    }

    /// <summary>What the performance modes change, read from the profiles and the builder's cell rule.</summary>
    /// <param name="picture">False on a phone, where the smoke and the trees have their own settings.</param>
    public static string PerformanceHint(bool picture = true)
    {
        var saver = SettingsModel.PerformanceProfileOf(PerformanceMode.Battery);
        var bal = SettingsModel.PerformanceProfileOf(PerformanceMode.Auto);
        var det = SettingsModel.PerformanceProfileOf(PerformanceMode.Quality);
        var maxKm = (int)(ScenarioParams.HighDetailMaxExtentM / 1000);
        var detCell = SetupModel.DetailCell(maxKm, Detail.Normal, SetupModel.TierOf(det.Tier));
        var saverWind = SetupModel.DetailCell(maxKm, Detail.Normal, SetupModel.TierOf(saver.Tier)).TwoD ? ", simple 2-D wind" : "";
        static string N(int x) => x.ToString("#,##0", CultureInfo.InvariantCulture);
        return $"Saver: up to {N(saver.MaxEmbers)} embers instead of {N(bal.MaxEmbers)}{(saver.Smoke || !picture ? "" : ", no smoke")}{saverWind}, for long runs on battery. " +
            $"Detail: up to {N(det.MaxEmbers)} embers and {detCell.CellM.ToString(CultureInfo.InvariantCulture)} m cells for areas up to {maxKm} km (the {ThisDevice.Noun} gets warmer). Applies to the next model you build.";
    }
}
