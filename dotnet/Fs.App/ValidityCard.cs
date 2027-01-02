// The validation card of "How sure are we?": its words. From src/ui/validityCard.ts. The figures are in validity-card.json. The checks
// are those of the C# engine (Fs.Solver.Tests/Validity/last-run.json); the claims and the grid study are those of src/sim/validation/card.json.
// ValidityFiguresTests works each figure out again from its source.
using System.Globalization;
using System.Text.Json;

namespace Fs.App;

/// <summary>The day of the run of the checks, and the commit that was run.</summary>
public sealed record CardRun(string RanAt, string Commit);

public sealed record CardClaims(int Total, int Checked, int Partly, int Unchecked, int KnownGap);

public sealed record CardProperties(int Total, int Hold, int Findings);

public sealed record CardGoldens(int Total, int Hold, string[] Tiers);

/// <summary>The scenarios of the specification (V1 to V22, the edits of the fuel) in whole runs.</summary>
public sealed record CardScenarios(int Total, int Hold);

public sealed record CardFuzz(int Cases);

public sealed record CardConvergence(string Site, bool Embers, double[] CellsM, double Hours, double AreaPct, double BlocksPct);

/// <summary>Runs with the Standard or the High tier against the same run with the Fast one: the least and the most difference in the burnt area at the end.</summary>
public sealed record CardTiers(int Compared, int LeastPct, int MostPct);

/// <summary>Recorded runs of the earlier version that this version repeats to the last bit (WholeRunTests), the longest in hours.</summary>
public sealed record CardSameFire(int Runs, int Hours, string[] Places);

/// <summary>The shape of validity-card.json. What no run has recorded yet is null.</summary>
public sealed record CardData(
    string? Release,
    CardRun? Run,
    CardClaims Claims,
    CardProperties? Properties,
    CardScenarios? Scenarios,
    CardGoldens? Goldens,
    CardFuzz? Fuzz,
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
        var facts = new List<CardFact>();
        if (p is not null)
            facts.Add(new CardFact(
                "val-properties",
                "Properties that must hold",
                $"{p.Hold} of {p.Total} hold",
                "Turn the map, add wind, add moisture, put in a firebreak, change something later, refine the grid or the step: the result must change the way it should. " +
                $"Run on random made-up terrains and on two real places{(p.Findings > 0 ? $"; {N(p.Findings, "case", "cases")} came out just outside the band set beforehand and {(p.Findings == 1 ? "is" : "are")} kept as a known finding" : "")}."));
        if (c.Scenarios is { } v)
            facts.Add(new CardFact(
                "val-scenarios",
                "Scenarios of the specification",
                $"{v.Hold} of {v.Total} checks pass",
                "Whole runs: slopes, ridge crests, gullies, winds of the day and the night, spotting distances, wind changes, recent burns, junctions, plumes, fuel breaks, going back in time. " +
                "The specification is our own, and real fires were not used."));
        if (g is not null)
            facts.Add(new CardFact(
                "val-golden",
                "Fixed scenarios",
                $"{g.Hold} of {g.Total} the same",
                $"{N(g.Total, "scenario", "scenarios")} (flat, slope, ridge, wind change, Katoomba in the {(g.Tiers.Length > 1 ? "Fast and Standard tiers" : "Fast tier")}) against the results that the earlier version stored. The same means that every figure is within 1{NB}%."));
        if (c.Fuzz is { } fuzz)
            facts.Add(new CardFact(
                "val-stress",
                "Random stress cases",
                $"{fuzz.Cases} run",
                "Gale and calm, bone dry and saturated, steep and flat, ignitions at an edge or a corner. No number went wrong, no area was impossible, no burnt cell un-burnt, and no Head fire speed stayed on the screen after the fire had stopped."));
        facts.Add(new CardFact(
            "val-claims",
            "Claims in the register",
            $"{c.Claims.Total}",
            $"What this app says about the fire, the wind and its data, each with its source and, where there is one, the check on it. At the last count, made with the earlier version: {c.Claims.Checked} checked, {c.Claims.Partly} partly, {c.Claims.Unchecked} not checked, {c.Claims.KnownGap} known gaps."));

        var missing = p is null || c.Scenarios is null || g is null || c.Fuzz is null;

        var grid = c.Convergence.Select(x => new CardBullet(
            "note",
            $"{x.Site}, {Num(x.Hours)} hours, {(x.Embers ? "with" : "without")} embers: {Num(x.CellsM[1])}{NB}m cells burn {MoreOrLess(x.AreaPct)} than {Num(x.CellsM[0])}{NB}m cells, and {Num(x.BlocksPct)}{NB}% of the 60{NB}m blocks that either run burnt are burnt in both."));

        var output = new List<CardBlock>
        {
            new CardText(
                (c.Run is { } run ? $"The checks below were run with this version of the app (commit {run.Commit}). " : "The checks were not run yet with this version of the app. ") +
                $"This version is a new program for the model of the earlier version{(c.Release is null ? "" : $" ({c.Release})")}. " +
                (c.SameFire is { } s ? $"In {s.Runs} recorded runs at {string.Join(" and ", s.Places)}, the longest of {s.Hours} hours, both versions gave exactly the same fire." : "Nothing recorded shows that both give the same fire.")),
            new CardFacts(facts.ToArray(), c.Run is null ? "Not checked yet with this version" : $"Checked with this version (the run of {Day(c.Run.RanAt)})"),
        };
        if (missing) output.Add(new CardText("Not recorded yet for this version: the properties that must hold, the scenarios of the specification, the fixed scenarios and the random stress cases.", "warn"));
        if (c.Fires.Length > 0) output.Add(new CardBullets("Compared with measured fires", c.Fires.Select(t => new CardBullet("note", t)).ToArray()));
        output.Add(new CardBullets("How far a finer grid changes the answer",
            [.. grid, new CardBullet("note", "Finer cells are a different setting of the same model, not a more accurate one: nothing shows which is closer to a real fire. These runs were made with the earlier version.")]));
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
