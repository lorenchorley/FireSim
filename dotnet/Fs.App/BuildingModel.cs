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
                var a = Labels.ArrivalOf(d, Format.FormatBytes);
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
            Total = bytes > 0 ? $"{(upTo ? "Up to " : "")}{Format.FormatBytes(bytes)} of data so far" : "";
        }

        Warnings = p.Warnings;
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
