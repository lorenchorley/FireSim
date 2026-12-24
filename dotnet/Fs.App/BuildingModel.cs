// What the build progress screen shows (the state side of src/ui/screens/building.ts).
namespace Fs.App;

public sealed record BuildRow(string Id, string Title, string Origin, string BadgeLabel, string Size, string? Sub);

public sealed class BuildingModel(string title, string subtitle)
{
    private readonly Dictionary<string, List<BuildRow>> _rows = [];
    private int _reached = -1;

    public string Title { get; } = title;
    public string Subtitle { get; } = subtitle;
    public int Percent { get; private set; }
    public string Message { get; private set; } = "Starting…";
    public string Total { get; private set; } = "";
    public BuildStepState[] States { get; private set; } = Enumerable.Repeat(BuildStepState.Pending, Labels.BUILD_STEPS.Count).ToArray();
    public IReadOnlyList<string> Warnings { get; private set; } = [];
    /// <summary>Set once the build failed: the reason shown above the warnings.</summary>
    public string? Failure { get; private set; }

    public IReadOnlyList<BuildRow> Rows(string step) => _rows.GetValueOrDefault(step) ?? [];

    public void Progress(BuildProgress p)
    {
        Percent = (int)Core.Units.JsRound(Math.Max(0, Math.Min(1, p.Fraction)) * 100);
        Message = p.Message;
        (States, _reached) = Labels.BuildStepStates(p.Step, _reached);
        if (p.Datasets is { } sets)
        {
            foreach (var d in sets)
            {
                var a = Labels.ArrivalOf(d, Bytes);
                var (origin, label) = a.Failed ? ("watch", "Not received") : a.Origin switch
                {
                    "live" => ("live", "Live"),
                    "saved" => ("saved", "Saved on device"),
                    "bundled" => ("bundled", "Bundled"),
                    _ => ("neutral", "Nothing yet"),
                };
                SetRow(Labels.DatasetStep(a.Id), new BuildRow(a.Id, a.Title, origin, label, a.Size, null));
            }

            var bytes = sets.Sum(d => d.Bytes);
            var upTo = sets.Any(d => d.NetworkUnmeasuredBytes > 0);
            Total = bytes > 0 ? $"{(upTo ? "Up to " : "")}{Bytes(bytes)} of data so far" : "";
        }

        Warnings = p.Warnings;
    }

    // The byte text of src/core/datasets.ts (1 KB = 1000 bytes), not the one of the other screens.
    private static string Bytes(double bytes) => SetupModel.FormatBytes(bytes);

    /// <summary>The finished run's measured inventory replaces the rows read from the request ledger.</summary>
    public void Inventory(IReadOnlyList<DatasetRecord> records)
    {
        _rows.Clear();
        double bytes = 0;
        var upTo = false;
        foreach (var r in records)
        {
            if (r.Role is DatasetRole.Bundle or DatasetRole.Pack) continue; // their files are counted under each data set
            var b = SetupModel.BuiltRowOf(r);
            bytes += r.Sizes.TransferredBytes;
            upTo |= (r.Sizes.NetworkUnmeasuredBytes ?? 0) > 0;
            var origin = b.Badge.Kind == "origin" ? b.Badge.Origin! : b.Badge.Tone ?? "neutral";
            var role = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(r.Role.ToString());
            SetRow(Labels.DatasetStep(r.Id, role), new BuildRow(r.Id, r.Title, origin, b.Badge.Label, b.Size, b.Provider));
        }

        Total = bytes > 0 ? $"{(upTo ? "Up to " : "")}{Bytes(bytes)} of data used" : "";
    }

    private void SetRow(string step, BuildRow row)
    {
        if (!_rows.TryGetValue(step, out var list)) _rows[step] = list = [];
        var i = list.FindIndex(r => r.Id == row.Id);
        if (i < 0) list.Add(row);
        else list[i] = row;
    }

    public void Fail(string reason)
    {
        Message = "The model could not be built.";
        Failure = reason;
    }
}
