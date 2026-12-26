// The rules of the collapsed chrome: menus, Back/Escape, the dock's detents. From src/ui/screens/sim/layoutModel.ts.
using static Fs.App.Core.Units;

namespace Fs.App.Screens.Sim;

public enum MenuEventType { Toggle, Pick, MapTap, Escape, PanelOpen }

public sealed record MenuFit(int Cols, int Rows, bool Scroll);

public enum ChromeLayer { Popover, Menu, Panel, Sheet }

public sealed record ChromeState(string? Popover, MenuId? Menu, bool PanelOpen, bool Pending, SheetDetent Sheet);

public static class LayoutModel
{
    /// <summary>Height (px) of the collapsed dock. Keep in step with --nav-h.</summary>
    public const double DOCK_H = 56;
    /// <summary>Height (px) of the head row of an open sheet.</summary>
    public const double GRIP_H = 44;

    public static MenuId? ReduceMenu(MenuId? cur, MenuEventType type, MenuId? id = null) =>
        type == MenuEventType.Toggle ? (cur == id ? null : id) : null;

    public static MenuFit FitMenu(int n, double availH, double availW, double itemH = 48, double itemW = 190, double gap = 4)
    {
        var maxCols = (int)Math.Max(1, Math.Min(n, Math.Floor((availW + gap) / (itemW + gap))));
        for (var cols = 1; cols <= maxCols; cols++)
        {
            var rows = (int)Math.Ceiling((double)n / cols);
            if (rows * itemH + (rows - 1) * gap <= availH) return new MenuFit(cols, rows, false);
        }

        return new MenuFit(maxCols, (int)Math.Ceiling((double)n / maxCols), true);
    }

    public static ChromeLayer? BackLayer(ChromeState s)
    {
        if (!string.IsNullOrEmpty(s.Popover)) return ChromeLayer.Popover;
        if (s.Menu is not null) return ChromeLayer.Menu;
        if (s.PanelOpen || s.Pending) return ChromeLayer.Panel;
        if (s.Sheet != SheetDetent.Closed) return ChromeLayer.Sheet;
        return null;
    }

    /// <summary>True when a key press belongs to the control it was aimed at.</summary>
    public static bool ControlOwnsKey(string key, string? tagName, string? type = null, bool isContentEditable = false, bool hasTarget = true)
    {
        if (!hasTarget) return false;
        var tag = (tagName ?? "").ToUpperInvariant();
        if (tag == "INPUT" && key == "Escape" && (type ?? "").ToLowerInvariant() is "radio" or "checkbox" or "range") return false;
        return tag is "INPUT" or "SELECT" or "TEXTAREA" || isContentEditable;
    }

    public static (SheetDetent Sheet, SheetTab Tab) PressTab((SheetDetent Sheet, SheetTab Tab) cur, SheetTab tab)
    {
        if (cur.Sheet == SheetDetent.Closed) return (SheetDetent.Peek, tab);
        if (cur.Tab == tab) return (SheetDetent.Closed, tab);
        return (cur.Sheet, tab);
    }

    public static SheetDetent TapHandle(SheetDetent sheet) => sheet == SheetDetent.Closed ? SheetDetent.Peek : SheetDetent.Closed;

    public static SheetDetent CycleDetent(SheetDetent sheet) =>
        sheet == SheetDetent.Peek ? SheetDetent.Half : sheet == SheetDetent.Half ? SheetDetent.Full : SheetDetent.Peek;

    /// <summary>Total dock height (px, navigation row included) of each detent.</summary>
    public static IReadOnlyDictionary<SheetDetent, double> DetentHeights(double avail)
    {
        var full = Math.Max(DOCK_H, JsRound(avail - 8));
        var peek = Math.Min(full, Math.Max(DOCK_H + GRIP_H + 96, JsRound(avail * 0.38)));
        var half = Math.Min(full, Math.Max(peek, JsRound(avail * 0.62)));
        return new Dictionary<SheetDetent, double>
        {
            [SheetDetent.Closed] = DOCK_H, [SheetDetent.Peek] = peek, [SheetDetent.Half] = half, [SheetDetent.Full] = full,
        };
    }

    public static SheetDetent SnapDetent(double h, IReadOnlyDictionary<SheetDetent, double> heights)
    {
        var best = SheetDetent.Closed;
        foreach (var d in Enum.GetValues<SheetDetent>())
            if (Math.Abs(heights[d] - h) < Math.Abs(heights[best] - h)) best = d;
        return best;
    }

    public static string BadgeText(int n) => n > 9 ? "9+" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
