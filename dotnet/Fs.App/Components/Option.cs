// One choice of a Segmented or ChipChoice control (src/ui/widgets.ts SegmentedOption).
namespace Fs.App.Components;

public sealed record Option<TValue>(TValue Value, string Label, string? Sub = null, string? Icon = null);
