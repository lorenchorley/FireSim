namespace Fs.Reference.Checks;

/// <summary>One measured number beside its pass mark (DESIGN.md section 7).</summary>
public sealed record Measure(string Name, double Value, string Mark, bool Pass);

public sealed record CheckResult(string Id, string Title, IReadOnlyList<Measure> Measures, double Seconds)
{
    public bool Pass => Measures.All(m => m.Pass);
    public override string ToString() => $"{(Pass ? "pass" : "FAIL")}  {Id}  {Title}  ({Seconds:F1} s)\n" + string.Join("\n", Measures.Select(m => $"        {(m.Pass ? " " : "x")} {m.Name} = {m.Value:G5}   [{m.Mark}]"));
}
