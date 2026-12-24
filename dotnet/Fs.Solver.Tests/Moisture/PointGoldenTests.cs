// Point functions of numbers against the TypeScript in Node 22, on generated inputs (points.bin.gz).
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class PointGoldenTests
{
    static readonly MoistureFamily[] Fams = [MoistureFamily.Forest, MoistureFamily.WetForest, MoistureFamily.Grass, MoistureFamily.Heath, MoistureFamily.Pine, MoistureFamily.None];

    static readonly Dictionary<string, Func<double[], double[]>> Functions = new()
    {
        ["forestMoisture"] = a => [Afdrs.ForestMoisture(I(a[0]), a[1], a[2])],
        ["wetForestMoisture"] = a => [Afdrs.WetForestMoisture(a[0] != 0, a[1], a[2])],
        ["heathMc1"] = a => [Afdrs.HeathMc1(a[0], a[1])],
        ["rainMemoryMc2"] = a => [Afdrs.RainMemoryMc2(a[0], a[1])],
        ["grassMoisture"] = a => [Afdrs.GrassMoisture(a[0], a[1])],
        ["pineMoisture"] = a => [Afdrs.PineMoisture(a[0], a[1])],
        ["forestPeriod"] = a => [Afdrs.ForestPeriod(a[0], I(a[1]), a[2])],
        ["isSummerHalf"] = a => [B(Afdrs.IsSummerHalf(I(a[0])))],
        ["isAfdrsNight"] = a => [B(Afdrs.IsAfdrsNight(a[0]))],
        ["afdrsMoisture"] = a => [Afdrs.AfdrsMoisture(Fams[I(a[0])], a[1], a[2], a[3], I(a[4]), a[5], a[6], a[7])],
        ["afdrsMoistureCode"] = a => [Afdrs.AfdrsMoistureCode((MFam)I(a[0]), a[1], a[2], I(a[3]), a[4] != 0, a[5])],
        ["familyCode"] = a => [(int)Afdrs.FamilyCode(Fams[I(a[0])])],
        ["lapseRate"] = a => [Air.LapseRate(a[0], a[1], double.IsNaN(a[2]) ? null : a[2])],
        ["cellAir"] = a =>
        {
            var f = new AirForcing { TS = a[0], TdS = a[1], ZS = a[2], Lapse = a[3], DTheta = a[4], HInv = a[5], DewLapse = a[6] };
            var o = new double[2];
            Air.CellAir(f, a[7], a[8], o);
            return [o[0], o[1], Air.ColdPoolTerm(f, a[7], a[8])];
        },
        ["isThermalBelt"] = a => [B(Air.IsThermalBelt(a[0], a[1], a[2]))],
        ["fuelAvailabilityMk2"] = a => [Availability.FuelAvailabilityMk2(a[0])],
        ["wetForestC1"] = a => [Availability.WetForestC1(a[0], a[1], a[2] != 0)],
        ["fuelAvailabilityWet"] = a => [Availability.FuelAvailabilityWet(a[0], a[1], a[2], a[3] != 0)],
        ["wetForestValidated"] = a => [B(Availability.WetForestValidated(a[0]))],
        ["faBlendWeight"] = a => [Availability.FaBlendWeight(a[0], a[1])],
        ["cellAvailability"] = a => [Availability.CellAvailability(Fams[I(a[0])], a[1], a[2], a[3], a[4])],
        ["afdrsAvailability"] = a => [Availability.AfdrsAvailability(Fams[I(a[0])], a[1], a[2], a[3])],
        ["esatFast"] = a => [FastMath.EsatFast(a[0])],
        ["rateTempFast"] = a => [FastMath.RateTempFast(a[0])],
        ["vanWagnerEdFast"] = a => [FastMath.VanWagnerEdFast(a[0], a[1])],
        ["vanWagnerRateFast"] = a => [FastMath.VanWagnerRateFast(a[0], a[1], a[2])],
        ["expNegFast"] = a => [FastMath.ExpNegFast(a[0])],
        ["vanWagnerEd"] = a => [FuelPhysics.VanWagnerEd(a[0], a[1])],
        ["vanWagnerEw"] = a => [FuelPhysics.VanWagnerEw(a[0], a[1])],
        ["vanWagnerRate"] = a => [FuelPhysics.VanWagnerRate(a[0], a[1], a[2])],
        ["referenceRate"] = _ => [FuelPhysics.ReferenceRate()],
        ["timeLagRatio"] = a => [FuelPhysics.TimeLagRatio(a[0], a[1], a[2], a[3] != 0)],
        ["relaxMoisture"] = a => [FuelPhysics.RelaxMoisture(a[0], a[1], a[2], a[3])],
        ["beamTransmittance"] = a => [FuelPhysics.BeamTransmittance(a[0], a[1], a[2])],
        ["diffuseTransmittance"] = a => [FuelPhysics.DiffuseTransmittance(a[0], a[1])],
        ["longwaveCooling"] = a => [FuelPhysics.LongwaveCooling(a[0], a[1], a[2])],
        ["litterWind"] = a => [FuelPhysics.LitterWind(a[0], a[1])],
        ["fuelTemperature"] = a => [FuelPhysics.FuelTemperature(a[0], a[1], a[2], a[3])],
        ["fuelHumidity"] = a => [FuelPhysics.FuelHumidity(a[0], a[1])],
        ["columnEmc"] = a =>
        {
            var r = FuelPhysics.ColumnEmc(new ColumnInput { TC = a[0], Rh = a[1], Direct = a[2], Diffuse = a[3], Cover = a[4], Lai = a[5], SunElevDeg = a[6], UF = a[7], CloudFrac = a[8] });
            return [r.SF, r.TF, r.HF, r.E];
        },
        ["droughtDamping"] = a => [FuelPhysics.DroughtDamping(a[0])],
        ["gullyOffsetBase"] = a => [FuelPhysics.GullyOffsetBase(a[0], a[1] != 0)],
        ["gullyKbdiFade"] = a => [FuelPhysics.GullyKbdiFade(a[0])],
        ["interceptionCapacity"] = a => [FuelPhysics.InterceptionCapacity(a[0])],
        ["dryingClockRate"] = a => [FuelPhysics.DryingClockRate(a[0])],
        ["rainMemory"] = a => [FuelPhysics.RainMemory(a[0], a[1])],
        ["dewStore"] = a => [FuelPhysics.DewStore(a[0], a[1], a[2], a[3], a[4])],
        ["dewTerm"] = a => [FuelPhysics.DewTerm(a[0])],
        ["ignitionProbability"] = a => [FuelPhysics.IgnitionProbability(a[0], a[1])],
    };

    static int I(double x) => (int)Math.Truncate(x);

    static double B(bool x) => x ? 1 : 0;

    static object? File => cache ??= Golden.Load("points.bin.gz");

    static object? cache;

    public static IEnumerable<string> Names => Golden.Map(Golden.Map(File)["points"]).Keys;

    /// <summary>
    /// What:  one point function of the moisture module gives the TypeScript bits on the generated inputs.
    /// Why:   no recording calls these functions alone; a wrong order of operations would change the fuel moisture without any error.
    /// ELI18: C# and TypeScript calculate the same function with the same numbers. The two answers are the same.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Names))]
    [TestCategory("Moisture")]
    public void PointFunction_GeneratedInputs_HaveTheTypeScriptBits(string name)
    {
        // Arrange
        var entry = Golden.Map(Golden.Map(Golden.Map(File)["points"])[name]);
        int arity = (int)Golden.Number(entry["arity"]);
        var args = (double[])entry["args"]!;
        var expected = (double[])entry["out"]!;
        int rows = arity == 0 ? expected.Length : args.Length / arity;
        int width = expected.Length / rows;

        // Act
        string? first = null;
        for (int r = 0; r < rows && first == null; r++)
        {
            double[] a = args[(r * arity)..((r + 1) * arity)];
            double[] got = Functions[name](a);
            for (int c = 0; c < width; c++)
            {
                if (Golden.Same(expected[r * width + c], got[c])) continue;
                first = FormattableString.Invariant($"{name}({string.Join(", ", a)})[{c}]: TypeScript {expected[r * width + c]:R}, C# {got[c]:R}");
                break;
            }
        }

        // Assert
        Assert.IsNull(first, first);
    }

    /// <summary>
    /// What:  the median of float32 and float64 arrays with NaN, infinities and signed zeros.
    /// Why:   the median elevation sets where the weather applies; a different order of -0 or NaN changes every air temperature.
    /// ELI18: C# finds the middle value of a list and gets the same number as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void MedianOf_DirtyArrays_HaveTheTypeScriptBits()
    {
        // Arrange
        var cases = Golden.List(Golden.Map(File)["medians"]);

        // Act
        var differences = new List<string>();
        foreach (object? node in cases)
        {
            var c = Golden.Map(node);
            var v = (double[])c["v"]!;
            float[] f = Array.ConvertAll(v, x => (float)x);
            if (!Golden.Same(Golden.Number(c["f32"]), Air.MedianOf(f))) differences.Add("float32 [" + string.Join(", ", v) + "]");
            if (!Golden.Same(Golden.Number(c["f64"]), Air.MedianOf(v))) differences.Add("float64 [" + string.Join(", ", v) + "]");
        }

        // Assert
        Assert.IsEmpty(differences, string.Join("; ", differences));
    }

    /// <summary>
    /// What:  the look-up tables of exp(-a·i·step).
    /// Why:   the rain memory reads these tables; one wrong entry changes the moisture for 48 h after rain.
    /// ELI18: C# makes the same table of numbers as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void FillExpTable_ThreeShapes_HasTheTypeScriptBits()
    {
        // Arrange
        var tables = Golden.List(Golden.Map(File)["expTables"]);

        // Act
        var differences = new List<string?>();
        foreach (object? node in tables)
        {
            var t = Golden.Map(node);
            var expected = (double[])t["out"]!;
            var got = new double[expected.Length];
            FastMath.FillExpTable(got, Golden.Number(t["a"]), Golden.Number(t["step"]));
            differences.Add(Golden.Diff(expected, got));
        }

        // Assert
        Assert.IsTrue(differences.TrueForAll(d => d == null), string.Join("; ", differences));
    }

    /// <summary>
    /// What:  the local fuel-type table of the moisture module equals the TypeScript table, type by type.
    /// Why:   a wrong cover or wind reduction factor would change one fuel type everywhere on the map.
    /// ELI18: each fuel type has the same numbers in C# and in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void MoistureTypeDefaults_AllTypes_EqualTheTypeScriptTable()
    {
        // Arrange
        var rows = Golden.List(Golden.Map(File)["typeDefaults"]);

        // Act
        var table = CellParams.MoistureTypeDefaults;
        var differences = new List<string>();
        foreach (object? node in rows)
        {
            var row = Golden.Map(node);
            int type = (int)Golden.Number(row["type"]);
            row.Remove("type");
            var got = Golden.Map(Golden.AsTree(table[type]));
            got.Remove("type");
            if (Golden.Diff(row, got, $"type {type}") is { } d) differences.Add(d);
        }

        // Assert
        Assert.IsEmpty(differences, string.Join("; ", differences));
        Assert.AreEqual(rows.Count, table.Count);
    }

    /// <summary>
    /// What:  every default constant of the moisture model equals the TypeScript constant.
    /// Why:   a mistyped constant moves the whole field and no error appears.
    /// ELI18: C# and TypeScript start with the same settings for the moisture.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void MoistureParamsDefault_AllFields_EqualTheTypeScript()
    {
        // Arrange
        var expected = Golden.Map(File)["moistureParams"];

        // Act
        string? difference = Golden.Diff(expected, Golden.AsTree(MoistureParams.Default));

        // Assert
        Assert.IsNull(difference, difference);
    }

    /// <summary>
    /// What:  every default constant of the fuel module equals the TypeScript constant.
    /// Why:   a mistyped load or curing value changes the fuel map of every scenario.
    /// ELI18: C# and TypeScript start with the same settings for the fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelParamsDefault_AllFields_EqualTheTypeScript()
    {
        // Arrange
        var expected = Golden.Map(File)["fuelParams"];

        // Act
        string? difference = Golden.Diff(expected, Golden.AsTree(FuelParams.Default));

        // Assert
        Assert.IsNull(difference, difference);
    }
}
