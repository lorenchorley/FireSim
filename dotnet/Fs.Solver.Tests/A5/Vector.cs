// The tolerance rule of src/fire/models/testUtil.ts (spec section 14): half a unit of the last printed digit or 0.1 %, at least minAbs.
using System.Globalization;

namespace Fs.Solver.Tests.A5;

static class Vector
{
    public static bool Near(double actual, string printed, double minAbs = 0)
    {
        double expected = double.Parse(printed, CultureInfo.InvariantCulture);
        int dot = printed.IndexOf('.');
        int decimals = dot < 0 ? 0 : printed.Length - dot - 1;
        double tolerance = Math.Max(0.5 * Math.Pow(10, -decimals), Math.Max(0.001 * Math.Abs(expected), minAbs));
        return Math.Abs(actual - expected) <= tolerance;
    }

    public static void Check(double actual, string printed, double minAbs = 0, string label = "") =>
        Assert.IsTrue(Near(actual, printed, minAbs), $"{label} expected {printed}, got {actual:R}");
}
