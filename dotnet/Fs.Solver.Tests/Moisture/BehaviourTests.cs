// The point fire models (object API), carried over from src/fire/models/behaviour.test.ts. They call lane P3.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;

namespace Fs.Solver.Tests.Moisture;

using Kernel = Fs.Solver.Fire.Models.Kernel;

[TestClass]
public sealed class BehaviourTests
{
    static FireBehaviourInput Default(FuelType type, double u10Ms, double m, double df, double? curing = null) =>
        Behaviour.DefaultBehaviourInput(type, new DefaultWeatherInput { U10Ms = u10Ms, MPct = m, Df = df, Curing = curing });

    static FireBehaviourInput Forest(double u10Kmh, double m, double df, Action<FireBehaviourInput>? over = null)
    {
        FireBehaviourInput input = Default(FuelType.DryForestShrubby, u10Kmh / 3.6, m, df);
        over?.Invoke(input);
        return input;
    }

    static readonly FuelType[] Families =
        [FuelType.DryForestShrubby, FuelType.WetForest, FuelType.Grassland, FuelType.Heath, FuelType.PinePlantation, FuelType.Urban, FuelType.SnowGumWoodland];

    // DryForestShrubby two years after a prescribed burn (spec 4.5).
    static CellFuelParams Burnt()
    {
        CellFuelParams p = FuelRef.GenericCellParams(FuelType.DryForestShrubby).Copy();
        p.SurfaceLoad = 8.3114;
        p.NearSurfaceLoad = 1.0886;
        p.ElevatedLoad = 3.915;
        p.FhsEl = (1.018 + 0.1 - 0.96) / 0.06;
        return p;
    }

    static ReferenceFactorsOut ReferenceOf(CellFuelParams p) =>
        Factors.ReferenceFactors(p, 15, 8, Availability(8), Factors.CreateReferenceFactorsOut());

    static double Availability(double df) => Fs.Solver.Fuel.Moisture.Availability.FuelAvailabilityMk2(df);

    /// <summary>
    /// What:  the four factors of the spread decomposition for a recently burnt forest.
    /// Why:   the explanation panel shows each factor; a wrong one gives a wrong reason.
    /// ELI18: The speed of the fire is a base speed multiplied by wind, fuel and moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void ReferenceFactors_RecentBurn_GiveTheSpecValues()
    {
        // Arrange
        CellFuelParams p = Burnt();

        // Act
        ReferenceFactorsOut f = ReferenceOf(p);

        // Assert
        Expect.Vector(f.Base * 3600, "15.43");
        Expect.Vector(f.Wind, "28.03");
        Expect.Vector(f.Fuel, "0.311");
        Expect.Vector(f.Moisture, "2.133");
        Expect.Vector(f.Rw, "286.7", 1);
        Assert.AreEqual(f.Rw, f.Base * 3600 * f.Wind * f.Fuel * f.Moisture, 1e-8);
    }

    /// <summary>
    /// What:  the factors of the same forest long unburnt.
    /// Why:   it is the comparison that teaches the effect of a prescribed burn.
    /// ELI18: A forest that did not burn for a long time burns faster.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void ReferenceFactors_LongUnburnt_GiveTheSpecValues()
    {
        // Arrange
        CellFuelParams p = FuelRef.GenericCellParams(FuelType.DryForestShrubby);

        // Act
        ReferenceFactorsOut f = ReferenceOf(p);

        // Assert
        Expect.Vector(f.Fuel, "1.000");
        Expect.Vector(f.Moisture, "1.281");
        Expect.Vector(f.Rw, "554.3", 1);
    }

    /// <summary>
    /// What:  the product of the factors equals the head rate of the kernel for every family and many conditions.
    /// Why:   a difference would make the explanation disagree with the fire on the map.
    /// ELI18: The parts that the app shows multiply to the real speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void ReferenceFactors_EveryFamily_MultiplyToTheHeadRate()
    {
        // Arrange
        FuelType[] types = [FuelType.DryForestShrubby, FuelType.WetForest, FuelType.Grassland, FuelType.GrassyWoodland, FuelType.Heath, FuelType.PinePlantation, FuelType.Urban];
        HeadKernelOut k = Kernel.CreateHeadKernelOut();
        var wrong = new List<string>();

        // Act
        foreach (FuelType t in types)
            foreach (double u in new double[] { 0, 3, 12, 40 })
                foreach (double m in new double[] { 4, 8, 14 })
                {
                    CellFuelParams p = FuelRef.CellParamsFromRow(t, FuelRef.FuelRow(t));
                    ReferenceFactorsOut f = Factors.ReferenceFactors(p, u, m, 0.8, Factors.CreateReferenceFactorsOut(), 8);
                    Kernel.HeadRosKernel(p, u, m, 0.8, k, 8);
                    double product = f.Base * 3600 * f.Wind * f.Fuel * f.Moisture;
                    if (Math.Abs(f.Rw - k.Rw) > 5e-10 || Math.Abs(product - k.Rw) > 1e-6 * Math.Max(1, k.Rw)) wrong.Add($"{t} {u} {m}");
                }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong));
    }

    /// <summary>
    /// What:  the factors of the object API multiply to the head rate on flat, sloping and capped cases.
    /// Why:   the panel would explain another speed than the one it shows.
    /// ELI18: The parts multiply to the speed, also on a slope.
    /// </summary>
    [TestMethod]
    [DataRow(15, 0)]
    [DataRow(30, 15)]
    [DataRow(60, -20)]
    [DataRow(80, 40)]
    [TestCategory("FireModels")]
    public void FireBehaviour_Slopes_FactorsMultiplyToRosHead(double wind, double slope)
    {
        // Arrange
        FireBehaviourInput input = Forest(wind, 5, 10, i => i.SlopeDeg = slope);

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        SpreadFactors f = o.Factors;
        Assert.AreEqual(o.RosHead, f.Base * f.Wind * f.Fuel * f.Moisture * f.Slope * f.Terrain, 1e-9);
        Assert.AreEqual(Common.SlopeFactor(slope), f.Slope, 1e-12);
    }

    /// <summary>
    /// What:  the model that each class of the same fuel type selects.
    /// Why:   alpine herbfields are grass, not heath; the wrong model changes the speed several times.
    /// ELI18: The vegetation class selects the fire model.
    /// </summary>
    [TestMethod]
    [DataRow(null, "AFDRS heath")]
    [DataRow(39, "CSIRO grassland")]
    [TestCategory("FireModels")]
    public void FireBehaviour_AlpineClass_SelectsTheModel(int? fuelClass, string model)
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.AlpineHeathGrass, 20 / 3.6, 8, 8);
        input.FuelClass = fuelClass;

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        StringAssert.StartsWith(o.Model, model);
    }

    /// <summary>
    /// What:  bogs and saline grasslands are eaten-out grass.
    /// Why:   the natural grass state would give a much faster fire.
    /// ELI18: Some grass classes are short grass.
    /// </summary>
    [TestMethod]
    [DataRow(FuelType.AlpineHeathGrass, 35)]
    [DataRow(FuelType.Grassland, 48)]
    [TestCategory("FireModels")]
    public void CellParamsFromInput_ShortGrassClasses_AreEatenOut(FuelType type, int fuelClass)
    {
        // Arrange
        FireBehaviourInput input = Default(type, 5, 8, 8);
        input.FuelClass = fuelClass;

        // Act
        CellFuelParams p = Behaviour.CellParamsFromInput(input);

        // Assert
        Assert.AreEqual(GrassState.EatenOut, p.GrassState);
    }

    /// <summary>
    /// What:  class 16 does not throw embers; the generic class does.
    /// Why:   spot fires would appear where the class has no bark to throw.
    /// ELI18: Some forests do not throw embers.
    /// </summary>
    [TestMethod]
    [DataRow(null, 1000.0, 1e9)]
    [DataRow(16, 0.0, 0.0)]
    [TestCategory("FireModels")]
    public void FireBehaviour_Class16_DoesNotSpot(int? fuelClass, double min, double max)
    {
        // Arrange
        FireBehaviourInput input = Forest(40, 5, 10, i => i.FuelClass = fuelClass);

        // Act
        double got = Behaviour.FireBehaviour(input).SpottingDistance;

        // Assert
        Assert.IsGreaterThanOrEqualTo(min, got);
        Assert.IsLessThanOrEqualTo(max, got);
    }

    /// <summary>
    /// What:  the wind reduction factor of the class applies when the input gives none.
    /// Why:   the factor of the type would be used for every wet-forest class.
    /// ELI18: Each forest class reduces the wind by its own number.
    /// </summary>
    [TestMethod]
    [DataRow(null, 4.5)]
    [DataRow(22, 4.0)]
    [TestCategory("FireModels")]
    public void CellParamsFromInput_NoWrf_TakesTheClassValue(int? fuelClass, double expected)
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.WetForest, 30 / 3.6, 8, 10);
        input.Wrf = null;
        input.FuelClass = fuelClass;

        // Act
        double got = Behaviour.CellParamsFromInput(input).Wrf;

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the Mk2 reference case through the object API.
    /// Why:   it is the check of the whole chain of the default forest model.
    /// ELI18: For one known forest and weather, the app gives the known speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void VestaMk2_SpecVector_Gives2114MetresPerHour()
    {
        // Arrange
        FireBehaviourInput input = Forest(30, 6, 10, i =>
        {
            i.SurfaceLoad = 13;
            i.NearSurfaceLoad = 2;
            i.ElevatedHeight = 2.9;
            i.ElevatedHazard = 3.5;
            i.Wrf = 3;
        });

        // Act
        FireBehaviourOutput o = Behaviour.VestaMk2(input);

        // Assert
        Expect.Vector(o.RosHead * 3600, "2114.2", 1);
        Assert.AreEqual(2, o.Phase);
        Assert.AreEqual("Vesta Mk2", o.Model);
        Expect.Vector(o.P3!.Value, "0.466");
        Assert.IsTrue(o.Validated!.Value);
    }

    /// <summary>
    /// What:  the back and flank rates on flat ground follow the ellipse.
    /// Why:   the fire shape on the map would not match the explained shape.
    /// ELI18: The back and the sides of the fire are slower than the front, by the rule of the ellipse.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_FlatGround_BackAndFlankFollowTheEllipse()
    {
        // Arrange
        FireBehaviourInput input = Forest(30, 6, 10);

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        EllipseCoeffs e = Shape.EllipseCoefficients(o.LengthBreadth, Shape.CreateEllipseCoeffs());
        Assert.AreEqual(Math.Max(e.Cb * o.RosHead, o.Ros0!.Value), o.RosBack, 1e-12);
        Assert.AreEqual(e.H * o.RosHead, o.RosFlank, 1e-12);
        Assert.AreEqual(e.Cb * o.RosHead, o.RosHead * Shape.EllipseSupportCos(e, -1), 1e-12);
        Expect.Vector(o.LengthBreadth, "3.843");
    }

    /// <summary>
    /// What:  a 20 degree slope multiplies the head by the slope factor and the back by the factor of the opposite slope.
    /// Why:   a wrong sign would make a fire run down a hill.
    /// ELI18: A fire goes faster up a hill and slower down a hill.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_Slope_ScalesHeadAndBack()
    {
        // Arrange
        FireBehaviourOutput flat = Behaviour.FireBehaviour(Forest(10, 8, 10));

        // Act
        FireBehaviourOutput up = Behaviour.FireBehaviour(Forest(10, 8, 10, i => i.SlopeDeg = 20));

        // Assert
        Assert.AreEqual(4, up.RosHead / flat.RosHead, 1e-9);
        Assert.AreEqual(Common.SlopeFactor(-20), up.RosBack / flat.RosBack, 1e-9);
    }

    /// <summary>
    /// What:  the forest head rate is capped at 15 km/h and then marked not validated.
    /// Why:   the model has no data above this speed.
    /// ELI18: The forest fire speed has a maximum, and the app says that it is not sure.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_FastForestFire_IsCappedAndNotValidated()
    {
        // Arrange
        FireBehaviourInput input = Forest(60, 4, 10, i => i.SlopeDeg = 30);

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        Assert.AreEqual(15000, o.RosHead * 3600, 1e-6);
        Assert.IsLessThan(1, o.Factors.Terrain);
        Assert.IsFalse(o.Validated!.Value);
    }

    /// <summary>
    /// What:  grass is not capped at 15 km/h.
    /// Why:   grass fires are faster than forest fires.
    /// ELI18: A grass fire can go faster than the forest limit.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_FastGrassFire_IsNotCapped()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Grassland, 60 / 3.6, 4, 10);
        input.SlopeDeg = 30;

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        Assert.IsGreaterThan(15000, o.RosHead * 3600);
    }

    /// <summary>
    /// What:  the validity flag against slope, wind and moisture limits.
    /// Why:   without it the trainee trusts a result outside the data.
    /// ELI18: Outside the tested conditions, the app says that the result is not sure.
    /// </summary>
    [TestMethod]
    [DataRow(30, 6, 19, true)]
    [DataRow(30, 6, 21, false)]
    [DataRow(30, 6, -31, false)]
    [DataRow(4, 6, 0, false)]
    [DataRow(30, 21, 0, false)]
    [TestCategory("FireModels")]
    public void FireBehaviour_OutsideTheData_IsNotValidated(double wind, double m, double slope, bool expected)
    {
        // Arrange
        FireBehaviourInput input = Forest(wind, m, 10, i => i.SlopeDeg = slope);

        // Act
        bool? got = Behaviour.FireBehaviour(input).Validated;

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  grass with low curing is flagged by the model and by the kernel.
    /// Why:   green grass is outside the data of the model.
    /// ELI18: The model is not sure about green grass.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void Grassland_LowCuring_IsFlagged()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Grassland, 5, 8, 8, 15);
        CellFuelParams p = FuelRef.CellParamsFromRow(FuelType.Grassland, FuelRef.FuelRow(FuelType.Grassland));
        p.Curing = 15;
        HeadKernelOut k = Kernel.CreateHeadKernelOut();

        // Act
        FireBehaviourOutput o = Behaviour.Grassland(input);
        Kernel.HeadRosKernel(p, 20, 8, 1, k);

        // Assert
        Assert.IsFalse(o.Validated!.Value);
        Assert.AreNotEqual(0, FsConv.ToInt32(k.Invalid) & KernelInvalid.Curing);
    }

    /// <summary>
    /// What:  the wet-forest availability rises with the drought index and drives the speed.
    /// Why:   a wet forest must be a barrier in a normal year and burn after a long drought.
    /// ELI18: A wet forest burns slowly, except after a long dry time.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_WetForest_FollowsTheDroughtIndex()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.WetForest, 30 / 3.6, 8, 10);

        // Act
        input.Kbdi = 20;
        FireBehaviourOutput low = Behaviour.FireBehaviour(input);
        input.Kbdi = 180;
        FireBehaviourOutput high = Behaviour.FireBehaviour(input);

        // Assert
        Assert.IsLessThan(0.2, low.FuelAvailability!.Value);
        Assert.IsGreaterThan(0.9, high.FuelAvailability!.Value);
        Assert.IsGreaterThan(3 * low.RosHead, high.RosHead);
    }

    /// <summary>
    /// What:  a wet forest with a wind reduction factor above 5 is not validated.
    /// Why:   the availability fit has no data there.
    /// ELI18: The model is not sure for a very closed forest.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_WetForestHighWrf_IsNotValidated()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.WetForest, 30 / 3.6, 8, 10);
        input.Kbdi = 180;
        input.Wrf = 5.5;

        // Act
        bool? got = Behaviour.FireBehaviour(input).Validated;

        // Assert
        Assert.IsFalse(got!.Value);
    }

    /// <summary>
    /// What:  switching the wet submodel off gives the dry availability.
    /// Why:   the edit panel can set a wet forest to dry.
    /// ELI18: When the user says that the forest is not wet, the dry rule applies.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_WetForestSwitchedOff_UsesTheDryAvailability()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.WetForest, 30 / 3.6, 8, 10);
        input.Kbdi = 20;
        input.WetForest = false;

        // Act
        double got = Behaviour.FireBehaviour(input).FuelAvailability!.Value;

        // Assert
        Assert.AreEqual(Availability(10), got, 1e-12);
    }

    /// <summary>
    /// What:  the grassland reference case in the open.
    /// Why:   it checks the grass chain through the object API.
    /// ELI18: For one known grass and weather, the app gives the known speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_NaturalGrass_Gives1854MetresPerHour()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Grassland, 10 / 3.6, 8, 8, 90);
        input.GrassState = GrassState.Natural;

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        Expect.Vector(o.RosHead * 3600, "1854", 1);
        Assert.AreEqual(0, o.SpottingDistance);
    }

    /// <summary>
    /// What:  trees over the grass slow the wind, and the woodland can spot.
    /// Why:   open grass values in a woodland would give a fire that is much too fast.
    /// ELI18: Grass under trees burns slower than open grass.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_GrassyWoodland_SlowsWithCanopyCover()
    {
        // Arrange
        FireBehaviourInput open = Default(FuelType.GrassyWoodland, 10 / 3.6, 8, 8, 90);
        open.CanopyCover = 0.2;
        open.GrassState = GrassState.Natural;
        FireBehaviourInput closed = open.Copy();
        closed.CanopyCover = 0.5;

        // Act
        FireBehaviourOutput a = Behaviour.FireBehaviour(open);
        FireBehaviourOutput b = Behaviour.FireBehaviour(closed);

        // Assert
        Expect.Vector(a.RosHead * 3600, "927", 1);
        Assert.AreEqual(0.6, b.RosHead / a.RosHead, 1e-9);
        Assert.IsGreaterThan(0, a.SpottingDistance);
    }

    /// <summary>
    /// What:  the default heath model and the older one selected by option.
    /// Why:   the option must change the result and then be restored.
    /// ELI18: The app has two heath formulas.
    /// </summary>
    [TestMethod]
    [DataRow(HeathModel.Refit2024, "3860.6")]
    [DataRow(HeathModel.V1, "3495.8")]
    [TestCategory("FireModels")]
    [DoNotParallelize] // the options are those of the whole process while the model runs
    public void Heath_BothForms_GiveTheSpecRate(HeathModel form, string expected)
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Heath, 30 / 3.6, 6, 10);

        // Act
        FireBehaviourOutput o = Behaviour.Heath(input, new FireModelOptionsPatch { HeathModel = form });

        // Assert
        Expect.Vector(o.RosHead * 3600, expected, 1);
    }

    /// <summary>
    /// What:  intensity, flame height and no spotting for the heath reference case.
    /// Why:   these numbers appear in the panel.
    /// ELI18: A heath fire has high flames and throws no embers.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void Heath_ReferenceCase_GivesIntensityAndFlameHeight()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Heath, 30 / 3.6, 6, 10);

        // Act
        FireBehaviourOutput o = Behaviour.Heath(input);

        // Assert
        Expect.Vector(o.Intensity, "39892", 1);
        Expect.Vector(o.FlameHeight, "12.99");
        Assert.AreEqual(0, o.SpottingDistance);
    }

    /// <summary>
    /// What:  the note that the two heath forms disagree by more than 25 %.
    /// Why:   the trainee must know when the models do not agree.
    /// ELI18: When the two formulas give very different speeds, the app says it.
    /// </summary>
    [TestMethod]
    [DataRow(30, 6, false)]
    [DataRow(5, 12, true)]
    [TestCategory("FireModels")]
    public void HeathModelSpread_Conditions_ShowsTheNoteWhenTheFormsDiffer(double windKmh, double m, bool expected)
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Heath, windKmh / 3.6, m, 10);

        // Act
        bool got = Behaviour.HeathModelSpread(input).ShowSpread;

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the pine reference case through the object API.
    /// Why:   it checks the pine chain with the canopy.
    /// ELI18: For one known pine plantation, the app gives the known speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void Pine_SpecVector_GivesRateAndIntensity()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.PinePlantation, 30 / 3.6, 4.3426 + 0.1188 * 20 - 0.0211 * 30, 10);
        input.Kbdi = 100;
        input.SurfaceLoad = 10;
        input.NearSurfaceLoad = 2;
        input.ElevatedLoad = 2;
        input.CanopyLoad = 10;
        input.ElevatedHeight = 1.0;
        input.ElevatedHazard = (1.0 + 0.1 - 0.48) / 0.06;
        input.CanopyHeight = 20;
        input.CanopyHeightEff = 20;
        input.Wrf = 4;

        // Act
        FireBehaviourOutput o = Behaviour.Pine(input);

        // Assert
        Expect.Vector(o.RosHead * 3600, "1481", 1);
        Expect.Vector(o.Intensity, "13128", 1);
        Expect.Vector(o.FlameHeight, "12.37");
        Assert.AreEqual("AFDRS pine", o.Model);
    }

    /// <summary>
    /// What:  the Vesta 2012 comparison model.
    /// Why:   the app shows it next to the default model.
    /// ELI18: The older forest formula gives its known speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void Vesta2012Behaviour_SpecVector_Gives1402MetresPerHour()
    {
        // Arrange
        FireBehaviourInput input = Forest(30, 6, 10, i =>
        {
            i.SurfaceHazard = 3.5;
            i.NearSurfaceHazard = 3;
            i.NearSurfaceHeight = 0.2;
            i.FuelAvailability = 1;
            i.Wrf = 3;
        });

        // Act
        FireBehaviourOutput o = Behaviour.Vesta2012Behaviour(input);

        // Assert
        Expect.Vector(o.RosHead * 3600, "1402", 1);
    }

    /// <summary>
    /// What:  the McArthur Mk5 comparison model.
    /// Why:   volunteers know the older meter; the app shows it for comparison.
    /// ELI18: The old McArthur formula gives its known speed and ember distance.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void McArthurMk5Behaviour_SpecVector_GivesRateAndSpotting()
    {
        // Arrange
        FireBehaviourInput input = Forest(40, 6, 10, i =>
        {
            i.Temperature = 35;
            i.RelativeHumidity = 15;
            i.FineFuelLoad = 15;
        });

        // Act
        FireBehaviourOutput o = Behaviour.McArthurMk5Behaviour(input);

        // Assert
        Expect.Vector(o.RosHead * 3600, "1105", 1);
        Expect.Vector(o.SpottingDistance, "3700", 10);
    }

    /// <summary>
    /// What:  water has no fire.
    /// Why:   a fire on a lake would be nonsense.
    /// ELI18: Water does not burn.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_Water_GivesZero()
    {
        // Arrange
        FireBehaviourInput input = Default(FuelType.Water, 10, 5, 10);

        // Act
        FireBehaviourOutput o = Behaviour.FireBehaviour(input);

        // Assert
        Assert.AreEqual(0, o.RosHead);
        Assert.AreEqual(0, o.Intensity);
        Assert.AreEqual(0, o.FlameHeight);
        Assert.AreEqual(0, o.SpottingDistance);
    }

    /// <summary>
    /// What:  the layer loads are scaled from the total fine load when they are not given.
    /// Why:   the point calculator gives only the total.
    /// ELI18: One total weight of fuel is divided between the layers in the usual parts.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void CellParamsFromInput_NoLayerLoads_ScalesFromTheTotal()
    {
        // Arrange
        FireBehaviourInput input = Forest(20, 8, 8, i =>
        {
            i.SurfaceLoad = null;
            i.NearSurfaceLoad = null;
            i.ElevatedLoad = null;
            i.FineFuelLoad = 10.65;
        });

        // Act
        CellFuelParams p = Behaviour.CellParamsFromInput(input);

        // Assert
        Assert.AreEqual(10.65, p.SurfaceLoad + p.NearSurfaceLoad + p.ElevatedLoad, 1e-9);
        Assert.AreEqual(14.5 / 1.9, p.SurfaceLoad / p.NearSurfaceLoad, 1e-9);
    }

    /// <summary>
    /// What:  a fresh burn scar with less than 1 t/ha does not spread.
    /// Why:   a fire would cross ground that has just burnt.
    /// ELI18: Ground with almost no fuel does not burn.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_AlmostNoFuel_DoesNotSpread()
    {
        // Arrange
        FireBehaviourInput input = Forest(30, 6, 10, i =>
        {
            i.SurfaceLoad = 0.3;
            i.NearSurfaceLoad = 0.2;
        });

        // Act
        double got = Behaviour.FireBehaviour(input).RosHead;

        // Assert
        Assert.AreEqual(0, got);
    }

    static double[] Sweep(CellFuelParams p, IEnumerable<(double U, double M)> points)
    {
        HeadKernelOut k = Kernel.CreateHeadKernelOut();
        var rates = new List<double>();
        foreach (var (u, m) in points)
        {
            Kernel.HeadRosKernel(p, u, m, 0.9, k, 9);
            rates.Add(double.IsFinite(k.Rw) && k.Rw >= k.R0 ? k.Rw : double.NaN);
        }
        return [.. rates];
    }

    /// <summary>
    /// What:  the head rate never falls when the wind rises, for seven fuels.
    /// Why:   a stronger wind that slows the fire would teach the opposite of the truth.
    /// ELI18: More wind never makes the fire slower.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void HeadRosKernel_RisingWind_NeverDecreases()
    {
        // Arrange
        var wrong = new List<string>();

        // Act
        foreach (FuelType t in Families)
        {
            CellFuelParams p = FuelRef.CellParamsFromRow(t, FuelRef.FuelRow(t));
            foreach (double m in new double[] { 3, 6, 10, 16, 22, 30 })
            {
                double[] r = Sweep(p, Enumerable.Range(0, 201).Select(i => (i * 0.5, m)));
                for (int i = 0; i < r.Length; i++)
                    if (!(r[i] >= (i == 0 ? 0 : r[i - 1] - 1e-9))) wrong.Add($"{t} M {m} step {i}");
            }
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong.Take(8)));
    }

    /// <summary>
    /// What:  the head rate never rises when the moisture rises, for seven fuels.
    /// Why:   wetter fuel that burns faster would teach the opposite of the truth.
    /// ELI18: Wetter fuel never makes the fire faster.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void HeadRosKernel_RisingMoisture_NeverIncreases()
    {
        // Arrange
        var wrong = new List<string>();

        // Act
        foreach (FuelType t in Families)
        {
            CellFuelParams p = FuelRef.CellParamsFromRow(t, FuelRef.FuelRow(t));
            foreach (double u in new double[] { 0, 5, 20, 50 })
            {
                double[] r = Sweep(p, Enumerable.Range(0, 133).Select(i => (u, 2 + i * 0.25)));
                for (int i = 0; i < r.Length; i++)
                    if (!(r[i] <= (i == 0 ? double.PositiveInfinity : r[i - 1] + 1e-9))) wrong.Add($"{t} U {u} step {i}");
            }
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong.Take(8)));
    }

    /// <summary>
    /// What:  a higher drought factor never slows a forest fire.
    /// Why:   a longer drought must not look safer.
    /// ELI18: A longer dry time never makes the fire slower.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_RisingDroughtFactor_NeverSlows()
    {
        // Arrange
        var rates = new List<double>();

        // Act
        for (double df = 0; df <= 10; df += 0.5) rates.Add(Behaviour.FireBehaviour(Forest(25, 7, df)).RosHead);

        // Assert
        for (int i = 1; i < rates.Count; i++) Assert.IsGreaterThanOrEqualTo(rates[i - 1] - 1e-12, rates[i]);
    }

    /// <summary>
    /// What:  intensity, flame height and spotting rise with the speed.
    /// Why:   a faster fire shown as weaker would mislead about the danger.
    /// ELI18: A faster fire is also stronger.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_StrongerWind_RaisesIntensityFlameAndSpotting()
    {
        // Arrange
        FireBehaviourOutput calm = Behaviour.FireBehaviour(Forest(10, 8, 9));

        // Act
        FireBehaviourOutput windy = Behaviour.FireBehaviour(Forest(40, 8, 9));

        // Assert
        Assert.IsGreaterThan(calm.Intensity, windy.Intensity);
        Assert.IsGreaterThan(calm.FlameHeight, windy.FlameHeight);
        Assert.IsGreaterThanOrEqualTo(calm.SpottingDistance, windy.SpottingDistance);
    }

    /// <summary>
    /// What:  3000 random inputs give finite, non-negative outputs and a back slower than the head.
    /// Why:   a NaN would spread over the map without an error.
    /// ELI18: With any input, the app gives sensible numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    public void FireBehaviour_RandomInputs_GiveFiniteNonNegativeOutputs()
    {
        // Arrange
        uint s = 12345;
        double Rnd()
        {
            // The TypeScript generator: Math.imul then >>> 0 (the addition is exact in a double).
            s = FsConv.ToUint32((double)unchecked((int)(s * 1664525u)) + 1013904223);
            return s / 4294967296.0;
        }
        var wrong = new List<int>();

        // Act
        for (int n = 0; n < 3000; n++)
        {
            var t = (FuelType)FsConv.ToInt32(Math.Floor(Rnd() * 13));
            FireBehaviourInput input = Default(t, Rnd() * 30, 1 + Rnd() * 40, Rnd() * 10, Rnd() * 100);
            input.SlopeDeg = (Rnd() - 0.5) * 100;
            input.Kbdi = Rnd() * 200;
            FireBehaviourOutput o = Behaviour.FireBehaviour(input);
            double[] values = [o.RosHead, o.RosBack, o.RosFlank, o.Intensity, o.FlameHeight, o.SpottingDistance, o.LengthBreadth, o.FuelConsumed];
            if (values.Any(v => !(double.IsFinite(v) && v >= 0)) || o.RosBack > o.RosHead + 1e-12) wrong.Add(n);
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join(", ", wrong.Take(8)));
    }

    /// <summary>
    /// What:  the Mk2 mixing switch changes the kernel.
    /// Why:   the option would be shown but have no effect.
    /// ELI18: The second way of mixing gives a smaller speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireModels")]
    [DoNotParallelize]
    public void HeadRosKernel_NormalisedMixing_IsSlowerThanCoded()
    {
        // Arrange
        CellFuelParams p = FuelRef.CellParamsFromRow(FuelType.WetForest, FuelRef.FuelRow(FuelType.WetForest));
        p.SurfaceLoad = 4;
        p.NearSurfaceLoad = 1;
        p.Wrf = 5;
        HeadKernelOut k = Kernel.CreateHeadKernelOut();
        Kernel.HeadRosKernel(p, 30, 6, 1, k);
        double coded = k.Rw;

        // Act
        FireModelOptions.SetFireModelOptions(new FireModelOptionsPatch { Mk2Mixing = Mk2Mixing.Normalised });
        try
        {
            Kernel.HeadRosKernel(p, 30, 6, 1, k);
        }
        finally
        {
            FireModelOptions.ResetFireModelOptions();
        }

        // Assert
        Assert.IsLessThan(coded, k.Rw);
    }
}
