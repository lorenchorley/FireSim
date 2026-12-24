// The tolerance rule of spec 14 (src/fire/models/testUtil.ts): half a unit of the last printed digit or 0.1 %.
using System.Globalization;

namespace Fs.Solver.Tests.Moisture;

internal static class Expect
{
    public static void Vector(double actual, string printed, double minAbs = 0)
    {
        double expected = double.Parse(printed, CultureInfo.InvariantCulture);
        int dot = printed.IndexOf('.');
        int decimals = dot < 0 ? 0 : printed.Length - dot - 1;
        double tolerance = Math.Max(Math.Max(0.5 * Math.Pow(10, -decimals), 0.001 * Math.Abs(expected)), minAbs);
        Assert.AreEqual(expected, actual, tolerance, $"expected {printed}");
    }
}
