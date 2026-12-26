// Every sentence of the slow-run sheet, from what was measured. From src/ui/paceSheetModel.ts.
using System.Globalization;
using Fs.App.Screens.Sim;
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record PaceSheetEngine(QualityTier Tier, bool Mock = false, EnginePerfInfo? Perf = null);

/// <param name="Desktop">The run computes on the desktop: the words change, the figures are the engine's own.</param>
public sealed record PaceSheetInput(PaceInfo? Pace, PaceSheetEngine? Engine, double RemainingS, bool Desktop = false);

/// <summary>Id is "air", "fire", "embers" or "other".</summary>
public sealed record PaceTimeRow(string Id, string Label, int Percent, string Text);

public sealed record PaceActions((double Speed, string Label)? PlayAt, (string Label, string Note)? Fast, string Pausing);

public sealed record PaceSheetView
{
    public required PaceLevel State { get; init; }
    public required string Title { get; init; }
    public required string Lead { get; init; }
    public required (string Question, string Answer) Result { get; init; }
    public (string Title, IReadOnlyList<PaceTimeRow> Rows)? Time { get; init; }
    public required IReadOnlyList<string> Reasons { get; init; }
    public PaceActions? Actions { get; init; }
    public string? End { get; init; }
    public required string Link { get; init; }
    public required string Footnote { get; init; }
}

public static class PaceSheetModel
{
    public const double ReasonShareAir = 0.4;
    public const double ReasonShareFire = 0.4;
    public const double ReasonShareEmbers = 0.25;
    public const double SLOWER_THAN_EARLIER = 0.75;

    public const string FAST_NOTE = "The fire is computed again from the last checkpoint, up to half an hour of fire ago, and comes out a little different.";
    public const string FAST_ANNOUNCEMENT = "Using the fast model. The simulation computes again from its last checkpoint.";

    private static readonly string[] RowIds = ["air", "fire", "embers", "other"];

    private static string Num(double v) =>
        v >= 10 ? JsRound(v).ToString(CultureInfo.InvariantCulture) : Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

    public static string SpeedWord(double speed) => Format.FormatSpeedMultiple(SpeedModel.NiceSpeed(speed));

    public static string FireEvery(double speed)
    {
        if (!(speed > 0) || !double.IsFinite(speed)) return "";
        if (speed == 1) return "real time";
        if (speed < 1) return $"1 second of fire takes about {Num(1 / speed)} seconds";
        static string Unit(double v, string one) => $"{Num(v)} {one}{(Num(v) == "1" ? "" : "s")} of fire every second";
        if (speed < 60) return Unit(speed, "second");
        if (speed < 3600) return Unit(speed / 60, "minute");
        return Unit(speed / 3600, "hour");
    }

    private static (double N, string Unit)? Span(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) return null;
        if (seconds < 45) return (Math.Max(1, JsRound(seconds)), "second");
        if (seconds < 5400) return (Math.Max(1, JsRound(seconds / 60)), "minute");
        return (JsRound(seconds / 1800) / 2, "hour");
    }

    /// <summary>A measured value that can be quoted: finite and above zero.</summary>
    private static bool Known(double? v) => v is { } x && double.IsFinite(x) && x > 0;

    private static string UnitText((double N, string Unit) s) => $"{Num(s.N)} {s.Unit}{(Num(s.N) == "1" ? "" : "s")}";

    /// <summary>Whole percentages that add up to 100 (largest remainder).</summary>
    public static int[] Percents(IReadOnlyList<double> shares)
    {
        var clean = shares.Select(s => double.IsFinite(s) && s > 0 ? s : 0).ToArray();
        var total = clean.Sum();
        if (!(total > 0)) return new int[clean.Length];
        var exact = clean.Select(s => s / total * 100).ToArray();
        var o = exact.Select(e => (int)Math.Floor(e)).ToArray();
        var left = 100 - o.Sum();
        foreach (var i in exact.Select((e, i) => (i, r: e - Math.Floor(e))).OrderByDescending(x => x.r).ThenBy(x => x.i).Select(x => x.i))
        {
            if (left <= 0) break;
            o[i]++;
            left--;
        }

        return o;
    }

    /// <summary>The fire's own work includes the coupling.</summary>
    private static string Group(PerfModuleId id) => id switch
    {
        PerfModuleId.Air => "air",
        PerfModuleId.Fire or PerfModuleId.Coupling => "fire",
        PerfModuleId.Embers => "embers",
        _ => "other",
    };

    private sealed record Groups(Dictionary<string, double> Shares, bool Recent);

    private static Groups? GroupsOf(EnginePerfInfo? perf)
    {
        var mods = perf?.Modules;
        if (mods is null || !mods.Any()) return null;
        var recent = mods.Any(m => m.Share10 is { } v && double.IsFinite(v) && v > 0);
        var shares = RowIds.ToDictionary(k => k, _ => 0.0);
        double total = 0;
        foreach (var m in mods)
        {
            var v = recent ? m.Share10 : m.Share;
            if (v is not { } x || !double.IsFinite(x) || x <= 0) continue;
            shares[Group(m.Id)] += x;
            total += x;
        }

        if (!(total > 0)) return null;
        foreach (var k in RowIds) shares[k] /= total;
        return new Groups(shares, recent);
    }

    private static double Median(IEnumerable<double> xs)
    {
        var s = xs.Order().ToArray();
        var m = s.Length >> 1;
        return s.Length % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2;
    }

    /// <summary>The median of the first four measured samples of the speed history, or null with fewer than four.</summary>
    public static double? EarlierSpeed(IEnumerable<double?>? history)
    {
        var first = new List<double>();
        foreach (var v in history ?? [])
        {
            if (Known(v)) first.Add(v!.Value);
            if (first.Count == 4) return Median(first);
        }

        return null;
    }

    /// <summary>The nearest preset at or below what is achieved, and below what was asked for.</summary>
    public static double? PlayAtSpeed(double wanted, double? achieved, double? capacity)
    {
        var seen = new[] { achieved, capacity }.Where(Known).Select(v => v!.Value).ToList();
        if (seen.Count == 0) return null;
        var basis = seen.Min();
        double? best = null;
        foreach (var p in SpeedModel.SPEED_PRESETS)
            if (p <= basis + 1e-9 && p < wanted && (best is null || p > best)) best = p;
        return best;
    }

    private static (PaceLevel State, string Title, string Lead) LeadOf(PaceInfo? pace, bool desktop)
    {
        var who = desktop ? "the desktop" : $"this {ThisDevice.Noun}";
        if (pace is null || pace.Level == PaceLevel.Ok)
        {
            var asked = pace is null ? "" : $" You asked for {SpeedWord(pace.Wanted)}{(Known(pace.Capacity) ? $"; {who} is computing about {SpeedWord(pace.Capacity!.Value)} right now" : "")}.";
            return (PaceLevel.Ok, "Keeping up with playback", $"The simulation is keeping up now.{asked}");
        }

        const string title = "Running slower than playback";
        if (pace.Level == PaceLevel.Behind)
        {
            var ahead = Known(pace.AheadS) && pace.AheadS >= 10 ? Span(pace.AheadS) : null;
            var computed = ahead is { } a ? $"About {UnitText(a)} of fire is already computed; after that, playback will wait." : "Playback is about to wait for the simulation.";
            var first = Known(pace.Capacity) ? $"Computing about {SpeedWord(pace.Capacity!.Value)}; you asked for {SpeedWord(pace.Wanted)}." : $"You asked for {SpeedWord(pace.Wanted)}.";
            return (PaceLevel.Behind, title, $"{first} {computed}");
        }

        var share = double.IsFinite(pace.WaitingShare) ? Math.Min(1, Math.Max(0, pace.WaitingShare)) : 0;
        var waits = (int)JsRound(share * 10);
        var wait = waits >= 10 ? "almost all the time" : waits >= 1 ? $"about {waits} {(waits == 1 ? "second" : "seconds")} in every 10" : "now and then";
        var mid = Known(pace.Capacity) ? $"{char.ToUpperInvariant(who[0])}{who[1..]} is computing about {SpeedWord(pace.Capacity!.Value)} right now, so playback waits" : "Playback waits";
        return (PaceLevel.Waiting, title, $"You asked for {SpeedWord(pace.Wanted)} ({FireEvery(pace.Wanted)}). {mid} for the simulation {wait}.");
    }

    private static List<(string Text, string Short)> Reasons(PaceInfo pace, PaceSheetEngine? engine, Groups? g, bool desktop = false)
    {
        var o = new List<(string, string)>();
        var tier = engine?.Tier;
        if (g is not null && tier is QualityTier.Standard or QualityTier.High && g.Shares["air"] > ReasonShareAir)
        {
            var heaviest = g.Shares["air"] >= g.Shares["fire"] && g.Shares["air"] >= g.Shares["embers"] && g.Shares["air"] >= g.Shares["other"];
            o.Add(($"{(heaviest ? "The 3-D air flow is the heaviest part." : "The 3-D air flow takes a big share of the time.")} The fast model skips it and is usually about three times faster, with less detail.",
                heaviest ? "the 3-D air flow is the heaviest part" : "the 3-D air flow takes a big share of the time"));
        }

        if (EarlierSpeed(engine?.Perf?.History) is { } earlier && Known(pace.Capacity) && pace.Capacity < SLOWER_THAN_EARLIER * earlier)
        {
            o.Add(($"Slower than before (about {SpeedWord(earlier)} earlier in this run). {(desktop ? "The desktop may be busy with other work." : $"The {ThisDevice.Noun} may be warm or in battery saver.")}",
                $"slower than before (about {SpeedWord(earlier)} earlier in this run)"));
        }

        if (g is not null && g.Shares["fire"] > ReasonShareFire) o.Add(("A big fire takes longer to compute; this eases as it burns out.", "a big fire takes longer to compute"));
        if (g is not null && g.Shares["embers"] > ReasonShareEmbers) o.Add(("Many embers are in the air, and each one takes time to follow. This eases when fewer are flying.", "many embers are in the air"));
        return o;
    }

    /// <summary>The first reason the sheet would list, in a few words, for the event log.</summary>
    public static string? LeadingReason(PaceInfo? pace, PaceSheetEngine? engine)
    {
        if (pace is null || pace.Level == PaceLevel.Ok || !Known(pace.Wanted)) return null;
        var list = Reasons(pace, engine, GroupsOf(engine?.Perf));
        return list.Count > 0 ? list[0].Short : null;
    }

    private static string? EndLine(PaceInfo pace, double remainingS)
    {
        if (!(remainingS >= 60) || !double.IsFinite(remainingS)) return null;
        var rate = Known(pace.Capacity) ? pace.Capacity : Known(pace.Achieved) ? pace.Achieved : null;
        if (rate is not { } r || r >= pace.Wanted) return null;
        var here = Span(remainingS / r);
        var asked = Span(remainingS / pace.Wanted);
        if (here is not { } h || asked is not { } a || h.Unit == "second" || (h.Unit == a.Unit && h.N == a.N)) return null;
        var b = h.Unit == a.Unit ? Num(a.N) : UnitText(a);
        return $"At this pace the end of the run is about {UnitText(h)} away ({b} at your speed).";
    }

    /// <summary>Everything the sheet says.</summary>
    public static PaceSheetView PaceSheet(PaceSheetInput input)
    {
        var engine = input.Engine;
        // A reading that does not say what was asked for cannot be explained: treat it as no reading.
        var pace = input.Pace is { } p && Known(p.Wanted) ? p : null;
        var (state, title, lead) = LeadOf(pace, input.Desktop);
        var g = GroupsOf(engine?.Perf);

        (string, IReadOnlyList<PaceTimeRow>)? time = null;
        if (g is not null)
        {
            string Label(string id) => id switch
            {
                "air" => engine?.Tier == QualityTier.Fast ? "Surface wind" : "3-D air flow",
                "fire" => "Fire spread and its wind",
                "embers" => "Embers",
                _ => "Everything else",
            };
            var pct = Percents(RowIds.Select(id => g.Shares[id]).ToList());
            time = (g.Recent ? "Where the time goes (last 10 s)" : "Where the time goes (this run so far)",
                RowIds.Select((id, i) => new PaceTimeRow(id, Label(id), pct[i], $"{pct[i]} %")).ToList());
        }

        PaceActions? actions = null;
        if (pace is not null && pace.Level != PaceLevel.Ok)
        {
            var speed = PlayAtSpeed(pace.Wanted, pace.Achieved, pace.Capacity);
            actions = new PaceActions(
                speed is { } s ? (s, $"Play at {Format.FormatSpeedMultiple(s)}") : null,
                engine is not null && !engine.Mock && engine.Tier != QualityTier.Fast ? ("Use the fast model from here", FAST_NOTE) : null,
                "Pausing stops the simulation too. Playing slower is what lets it keep up.");
        }

        var lagging = pace is not null && pace.Level != PaceLevel.Ok;
        return new PaceSheetView
        {
            State = state,
            Title = title,
            Lead = lead,
            Result = ("Does it change the result?", "No. The same choices give the same fire at any speed. It only takes longer to appear."),
            Time = time,
            Reasons = lagging ? Reasons(pace!, engine, g, input.Desktop).Select(r => r.Text).ToList() : [],
            Actions = actions,
            End = lagging ? EndLine(pace!, input.RemainingS) : null,
            Link = "All the numbers",
            Footnote = input.Desktop
                ? $"Measured by the desktop's own engine while it computes this run, over the last 10 seconds. No test of this {ThisDevice.Noun} is used."
                : $"Measured on this {ThisDevice.Noun}, over the last 10 seconds.",
        };
    }
}
