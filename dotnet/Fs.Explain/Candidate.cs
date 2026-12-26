// src/explain/text.ts: Candidate and CardText. The `number | string` values of a candidate are a Val.
namespace Fs.Explain;

public readonly struct Val
{
    public readonly double Number;
    public readonly string? Text;

    Val(double number, string? text)
    {
        Number = number;
        Text = text;
    }

    public bool IsNumber => Text == null;
    public static implicit operator Val(double number) => new(number, null);
    public static implicit operator Val(string text) => new(double.NaN, text);
}

public sealed class Values : Dictionary<string, Val>
{
    public Values() { }
    public Values(Values other) : base(other) { }
}

/// <summary>Detector output (spec §10.1).</summary>
public sealed class Candidate
{
    public required string Key { get; set; }
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Score { get; set; }
    public required InsightSeverity Severity { get; set; }
    public required Values Values { get; set; }
    /// <summary>Per-candidate override of the rule's persistence (cycles).</summary>
    public double? Persistence { get; set; }
    /// <summary>Per-candidate override of the rule's cool-down (s).</summary>
    public double? Cooldown { get; set; }
    public Candidate Copy() => (Candidate)MemberwiseClone();
}

/// <summary>The part of an Insight that a card template writes.</summary>
public sealed class CardText
{
    public required string Title { get; set; }
    public required string Body { get; set; }
    public required string Safety { get; set; }
    public required InsightFactor[] Factors { get; set; }
    public required string Source { get; set; }
    public required InsightConfidence Confidence { get; set; }
    public required string[] ShowLayers { get; set; }
}
