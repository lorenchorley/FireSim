// The grid, the background profile, the plume and the face helpers of the air against the recorded raw frames.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public class GridProfileReplayTests
{
    static float[] Copy(object? v) => (float[])((float[])v!).Clone();
    static double Number(object? v) => AirSamples.Number(v);

    /// What:  the air grid built for each recorded scenario.
    /// Why:   every air cell would sit at another height and no error would show.
    /// ELI18: The test builds the boxes of the air. They must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void BuildAtmosGrid_RecordedFrames_GivesTheRecordedGrid(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/buildAtmosGrid"))
        {
            var a = f.Args;
            var terrain = Codec.Bind<Terrain>(a[0]);
            TerrainHiRes? hiRes = a[1] == null ? null : Codec.Bind<TerrainHiRes>(a[1]);
            FuelMap? fuel = a[2] == null ? null : Codec.Bind<FuelMap>(a[2]);
            var tier = Codec.Bind<QualityTier>(a[3]);
            AtmosGridOptions? opts = a.Count > 5 && a[5] != null ? Codec.Bind<AtmosphereOptions>(a[5]) : null; // the atmosphere passes all its options

            // Act
            AtmosGrid g = AtmosGrid.BuildAtmosGrid(terrain, hiRes, fuel, tier, Number(a[4]), opts);

            // Assert
            Exact.Same(f.Result, g, f.ToString());
        }
    }

    /// What:  the background profile of each recorded weather hour.
    /// Why:   the whole air would start from another wind and temperature.
    /// ELI18: The test builds the weather above the ground. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void BuildProfile_RecordedFrames_GivesTheRecordedProfile(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/buildProfile"))
        {
            var hour = Codec.Bind<WeatherHour>(f.Args[0]);
            var series = Codec.Bind<WeatherSeries>(f.Args[1]);

            // Act
            BackgroundProfile p = Profile.BuildProfile(hour, series, Number(f.Args[2]), Number(f.Args[3]));

            // Assert
            Exact.Same(f.Result, p, f.ToString());
        }
    }

    /// What:  the weather between two recorded hours.
    /// Why:   the wind would turn at another time than in the old program.
    /// ELI18: The test mixes two weather hours. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void InterpolateHour_RecordedFrames_GivesTheRecordedHour(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/interpolateHour"))
        {
            var a = Codec.Bind<WeatherHour>(f.Args[0]);
            var b = Codec.Bind<WeatherHour>(f.Args[1]);

            // Act
            WeatherHour w = WeatherInterp.InterpolateHour(a, b, Number(f.Args[2]));

            // Assert
            Exact.Same(f.Result, w, f.ToString());
        }
    }

    /// What:  the plume column of each recorded fire power.
    /// Why:   the smoke and the embers would rise to another height.
    /// ELI18: The test computes how high the smoke goes. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void PlumeColumn_RecordedFrames_GivesTheRecordedPlume(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/plumeColumn"))
        {
            var p = Codec.Bind<BackgroundProfile>(f.Args[0]);

            // Act
            PlumeResult pl = Plume.PlumeColumn(p, Number(f.Args[1]), Number(f.Args[2]), Number(f.Args[3]), Number(f.Args[4]), Number(f.Args[5]));

            // Assert
            Exact.Same(f.Result, pl, f.ToString());
        }
    }

    /// What:  the wind at the ground faces on every recorded frame.
    /// Why:   air would go through the ground without any error.
    /// ELI18: The test sets the wind at the ground. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void SetGroundW_RecordedFrames_GivesTheRecordedFaces(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/setGroundW"))
        {
            float[] u = Copy(f.Args[1]), v = Copy(f.Args[2]), w = Copy(f.Args[3]);

            // Act
            MassConsistent.SetGroundW(g, u, v, w);

            // Assert
            Exact.Same(f.ArgsAfter[3], w, f.ToString());
        }
    }

    /// What:  the wind at the cell centres on every recorded frame.
    /// Why:   the fire would read the wind half a cell away.
    /// ELI18: The test moves the wind to the middle of each box. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void FacesToCentres_RecordedFrames_GivesTheRecordedCentres(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/facesToCentres"))
        {
            float[] u = Copy(f.Args[1]), v = Copy(f.Args[2]), w = Copy(f.Args[3]);
            float[] uc = Copy(f.Args[4]), vc = Copy(f.Args[5]), wc = Copy(f.Args[6]);

            // Act
            MassConsistent.FacesToCentres(g, u, v, w, uc, vc, wc);

            // Assert
            Exact.Same(f.ArgsAfter[4], uc, $"{f} uc");
            Exact.Same(f.ArgsAfter[5], vc, $"{f} vc");
            Exact.Same(f.ArgsAfter[6], wc, $"{f} wc");
        }
    }
}
