// The per-release validation card of "How sure are we?": its words. From src/ui/validityCard.ts. The figures are in
// validity-card.json. The checks were run with the TypeScript, so they are those of src/sim/validation/card.json; what is only
// true of the C# engine is said there too. ValidityFiguresTests works each figure out again from its source.
using System.Globalization;
using System.Text.Json;

namespace Fs.App;

public sealed record CardRun(string RanAt, string Node, string Platform);

public sealed record CardClaims(int Total, int Checked, int Partly, int Unchecked, int KnownGap);

public sealed record CardProperties(int Total, int Hold, int Findings);

public sealed record CardGoldens(int Total, int Hold, string[] Tiers);

public sealed record CardFuzz(int Cases, int Findings);

public sealed record CardEngines(bool Same, int ScenariosIdentical, int Scenarios, int Marks, string Browser, double MaxRelativePct);

public sealed record CardConvergence(string Site, bool Embers, double[] CellsM, double Hours, double AreaPct, double BlocksPct);

/// <summary>Runs with the Standard or the High tier against the same run with the Fast one: the least and the most difference in the burnt area at the end.</summary>
public sealed record CardTiers(int Compared, int LeastPct, int MostPct);

/// <summary>Recorded runs of the earlier version that this version repeats to the last bit (WholeRunTests), the longest in hours.</summary>
public sealed record CardSameFire(int Runs, int Hours, string[] Places);

/// <summary>The shape of card.json (src/sim/validation/cardData.ts). What a release has not recorded yet is null.</summary>
public sealed record CardData(
    string? Release,
    CardRun? Run,
    CardClaims Claims,
    CardProperties? Properties,
    CardGoldens? Goldens,
    CardFuzz? Fuzz,
    CardEngines? Engines,
    CardConvergence[] Convergence,
    CardTiers Tiers,
    string[] Fires,
    string[] Studies,
    string[] KnownGaps,
    CardSameFire? SameFire = null);

public static class ValidityCard
{
    private const string NB = "\u00a0";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Lazy<CardData> Embedded = new(() =>
    {
        using var stream = typeof(ValidityCard).Assembly.GetManifestResourceStream("FireSim.validity-card.json")
            ?? throw new InvalidOperationException("card.json is not in this build.");
        return JsonSerializer.Deserialize<CardData>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    });

    /// <summary>card.json of this build.</summary>
    public static CardData Data => Embedded.Value;

    private static string Num(double v) => Datasets.JsNumber(v);
    private static string Day(string iso) => iso.Length > 10 ? iso[..10] : iso;
    private static string N(int v, string one, string many) => $"{v.ToString(Inv)} {(v == 1 ? one : many)}";

    /// <summary>"10 % more" or "52 % less": how much more area the finer cells burn.</summary>
    private static string MoreOrLess(double pct) => pct == 0 ? "the same area" : $"{Num(Math.Abs(pct))}{NB}% {(pct > 0 ? "more" : "less")} area";

    /// <summary>What is not known, or known to be wrong. It stands near the top of the section, before what was checked.</summary>
    public static CardBullets KnownFaults(CardData c) => new("Not known, or known to be wrong", c.KnownGaps.Select(t => new CardBullet("issue", t)).ToArray());

    /// <summary>The blocks of the card for "How sure are we?": what the checks did, the grid study, the tiers.</summary>
    public static CardBlock[] ValidityBlocks(CardData c)
    {
        var p = c.Properties;
        var g = c.Goldens;
        var e = c.Engines;
        var facts = new List<CardFact>();
        if (p is not null)
            facts.Add(new CardFact(
                "val-properties",
                "Properties that must hold",
                $"{p.Hold} of {p.Total} hold",
                "Turn the map, add wind, add moisture, put in a firebreak, change something later, refine the grid or the step: the result must change the way it should. " +
                $"Run on random made-up terrains and on two real places{(p.Findings > 0 ? $"; {N(p.Findings, "case", "cases")} came out just outside the band set beforehand and {(p.Findings == 1 ? "is" : "are")} kept as a known finding" : "")}."));
        if (g is not null)
            facts.Add(new CardFact(
                "val-golden",
                "Fixed scenarios",
                $"{g.Hold} of {g.Total} recorded",
                $"{N(g.Total, "scenario", "scenarios")} (flat, slope, ridge, wind change, Katoomba in the {(g.Tiers.Length > 1 ? "Fast and Standard tiers" : "Fast tier")}) were recorded for the first time in this run, so there is no earlier result to compare with."));
        if (c.Fuzz is { } fuzz)
            facts.Add(new CardFact(
                "val-stress",
                "Random stress cases",
                $"{fuzz.Cases} run",
                $"Gale and calm, bone dry and saturated, steep and flat, ignitions at an edge or a corner. No number went wrong, no area was impossible, no burnt cell un-burnt{(fuzz.Findings > 0 ? $"; in {N(fuzz.Findings, "case", "cases")} the Head fire speed stayed on the screen after the fire had stopped. This version no longer shows it then" : "")}."));
        if (e is not null)
            facts.Add(new CardFact(
                "val-engines",
                "Same result in a browser",
                e.Same ? "Identical" : $"{e.ScenariosIdentical} of {e.Scenarios} identical",
                e.Same
                    ? $"{N(e.Scenarios, "scenario", "scenarios")} run in Node and in a browser worker ({e.Browser}) gave the same result at all {e.Marks} marks. No phone was tried."
                    : $"{N(e.Scenarios, "scenario", "scenarios")} run in Node and in a browser worker ({e.Browser}); {e.ScenariosIdentical} gave the same result at every mark, the others are not identical (burnt area, head rate and arrival times {(e.MaxRelativePct == 0 ? "show no difference above 0.01" : $"agree within {Num(e.MaxRelativePct)}")}{NB}%). No phone was tried."));
        facts.Add(new CardFact(
            "val-claims",
            "Claims in the register",
            $"{c.Claims.Total}",
            $"What this app says about the fire, the wind and its data, each with its source and, where there is one, the check on it. At the time of this run: {c.Claims.Checked} checked, {c.Claims.Partly} partly, {c.Claims.Unchecked} not checked, {c.Claims.KnownGap} known gaps."));

        var missing = new List<string>();
        if (!(p is not null && g is not null && c.Fuzz is not null)) missing.Add("the properties that must hold, the fixed scenarios and the random stress cases");
        if (e is null) missing.Add("the same scenarios in a browser");

        var grid = c.Convergence.Select(x => new CardBullet(
            "note",
            $"{x.Site}, {Num(x.Hours)} hours, {(x.Embers ? "with" : "without")} embers: {Num(x.CellsM[1])}{NB}m cells burn {MoreOrLess(x.AreaPct)} than {Num(x.CellsM[0])}{NB}m cells, and {Num(x.BlocksPct)}{NB}% of the 60{NB}m blocks that either run burnt are burnt in both."));

        var output = new List<CardBlock>
        {
            new CardText(
                $"The checks below were run with the earlier version of this app{(c.Release is null ? "" : $" ({c.Release})")}. This version is a new program for the same model, and the checks were not run again with it. " +
                (c.SameFire is { } s ? $"In {s.Runs} recorded runs at {string.Join(" and ", s.Places)}, the longest of {s.Hours} hours, both versions gave exactly the same fire." : "Nothing recorded shows that both give the same fire.")),
            new CardFacts(facts.ToArray(), c.Run is null ? "Checked with the earlier version" : $"Checked with the earlier version (the run of {Day(c.Run.RanAt)})"),
        };
        if (missing.Count > 0) output.Add(new CardText($"Not recorded yet for this release: {string.Join("; ", missing)}.", "warn"));
        if (c.Fires.Length > 0) output.Add(new CardBullets("Compared with measured fires", c.Fires.Select(t => new CardBullet("note", t)).ToArray()));
        output.Add(new CardBullets("How far a finer grid changes the answer",
            [.. grid, new CardBullet("note", "Finer cells are a different setting of the same model, not a more accurate one: nothing shows which is closer to a real fire.")]));
        output.Add(new CardText(
            "The Fast, Standard and High settings give different fires. " +
            $"In {c.Tiers.Compared} test runs with Standard or High on two real places, the burnt area at the end differed from the one with Fast by {c.Tiers.LeastPct}{NB}% to {c.Tiers.MostPct}{NB}%, and nothing shows which setting is closest to a real fire."));
        if (c.Studies.Length > 0) output.Add(new CardBullets("What other measurements found", c.Studies.Select(t => new CardBullet("note", t)).ToArray()));
        output.Add(new CardText(
            c.Fires.Length > 0
                ? "Apart from what is named under \u201cCompared with measured fires\u201d, all of this compares the simulation with its own formulas, with published rules of thumb, with a finer run of itself or with itself turned or changed. No recorded bushfire has been compared."
                : "All of this compares the simulation with its own formulas, with published rules of thumb, with a finer run of itself or with itself turned or changed. None of it compares it with a recorded fire.",
            "warn"));
        return [.. output];
    }
}
