// src/explain/statics.ts: the caches of the insight engine that depend only on the terrain, the features and the fuel.
using Fs.Solver.Terrain;

namespace Fs.Explain;

/// <summary>One connected gully (trench) segment of <c>features.gullyBase</c> (spec §7.6, §10.1).</summary>
public sealed class GullySegment
{
    /// <summary>Lowest cell (features.gullyBase).</summary>
    public required int Base { get; set; }
    public required double ZBase { get; set; }
    public required double ZTop { get; set; }
    /// <summary>Segment cells (trench ≥ minTrench).</summary>
    public required int[] Cells { get; set; }
    /// <summary>Cells with z ≤ z_base + (z_top − z_base)/3.</summary>
    public required int[] LowerThird { get; set; }
    /// <summary>Steep, deep drainage cells: axial slope ≥ 20°, TPI_small ≤ −10 m, trench ≥ 0.3.</summary>
    public required int[] Steep { get; set; }
    public required double AxialMax { get; set; }
    /// <summary>Up-gully azimuth at the base (deg).</summary>
    public required double UpAzimuth { get; set; }
}

public static class Statics
{
    /// <summary>Two-pass chamfer (1, √2) distance transform from source cells, with nearest-source propagation.</summary>
    public static void DistanceTransform(GridSpec g, byte[] isSource, float[] dist, int[] nearest)
    {
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        double d2 = Math.Sqrt(2) * h;
        for (int k = 0; k < nx * ny; k++)
        {
            if (isSource[k] != 0)
            {
                dist[k] = 0;
                nearest[k] = k;
            }
            else
            {
                dist[k] = float.PositiveInfinity;
                nearest[k] = -1;
            }
        }
        void Relax(int k, int q, double w)
        {
            double c = dist[q] + w;
            if (c < dist[k])
            {
                dist[k] = (float)c;
                nearest[k] = nearest[q];
            }
        }
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                if (i > 0) Relax(k, k - 1, h);
                if (j > 0)
                {
                    Relax(k, k - nx, h);
                    if (i > 0) Relax(k, k - nx - 1, d2);
                    if (i < nx - 1) Relax(k, k - nx + 1, d2);
                }
            }
        }
        for (int j = ny - 1; j >= 0; j--)
        {
            for (int i = nx - 1; i >= 0; i--)
            {
                int k = j * nx + i;
                if (i < nx - 1) Relax(k, k + 1, h);
                if (j < ny - 1)
                {
                    Relax(k, k + nx, h);
                    if (i < nx - 1) Relax(k, k + nx + 1, d2);
                    if (i > 0) Relax(k, k + nx - 1, d2);
                }
            }
        }
    }

    /// <summary>Is the site east (lee) of the Great Dividing Range? Demo flag within 20 km of a demo centre, else the divide line.</summary>
    public static bool LeeOfDivide(double lat, double lon)
    {
        foreach (var s in Params.DemoSiteCentres)
        {
            double dy = (s.Lat - lat) * 111.2;
            double dx = (s.Lon - lon) * 111.2 * FsMath.Cos(lat * Math.PI / 180);
            if (FsMath.Hypot(dx, dy) < 20 && Params.LeeOfDivide.TryGetValue(s.Id, out bool lee)) return lee;
        }
        var l = Params.DivideLine;
        if (lat >= l[0].Lat) return lon > l[0].Lon;
        for (int a = 0; a + 1 < l.Length; a++)
        {
            var (la0, lo0) = l[a];
            var (la1, lo1) = l[a + 1];
            if (lat <= la0 && lat >= la1)
            {
                double t = (lat - la0) / (la1 - la0);
                return lon > lo0 + t * (lo1 - lo0);
            }
        }
        return lon > l[^1].Lon;
    }
}

public sealed class StaticMaps
{
    public readonly Terrain Terrain;
    public readonly TerrainDerived Derived;
    public readonly FuelMap Fuel;
    public readonly TerrainFeatures Features;
    public readonly GridSpec Grid;
    public readonly Tiles Tiles;
    public readonly int[] RidgeCells;
    /// <summary>Highest ridge cell of each 500 m tile (−1 where none).</summary>
    public readonly int[] RidgeRepOfTile;
    public readonly int[] RidgeReps;
    public readonly int[] SaddleCells;
    /// <summary>Valley-floor samples (≤ 6 lowest per tile) with localRelief ≥ 150 m.</summary>
    public readonly int[] ValleyFloorCells;
    public readonly GullySegment[] Gullies;
    public readonly int[] NarrowValleyCells;
    /// <summary>Distance (m) to the nearest ridge cell and its index.</summary>
    public readonly float[] RidgeDist;
    public readonly int[] RidgeNearest;
    /// <summary>Distance (m) to the nearest narrow-valley floor cell (S43).</summary>
    public readonly float[] NarrowDist;
    public readonly int[] NarrowNearest;
    /// <summary>Distance (m) to the nearest recently burnt cell and its index; refreshed with the fuel.</summary>
    public readonly float[] RecentDist;
    public readonly int[] RecentNearest;
    public int[] WetGullyCells;
    public int[] BreakCells;
    /// <summary>Slope cells for the mountain-wave lee/windward medians.</summary>
    public readonly int[] RidgeSlopeCells;
    /// <summary>Upslope azimuth (aspect + 180°, deg) per cell, NaN on flat cells.</summary>
    public readonly float[] UpslopeAz;
    /// <summary>Aspect octant (0 = N … 7 = NW) of cells with slope ≥ 10°, 255 elsewhere.</summary>
    public readonly byte[] AspectOctant;
    /// <summary>Up to 4 lowest saddle cells per tile.</summary>
    public readonly int[] SaddleReps;
    /// <summary>Lee of the Great Dividing Range (foehn note).</summary>
    public readonly bool LeeOfDivide;
    /// <summary>Domain relief (m).</summary>
    public readonly double Relief;
    readonly Dictionary<int, int[]> floorCache = [];
    /// <summary>Cached gully widths (m) for the narrow-gully note; NaN = not computed.</summary>
    public readonly float[] GullyWidth;
    readonly int[] crestOf;
    readonly float[] crestNormalTo;
    readonly float[] crestNormalV;

    public StaticMaps(Terrain terrain, TerrainDerived derived, FuelMap fuel, TerrainFeatures features)
    {
        Terrain = terrain;
        Derived = derived;
        Fuel = fuel;
        Features = features;
        GridSpec g = Grid = terrain.Grid;
        int n = g.Nx * g.Ny;
        Tiles tiles = Tiles = new Tiles(g, Params.Engine.TileM);
        float[] z = terrain.Elevation;
        Relief = terrain.MaxElevation - terrain.MinElevation;
        LeeOfDivide = Explain.Statics.LeeOfDivide(g.Origin.Lat, g.Origin.Lon);

        // Ridge / saddle lists, ridge representatives.
        var ridge = new List<int>();
        var saddle = new List<int>();
        var narrow = new List<int>();
        RidgeRepOfTile = new int[tiles.Count];
        Array.Fill(RidgeRepOfTile, -1);
        for (int k = 0; k < n; k++)
        {
            if (features.Ridge[k] != 0)
            {
                ridge.Add(k);
                int t = tiles.OfCell(k);
                int r = RidgeRepOfTile[t];
                if (r < 0 || z[k] > z[r]) RidgeRepOfTile[t] = k;
            }
            if (features.Saddle[k] != 0) saddle.Add(k);
            if (features.NarrowValley[k] != 0) narrow.Add(k);
        }
        RidgeCells = [.. ridge];
        SaddleCells = [.. saddle];
        int ByHeight(int a, int b) => z[a] < z[b] ? -1 : z[a] > z[b] ? 1 : a - b;
        {
            var byTile = new SortedDictionary<int, List<int>>();
            foreach (int k in saddle)
            {
                int t = tiles.OfCell(k);
                if (!byTile.TryGetValue(t, out var l)) byTile[t] = l = [];
                l.Add(k);
            }
            var reps = new List<int>();
            foreach (var l in byTile.Values)
            {
                l.Sort(ByHeight);
                for (int a = 0; a < Math.Min(4, l.Count); a++) reps.Add(l[a]);
            }
            SaddleReps = [.. reps];
        }
        UpslopeAz = new float[n];
        AspectOctant = new byte[n];
        Array.Fill(AspectOctant, (byte)255);
        for (int k = 0; k < n; k++)
        {
            double a = terrain.AspectDeg[k];
            UpslopeAz[k] = double.IsFinite(a) ? (float)((a + 180) % 360) : float.NaN;
            if (double.IsFinite(a) && terrain.SlopeDeg[k] >= Params.AspectDry.MinSlopeDeg) AspectOctant[k] = FsConv.ToUint8(FsConv.Round((a % 360 + 360) % 360 / 45) % 8);
        }
        crestNormalTo = new float[n];
        Array.Fill(crestNormalTo, float.NaN);
        crestNormalV = new float[n];
        Array.Fill(crestNormalV, float.NaN);
        NarrowValleyCells = [.. narrow];
        var repsOfTiles = new List<int>();
        foreach (int k in RidgeRepOfTile)
        {
            if (k >= 0) repsOfTiles.Add(k);
        }
        RidgeReps = [.. repsOfTiles];

        // Distance transforms.
        var src = new byte[n];
        RidgeDist = new float[n];
        RidgeNearest = new int[n];
        foreach (int k in ridge) src[k] = 1;
        Explain.Statics.DistanceTransform(g, src, RidgeDist, RidgeNearest);
        Array.Clear(src);
        foreach (int k in narrow) src[k] = 1;
        NarrowDist = new float[n];
        NarrowNearest = new int[n];
        Explain.Statics.DistanceTransform(g, src, NarrowDist, NarrowNearest);
        RecentDist = new float[n];
        RecentNearest = new int[n];

        // Valley floors (for valley-channelling): lowest ≤ 6 per tile with relief ≥ 150 m.
        var perTile = new SortedDictionary<int, List<int>>();
        for (int k = 0; k < n; k++)
        {
            bool isFloor = terrain.Landform[k] == (byte)Landform.ValleyFloor || derived.HeightAboveValley[k] <= Params.Valley.FloorHavM;
            if (!isFloor || !(derived.LocalRelief[k] >= Params.Valley.MinReliefM)) continue;
            int t = tiles.OfCell(k);
            if (!perTile.TryGetValue(t, out var l)) perTile[t] = l = [];
            l.Add(k);
        }
        var floors = new List<int>();
        foreach (var l in perTile.Values)
        {
            l.Sort(ByHeight);
            for (int a = 0; a < Math.Min(6, l.Count); a++) floors.Add(l[a]);
        }
        ValleyFloorCells = [.. floors];

        Gullies = BuildGullies();

        // Ridge-slope sample for mountain waves.
        var rs = new List<int>();
        for (int k = 0; k < n; k += 3)
        {
            if (features.Ridge[k] == 0 && terrain.SlopeDeg[k] >= 10 && RidgeDist[k] <= 500 && float.IsFinite(terrain.AspectDeg[k])) rs.Add(k);
        }
        RidgeSlopeCells = [.. rs];
        GullyWidth = new float[n];
        Array.Fill(GullyWidth, float.NaN);
        crestOf = new int[n];
        Array.Fill(crestOf, -2);

        WetGullyCells = [];
        BreakCells = [];
        RefreshFuel();
    }

    GullySegment[] BuildGullies()
    {
        float[] z = Terrain.Elevation;
        int n = z.Length;
        var bySeg = new SortedDictionary<int, List<int>>();
        for (int k = 0; k < n; k++)
        {
            int b = Features.GullyBase[k];
            if (b < 0 || !(Features.Trench[k] >= Params.Gully.MinTrench)) continue;
            if (!bySeg.TryGetValue(b, out var l)) bySeg[b] = l = [];
            l.Add(k);
        }
        var result = new List<GullySegment>();
        foreach (var (b, cells) in bySeg)
        {
            double zTop = double.NegativeInfinity;
            foreach (int k in cells)
            {
                if (z[k] > zTop) zTop = z[k];
            }
            double zBase = z[b];
            double lim = zBase + (zTop - zBase) / 3;
            var lower = new List<int>();
            var steep = new List<int>();
            double axialMax = 0;
            double sx = 0;
            double sy = 0;
            foreach (int k in cells)
            {
                if (z[k] <= lim)
                {
                    lower.Add(k);
                    double axLow = Features.GullyAxis[k];
                    if (double.IsFinite(axLow))
                    {
                        sx += FsMath.Sin(axLow * Math.PI / 180);
                        sy += FsMath.Cos(axLow * Math.PI / 180);
                    }
                }
                double ax = Features.GullyAxis[k];
                if (Features.Drainage[k] == 0 || !double.IsFinite(ax)) continue;
                double axial = Analysis.DirectionalSlopeDeg(Terrain, k, ax);
                if (axial >= Params.Gully.MinAxialSlopeDeg && Derived.TpiSmall[k] <= Params.Gully.MaxTpiSmall)
                {
                    steep.Add(k);
                    if (axial > axialMax) axialMax = axial;
                }
            }
            if (steep.Count < Params.Gully.MinSteepCells) continue;
            double up = sx * sx + sy * sy > 1e-6 ? (FsMath.Atan2(sx, sy) * 180 / Math.PI + 360) % 360 : double.NaN;
            result.Add(new GullySegment
            {
                Base = b,
                ZBase = zBase,
                ZTop = zTop,
                Cells = [.. cells],
                LowerThird = [.. lower],
                Steep = [.. steep],
                AxialMax = axialMax,
                UpAzimuth = up,
            });
        }
        return [.. result];
    }

    /// <summary>Recompute the fuel-dependent caches (recent burns, wet gullies, fuel breaks); call after fuel edits.</summary>
    public void RefreshFuel()
    {
        GridSpec grid = Grid;
        int n = grid.Nx * grid.Ny;
        var src = new byte[n];
        float[] tsf = Fuel.TimeSinceFire;
        for (int k = 0; k < n; k++)
        {
            double v = tsf[k];
            if (!double.IsNaN(v) && v <= Params.RecentBurn.MaxYears && !Deps.IsNonFuel(Fuel.Type[k])) src[k] = 1;
        }
        Explain.Statics.DistanceTransform(grid, src, RecentDist, RecentNearest);
        var wet = new List<int>();
        var brk = new List<int>();
        ushort[]? flags = Fuel.Flags;
        float[]? bw = Fuel.BreakWidth;
        for (int k = 0; k < n; k++)
        {
            var t = (FuelType)Fuel.Type[k];
            bool wetType = t == FuelType.WetForest || t == FuelType.Rainforest || (flags != null && (flags[k] & (int)FuelFlag.WetGullyMinority) != 0);
            if (wetType)
            {
                var lf = (Landform)Terrain.Landform[k];
                bool gullyish = Features.Drainage[k] == 1 || lf == Landform.Gully || lf == Landform.ValleyFloor || Derived.TpiSmall[k] <= Params.MoistGully.MaxTpiSmall;
                if (gullyish) wet.Add(k);
            }
            if (bw != null && bw[k] > 0) brk.Add(k);
        }
        WetGullyCells = [.. wet];
        BreakCells = [.. brk];
    }

    /// <summary>Valley-floor cells (height above valley ≤ 20 m) within 1 km of tile t's centre, ≤ 40 samples (cached).</summary>
    public int[] FloorCellsNearTile(int t)
    {
        if (floorCache.TryGetValue(t, out var r)) return r;
        GridSpec g = Grid;
        double cpt = Tiles.CellsPerTile;
        double ci = (Tiles.Tx(t) + 0.5) * cpt;
        double cj = (Tiles.Ty(t) + 0.5) * cpt;
        double rc = Params.ThermalBelt.FloorRadiusM / g.CellSize;
        float[] hav = Derived.HeightAboveValley;
        var cand = new List<int>();
        int i0 = FsConv.ToInt32(Math.Max(0, Math.Floor(ci - rc)));
        int i1 = FsConv.ToInt32(Math.Min(g.Nx - 1, Math.Ceiling(ci + rc)));
        int j0 = FsConv.ToInt32(Math.Max(0, Math.Floor(cj - rc)));
        int j1 = FsConv.ToInt32(Math.Min(g.Ny - 1, Math.Ceiling(cj + rc)));
        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                if ((i - ci) * (i - ci) + (j - cj) * (j - cj) > rc * rc) continue;
                int k = j * g.Nx + i;
                if (hav[k] <= Params.ThermalBelt.FloorHavM) cand.Add(k);
            }
        }
        int step = Math.Max(1, (cand.Count + 39) / 40);
        var pick = new List<int>();
        for (int a = 0; a < cand.Count; a += step) pick.Add(cand[a]);
        r = [.. pick];
        floorCache[t] = r;
        return r;
    }

    /// <summary>The crest cell of ridge cell r: steepest 8-neighbour ascent (≤ 300 m). Cached.</summary>
    public int CrestCell(int r)
    {
        int c = crestOf[r];
        if (c != -2) return c;
        GridSpec g = Grid;
        float[] z = Terrain.Elevation;
        int k = r;
        double steps = Math.Ceiling(300 / g.CellSize);
        for (int s = 0; s < steps; s++)
        {
            int j = k / g.Nx;
            int i = k - j * g.Nx;
            int best = k;
            for (int dj = -1; dj <= 1; dj++)
            {
                for (int di = -1; di <= 1; di++)
                {
                    int ii = i + di;
                    int jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= g.Nx || jj >= g.Ny) continue;
                    int q = jj * g.Nx + ii;
                    if (z[q] > z[best] + 1e-3) best = q;
                }
            }
            if (best == k) break;
            k = best;
        }
        crestOf[r] = k;
        return k;
    }

    /// <summary>Crest-normal of ridge cell r for a wind blowing towards <paramref name="windTo"/>; NaN when none.</summary>
    public double CrestNormal(int r, double windTo)
    {
        if (double.IsNaN(windTo)) return double.NaN;
        // Evaluated at the centre of the 2° windTo bin, so the cached value depends only on the bin (rewind determinism).
        double bin = FsConv.Round((windTo % 360 + 360) % 360 / 2) % 180;
        if (crestNormalTo[r] == bin) return crestNormalV[r];
        double to = bin * 2;
        // Non-ridge cells only; where the ridge mask is wider than 90 m, every sloping cell on the windTo side.
        double a = MeanAspect(r, to, true);
        if (double.IsNaN(a)) a = MeanAspect(r, to, false);
        crestNormalTo[r] = (float)bin;
        crestNormalV[r] = (float)a;
        return a;
    }

    double MeanAspect(int r, double windTo, bool nonRidgeOnly)
    {
        GridSpec g = Grid;
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        int rc = FsConv.ToInt32(Math.Max(1, FsConv.Round(Params.RidgeCrest.NormalRadiusM / h)));
        int jr = r / nx;
        int ir = r - jr * nx;
        double wx = FsMath.Sin(windTo * Math.PI / 180);
        double wy = FsMath.Cos(windTo * Math.PI / 180);
        double sx = 0;
        double sy = 0;
        double n = 0;
        for (int dj = -rc; dj <= rc; dj++)
        {
            int j = jr + dj;
            if (j < 0 || j >= ny) continue;
            for (int di = -rc; di <= rc; di++)
            {
                int i = ir + di;
                if (i < 0 || i >= nx || di * di + dj * dj > rc * rc) continue;
                if (di * wx + dj * wy <= 0) continue; // windTo side only
                int k = j * nx + i;
                if (nonRidgeOnly && Features.Ridge[k] != 0) continue;
                double a = Terrain.AspectDeg[k];
                if (!double.IsFinite(a)) continue;
                sx += FsMath.Sin(a * Math.PI / 180);
                sy += FsMath.Cos(a * Math.PI / 180);
                n++;
            }
        }
        if (n == 0 || sx * sx + sy * sy < 1e-6 * n * n) return double.NaN;
        return (FsMath.Atan2(sx, sy) * 180 / Math.PI + 360) % 360;
    }

    /// <summary>Width (m) of the trench at drainage cell k, between the wall crests on both sides up to 300 m. Cached.</summary>
    public double TrenchWidth(int k)
    {
        double c = GullyWidth[k];
        if (!double.IsNaN(c)) return c;
        double ax = Features.GullyAxis[k];
        if (!double.IsFinite(ax))
        {
            GullyWidth[k] = float.PositiveInfinity;
            return double.PositiveInfinity;
        }
        GridSpec g = Grid;
        float[] z = Terrain.Elevation;
        int j0 = k / g.Nx;
        int i0 = k - j0 * g.Nx;
        double maxSteps = Math.Ceiling(Params.General.NarrowGullySearchM / g.CellSize);
        double width = 0;
        ReadOnlySpan<int> sides = [90, -90];
        foreach (int side in sides)
        {
            double r = (ax + side) * Math.PI / 180;
            double ux = FsMath.Sin(r);
            double uy = FsMath.Cos(r);
            double zPrev = z[k];
            double d = maxSteps * g.CellSize;
            for (int s = 1; s <= maxSteps; s++)
            {
                double i = FsConv.Round(i0 + ux * s);
                double j = FsConv.Round(j0 + uy * s);
                if (i < 0 || j < 0 || i >= g.Nx || j >= g.Ny)
                {
                    d = s * g.CellSize;
                    break;
                }
                double zz = z[FsConv.ToInt32(j * g.Nx + i)];
                // The wall top: where the rise per step drops below tan 5° (flattened) or the terrain falls.
                if (zz - zPrev < 0.0875 * g.CellSize)
                {
                    d = (s - 1) * g.CellSize;
                    break;
                }
                zPrev = zz;
            }
            width += d;
        }
        GullyWidth[k] = (float)width;
        return width;
    }
}
