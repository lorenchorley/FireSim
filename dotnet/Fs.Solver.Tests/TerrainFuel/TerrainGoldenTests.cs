// Terrain, terrain features, hillshade and terrain sunlight against the TypeScript in Node 22 (terrain.json.gz):
// small synthetic terrains with holes, flats, cliffs and single rows that no recording reaches.
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Golden;
using Node = System.Collections.Generic.OrderedDictionary<string, object?>;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class TerrainGoldenTests
{
    static IEnumerable<Node> Cases => Maps(Load("terrain")["terrains"]);
    static IEnumerable<Node> FeatureCases => Cases.Where(c => c.ContainsKey("features"));
    static string Name(Node c) => S(c["name"]);

    static TerrainFeaturesExt Features(Terrain t) => TerrainFeaturesExt.ComputeTerrainFeatures(t, Analysis.TerrainDerived(t));

    /// <summary>
    /// What:  buildTerrain on synthetic terrains, with holes, flats and one row of cells.
    /// Why:   the recorded site has no hole and no degenerate grid, so these branches are not seen elsewhere.
    /// ELI18: C# builds odd terrains. All the arrays are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_SyntheticTerrains_GivesTheTypeScriptTerrain()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            var expected = c["terrain"];

            // Act
            Terrain terrain = BuildTerrain(c);

            // Assert
            Exact.Same(expected, terrain, Name(c));
        }
    }

    /// <summary>
    /// What:  terrainDerived on synthetic terrains.
    /// Why:   curvature and relative position of edges and flats decide the landforms there.
    /// ELI18: C# computes the extra terrain fields of odd terrains. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void TerrainDerived_SyntheticTerrains_GivesTheTypeScriptFields()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            // Act
            TerrainDerived derived = Analysis.TerrainDerived(terrain);

            // Assert
            Exact.Same(c["derived"], derived, Name(c));
        }
    }

    /// <summary>
    /// What:  computeTerrainFeatures on synthetic terrains: flats, a gorge, a saddle, a mesa.
    /// Why:   equal heights exercise the tie order of the flood and of the flow.
    /// ELI18: C# finds gullies and ridges on test shapes. They are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_SyntheticTerrains_GivesTheTypeScriptFeatures()
    {
        foreach (Node c in FeatureCases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            // Act
            TerrainFeaturesData data = Features(terrain).Data();

            // Assert
            Exact.Same(c["features"], data, Name(c));
        }
    }

    /// <summary>
    /// What:  the crest of cells for several wind directions, with a direction that changes the sector and NaN.
    /// Why:   the cache per wind sector gives a wrong crest if the sector is not reset.
    /// ELI18: C# looks upwind for hill tops with many winds. It finds the same tops as TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Crest_SeveralWindDirections_GivesTheTypeScriptCrests()
    {
        foreach (Node c in FeatureCases)
        {
            // Arrange
            TerrainFeaturesExt features = Features(BuildTerrain(c));
            int n = features.Ridge.Length;

            foreach (Node w in Maps(c["crest"]))
            {
                var found = new byte[n];
                double[] d = new double[n], zc = new double[n], rel = new double[n];
                var kc = new int[n];

                // Act
                for (int k = 0; k < n; k += 3)
                {
                    if (features.Crest(k, D(w["from"])) is not { } r) continue;
                    found[k] = 1;
                    d[k] = r.D;
                    zc[k] = r.ZCrest;
                    rel[k] = r.Relief;
                    kc[k] = r.KCrest;
                }
                CrestSectorMaps sector = features.CrestSector(D(w["from"]));

                // Assert
                string what = $"{Name(c)} wind {w["from"]}";
                Exact.Same(w["found"], found, what + " found");
                Exact.Same(w["d"], d, what + " d");
                Exact.Same(w["zCrest"], zc, what + " zCrest");
                Exact.Same(w["relief"], rel, what + " relief");
                Exact.Same(w["kCrest"], kc, what + " kCrest");
                Exact.Same(w["sector"], sector, what + " sector maps");
            }
        }
    }

    /// <summary>
    /// What:  depression filling, D8 receivers and flow accumulation.
    /// Why:   another order of equal cells moves the drainage lines and the gullies.
    /// ELI18: C# lets water run down the terrain. The water goes the same way as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void FlowAccumulation_SyntheticTerrains_GivesTheTypeScriptDrainage()
    {
        foreach (Node c in FeatureCases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);
            Node flow = Map(c["flow"]);

            // Act
            double[] filled = TerrainFeaturesExt.PriorityFloodFill(terrain.Grid, terrain.Elevation);
            int[] receiver = TerrainFeaturesExt.D8Receivers(terrain.Grid, filled);
            var (acc, order, mainDonor) = TerrainFeaturesExt.FlowAccumulation(terrain.Grid, receiver);

            // Assert
            Exact.Same(flow["filled"], filled, Name(c) + " filled");
            Exact.Same(flow["recv"], receiver, Name(c) + " receiver");
            Exact.Same(flow["acc"], acc, Name(c) + " area");
            Exact.Same(flow["order"], order, Name(c) + " order");
            Exact.Same(flow["mainDonor"], mainDonor, Name(c) + " main donor");
        }
    }

    /// <summary>
    /// What:  the point helpers of every cell: uphill azimuth, slope along a direction, curvature axes.
    /// Why:   the explanations and the wind shelter read them; a flat cell must give NaN.
    /// ELI18: C# answers small questions about one cell. The answers are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void PointHelpers_EveryCell_GivesTheTypeScriptValues()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain t = BuildTerrain(c);
            int n = t.Elevation.Length;
            double[] up = new double[n], directional = new double[n], max = new double[n], min = new double[n], across = new double[n], axis = new double[n], down = new double[n];
            Node p = Map(c["points"]);

            // Act
            for (int k = 0; k < n; k++)
            {
                up[k] = Analysis.UpslopeAzimuth(t, k);
                directional[k] = Analysis.DirectionalSlopeDeg(t, k, (k * 37) % 360);
                HessianInfo h = Analysis.HessianAt(t, k);
                max[k] = h.LambdaMax;
                min[k] = h.LambdaMin;
                across[k] = h.AcrossValleyAzimuth;
                axis[k] = Analysis.ValleyAxisAzimuth(t, k);
                down[k] = Analysis.DownValleyAzimuth(t, k);
            }

            // Assert
            Exact.Same(p["upslope"], up, Name(c) + " upslope");
            Exact.Same(p["directional"], directional, Name(c) + " directional");
            Exact.Same(p["lambdaMax"], max, Name(c) + " lambdaMax");
            Exact.Same(p["lambdaMin"], min, Name(c) + " lambdaMin");
            Exact.Same(p["across"], across, Name(c) + " across");
            Exact.Same(p["axis"], axis, Name(c) + " axis");
            Exact.Same(p["down"], down, Name(c) + " down");
        }
    }

    /// <summary>
    /// What:  windShelter for several directions and search distances.
    /// Why:   a sheltered cell gets less wind; a wrong sample moves the shelter.
    /// ELI18: C# finds how much a hill protects each cell from the wind. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void WindShelter_SeveralDirections_GivesTheTypeScriptAngles()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node s in Maps(c["shelter"]))
            {
                // Act
                float[] shelter = Analysis.WindShelter(terrain, D(s["from"]), D(s["max"]));

                // Assert
                Exact.Same(s["out"], shelter, $"{Name(c)} wind {s["from"]}");
            }
        }
    }

    /// <summary>
    /// What:  reliefStats, with its sorted slopes and reliefs.
    /// Why:   the site description shows these numbers.
    /// ELI18: C# sums up the terrain (highest, steepest and more). The numbers are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ReliefStats_SyntheticTerrains_GivesTheTypeScriptStatistics()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            // Act
            ReliefStats stats = Analysis.ReliefStats(terrain);

            // Assert
            Exact.Same(c["relief"], stats, Name(c));
        }
    }

    /// <summary>
    /// What:  the compass point and the aspect name of edge azimuths.
    /// Why:   a half sector must round the same way, or the text names the wrong side.
    /// ELI18: C# turns an angle into words like "north-east". The words are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void CompassPoint_EdgeAzimuths_GivesTheTypeScriptNames()
    {
        foreach (Node c in Maps(Load("terrain")["compass"]))
        {
            // Arrange
            double a = D(c["a"]);

            // Act
            string point = Analysis.CompassPoint(a);
            string aspect = Analysis.AspectName(a);

            // Assert
            Assert.AreEqual(S(c["point"]), point, $"azimuth {a}");
            Assert.AreEqual(S(c["aspect"]), aspect, $"azimuth {a}");
        }
    }

    static MultiHillshadeOptions LightOptions(Node o) => new()
    {
        Azimuths = o.GetValueOrDefault("azimuths") is { } a ? Doubles(a) : null,
        Elevation = o.GetValueOrDefault("elevation") is { } e ? D(e) : null,
        ZFactor = o.GetValueOrDefault("zFactor") is { } z ? D(z) : null,
        Weighting = o.GetValueOrDefault("weighting") is "equal" ? HillshadeWeighting.Equal : null,
    };

    /// <summary>
    /// What:  the single-light and the multi-light hillshade.
    /// Why:   the map shading comes from these two functions.
    /// ELI18: C# draws the light and shade of hills. The values are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Hillshade_SyntheticTerrains_GivesTheTypeScriptShading()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node h in Maps(c["hillshade"]))
            {
                // Act
                float[] shade = Hillshades.Hillshade(terrain, D(h["az"]), D(h["el"]), D(h["zf"]));

                // Assert
                Exact.Same(h["out"], shade, Name(c) + " single light");
            }
            foreach (Node m in Maps(c["multi"]))
            {
                var options = m["opts"] is Node o ? LightOptions(o) : null;

                // Act
                float[] shade = Hillshades.MultiHillshade(terrain, options);

                // Assert
                Exact.Same(m["out"], shade, Name(c) + " several lights");
            }
        }
    }

    /// <summary>
    /// What:  a sequence of castShadows calls on one terrain: near-equal sun positions, halves and more than 12 entries.
    /// Why:   the cache key is the position to 0.01 degree; another rounding or eviction returns another array.
    /// ELI18: C# keeps the last shadow maps. It gives the same map as TypeScript for each call.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void CastShadows_CallSequence_GivesTheTypeScriptShadows()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node s in Maps(c["shadows"]))
            {
                // Act
                float[] shadow = Solar.CastShadows(terrain, D(s["az"]), D(s["el"]));

                // Assert
                Exact.Same(s["out"], shadow, $"{Name(c)} sun {s["az"]}, {s["el"]}");
            }
        }
    }

    /// <summary>
    /// What:  the sky-view factor with 16, 5 and 8 directions.
    /// Why:   only 16 directions are recorded; other counts use other digital lines.
    /// ELI18: C# measures the visible sky in a few directions. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void SkyViewFactor_SeveralDirectionCounts_GivesTheTypeScriptFactors()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node s in Maps(c["svf"]))
            {
                // Act
                float[] svf = Solar.SkyViewFactor(terrain, I(s["dirs"]));

                // Assert
                Exact.Same(s["out"], svf, $"{Name(c)} {s["dirs"]} directions");
            }
        }
    }

    /// <summary>
    /// What:  insolation with cloud, a measured value, another place and a time that is not a number.
    /// Why:   the recorded runs use the clear sky only.
    /// ELI18: C# computes the sunlight with clouds and other inputs. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void Insolation_AllOptions_GivesTheTypeScriptIrradiance()
    {
        foreach (Node c in Cases)
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node s in Maps(c["insolation"]))
            {
                var options = s["opts"] == null ? null : Bind<InsolationOptions>(s["opts"]);

                // Act
                InsolationResult result = Solar.Insolation(terrain, D(s["time"]), options);

                // Assert
                Exact.Same(s["out"], result, $"{Name(c)} time {s["time"]}");
            }
        }
    }

    /// <summary>
    /// What:  the sunlight of a whole day, with polar day and polar night.
    /// Why:   the sum in float32 drifts if one step differs.
    /// ELI18: C# adds the sunlight over one day. The totals are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Solar")]
    public void DailyInsolation_DaysAndPolarCases_GivesTheTypeScriptEnergy()
    {
        foreach (Node c in Cases.Where(c => c.ContainsKey("daily")))
        {
            // Arrange
            Terrain terrain = BuildTerrain(c);

            foreach (Node s in Maps(c["daily"]))
            {
                var options = s["opts"] == null ? null : Bind<DailyInsolationOptions>(s["opts"]);

                // Act
                DailyInsolation day = Solar.DailyInsolation(terrain, D(s["time"]), options);

                // Assert
                Exact.Same(s["out"], day, $"{Name(c)} time {s["time"]}");
            }
        }
    }

    static (Terrain Terrain, TerrainHiRes Fine) HiRes(Node c)
    {
        Terrain t = Analysis.BuildTerrain(Grid(c["grid"]), Floats(c["elevation"]), "golden hires");
        return (t, new TerrainHiRes { Grid = Grid(c["fine"]), Elevation = Floats(c["fineElevation"]) });
    }

    /// <summary>
    /// What:  slopeAtScale from a finer elevation grid and from the fire grid.
    /// Why:   the recorded site gives no finer grid, so the averaging is not seen elsewhere.
    /// ELI18: C# measures the slope at a large scale from a fine map. It is the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void SlopeAtScale_WithFineGrid_GivesTheTypeScriptSlopes()
    {
        foreach (Node c in Maps(Load("terrain")["hires"]))
        {
            // Arrange
            var (terrain, fine) = HiRes(c);

            // Act
            float[] slope30 = TerrainFeaturesExt.SlopeAtScale(terrain, fine);
            float[] slope90 = TerrainFeaturesExt.SlopeAtScale(terrain, fine, 90);
            float[] coarse = TerrainFeaturesExt.SlopeAtScale(terrain);

            // Assert
            Exact.Same(c["slope30"], slope30, "30 m");
            Exact.Same(c["slope90"], slope90, "90 m");
            Exact.Same(c["slope30NoFine"], coarse, "without a fine grid");
        }
    }

    /// <summary>
    /// What:  the 90th percentile slope and the cliff fraction of each fire cell from the finer grid.
    /// Why:   the typed sort and the interpolation decide which cells are cliffs.
    /// ELI18: C# finds the steep parts inside each cell. The results are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void SubCellSlopeStats_FineGrid_GivesTheTypeScriptStatistics()
    {
        foreach (Node c in Maps(Load("terrain")["hires"]))
        {
            // Arrange
            var (terrain, fine) = HiRes(c);

            // Act
            var steep = TerrainFeaturesExt.SubCellSlopeStats(terrain.Grid, fine);
            var gentle = TerrainFeaturesExt.SubCellSlopeStats(terrain.Grid, fine, 20);

            // Assert
            Exact.Same(Map(c["stats"])["slopeP90Deg"], steep.SlopeP90Deg, "p90");
            Exact.Same(Map(c["stats"])["cliffFraction"], steep.CliffFraction, "cliff fraction");
            Exact.Same(Map(c["stats20"])["cliffFraction"], gentle.CliffFraction, "cliff fraction above 20 degrees");
        }
    }

    /// <summary>
    /// What:  the features computed with a finer grid.
    /// Why:   the cliff mask then comes from the sub-cell statistics.
    /// ELI18: C# uses the fine map to mark cliffs. The marks are the same as in TypeScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_WithFineGrid_GivesTheTypeScriptCliffs()
    {
        foreach (Node c in Maps(Load("terrain")["hires"]))
        {
            // Arrange
            var (terrain, fine) = HiRes(c);

            // Act
            TerrainFeaturesExt features = TerrainFeaturesExt.ComputeTerrainFeatures(terrain, Analysis.TerrainDerived(terrain), fine);

            // Assert
            Exact.Same(c["cliff"], features.Cliff, "cliff");
            Exact.Same(c["featureSlope30"], features.Slope30, "slope30");
        }
    }
}
