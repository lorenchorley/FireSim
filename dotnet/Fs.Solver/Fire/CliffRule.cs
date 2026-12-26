// The cliff rule of studies/cliff-effect/SPEC-FOR-CSHARP.md (decision D46). Not in the TypeScript.
// A wall cell stops being a wall when trees are known to cover it and it is steep, but not as steep as a cliff.
// The scenario builder calls OpenWalls once, after the canopy is loaded and before the fuel map is made. Not called = the walls of the TypeScript.
namespace Fs.Solver.Fire;

using Fs.Solver.Terrain;
using Terrain = Fs.Solver.Core.Terrain;

/// <summary>
/// When a wall opens. Single precision, because the terrain and the canopy are stored that way (0.7 is less in 32 bits than in 64).
/// The values were chosen before any fire was measured (EVIDENCE-METHOD.md, section 3) and are not fitted.
/// </summary>
public sealed class CliffOpeningParams
{
    /// <summary>Least share of the cell under trees of 2 m or more.</summary>
    public float MinCover { get; set; } = 0.7f;
    /// <summary>Steepest cell that opens (degrees).</summary>
    public float MaxSlopeDeg { get; set; } = 60f;
    /// <summary>The share of 10 m sub-cells over 60 degrees must be less than this.</summary>
    public float MaxCliffFraction { get; set; } = 0.3f;
}

public sealed class OpenedWalls
{
    /// <summary>The terrain with ordinary ground in the opened cells. The same object as the input when nothing opened.</summary>
    public required Terrain Terrain { get; init; }
    /// <summary>1 where a wall was opened.</summary>
    public required byte[] Opened { get; init; }
    public required int Count { get; init; }
}

public static class CliffRule
{
    static readonly double s_wallSlopeDeg = Analysis.DefaultLandformThresholds.CliffSlopeDeg;

    /// <summary>Whether a cell is a wall today: slope of the cell, share of its 10 m sub-cells over 60 degrees, 90th percentile of their slopes.</summary>
    public static bool WallToday(float slopeDeg, float cliffFraction, float slopeP90Deg) =>
        slopeDeg > s_wallSlopeDeg || cliffFraction >= TerrainFeatureParams.Cliff.MinFraction || slopeP90Deg >= TerrainFeatureParams.Cliff.P90SlopeDeg;

    /// <summary>Whether that wall opens. A cover that is not a number, or that is not valid here, keeps the wall.</summary>
    public static bool Opens(float slopeDeg, float cliffFraction, float slopeP90Deg, bool coverValid, float cover, CliffOpeningParams? p = null)
    {
        p ??= new CliffOpeningParams();
        return coverValid && cover >= p.MinCover && slopeDeg <= p.MaxSlopeDeg && cliffFraction < p.MaxCliffFraction && WallToday(slopeDeg, cliffFraction, slopeP90Deg);
    }

    /// <summary>
    /// The terrain in which the cells of the rule are ordinary ground: no cliff share, no steep percentile, and the landform that the cell has
    /// when nothing is called a cliff. Heights and slopes stay. Without canopy data, or without the slopes inside the cells, no wall opens.
    /// </summary>
    /// <param name="terrain">fire-grid terrain; not changed</param>
    /// <param name="cover">canopy cover on the same grid, 0 to 1</param>
    /// <param name="valid">1 where the cover is known</param>
    /// <param name="hiRes">10 m heights, used when the terrain does not carry the slopes inside its cells</param>
    public static OpenedWalls OpenWalls(Terrain terrain, float[]? cover, byte[]? valid, TerrainHiRes? hiRes = null, CliffOpeningParams? p = null)
    {
        int n = terrain.Elevation.Length;
        var opened = new byte[n];
        float[]? p90 = terrain.SlopeP90Deg;
        float[]? share = terrain.CliffFraction;
        if ((p90 is null || share is null) && hiRes is not null)
        {
            var st = TerrainFeaturesExt.SubCellSlopeStats(terrain.Grid, hiRes);
            p90 ??= st.SlopeP90Deg;
            share ??= st.CliffFraction;
        }
        if (cover is null || valid is null || p90 is null || share is null) return new OpenedWalls { Terrain = terrain, Opened = opened, Count = 0 };
        if (cover.Length != n || valid.Length != n) throw new ArgumentException($"openWalls: the canopy has {cover.Length} cells, the terrain has {n}");
        p ??= new CliffOpeningParams();
        int count = 0;
        for (int k = 0; k < n; k++)
        {
            if (!Opens(terrain.SlopeDeg[k], share[k], p90[k], valid[k] == 1, cover[k], p)) continue;
            opened[k] = 1;
            count++;
        }
        if (count == 0) return new OpenedWalls { Terrain = terrain, Opened = opened, Count = 0 };

        // The landform of each cell when the cliff slope is out of reach.
        byte[] plain = Analysis.BuildTerrain(terrain.Grid, terrain.Elevation, terrain.Source, new BuildTerrainOptions { Thresholds = t => t.CliffSlopeDeg = 91 }).Landform;
        Terrain o = terrain.Copy();
        o.Landform = (byte[])terrain.Landform.Clone();
        // Present and zero, not absent: when they are absent the features are computed again from the 10 m heights.
        o.CliffFraction = (float[])share.Clone();
        o.SlopeP90Deg = (float[])p90.Clone();
        for (int k = 0; k < n; k++)
        {
            if (opened[k] == 0) continue;
            if (o.Landform[k] == (byte)Landform.Cliff) o.Landform[k] = plain[k];
            o.CliffFraction[k] = 0;
            o.SlopeP90Deg[k] = 0;
        }
        return new OpenedWalls { Terrain = o, Opened = opened, Count = count };
    }
}
