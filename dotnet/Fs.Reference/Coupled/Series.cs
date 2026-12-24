using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fs.Reference.Coupled;

/// <summary>A number on three levels of detail, and the error of the finest one (DESIGN.md section 6; Roache 1994).</summary>
/// <param name="Order">observed order; NaN when the three values do not come closer evenly</param>
/// <param name="Error">1.25·|f3-f2|/(2^p-1) with p at most 2, the order of the scheme; without an order the whole spread of the three values</param>
public sealed record Refined(double Coarse, double Middle, double Fine, double Order, double Error, bool Even)
{
    public static Refined Of(double a, double b, double c)
    {
        double d1 = a - b, d2 = b - c;
        if (d2 == 0 && d1 == 0) return new(a, b, c, double.NaN, 0, true);
        if (d1 * d2 > 0 && Math.Abs(d1) > Math.Abs(d2))
        {
            double p = Math.Log2(d1 / d2);
            return new(a, b, c, p, 1.25 * Math.Abs(d2) / (Math.Pow(2, Math.Min(p, 2)) - 1), true);
        }
        return new(a, b, c, double.NaN, Math.Max(a, Math.Max(b, c)) - Math.Min(a, Math.Min(b, c)), false);
    }
}

public sealed record AreaRow(double Time, Refined Hectares);

/// <summary>Arrival times of all cells reached at every level. Differences in seconds; the last two say how many cells only one of two levels reached.</summary>
public sealed record ArrivalSummary(int Cells, double MeanChangeCoarseToMiddle, double MeanChangeMiddleToFine, double Order, double MeanError, int DifferCoarseToMiddle, int DifferMiddleToFine);

/// <summary>The result file (RESULT.md). Text form: JSON, numbers in SI units unless the name says otherwise.</summary>
public sealed record SeriesResult
{
    public string Format { get; init; } = "firesim-reference-result/1";
    public required string Case { get; init; }
    public required string WindRule { get; init; }
    public required double Width { get; init; }
    public required double Height { get; init; }
    public required double Duration { get; init; }

    /// <summary>What a reader must know before using the numbers.</summary>
    public required IReadOnlyList<string> Warnings { get; init; }
    public required IReadOnlyList<AreaRow> Area { get; init; }
    public required ArrivalSummary Arrival { get; init; }

    /// <summary>Arrival raster of the finest level (s, null = not reached), row by row from the south-west corner, and its error where all three levels reached the cell.</summary>
    public required int Nx { get; init; }
    public required int Ny { get; init; }
    public required double Cell { get; init; }
    public required double[] ArrivalS { get; init; }
    public required double[] ArrivalErrorS { get; init; }
    public required IReadOnlyList<LevelResult> Levels { get; init; }

    static readonly JsonSerializerOptions Form = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new Finite() } };

    /// <summary>Numbers that are not finite become null.</summary>
    sealed class Finite : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType == JsonTokenType.Null ? double.NaN : r.GetDouble();
        public override bool HandleNull => true;
        public override void Write(Utf8JsonWriter w, double v, JsonSerializerOptions o) { if (double.IsFinite(v)) w.WriteNumberValue(v); else w.WriteNullValue(); }
    }

    public void Write(string path)
    {
        string part = path + ".part";
        using (var f = File.Create(part)) JsonSerializer.Serialize(f, this, Form);
        File.Move(part, path, true);
    }

    public static SeriesResult Read(string path) { using var f = File.OpenRead(path); return JsonSerializer.Deserialize<SeriesResult>(f, Form) ?? throw new InvalidDataException("an empty result file"); }
}

public static class Series
{
    /// <summary>
    /// Run three levels one after the other. With <paramref name="folder"/>, each level leaves a restart file there while it runs and its result when it is done, and a new
    /// start goes on from them.
    /// </summary>
    public static SeriesResult Run(Case c, Level first, string? folder = null, int threads = 0, IProgress<(int Level, double Part)>? progress = null, CancellationToken stop = default)
    {
        var done = new List<LevelResult>(); var level = first;
        // a level costs about 16 times the one before: cells times 8, steps times 2
        for (int n = 0; n < 3; n++, level = level.Finer())
        {
            var run = new CoupledRun(c, level, first, threads);
            string? file = folder == null ? null : Path.Combine(folder, $"level{level.Number}.restart");
            if (file != null && File.Exists(file)) run.Load(file);
            int number = level.Number;
            var part = progress == null ? null : new Forward(p => progress.Report((number, p)));
            try { done.Add(run.Finish(part, file == null ? null : () => run.Save(file), stop)); }
            finally { if (file != null) run.Save(file); }
        }
        return Combine(c, done);
    }

    sealed class Forward(Action<double> to) : IProgress<double> { public void Report(double value) => to(value); }

    public static SeriesResult Combine(Case c, IReadOnlyList<LevelResult> l)
    {
        var (a, b, f) = (l[0], l[1], l[2]);
        var area = a.History.Select((h, n) => new AreaRow(h.Time, Refined.Of(h.Hectares, b.History[n].Hectares, f.History[n].Hectares))).ToList();
        double s1 = 0, s2 = 0; int cells = 0, d1 = 0, d2 = 0; var error = new double[f.Arrival.Length];
        for (int n = 0; n < error.Length; n++)
        {
            double x = a.Arrival[n], y = b.Arrival[n], z = f.Arrival[n];
            if (double.IsNaN(x) != double.IsNaN(y)) d1++;
            if (double.IsNaN(y) != double.IsNaN(z)) d2++;
            error[n] = double.NaN;
            if (double.IsNaN(x + y + z)) continue;
            error[n] = Refined.Of(x, y, z).Error;
            // the first burning area is not a result
            if (x == 0 && y == 0 && z == 0) continue;
            s1 += Math.Abs(x - y); s2 += Math.Abs(y - z); cells++;
        }
        if (cells > 0) { s1 /= cells; s2 /= cells; }
        double p = s1 > s2 && s2 > 0 ? Math.Log2(s1 / s2) : double.NaN;
        var w = new List<string> { "This file measures errors of calculation. It does not say whether the fire formulas are true." };
        if (l.Any(x => x.ReachedEdge)) w.Add("The fire came near the edge of the site. The area after that is too small.");
        if (f.GroundChanged > 0) w.Add($"The ground under the air was smoothed to slopes of at most 40 degrees; the largest change is {f.GroundChanged:F1} m.");
        if (area.Any(r => !r.Hectares.Even)) w.Add("At some times the burnt area does not converge evenly over the three levels. The error given there is the spread of the three values.");
        if (double.IsNaN(p)) w.Add("The arrival times do not come closer from level to level.");
        return new()
        {
            Case = c.Name, WindRule = c.Rule.ToString(), Width = c.Width, Height = c.Height, Duration = c.Duration, Warnings = w, Area = area,
            Arrival = new(cells, s1, s2, p, double.IsNaN(p) ? Math.Max(s1, s2) : 1.25 * s2 / (Math.Pow(2, Math.Min(p, 2)) - 1), d1, d2),
            Nx = f.Nx, Ny = f.Ny, Cell = f.Cell, ArrivalS = f.Arrival, ArrivalErrorS = error, Levels = l,
        };
    }
}
