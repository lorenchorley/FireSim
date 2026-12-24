// src/embers/validation.test.ts: spotting distance against McArthur Mk5 and the AFDRS envelope, the effect of fuel moisture
// and the shape of the distance distribution. Planar head front on a flat 20 km domain, fast tier, fixed seed.
using System.Collections.Concurrent;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class ValidationTests
{
    private static readonly ConcurrentDictionary<string, Lazy<LineFireResult>> Cache = new();

    private static LineFireResult Run(string key, LineFireSpec spec) => Cache.GetOrAdd(key, _ => new(() => RunLineFire(spec))).Value;

    /// <summary>V9 conditions: T 34 C, RH 18 %, DF 10, W 15 t/ha.</summary>
    private static (LineFireSpec Spec, double S, double Ffdi) V9(double u10Kmh)
    {
        var m = Mk5(34, 18, u10Kmh, 10);
        return (new LineFireSpec
        {
            U10Kmh = u10Kmh, RosMh = m.RosMh, Intensity = 0.5167 * 15 * m.RosMh, FlameHeight = m.FlameHeight,
            Env = new EmberEnvironment { TemperatureC = 34 },
        }, m.SpotKm * 1000, m.Ffdi);
    }

    private static LineFireResult Ffdi50() => Run("v9-37.1", V9(37.1).Spec);

    private static double ExpectedSpots(LineFireResult r) => r.Events.Sum(e => e.Outcome == LandingOutcome.Attempt ? e.PSpot : 0);

    private static double LandedBrands(LineFireResult r) => r.Events.Sum(e => e.Weight);

    /// <summary>
    /// What:  the three reference days give FFDI 25, 50, 100 and their Mk5 spot distances.
    /// Why:   the distance targets of the other tests would be wrong.
    /// ELI18: This checks the numbers that the model is compared with.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    [DataRow(7.5, 25.0, 1.29)]
    [DataRow(37.1, 50.0, 2.95)]
    [DataRow(66.7, 100.0, 6.25)]
    public void Mk5_ReferenceWind_ReproducesTheDangerIndexAndDistance(double u10, double ffdi, double km)
    {
        // Arrange
        double wind = u10;

        // Act
        var c = V9(wind);

        // Assert
        Assert.AreEqual(ffdi, Math.Floor(c.Ffdi + 0.5));
        Close(km, c.S / 1000, 2);
    }

    /// <summary>
    /// What:  P95 and P99 of the distance of ignition capable landings on the three reference days.
    /// Why:   spot fires would appear at distances far from field knowledge.
    /// ELI18: On a worse fire day, embers go further, and near the distance that the old tables give.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_RisingFireDanger_SpotsFurtherAndNearMk5()
    {
        // Arrange
        var cases = new[] { 7.5, 37.1, 66.7 }.Select(u => (U: u, Case: V9(u))).ToArray();
        LineFireResult Of(int q) => Run(FormattableString.Invariant($"v9-{cases[q].U}"), cases[q].Case.Spec);

        // Act
        var p95 = Enumerable.Range(0, 3).Select(q => CapableQuantile(Of(q).Events, 0.95)).ToArray();
        var p99 = Enumerable.Range(0, 3).Select(q => CapableQuantile(Of(q).Events, 0.99)).ToArray();

        // Assert
        Below(p95[1], p95[0]);
        Below(p95[2], p95[1]);
        for (int q = 1; q <= 2; q++)
        {
            Between(0.5, 2, p95[q] / cases[q].Case.S);
            Between(0.5, 2, p99[q] / cases[q].Case.S);
        }
        // FFDI 25 is limited by the light wind: P99 within x2 of Mk5, P95 within x2 of the AFDRS envelope (known deviation).
        double env25 = SpottingEnvelope(cases[0].Case.Spec.RosMh, 7.5, 3.4);
        Between(0.5, 2, p99[0] / cases[0].Case.S);
        Between(0.5, 2, p95[0] / env25);
        Above(0.45, p95[0] / cases[0].Case.S);
    }

    /// <summary>
    /// What:  spot fires per km of front and hour on the reference severe day, and their provenance.
    /// Why:   the fire would be full of spot fires, or have none.
    /// ELI18: A severe day gives a few dozen new fires for each kilometre of fire line in one hour.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_SevereDay_GivesFiveToFiftySpotsPerKilometreAndHour()
    {
        // Arrange
        var spec = V9(37.1).Spec;

        // Act
        var r = Run("v9-37.1", spec);
        double PerKmH(double n) => n / r.FrontKm / r.Hours;

        // Assert
        Assert.IsTrue(PerKmH(ExpectedSpots(r)) is >= 5 and <= 50, $"{PerKmH(ExpectedSpots(r))}");
        Assert.IsTrue(PerKmH(r.Spots.Count) is >= 2.5 and <= 50, $"{PerKmH(r.Spots.Count)}");
        foreach (var s in r.Spots)
        {
            Above(0, s.Prov.FlightTime);
            Assert.AreEqual(5, s.Prov.LandingMoisture);
            Close(s.Prov.Distance, s.Travel, 6);
        }
    }

    /// <summary>
    /// What:  P95 and P99 against the AFDRS envelope at 2000 m/h.
    /// Why:   the model would leave the range between the two official methods.
    /// ELI18: A second official table gives a distance. The model must be near it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_AfdrsReferenceFire_SpotsNearTheEnvelope()
    {
        // Arrange
        double s = SpottingEnvelope(2000, 40, 3.5);
        var spec = new LineFireSpec
        {
            U10Kmh = 40, RosMh = 2000, Intensity = 0.5167 * 17.62 * 2000, FlameHeight = 18.3, Fuel = new UniformFuel { SurfaceHazard = 3.5 },
        };

        // Act
        var r = Run("env", spec);

        // Assert
        Close(3455, s, -1);
        Between(0.5, 2, CapableQuantile(r.Events, 0.95) / s);
        Between(0.5, 2, CapableQuantile(r.Events, 0.99) / s);
    }

    /// <summary>
    /// What:  fuel moisture 6 % against 18 %.
    /// Why:   damp fuel would catch like dry fuel.
    /// ELI18: The same embers on damp fuel start five to ten times fewer fires.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_DampFuel_CutsTheSpotsButNotTheLandings()
    {
        // Arrange
        var spec = V9(37.1).Spec;

        // Act
        var a = Run("m6", spec.With(s => s.Moisture = 6));
        var b = Run("m18", spec.With(s => s.Moisture = 18));

        // Assert
        Between(5, 10, ExpectedSpots(a) / ExpectedSpots(b));
        Between(0.9, 1.1, LandedBrands(b) / LandedBrands(a));
        Assert.IsTrue(b.Spots.Count * 3 <= a.Spots.Count, $"{b.Spots.Count} and {a.Spots.Count}");
    }

    /// <summary>
    /// What:  landings just ahead of the front on the reference day.
    /// Why:   short range spotting would be counted two times.
    /// ELI18: Embers that land close to the fire never start a new fire, and most heavy pieces land close.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_ShortRangeLandings_NeverIgnite()
    {
        // Arrange
        var spec = V9(37.1).Spec;

        // Act
        var r = Run("v9-37.1", spec);
        var shortRange = r.Events.Where(e => e.Outcome == LandingOutcome.ShortRange).ToList();
        var heavy = r.Events.Where(e => e.EmberClass == EmberClass.Heavy).ToList();

        // Assert
        Assert.IsNotEmpty(shortRange);
        Assert.IsTrue(shortRange.All(e => e.P == 0 && !e.Scheduled));
        Above(0.5, heavy.Where(e => e.Outcome != LandingOutcome.Attempt).Sum(e => e.Weight) / heavy.Sum(e => e.Weight));
        Above(0, r.Model.Stats().Base.ShortRange10min);
    }

    /// <summary>
    /// What:  the tail of the distance distribution.
    /// Why:   all embers would land near one distance.
    /// ELI18: A few embers fly much further than the usual ember.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_ReferenceDay_HasALongTailOfDistances()
    {
        // Arrange
        var r = Ffdi50();

        // Act
        double p50 = CapableQuantile(r.Events, 0.5), p99 = CapableQuantile(r.Events, 0.99);

        // Assert
        Above(2.5 * p50, p99);
    }

    /// <summary>
    /// What:  a hotter fire and a windier day.
    /// Why:   intensity or wind would not change the spotting distance.
    /// ELI18: A stronger fire or a stronger wind sends embers further.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    [DataRow("hot", 1.3)]
    [DataRow("windy", 1.15)]
    public void EmitAndStep_StrongerFireOrWind_SpotsFurther(string change, double factor)
    {
        // Arrange
        var spec = V9(37.1).Spec.With(s =>
        {
            if (change == "hot") s.Intensity = 20000;
            else s.U10Kmh = 60;
        });

        // Act
        var stronger = Run(change, spec);

        // Assert
        Above(factor * CapableQuantile(Ffdi50().Events, 0.95), CapableQuantile(stronger.Events, 0.95));
    }

    /// <summary>
    /// What:  ribbon bark under a deep plume against stringybark only.
    /// Why:   the longest spotting of Australian fires would be missing.
    /// ELI18: Long strips of bark fly the furthest, often more than 10 km.
    /// </summary>
    [TestMethod]
    [TestCategory("Validation")]
    public void EmitAndStep_RibbonBarkUnderADeepPlume_SpotsFurthest()
    {
        // Arrange
        var spec = new LineFireSpec
        {
            U10Kmh = 50, RosMh = 4000, Intensity = 38337, FlameHeight = 29.9, Env = new EmberEnvironment { PlumeTopAGL = 4000 }, Extent = 30000,
        };

        // Act
        var stringy = Run("deep-stringy", spec.With(s => s.Fuel = new UniformFuel { Flags = (int)FuelFlag.Stringybark }));
        var ribbon = Run("deep-ribbon", spec.With(s => s.Fuel = new UniformFuel { Flags = (int)(FuelFlag.Stringybark | FuelFlag.RibbonBark) }));
        var far = ribbon.Events.Where(e => e.P >= 0.05 && e.Travel > 10000).ToList();

        // Assert
        Above(CapableQuantile(ribbon.Events, 0.5, EmberClass.Flake), CapableQuantile(ribbon.Events, 0.5, EmberClass.Ribbon));
        Above(0.5, far.Where(e => e.EmberClass == EmberClass.Ribbon).Sum(e => e.Weight) / far.Sum(e => e.Weight));
        Above(1.5 * CapableQuantile(stringy.Events, 0.95), CapableQuantile(ribbon.Events, 0.95));
        Below(CapableQuantile(ribbon.Events, 0.95, EmberClass.Ribbon), CapableQuantile(ribbon.Events, 0.95, EmberClass.Twig));
    }
}
