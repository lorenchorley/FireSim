// Builders that the carried fuel tests share.
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using Terrain = Fs.Solver.Core.Terrain;

internal static class FuelFixtures
{
    public static readonly double T0 = new DateTimeOffset(2026, 9, 27, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    public static float[] Filled(int n, float value)
    {
        var a = new float[n];
        Array.Fill(a, value);
        return a;
    }

    public static byte[] Filled(int n, byte value)
    {
        var a = new byte[n];
        Array.Fill(a, value);
        return a;
    }

    public static CanopyRaster Canopy(int n, float height, float cover) => new() { Height = Filled(n, height), Cover = Filled(n, cover), Valid = Filled(n, (byte)1) };

    public static FuelMapExt Build(Terrain terrain, TerrainDerived derived, byte[] classId, HistoryRaster? history = null, CanopyRaster? canopy = null,
        double droughtFactor = 7, double kbdi = 60, int month = 1, byte[]? minorityWet = null, Action<FuelParams>? parameters = null) =>
        (FuelMapExt)FuelMapExt.BuildFuelMap(new BuildFuelArgs
        {
            Terrain = terrain, Derived = derived, ClassId = classId, History = history, Canopy = canopy, T0 = T0, DroughtFactor = droughtFactor,
            Kbdi = kbdi, Month = month, MinorityWet = minorityWet, Params = parameters,
        });
}
