// The words of the application about how a fire can be attacked and about cliffs: one source for the key, the statistics, the
// glossary, the list of layers and the model card. They are not those of the TypeScript (docs/validity/dotnet-wording.md).
using System.Globalization;
using Fs.App.Screens.Sim;

namespace Fs.App;

/// <summary>One class of fireline intensity, from <paramref name="From"/> kW/m to the start of the next. Meaning: how the fire can be attacked.</summary>
public sealed record IntensityClass(double From, string Colour, string Meaning);

/// <summary>The classes of fireline intensity. About: under the key. MapNote: under the key of the map, null keeps the words of the map.</summary>
public sealed record IntensityTable(string About, string? MapNote, IReadOnlyList<IntensityClass> Classes)
{
    /// <summary>
    /// The limits of attack are those of the NSW RFS table for forest of 2014 (fuel of 20 t/ha), as copied in the AFDRS Research Prototype
    /// report of 2019, table 2.5: offensive operations up to 500 kW/m, parallel attack up to 2,000, indirect attack above. "Crown fire
    /// likely" is the CFA readiness level from 10,000 kW/m (table 2.9). "Uncontrollable" is a word of this application.
    /// Quoted in docs/research/10-firefighter-education.md, 4.4.
    /// </summary>
    public static readonly IntensityTable NswRfs2014 = new(
        "Energy released per metre of fire edge. Limits of attack: NSW RFS table for forest (2014), as copied in a national report of 2019.",
        "Limits of attack: NSW RFS table for forest (2014), as copied in a national report of 2019; approximate. Intensity is at the time the fire arrived.",
        [
            new(0, "#bfe3a1", "Attack usually possible"),
            new(500, "#f7e36b", "Too intense for direct attack"),
            new(2000, "#f6a13a", "Indirect attack recommended"),
            new(4000, "#e4572e", "Indirect attack recommended"),
            new(10000, "#a51d2d", "Crown fire likely"),
            new(30000, "#4d0b2e", "Uncontrollable"),
        ]);

    internal static string Num(double v) => v.ToString("#,##0", CultureInfo.InvariantCulture);

    /// <summary>"&lt; 500", "500 – 2,000", "> 30,000".</summary>
    public string Range(int i) =>
        i == 0 ? $"< {Num(Classes[1].From)}" : i == Classes.Count - 1 ? $"> {Num(Classes[i].From)}" : $"{Num(Classes[i].From)} – {Num(Classes[i + 1].From)}";

    /// <summary>How a fire of this intensity (kW/m) can be attacked, as a note that starts in lower case.</summary>
    public string MeaningOf(double kwm)
    {
        var words = (Classes.LastOrDefault(c => kwm >= c.From) ?? Classes[0]).Meaning;
        return char.ToLowerInvariant(words[0]) + words[1..];
    }

    public ClassesLegend Legend() => new("Fireline intensity", "kW/m", About, [.. Classes.Select((c, i) => new LegendStop(c.Colour, Range(i), Note: c.Meaning))]);
}

/// <summary>The words that differ from the TypeScript. A comparison with it passes its own set.</summary>
public sealed record SafetyWords(IntensityTable Intensity, string LandformAbout)
{
    public static readonly SafetyWords Current = new(
        IntensityTable.NswRfs2014,
        "Gullies act like chimneys that fire races up. Ridge tops and spurs are exposed to the wind. In this app a cliff stops fire on the ground, but a real fire can get past one.");

    /// <summary>The glossary, "Intensity".</summary>
    public static readonly string IntensityHelp =
        $"Energy released per metre of fire edge. Under about {Limit(1)} kW/m crews can usually attack a forest fire. Above that it is too intense for direct attack, and parallel attack is recommended; " +
        $"above about {Limit(2)} kW/m, indirect attack (NSW RFS table for forest, 2014). Above {Limit(4)} kW/m crown fire is likely.";

    private static string Limit(int i) => IntensityTable.Num(IntensityTable.NswRfs2014.Classes[i].From);

    /// <summary>The list of layers, "Fire intensity".</summary>
    public const string IntensityLayerWhat = "How much heat the fire edge gave out at each place, sorted into classes that say how a fire can be attacked.";
    public const string IntensityLayerWhy = "It shows where a fire is too intense for direct attack, and where indirect attack is recommended.";

    /// <summary>The model's rule for cliffs, in the help. True while CliffNonFlammable is set and only trees do not open a wall.</summary>
    public const string CliffHelp =
        "In this app a cliff, or very steep ground, is a wall: fire on the ground cannot cross it, only embers do. " +
        "Real fires also get past cliffs, by ledges and gullies that this app does not see. Ground that stays unburnt above a cliff is not a sign of safety.";

    public const string CoarseTerrain =
        "Coarse terrain: real gully walls and cliffs are likely steeper than shown. Fire may run up gullies faster than here. A real cliff may be missing, and in this app a cliff stops fire on the ground.";

    private const string IntensityLayer = "intensity";

    /// <summary>The rows of the map's list of layers, with the words of this file.</summary>
    public static LayerCatalogData Apply(LayerCatalogData data) => data with
    {
        Rows = [.. data.Rows.Select(r => r.Id == IntensityLayer ? r with { What = IntensityLayerWhat, Why = IntensityLayerWhy } : r)],
    };

    /// <summary>The same for the list of layers of the model card.</summary>
    public static ModelLayerCatalog Apply(ModelLayerCatalog data) => data with
    {
        Groups = [.. data.Groups.Select(g => g with { Layers = [.. g.Layers.Select(l => l.Id == IntensityLayer ? l with { What = IntensityLayerWhat } : l)] })],
    };
}
