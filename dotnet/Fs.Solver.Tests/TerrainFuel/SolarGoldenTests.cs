// The sun and the irradiance formulas against the TypeScript in Node 22 (solar.json.gz): random times and places,
// polar latitudes and the branches of the refraction and decomposition formulas.
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Golden;
using Node = System.Collections.Generic.OrderedDictionary<string, object?>;

[TestClass]
public sealed class SolarGoldenTests
{
    /// <summary>
    /// What:  250 sun positions and day times at random places and years.
    /// Why:   polar day, polar night and times before 1970 use other branches than the recorded site.
    /// ELI18: C# finds the sun for many places and dates. The results are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SolarPosition_RandomTimesAndPlaces_GivesTheTypeScriptValues()
    {
        foreach (Node c in Maps(Load("solar")["positions"]))
        {
            // Arrange
            double t = D(c["t"]), lat = D(c["lat"]), lon = D(c["lon"]);

            // Act
            SolarPosition position = Solar.SolarPosition(t, lat, lon);
            SunTimes times = Solar.SunTimes(t, lat, lon);

            // Assert
            Exact.Same(c["position"], position, $"t={t} lat={lat} lon={lon}");
            Exact.Same(c["times"], times, $"t={t} lat={lat} lon={lon}");
        }
    }

    /// <summary>
    /// What:  the clear-sky, cloud and decomposition formulas at 250 points.
    /// Why:   these formulas use powers; another power function changes the last bit.
    /// ELI18: C# computes the light from the sky. The numbers are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void IrradianceFormulas_RandomInputs_GivesTheTypeScriptValues()
    {
        foreach (Node c in Maps(Load("solar")["irradiance"]))
        {
            // Arrange
            double el = D(c["el"]), alt = D(c["alt"]), tl = D(c["tl"]), au = D(c["au"]), cloud = D(c["cloud"]), ghi = D(c["ghi"]);
            string what = $"el={el} alt={alt} tl={tl} au={au} cloud={cloud} ghi={ghi}";

            // Act
            double extra = Solar.Extraterrestrial(au);
            double mass = Solar.AirMass(el);
            double haurwitz = Solar.ClearSkyGhiHaurwitz(el);
            Irradiance clear = Solar.ClearSkyIrradiance(el, alt, tl, au);
            double attenuation = Solar.CloudAttenuation(cloud);
            Irradiance erbs = Solar.ErbsDecomposition(ghi, el, au);

            // Assert
            Exact.Same(c["extra"], extra, what);
            Exact.Same(c["airMass"], mass, what);
            Exact.Same(c["haurwitz"], haurwitz, what);
            Exact.Same(c["clear"], clear, what);
            Exact.Same(c["attenuation"], attenuation, what);
            Exact.Same(c["erbs"], erbs, what);
        }
    }

    /// <summary>
    /// What:  horizontal irradiance from a measured value, from cloud cover or from the clear sky.
    /// Why:   the choice between the three inputs sets the fuel temperature.
    /// ELI18: C# picks the best light input and splits it. The result is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void HorizontalIrradiance_AllInputs_GivesTheTypeScriptSplit()
    {
        foreach (Node c in Maps(Load("solar")["horizontal"]))
        {
            // Arrange
            SolarPosition sun = Bind<SolarPosition>(c["sun"]);
            var options = Bind<InsolationOptions>(c["opts"]);

            // Act
            Irradiance result = Solar.HorizontalIrradiance(sun, D(c["alt"]), options);

            // Assert
            Exact.Same(c["out"], result, $"elevation {sun.Elevation}, altitude {c["alt"]}");
        }
    }
}
