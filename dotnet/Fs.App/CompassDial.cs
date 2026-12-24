// Geometry and words of the compass rose (compassRose of src/ui/widgets.ts).
using System.Globalization;
using System.Text;

namespace Fs.App;

public static class CompassDial
{
    private static string N(double v) => v.ToString(CultureInfo.InvariantCulture);

    public static string ValueText(double deg, bool from) =>
        $"{(from ? "from" : "towards")} {Core.Units.CompassName(deg)}, {N(Core.Units.JsRound(deg))} degrees";

    public static string Readout(double deg, bool from) =>
        $"{(from ? "From" : "Towards")} {Core.Units.CompassName(deg)} · {N(Core.Units.JsRound(deg))}°";

    /// <summary>The SVG of the dial: face r = 74, ticks 66–74, labels outside, the arrow inside.</summary>
    public static string Svg(double value, bool from, int size = 220)
    {
        var s = new StringBuilder($"<svg viewBox=\"0 0 200 200\" width=\"{size}\" height=\"{size}\" class=\"rose-svg\" aria-hidden=\"true\">");
        s.Append("<circle cx=\"100\" cy=\"100\" r=\"74\" class=\"rose-face\"></circle>");
        for (var d = 0.0; d < 360; d += 22.5)
        {
            var major = d % 90 == 0;
            var a = d * Math.PI / 180;
            var r0 = major ? 62 : 67;
            s.Append($"<line x1=\"{N(100 + r0 * Math.Sin(a))}\" y1=\"{N(100 - r0 * Math.Cos(a))}\" x2=\"{N(100 + 74 * Math.Sin(a))}\" y2=\"{N(100 - 74 * Math.Cos(a))}\" class=\"{(major ? "rose-tick major" : "rose-tick")}\"></line>");
        }

        string[] names = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
        for (var i = 0; i < names.Length; i++)
        {
            var a = i * 45 * Math.PI / 180;
            var r = i % 2 == 0 ? 88 : 90;
            s.Append($"<text x=\"{N(100 + r * Math.Sin(a))}\" y=\"{N(100 - r * Math.Cos(a) + 6)}\" class=\"{(i % 2 == 0 ? "rose-label major" : "rose-label")}\" text-anchor=\"middle\">{names[i]}</text>");
        }

        var arrow = from ? "M100 36 L100 70 M100 84 L89 64 L111 64 Z" : "M100 30 L111 58 L100 52 L89 58 Z M100 52 L100 100";
        s.Append($"<g class=\"rose-arrow\" transform=\"rotate({N(value)} 100 100)\"><path d=\"{arrow}\" class=\"rose-arrow-shape\"></path></g>");
        s.Append("<circle cx=\"100\" cy=\"100\" r=\"10\" class=\"rose-hub\"></circle></svg>");
        return s.ToString();
    }

    /// <summary>The new direction after a key press, or null for another key.</summary>
    public static double? Key(double value, string key)
    {
        double? step = key switch { "ArrowRight" or "ArrowUp" => 5, "ArrowLeft" or "ArrowDown" => -5, "PageUp" => 45, "PageDown" => -45, _ => null };
        return step is null ? null : Core.Units.WrapDeg(Core.Units.JsRound((value + step.Value) / 5) * 5);
    }
}
