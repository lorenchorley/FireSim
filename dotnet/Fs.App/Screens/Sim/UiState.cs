// The UI state of the simulation screen. From src/ui/screens/sim/context.ts.
namespace Fs.App.Screens.Sim;

public enum ToolId { Why, Fire, Fuel, Wind, Layers, WhatIf, Air }

/// <summary>Bottom dock: Closed = only the navigation row, then three heights of open sheet.</summary>
public enum SheetDetent { Closed, Peek, Half, Full }

public enum MenuId { Tools, View }

public enum SheetTab { Insights, Weather, Stats, Help }

public enum FireInput { Point, Line }

public enum PendingKind { Point, Line, Brush }

/// <summary>Something being placed on the map and not confirmed yet. A point has one entry in Points.</summary>
public sealed record Pending(PendingKind Kind, IReadOnlyList<(double X, double Y)> Points, double Radius = 0);

public sealed record WhyState
{
    public required double X { get; init; }
    public required double Y { get; init; }
    /// <summary>Simulation time (s) the explanation describes.</summary>
    public required double Time { get; init; }
    public bool Loading { get; init; }
    public CellExplanation? Explanation { get; init; }
    public string? Error { get; init; }
    /// <summary>The map icon the question is about; null for a tap on the ground.</summary>
    public MapMarkerData? Marker { get; init; }
}

public sealed record UiState
{
    public ToolId Tool { get; init; } = ToolId.Why;
    public bool PanelOpen { get; init; }
    /// <summary>The open panel is "Air and runs" (lane V's views), not a tool's.</summary>
    public bool Views { get; init; }
    public SheetDetent Sheet { get; init; } = SheetDetent.Closed;
    public SheetTab Tab { get; init; } = SheetTab.Insights;
    public MenuId? Menu { get; init; }
    public WhyState? Why { get; init; }
    public Pending? Pending { get; init; }
    /// <summary>Finger drawing for lines and fuel painting (camera gestures off).</summary>
    public bool Drawing { get; init; }
    public IgnitionOrigin FireOrigin { get; init; } = IgnitionOrigin.Observed;
    public FireInput FireInput { get; init; } = FireInput.Point;
    public double FirePointRadius { get; init; } = 40;
    public string FuelPreset { get; init; } = "litter";
    public double BrushRadius { get; init; } = 100;
    /// <summary>The Wind direction tool's dial: the direction (from) it will turn the wind to.</summary>
    public double WindDir { get; init; } = 225;
    public string ViewMode { get; init; } = "orbit";
    /// <summary>The Air slices tool's own state, held by lane U5; null until the tool is first opened.</summary>
    public object? Slice { get; init; }

    /// <summary>True when the snapshot carries the time-stepped 3-D atmosphere (wind, temperature and smoke).</summary>
    public static bool Has3dAtmosphere(SimSnapshot? snap) =>
        snap?.Atmosphere is { } a && Fs.Solver.Core.AirView.AirKind(a) == AirKind.Prognostic;
}
