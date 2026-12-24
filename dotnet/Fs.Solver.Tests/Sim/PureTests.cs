// windDirection.ts, sliceRecording.ts and engineInfo.ts against Node 22 on generated inputs (goldens/pure.bin.gz,
// made by make-pure.mjs). The recorded runs reach few of their branches.
using System.IO.Compression;
using Fs.Solver.Core;
using Fs.Solver.Scenario;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;
using Map = System.Collections.Generic.OrderedDictionary<string, object?>;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class PureTests
{
    static readonly Lazy<Map> Golden = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Sim", "goldens", "pure.bin.gz"));
        using var gz = new GZipStream(file, CompressionMode.Decompress);
        var bytes = new MemoryStream();
        gz.CopyTo(bytes);
        return (Map)Codec.DecodeValue(bytes.ToArray())!;
    });

    static IEnumerable<Map> Rows(string name) => ((List<object?>)Golden.Value[name]!).Cast<Map>();
    static double N(Map m, string key) => (double)m[key]!;

    /// <summary>
    /// What:  the change time, the turn fraction, the turned direction and the phase of a wind change.
    /// Why:   a change of the wind starts at another step than in TypeScript and the two fires part.
    /// ELI18: The C# wind change helpers give the same numbers as the TypeScript ones.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void WindDirectionHelpers_GeneratedInputs_EqualTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("small"))
        {
            // Act
            double t = WindDirection.WindDirectionTime(N(r, "seconds"), N(r, "duration"));
            double fraction = WindDirection.TurnFraction(N(r, "elapsed"));
            double turned = WindDirection.TurnDirection(N(r, "from"), N(r, "to"), N(r, "f"));
            var edit = new WindDirectionEdit { Id = "a", Dir = 0, Time = N(r, "time") };
            WindChangePhase phase = WindDirection.WindChangePhase(edit, N(r, "nowS"));

            // Assert
            Exact.Same(r["t"], t, $"small[{i}].t");
            Exact.Same(r["fraction"], fraction, $"small[{i}].fraction");
            Exact.Same(r["turned"], turned, $"small[{i}].turned");
            Exact.Same(r["phase"], phase, $"small[{i}].phase");
            i++;
        }
        Assert.AreEqual(300, i);
    }

    /// <summary>
    /// What:  the swings, the replaced forecast changes and the turned weather series of generated wind changes.
    /// Why:   the engine reads its wind from this series.
    /// ELI18: The C# program turns the wind forecast in the same way as the TypeScript program.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void ApplyWindDirection_GeneratedSeries_EqualsTypeScript()
    {
        // Arrange
        double start = N(Golden.Value, "start");
        int i = 0;

        foreach (Map r in Rows("wind"))
        {
            var series = Codec.Bind<WeatherSeries>(r["series"]);
            var edits = Codec.Bind<WindDirectionEdit[]>(r["edits"]);
            Map[] changes = ((List<object?>)r["changes"]!).Cast<Map>().ToArray();
            double[] times = ((List<object?>)r["times"]!).Cast<double>().ToArray();
            string at = $"wind[{i}]";

            // Act
            double? from = WindDirection.WindOverrideFrom(edits);
            var rerun = edits.Select(WindDirection.WindRerunFrom).Cast<object?>().ToList();
            var sorted = WindDirection.WindDirectionEdits(edits);
            var kept = WindDirection.ForecastSwingsKept<Map>(changes, c => N(c, "time"), start, edits);
            var (next, replaced) = WindDirection.ForecastSwingNotice<Map>(changes, c => N(c, "time"), start, edits, N(r, "now"));
            var swings = WindDirection.PlanSwings(series, start, edits);
            var user = WindDirection.UserWindChanges(series, start, edits, t => Weather.WeatherAt(series, t).WindSpeed10);
            var direction = times.Select(t => (object?)WindDirection.WindDirectionAt(series, start, edits, t)).ToList();
            WeatherSeries applied = WindDirection.ApplyWindDirection(series, start, edits);

            // Assert
            Exact.Same(r["from"], from, $"{at}.from");
            Exact.Same(r["rerun"], rerun, $"{at}.rerun");
            Exact.Same(r["sorted"], sorted, $"{at}.sorted");
            Exact.Same(r["kept"], kept.ToList(), $"{at}.kept");
            Exact.Same(r["notice"], new Map { ["next"] = next, ["replaced"] = replaced }, $"{at}.notice");
            Exact.Same(r["swings"], swings, $"{at}.swings");
            Exact.Same(r["user"], user, $"{at}.user");
            Exact.Same(r["at"], direction, $"{at}.at");
            Exact.Same(r["applied"], applied, $"{at}.applied");
            i++;
        }
        Assert.AreEqual(60, i);
    }

    /// <summary>
    /// What:  the 16-bit fields and smoke codes of the slice recorder, packed and unpacked.
    /// Why:   a recorded slice shows other winds and smoke than the run had.
    /// ELI18: The C# program makes a list of numbers small in the same way as the TypeScript program.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void PackFieldAndSmoke_GeneratedArrays_EqualTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("packs"))
        {
            int n = (int)N(r, "n"), offset = (int)N(r, "offset");
            var src = (float[])r["src"]!;
            var smoke = (float[])r["smoke"]!;
            var dst = new short[n + offset];
            var q = new short[n + offset];
            var unpacked = new float[n];
            var back = new float[n];

            // Act
            double scale = SliceRecording.PackField(src, n, dst, offset);
            SliceRecording.UnpackField(dst, offset, n, scale, unpacked);
            SliceRecording.PackSmoke(smoke, n, q, offset);
            SliceRecording.UnpackSmoke(q, offset, n, back);
            double[] codes = smoke.Select(x => SliceRecording.SmokeCode(x)).ToArray();

            // Assert
            Exact.Same(r["scale"], scale, $"packs[{i}].scale");
            Exact.Same(r["dst"], dst, $"packs[{i}].dst");
            Exact.Same(r["unpacked"], unpacked, $"packs[{i}].unpacked");
            Exact.Same(r["q"], q, $"packs[{i}].q");
            Exact.Same(r["back"], back, $"packs[{i}].back");
            Exact.Same(r["codes"], codes, $"packs[{i}].codes");
            i++;
        }
        Assert.AreEqual(120, i);
    }

    /// <summary>
    /// What:  the byte budget, the bytes of a sample, the field count and the error bound of the slice recorder.
    /// Why:   the recorder keeps another number of samples than TypeScript.
    /// ELI18: The C# program counts the memory of a recording in the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void SliceRecorderBytes_GeneratedSizes_EqualTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("budgets"))
        {
            var kind = Codec.Bind<RecordedKind>(r["kind"]);
            int points = (int)N(r, "points");

            // Act
            double budget = SliceRecording.SliceRecorderBudgetBytes(N(r, "history"));
            double bytes = SliceRecording.SliceSampleBytes(points, kind);
            int fields = SliceRecording.SliceFieldsOf(kind);
            double bound = SliceRecording.SliceFieldErrorBound(N(r, "scale"));

            // Assert
            Exact.Same(r["budget"], budget, $"budgets[{i}].budget");
            Exact.Same(r["bytes"], bytes, $"budgets[{i}].bytes");
            Exact.Same(r["fields"], fields, $"budgets[{i}].fields");
            Exact.Same(r["bound"], bound, $"budgets[{i}].bound");
            i++;
        }
        Assert.AreEqual(100, i);
    }

    /// <summary>
    /// What:  the tier choice from step times and the sentences about it and about durations.
    /// Why:   C# picks another quality tier than TypeScript, or says why in other words.
    /// ELI18: The C# program picks the same air model and writes the same sentence.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void AutoTuneAndTexts_GeneratedInputs_EqualTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("tune"))
        {
            var autoTune = r["autoTune"] is null ? null : Codec.Bind<EngineAutoTune>(r["autoTune"]);
            double? changedAt = (double?)r["changedAt"];
            string at = $"tune[{i}]";

            // Act
            AutoTuneDecision d = EngineInfoText.AutoTuneDecision((double[])r["times"]!, N(r, "duration"));
            string text = EngineInfoText.AutoTuneEventText(d);
            string wall = EngineInfoText.FormatWallDuration(N(r, "s"));
            string sim = EngineInfoText.FormatSimTime(N(r, "s"));
            string reason = EngineInfoText.TierReasonText(Codec.Bind<QualityTier>(r["tier"]), Codec.Bind<TierCause>(r["cause"]), autoTune, changedAt, N(r, "duration"));

            // Assert
            Exact.Same(r["decision"], d, $"{at}.decision");
            Exact.Same(r["text"], text, $"{at}.text");
            Exact.Same(r["wall"], wall, $"{at}.wall");
            Exact.Same(r["sim"], sim, $"{at}.sim");
            Exact.Same(r["reason"], reason, $"{at}.reason");
            i++;
        }
        Assert.AreEqual(300, i);
    }

    /// <summary>
    /// What:  the median time between weather stamps and the names of the spread models.
    /// Why:   the engine information panel says other things than in TypeScript.
    /// ELI18: The C# program gives the same facts about the weather and the fire model.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void MedianStampAndModelNames_GeneratedInputs_EqualTypeScript()
    {
        // Arrange
        var stamps = Rows("stamps").ToArray();
        var names = Rows("names").ToArray();

        // Act
        double[] medians = stamps.Select(r => EngineInfoText.MedianStampS(new WeatherSeries
        {
            Kind = default,
            Source = "",
            Location = default!,
            Timezone = "",
            Hours = ((double[])r["times"]!).Select(t => new WeatherHour { Time = t, Temperature = 0, RelativeHumidity = 0, WindSpeed10 = 0, WindDir10 = 0 }).ToArray(),
        })).ToArray();
        string[] spread = names.Select(r => EngineInfoText.SpreadModelName(Codec.Bind<FuelFamily>(r["family"]), Codec.Bind<HeathModel>(r["heath"]))).ToArray();

        // Assert
        for (int i = 0; i < stamps.Length; i++) Exact.Same(stamps[i]["median"], medians[i], $"stamps[{i}]");
        CollectionAssert.AreEqual(names.Select(r => (string)r["name"]!).ToArray(), spread);
    }

    /// <summary>
    /// What:  the spread models in use over a generated fuel map, with their cells and shares, in order.
    /// Why:   the engine information lists other models than the fire uses.
    /// ELI18: The C# program counts the fuel cells of each fire model in the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void SpreadModelUse_GeneratedFuelMaps_EqualsTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("uses"))
        {
            // Act
            SpreadModelUse[] use = EngineInfoText.SpreadModelUse((byte[])r["type"]!, (byte[]?)r["cls"], Codec.Bind<HeathModel>(r["heath"]));

            // Assert
            Exact.Same(r["use"], use, $"uses[{i}]");
            i++;
        }
        Assert.AreEqual(80, i);
    }

    /// <summary>
    /// What:  the memory parts of the engine information, in their fixed order, a missing part as zero.
    /// Why:   the statistics screen shows the bytes of one part under the name of another.
    /// ELI18: The C# program lists the memory in the same order as the TypeScript program.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void EngineMemory_GeneratedReports_EqualsTypeScript()
    {
        // Arrange
        int i = 0;

        foreach (Map r in Rows("memory"))
        {
            var report = Codec.Bind<SimMemoryReport>(r["report"]);

            // Act
            EngineMemoryInfo info = EngineInfoText.EngineMemory(report, N(r, "at"));

            // Assert
            Exact.Same(r["info"], info, $"memory[{i}]");
            i++;
        }
        Assert.AreEqual(30, i);
    }
}
