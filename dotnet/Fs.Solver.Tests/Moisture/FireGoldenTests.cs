// The point fire models and the FBI against the TypeScript in Node 22, on generated inputs (behaviour.bin.gz).
// They call the spread kernels of lane P3.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;

namespace Fs.Solver.Tests.Moisture;

using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

[TestClass]
public sealed class FireGoldenTests
{
    static Tree? cache;

    static Tree File => cache ??= Golden.Load("behaviour.bin.gz");

    static readonly Dictionary<string, Func<double[], double>> Functions = new()
    {
        ["fbiFromMetric"] = a => Fbi.FbiFromMetric(a[1], (a[0] < 4 ? Fbi.FbiTablesFbitg : Fbi.FbiTablesPyroxl2024)[(FbiTableId)((int)Math.Truncate(a[0]) % 4)]),
        ["ffdi"] = a => Mcarthur.Ffdi(a[0], a[1], a[2], a[3]),
        ["mk5RosMh"] = a => Mcarthur.Mk5(a[0], a[1]).RosMh,
        ["mk5FlameHeight"] = a => Mcarthur.Mk5(a[0], a[1]).FlameHeight,
        ["mk5SpottingKm"] = a => Mcarthur.Mk5(a[0], a[1]).SpottingKm,
        ["spottingRaw"] = a => Spotting.SpottingRaw(a[0], a[1], a[2]),
        ["spottingEnvelope"] = a => Spotting.SpottingEnvelope(a[0], a[1], a[2]),
        ["vesta2012PhiM"] = a => Vesta2012.Vesta2012PhiM(a[0]),
        ["vesta2012R0"] = a => Vesta2012.Vesta2012R0(a[0], a[1], a[2], a[3], a[4], a[5]),
        ["vesta2012Ros"] = a => Vesta2012.Vesta2012Ros(a[0], a[1], a[2], a[3], a[4], a[5], a[6]),
    };

    public static IEnumerable<string> Names => Golden.Map(File["fire"]).Keys;

    /// <summary>
    /// What:  one numeric function of the fire indices gives the TypeScript bits on the generated inputs.
    /// Why:   the comparison models and the spotting distance are shown to the trainee; no recording calls them alone.
    /// ELI18: C# and TypeScript calculate the same function with the same numbers. The two answers are the same.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Names))]
    [TestCategory("FireModels")]
    public void IndexFunction_GeneratedInputs_HaveTheTypeScriptBits(string name)
    {
        // Arrange
        var entry = Golden.Map(Golden.Map(File["fire"])[name]);
        int arity = (int)Golden.Number(entry["arity"]);
        var args = (double[])entry["args"]!;
        var expected = (double[])entry["out"]!;

        // Act
        string? first = null;
        for (int r = 0; r < expected.Length && first == null; r++)
        {
            double[] a = args[(r * arity)..((r + 1) * arity)];
            double got = Functions[name](a);
            if (!Golden.Same(expected[r], got)) first = FormattableString.Invariant($"{name}({string.Join(", ", a)}): TypeScript {expected[r]:R}, C# {got:R}");
        }

        // Assert
        Assert.IsNull(first, first);
    }

    static FuelFamily? Forced(string fn) => fn switch
    {
        "vestaMk2" => FuelFamily.Vesta2,
        "grassland" => FuelFamily.Grass,
        "heath" => FuelFamily.Heath,
        "pine" => FuelFamily.Pine,
        _ => null,
    };

    static object? Run(string fn, FireBehaviourInput input, FireModelOptionsPatch? opts)
    {
        switch (fn)
        {
            case "fireBehaviour": return Behaviour.FireBehaviour(input, opts);
            case "vestaMk2": return Behaviour.VestaMk2(input, opts);
            case "grassland": return Behaviour.Grassland(input, opts);
            case "heath": return Behaviour.Heath(input, opts);
            case "pine": return Behaviour.Pine(input, opts);
            case "vesta2012": return Behaviour.Vesta2012Behaviour(input);
            case "mcArthurMk5": return Behaviour.McArthurMk5Behaviour(input);
            default:
                var s = Behaviour.HeathModelSpread(input);
                return new Tree { ["refit"] = s.Refit, ["v1"] = s.V1, ["ratio"] = s.Ratio, ["showSpread"] = s.ShowSpread };
        }
    }

    /// <summary>
    /// What:  the object API of the point fire models, with its forced families and switches, on random inputs.
    /// Why:   the explanation panels read these outputs; a wrong default or branch gives a wrong number on screen.
    /// ELI18: C# calculates one fire in one place and gets the same answer as TypeScript, for many different places.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    [DoNotParallelize] // the options are those of the whole process while the model runs
    public void FireBehaviour_GeneratedInputs_HaveTheTypeScriptOutputs()
    {
        // Arrange
        var cases = Golden.List(File["behaviour"]);

        // Act
        var differences = new List<string>();
        for (int n = 0; n < cases.Count; n++)
        {
            var c = Golden.Map(cases[n]);
            string fn = (string)c["fn"]!;
            var input = Golden.Bind<FireBehaviourInput>(c["input"]);
            var opts = c.GetValueOrDefault("opts") is { } o ? Golden.Bind<FireModelOptionsPatch>(o) : null;
            object? got = Run(fn, input, opts);
            if (Golden.Diff(c["out"], got as Tree ?? Golden.AsTree(got), $"case {n} {fn}") is { } d) differences.Add(d);
            if (c.GetValueOrDefault("params") is { } p
                && Golden.Diff(p, Golden.AsTree(Behaviour.CellParamsFromInput(input, Forced(fn))), $"case {n} {fn} params") is { } e) differences.Add(e);
        }

        // Assert
        Assert.IsEmpty(differences, $"{differences.Count} differences: " + string.Join("; ", differences.Take(8)));
    }

    /// <summary>
    /// What:  the AFDRS-parity FBI, its rating and the FBI table for random fuels and weather hours.
    /// Why:   the fire danger rating on the screen comes from this function.
    /// ELI18: C# gives the same fire danger number as TypeScript for the same weather.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void AfdrsFbi_GeneratedHours_HaveTheTypeScriptOutputs()
    {
        // Arrange
        var cases = Golden.List(File["fbi"]);

        // Act
        var differences = new List<string>();
        for (int n = 0; n < cases.Count; n++)
        {
            var c = Golden.Map(cases[n]);
            var type = (FuelType)(int)Golden.Number(c["type"]);
            var w = Golden.Bind<WeatherHour>(c["w"]);
            var opts = Golden.Bind<AfdrsFbiOptions>(c["opts"]);
            var r = Fbi.AfdrsFbi(type, w, Golden.Number(c["lon"]), Golden.Number(c["df"]), Golden.Number(c["kbdi"]), opts);
            if (Golden.Diff(c["out"], Golden.AsTree(r), $"case {n}") is { } d) differences.Add(d);
            FbiTableId? table = Fbi.FbiTableFor(type, opts.FuelClass);
            if (Golden.Diff(c.GetValueOrDefault("table"), table is { } id ? Wire<FbiTableId>.Name(id) : null, $"case {n} table") is { } e) differences.Add(e);
        }

        // Assert
        Assert.IsEmpty(differences, $"{differences.Count} differences: " + string.Join("; ", differences.Take(8)));
    }

    /// <summary>
    /// What:  the rating name and colours of the FBI and the legacy McArthur names at their limits.
    /// Why:   an off-by-one limit would show "High" for a "Moderate" day.
    /// ELI18: each fire danger number gets the same word and the same colour as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void Ratings_AtTheLimits_EqualTheTypeScript()
    {
        // Arrange
        var ratings = Golden.List(File["ratings"]);
        var legacy = Golden.List(File["legacy"]);

        // Act
        var differences = new List<string>();
        foreach (object? node in ratings)
        {
            var c = Golden.Map(node);
            double v = Golden.Number(c["v"]);
            var shown = Fbi.FireDangerRating(v);
            var display = new Tree { ["rating"] = Wire<FireDangerRatingName>.Name(shown.Rating), ["colour"] = shown.Colour, ["border"] = shown.Border };
            if (Golden.Diff(c["display"], display, $"fbi {v}") is { } d) differences.Add(d);
            if (Golden.Diff(c["rating"], Wire<FireDangerRatingName>.Name(Fbi.RatingFromFbi(v)), $"fbi {v}") is { } e) differences.Add(e);
        }
        foreach (object? node in legacy)
        {
            var c = Golden.Map(node);
            double v = Golden.Number(c["v"]);
            if (Golden.Diff(c["rating"], Mcarthur.LegacyFfdiRating(v), $"ffdi {v}") is { } d) differences.Add(d);
        }

        // Assert
        Assert.IsEmpty(differences, string.Join("; ", differences));
    }
}
