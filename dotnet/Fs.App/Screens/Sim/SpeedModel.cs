// The maths of the speed control. From src/ui/screens/sim/speedModel.ts.
using static Fs.App.Core.Units;

namespace Fs.App.Screens.Sim;

public enum CustomUnit { X, Minps }

public static class SpeedModel
{
    public static readonly IReadOnlyList<double> SPEED_PRESETS = [0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300, 600, 1800, 3600];
    public const double SPEED_MIN = 0.25;
    public const double SPEED_MAX = 3600;
    public const double CUSTOM_MIN = 0.1;
    public const double CUSTOM_MAX = 86400;
    public const int SLIDER_STEPS = 1000;
    private static readonly double LogRange = Math.Log(SPEED_MAX / SPEED_MIN);

    /// <summary>Slider position of a speed; "as fast as possible" sits at the top.</summary>
    public static double SpeedToSlider(double speed)
    {
        if (!double.IsFinite(speed)) return SLIDER_STEPS;
        var v = Math.Min(SPEED_MAX, Math.Max(SPEED_MIN, speed));
        return JsRound(Math.Log(v / SPEED_MIN) / LogRange * SLIDER_STEPS);
    }

    public static double NiceSpeed(double x)
    {
        if (x < 1) return JsRound(x * 20) / 20;
        if (x < 10) return JsRound(x * 10) / 10;
        if (x < 100) return JsRound(x);
        if (x < 1000) return JsRound(x / 10) * 10;
        return JsRound(x / 100) * 100;
    }

    public static double SliderToSpeed(double pos)
    {
        var p = Math.Min(SLIDER_STEPS, Math.Max(0, pos)) / SLIDER_STEPS;
        var raw = SPEED_MIN * Math.Exp(p * LogRange);
        foreach (var preset in SPEED_PRESETS)
            if (Math.Abs(raw - preset) / preset < 0.04) return preset;
        return Math.Min(SPEED_MAX, Math.Max(SPEED_MIN, NiceSpeed(raw)));
    }

    public static double? ParseCustomSpeed(double value, CustomUnit unit)
    {
        if (!double.IsFinite(value) || value <= 0) return null;
        var speed = unit == CustomUnit.Minps ? value * 60 : value;
        return Math.Min(CUSTOM_MAX, Math.Max(CUSTOM_MIN, speed));
    }

    public static string CustomFieldValue(double speed, CustomUnit unit)
    {
        if (!double.IsFinite(speed)) return "";
        var v = unit == CustomUnit.Minps ? speed / 60 : speed;
        return Math.Round(v, 3, MidpointRounding.AwayFromZero).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
