// src/embers/emission.test.ts: brands per metre of front, bark hazard, class split, VLS injection, landing density and
// plume top, with the expected values of the TypeScript.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class EmissionTests
{
    private const double QRef = 9e-5; // brands m-1 s-1 at 10 MW/m, BH 3, e = g = 1
    private const double R = 1500;
    private static readonly double ChordIntegral = R * R * (Math.Sqrt(3) / 2 + Math.PI / 3); // chord integral over |s| <= r/2

    /// <summary>DryForestShrubby inside a circle of radius R, grassland (no spotting) outside.</summary>
    private static FuelMap CircleFuel(GridSpec g, double bh = 3)
    {
        var f = UniformMap(g, new UniformFuel { BarkHazard = bh, Flags = (int)FuelFlag.Stringybark });
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++)
            {
                double x = g.X0 + i * g.CellSize, y = g.Y0 + j * g.CellSize;
                if (x * x + y * y > R * R) f.Type[j * g.Nx + i] = (byte)FuelType.Grassland;
            }
        return f;
    }

    /// <summary>Burning cells with an unburnt 4-neighbour at time t.</summary>
    private static int[] FrontCellsAt(FireField fire, double t)
    {
        int nx = fire.Grid.Nx, ny = fire.Grid.Ny;
        var a = fire.ArrivalTime;
        var cells = new List<int>();
        bool Unburnt(int k) => !(a[k] <= t);
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                if (Unburnt(k)) continue;
                if ((i > 0 && Unburnt(k - 1)) || (i < nx - 1 && Unburnt(k + 1)) || (j > 0 && Unburnt(k - nx)) || (j < ny - 1 && Unburnt(k + nx)))
                    cells.Add(k);
            }
        return [.. cells];
    }

    private sealed record EmitRun(EmberModel Model, double Emitted, double[] ByClass);

    /// <summary>Emit() only, from t = 0 to t2: the emission of the window [t1, t2].</summary>
    private static EmitRun Window(GridSpec g, FuelMap fuel, PlanarFront front, double t1, double t2, Func<int, EmberCellFuel>? cellFuel = null,
        bool frontList = false, bool vls = false)
    {
        var fire = PlanarFire(g, front);
        var aux = Aux(g.Nx * g.Ny);
        if (vls) Array.Fill(aux.VlsActive, (byte)1);
        var model = new EmberModel(Flat(g), fuel, new EmberModelOptions { MaxEmbers = 50, Tier = QualityTier.Fast, CellFuel = cellFuel }, new Rng(1));
        const double dt = 10;
        double[] e1 = [0, 0, 0, 0, 0];
        for (double t = 0; t < t2; t += dt)
        {
            if (t == t1) e1 = model.Stats().EmittedBrands;
            var burning = frontList ? FrontCellsAt(fire, t + dt) : BurningAt(fire, t, dt, 400);
            model.Emit(fire, fuel, burning, dt, t, aux);
        }
        var byClass = model.Stats().EmittedBrands.Select((v, c) => v - e1[c]).ToArray();
        return new EmitRun(model, byClass.Sum(), byClass);
    }

    private static PlanarFront Front(double x0, double y0, double dir, double ros, double intensity, double flame) =>
        new() { X0 = x0, Y0 = y0, DirDeg = dir, Ros = ros, Intensity = intensity, FlameHeight = flame };

    /// <summary>
    /// What:  brands emitted by a grid-aligned front and by a 45 degree front through the same circle of fuel.
    /// Why:   the emission would depend on the angle between the front and the grid.
    /// ELI18: A straight fire line throws the same number of embers in all directions of travel.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_GridAlignedAndDiagonalFronts_GiveTheReferenceRatePerMetre()
    {
        // Arrange
        var g = Square(5000, 30);
        var fuel = CircleFuel(g);
        const double ros = 0.5;
        double expected = (QRef / ros) * ChordIntegral;
        var res = new List<double>();

        // Act
        foreach (double dir in new double[] { 90, 45 })
        {
            double d = (dir * Math.PI) / 180;
            var front = Front(-2000 * Fs.Kernel.FsMath.Sin(d), -2000 * Fs.Kernel.FsMath.Cos(d), dir, ros, 10000, 20);
            // front position s = R t - 2000 crosses |s| <= r/2 during t in [2500, 5500] s
            res.Add(Window(g, fuel, front, 2500, 5500).Emitted);
        }

        // Assert
        foreach (double v in res) Between(0.95, 1.05, v / expected);
        Between(0.95, 1.05, res[1] / res[0]);
    }

    /// <summary>
    /// What:  emission for two spread rates and two residence times.
    /// Why:   a slow fire or a long flame would throw a different total number of embers.
    /// ELI18: The number of embers for each metre of fire line stays the same when the fire is faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.25, 45.0)]
    [DataRow(1.0, 45.0)]
    [DataRow(0.5, 15.0)]
    [DataRow(0.5, 120.0)]
    public void Emit_AnySpreadRateAndResidenceTime_GivesTheSameRatePerMetre(double ros, double tauF)
    {
        // Arrange
        var g = Square(5000, 30);
        var fuel = CircleFuel(g);
        var front = Front(-2000, 0, 90, ros, 10000, 20);
        EmberCellFuel CellFuel(int k) => new()
        {
            Spotting = fuel.Type[k] != (byte)FuelType.Grassland, BarkClass = BarkClass.Stringy, TauF = tauF, Receptivity = 1, HOEff = 20,
            Family = FuelFamily.Vesta2, Flags = 4,
        };

        // Act
        var run = Window(g, fuel, front, Math.Floor(1250 / ros / 10 + 0.5) * 10, Math.Floor(2750 / ros / 10 + 0.5) * 10, CellFuel);

        // Assert
        Between(0.95, 1.05, (run.Emitted * ros) / ChordIntegral / QRef);
    }

    /// <summary>
    /// What:  emission from the list of front cells against the list of all burning cells.
    /// Why:   the simulation gives only front cells, so embers of cells behind the front would be lost.
    /// ELI18: A cell keeps throwing embers after the fire line has passed it.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_FrontCellList_LosesNoEmission()
    {
        // Arrange
        var g = Square(5000, 30);
        var fuel = CircleFuel(g);
        var front = Front(-1000, -600, 60, 0.4, 8000, 15);

        // Act
        var a = Window(g, fuel, front, 0, 4000);
        var b = Window(g, fuel, front, 0, 4000, frontList: true);

        // Assert
        Above(0, a.Emitted);
        Close(1, b.Emitted / a.Emitted, 6);
    }

    /// <summary>
    /// What:  bark hazard 2 against 3.
    /// Why:   the effect of prescribed burning of bark on spotting would be wrong.
    /// ELI18: Rough bark that hazard 3 describes throws three times more embers than hazard 2.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_BarkHazardTwoToThree_TriplesTheEmission()
    {
        // Arrange
        var g = Square(5000, 30);
        var front = Front(-2000, 0, 90, 0.5, 10000, 20);

        // Act
        double e2 = Window(g, CircleFuel(g, 2), front, 0, 3000).Emitted;
        double e3 = Window(g, CircleFuel(g), front, 0, 3000).Emitted;

        // Assert
        Close(3, e3 / e2, 6);
    }

    /// <summary>
    /// What:  a fire too weak or too low to lift bark.
    /// Why:   a low burn would start spot fires.
    /// ELI18: A small flame does not throw embers.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(480.0, 20.0)]
    [DataRow(10000.0, 1.0)]
    public void Emit_BelowTheOnset_EmitsNothing(double intensity, double flame)
    {
        // Arrange
        var g = Square(5000, 30);

        // Act
        var run = Window(g, CircleFuel(g), Front(-2000, 0, 90, 0.5, intensity, flame), 0, 3000);

        // Assert
        Assert.AreEqual(0, run.Emitted);
    }

    /// <summary>
    /// What:  grass fire: no brand, but the plume power still counts.
    /// Why:   grass would spot like forest, or a grass fire would have no plume.
    /// ELI18: Grass throws no embers. Its heat still makes rising air.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_NonSpottingFuel_FeedsThePlumeOnly()
    {
        // Arrange
        var g = Square(5000, 30);
        var grass = UniformMap(g, new UniformFuel { Type = FuelType.Grassland });

        // Act
        var run = Window(g, grass, Front(-2000, 0, 90, 0.5, 10000, 20), 0, 3000);

        // Assert
        Assert.AreEqual(0, run.Emitted);
        Above(0, run.Model.Stats().FirePowerW);
    }

    private static readonly PlanarFront SplitFront = Front(-1200, 0, 90, 0.5, 10000, 10);

    /// <summary>
    /// What:  the class shares in a stringybark forest.
    /// Why:   the mix of embers sets how far they fly.
    /// ELI18: Stringybark gives flakes, twigs and heavy pieces, but no ribbons and no leaves.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_StringybarkOnly_SplitsTheSharesOverThePresentClasses()
    {
        // Arrange
        var g = Square(3000, 30);
        var fuel = UniformMap(g, new UniformFuel { Flags = (int)FuelFlag.Stringybark, CanopyHeight = 20 });

        // Act
        var run = Window(g, fuel, SplitFront, 0, 2000);

        // Assert
        Close(0.35 / 0.55, run.ByClass[(int)EmberClass.Flake] / run.Emitted, 6);
        Close(0.15 / 0.55, run.ByClass[(int)EmberClass.Twig] / run.Emitted, 6);
        Close(0.05 / 0.55, run.ByClass[(int)EmberClass.Heavy] / run.Emitted, 6);
        Assert.AreEqual(0, run.ByClass[(int)EmberClass.Ribbon]);
        Assert.AreEqual(0, run.ByClass[(int)EmberClass.Leaf]);
    }

    /// <summary>
    /// What:  ribbons need ribbon bark with bark hazard 3 or more.
    /// Why:   the longest spotting would appear in forests without ribbon bark.
    /// ELI18: Only trees with long loose strips of bark throw ribbons.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(3.0, 0.3 / 0.85)]
    [DataRow(2.9, 0.0)]
    public void Emit_RibbonBark_GivesRibbonsFromHazardThree(double barkHazard, double share)
    {
        // Arrange
        var g = Square(3000, 30);
        var fuel = UniformMap(g, new UniformFuel { Flags = (int)(FuelFlag.RibbonBark | FuelFlag.Stringybark), BarkHazard = barkHazard });

        // Act
        var run = Window(g, fuel, SplitFront, 0, 2000);

        // Assert
        Close(share, run.ByClass[(int)EmberClass.Ribbon] / run.Emitted, 6);
    }

    /// <summary>
    /// What:  leaves only when the flames reach two thirds of the canopy.
    /// Why:   a surface fire would throw crown leaves.
    /// ELI18: Tall flames that reach the tree tops throw leaves.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Emit_FlamesInTheCrown_GiveLeaves()
    {
        // Arrange
        var g = Square(3000, 30);
        // H_o,eff = max(CHM 12, 0.8 x 20 m type height) = 16 m: leaves need FH above 10.6 m
        var fuel = UniformMap(g, new UniformFuel { CanopyHeight = 12 });

        // Act
        var run = Window(g, fuel, Front(-1200, 0, 90, 0.5, 10000, 12), 0, 2000);

        // Assert
        Close(0.15 / 0.7, run.ByClass[(int)EmberClass.Leaf] / run.Emitted, 6);
    }

    /// <summary>
    /// What:  VLS cells emit 2.5 times more brands of classes E1 to E4.
    /// Why:   fire whirls on lee slopes would throw no extra embers.
    /// ELI18: Where the fire runs sideways along a ridge, it throws more small embers, not more heavy ones.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(EmberClass.Flake, 2.5)]
    [DataRow(EmberClass.Twig, 2.5)]
    [DataRow(EmberClass.Heavy, 1.0)]
    public void Emit_VlsActiveCells_BoostsTheLightClasses(EmberClass cls, double factor)
    {
        // Arrange
        var g = Square(3000, 30);
        var fuel = UniformMap(g);

        // Act
        var plain = Window(g, fuel, SplitFront, 0, 2000);
        var boosted = Window(g, fuel, SplitFront, 0, 2000, vls: true);

        // Assert
        Close(factor, boosted.ByClass[(int)cls] / plain.ByClass[(int)cls], 6);
    }

    /// <summary>
    /// What:  the weighted landing density for bark hazard 2 and 3.
    /// Why:   the map of landed embers would not follow the emission.
    /// ELI18: Three times more embers thrown gives about three times more embers on the ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_BarkHazardTwoToThree_TriplesTheLandingDensity()
    {
        // Arrange
        var g = Square(6000, 30);
        var front = new PlanarFront { X0 = -2500, Y0 = 0, DirDeg = 90, Ros = 0.4, Intensity = 12000, FlameHeight = 18, HalfLength = 800 };
        var dens = new List<double>();

        // Act
        foreach (int bh in new[] { 2, 3 })
        {
            var fuel = UniformMap(g, new UniformFuel { BarkHazard = bh });
            var fire = PlanarFire(g, front);
            var aux = Aux(g.Nx * g.Ny);
            double now = 0;
            var m = new EmberModel(Flat(g), fuel, new EmberModelOptions { MaxEmbers = 3000, Tier = QualityTier.Fast }, new Rng(bh * 17));
            var landing = PlanarLanding(g, fire, front, () => now, new LandingSetup { Moisture = 6 });
            var wind = UniformWind(8, 0);
            var turb = ConstTurb(1500, 1.5, 0.6);
            double sum = 0;
            for (double t = 0; t < 2400; t += 10)
            {
                now = t;
                m.Emit(fire, fuel, BurningAt(fire, t, 10, 400), 10, t, aux);
                now = t + 10;
                m.Step(10, wind, turb, landing, (_, _, _, _) => { });
                if (t >= 600 && t % 300 == 0)
                    foreach (float v in m.Overlays().Landing) sum += v;
            }
            dens.Add(sum);
        }

        // Assert
        Between(2.7, 3.3, dens[1] / dens[0]);
    }

    /// <summary>
    /// What:  plume power and top of a 1 km line fire of 10 MW/m in a 10 m/s wind.
    /// Why:   the loft height of the fast tier would be wrong.
    /// ELI18: A large fire makes a smoke column of about 1.2 km in this wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void Step_LineFire_DiagnosesThePlumePowerAndTop()
    {
        // Arrange
        var g = Square(4000, 30);
        var fuel = UniformMap(g);
        var front = new PlanarFront { X0 = -1500, Y0 = 0, DirDeg = 90, Ros = 0.5, Intensity = 10000, FlameHeight = 20, HalfLength = 500 };
        var fire = PlanarFire(g, front);
        var aux = Aux(g.Nx * g.Ny);
        var m = new EmberModel(Flat(g, 100), fuel, new EmberModelOptions { MaxEmbers = 200, Tier = QualityTier.Fast }, new Rng(2));
        m.SetEnvironment(new EmberEnvironment { NSquared = 1e-4, TemperatureC = 30 });
        LandingFn water = (_, _) => new LandingInfo
        {
            Moisture = 30, FuelType = FuelType.DryForestShrubby, Burnable = false, Burnt = false, FuelTempC = 20, SurfaceHazard = 0,
            NearSurfaceHazard = 0, Family = FuelFamily.Vesta2, Curing = 0, BedWindMs = 0, DistToFront = 0, FrontDirX = 0, FrontDirY = 0, RosLocal = 0,
        };
        double pSum = 0, zSum = 0;
        int n = 0;

        // Act
        for (double t = 0; t < 1200; t += 10)
        {
            m.Emit(fire, fuel, BurningAt(fire, t, 10, 400), 10, t, aux);
            m.Step(10, UniformWind(10, 0), NoTurb, water, (_, _, _, _) => { });
            if (t >= 600)
            {
                var st = m.Stats();
                pSum += st.FirePowerW;
                zSum += st.PlumeTopAGL;
                n++;
            }
        }

        // Assert
        // Q = I L = 10 MW/m x 33 rows x 30 m (0.99 km of front inside |y| <= 500 m)
        Between(0.95, 1.05, pSum / n / 0.99e10);
        Between(1200 * 0.7, 1200 * 1.3, zSum / n);
    }
}
