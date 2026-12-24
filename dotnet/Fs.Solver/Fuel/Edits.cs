// src/fuel/edits.ts: the fuel brush.
using System.Globalization;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

public static class Edits
{
    /// <summary>Cell indices whose centres lie inside a brush shape (circle: distance at most r; polygon: even-odd).</summary>
    public static int[] CellsInBrush(GridSpec grid, BrushShape shape)
    {
        var @out = new List<int>();
        int nx = grid.Nx, ny = grid.Ny;
        double h = grid.CellSize, x0 = grid.X0, y0 = grid.Y0;
        if (shape is BrushShape.Circle circle)
        {
            double r = Math.Max(0, circle.Radius);
            double i0 = Math.Max(0, Math.Ceiling((circle.X - r - x0) / h));
            double i1 = Math.Min(nx - 1, Math.Floor((circle.X + r - x0) / h));
            double j0 = Math.Max(0, Math.Ceiling((circle.Y - r - y0) / h));
            double j1 = Math.Min(ny - 1, Math.Floor((circle.Y + r - y0) / h));
            double r2 = r * r;
            for (double j = j0; j <= j1; j++)
            {
                double dy = y0 + j * h - circle.Y;
                for (double i = i0; i <= i1; i++)
                {
                    double dx = x0 + i * h - circle.X;
                    if (dx * dx + dy * dy <= r2) @out.Add(FsConv.ToInt32(j * nx + i));
                }
            }
            return @out.ToArray();
        }
        var pts = ((BrushShape.Polygon)shape).Points;
        if (pts == null || pts.Length < 3) return [];
        new ScanlineRasteriser().Rasterise([Flat(pts)], Polygon.CellCentreLattice(grid), (j, a, b) =>
        {
            for (int i = a; i <= b; i++) @out.Add(j * nx + i);
        });
        return @out.ToArray();
    }

    static double[] Flat((double X, double Y)[] pts)
    {
        var ring = new double[pts.Length * 2];
        for (int p = 0; p < pts.Length; p++)
        {
            ring[2 * p] = pts[p].X;
            ring[2 * p + 1] = pts[p].Y;
        }
        return ring;
    }

    /// <summary>True when a point (x, y) is inside the brush.</summary>
    public static bool BrushContains(BrushShape shape, double x, double y)
    {
        if (shape is BrushShape.Circle circle)
        {
            double dx = x - circle.X;
            double dy = y - circle.Y;
            return dx * dx + dy * dy <= circle.Radius * circle.Radius;
        }
        return Polygon.PointInRings(x, y, [Flat(((BrushShape.Polygon)shape).Points)]);
    }

    static FuelBuildContext ContextOf(FuelMapExt fuel, FuelMapExt @base, double t0)
    {
        FuelBuildContext? bc = fuel.BuildContext ?? @base.BuildContext;
        if (bc != null) return bc;
        // Maps from other producers: drought defaults (DF 7, KBDI 60) and the month of t0.
        int month = int.Parse(Physics.LocalDate(t0).AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture);
        return new FuelBuildContext { T0 = t0, DroughtFactor = 7, Kbdi = 60, Month = month };
    }

    static double FiniteOr0(double? v) => v is { } x && double.IsFinite(x) ? x : 0;

    /// <summary>
    /// Applies one fuel edit in place. <c>base</c> is the unedited map, <c>history</c> the base per-cell fire records.
    /// Both maps must be <see cref="FuelMapExt"/>. Returns the number of cells changed.
    /// </summary>
    public static int ApplyFuelEdit(FuelMap fuel, FuelEdit edit, FuelMap @base, FuelHistoryCompact history, double t0)
    {
        var f = (FuelMapExt)fuel;
        var b = (FuelMapExt)@base;
        int[] cells = CellsInBrush(f.Grid, edit.Shape);
        if (cells.Length == 0) return 0;
        FuelBuildContext bc = ContextOf(f, b, t0);
        FuelParams P = FuelParams.ResolveFuelParams(bc.Params);
        FuelArrays a = FuelMapExt.EnsureFuelArrays(f);
        if (f.CellContext == null && b.CellContext != null && b.CellContext.Length == f.Type.Length) f.CellContext = (byte[])b.CellContext.Clone();
        if (f.FaBlendW == null && b.FaBlendW != null) f.FaBlendW = (float[])b.FaBlendW.Clone();
        var env = new CellWriteEnv { P = P, T0 = t0, DroughtFactor = bc.DroughtFactor, Kbdi = bc.Kbdi, Month = bc.Month, State = Accumulation.MakeFuelState() };
        CellHistory hist = Accumulation.MakeCellHistory();

        FuelType? setType = edit.SetType is { } asked && (int)asked >= 0 && (int)asked < Core.FuelTypes.Count ? asked : null;
        double? tau = edit.SetTimeSinceFire is { } years && double.IsFinite(years) ? Math.Max(0, years) : null;
        if (tau != null && f.SyntheticBurnTime == null)
        {
            f.SyntheticBurnTime = new double[f.Type.Length];
            Array.Fill(f.SyntheticBurnTime, JsRules.NaN);
        }
        double dS = FiniteOr0(edit.SurfaceHazardDelta);
        double dNs = FiniteOr0(edit.NearSurfaceHazardDelta);
        double dEl = FiniteOr0(edit.ElevatedHazardDelta);
        double dB = FiniteOr0(edit.BarkHazardDelta);
        double? hEl = edit.ElevatedHeight is { } height && double.IsFinite(height) ? Math.Max(0, height) : null;
        double dM = FiniteOr0(edit.MoistureDelta);
        byte[] baseClass = b.FuelClass ?? b.Type;
        CellFuelParams? scratch = null;

        int changed = 0;
        for (int q = 0; q < cells.Length; q++)
        {
            int k = cells[q];
            int oldClass = a.FuelClass[k];
            int classId = oldClass;
            bool recompute = false;
            if (setType is { } type)
            {
                classId = Catalogue.GenericClassOf(type);
                recompute = true;
            }
            if (tau is { } t)
            {
                f.SyntheticBurnTime![k] = t0 - t * FuelParams.YearMs;
                recompute = true;
            }
            if (recompute)
            {
                FuelMapExt.CellHistoryFor(f, history, k, hist);
                // Still "inferred" only while the user has not set a type and the class is the inferred one.
                bool inferred = setType == null && f.CellContext != null && (f.CellContext[k] & FuelMapExt.CtxInferred) != 0 && classId == baseClass[k];
                FuelMapExt.WriteCell(f, k, classId, hist, env, inferred);
                if (classId != oldClass)
                {
                    double off = a.MoistureOffset[k] - FuelMapExt.ClassMoistureOffset(Catalogue.ResolveClass(oldClass), bc.Kbdi)
                        + FuelMapExt.ClassMoistureOffset(Catalogue.ResolveClass(classId), bc.Kbdi);
                    a.MoistureOffset[k] = (float)Units.Clamp(off, P.MoistureOffsetMin, P.MoistureOffsetMax);
                }
            }
            bool burnable = Catalogue.ResolveClass(classId).Family != FuelFamily.None;
            // Hazard and height edits do nothing on non-fuel cells: such cells are not "changed".
            bool fuelEdit = burnable && (dS != 0 || dNs != 0 || dEl != 0 || dB != 0 || hEl != null);
            if (!recompute && !fuelEdit && dM == 0) continue;
            if (fuelEdit)
            {
                // A NaN hazard means "the type's steady-state row": the delta starts from that effective value.
                if ((dS != 0 && !float.IsFinite(f.SurfaceHazard[k])) || (dNs != 0 && !float.IsFinite(f.NearSurfaceHazard[k]))
                    || (dEl != 0 && !float.IsFinite(f.ElevatedHazard[k])) || (dB != 0 && !float.IsFinite(f.BarkHazard[k])))
                {
                    scratch ??= FuelMapExt.MakeCellFuelParams();
                    CellFuelParams eff = FuelMapExt.FuelParamsInto(f, k, scratch);
                    if (!float.IsFinite(f.SurfaceHazard[k])) f.SurfaceHazard[k] = (float)eff.FhsS;
                    if (!float.IsFinite(f.NearSurfaceHazard[k])) f.NearSurfaceHazard[k] = (float)eff.FhsNs;
                    if (!float.IsFinite(f.ElevatedHazard[k])) f.ElevatedHazard[k] = (float)eff.FhsEl;
                    if (!float.IsFinite(f.BarkHazard[k])) f.BarkHazard[k] = (float)eff.BarkHazard;
                }
                if (dS != 0)
                {
                    double v = Units.Clamp(f.SurfaceHazard[k] + dS, 0, 4);
                    f.SurfaceHazard[k] = (float)v;
                    f.SurfaceLoad[k] = (float)Hazard.LoadFromFhs(HazardLayer.Surface, v);
                }
                if (dNs != 0)
                {
                    double v = Units.Clamp(f.NearSurfaceHazard[k] + dNs, 0, 4);
                    f.NearSurfaceHazard[k] = (float)v;
                    f.NearSurfaceLoad[k] = (float)Hazard.LoadFromFhs(HazardLayer.NearSurface, v);
                }
                if (dEl != 0)
                {
                    double v = Units.Clamp(f.ElevatedHazard[k] + dEl, 0, 4);
                    f.ElevatedHazard[k] = (float)v;
                    f.ElevatedLoad[k] = (float)Hazard.LoadFromFhs(HazardLayer.Elevated, v);
                }
                if (dB != 0)
                {
                    double v = Units.Clamp(f.BarkHazard[k] + dB, 0, 4);
                    f.BarkHazard[k] = (float)v;
                    f.BarkLoad[k] = (float)Hazard.LoadFromFhs(HazardLayer.Bark, v);
                }
                if (dS != 0 || dB != 0)
                {
                    bool heavy = f.SurfaceHazard[k] >= P.HeavyFuelFhsS || f.BarkHazard[k] >= P.HeavyFuelBarkHazard;
                    a.Flags[k] = (ushort)(heavy ? a.Flags[k] | (int)FuelFlag.HeavyFuel : a.Flags[k] & ~(int)FuelFlag.HeavyFuel);
                }
                if (hEl is { } tall) f.ElevatedHeight[k] = (float)tall;
            }
            if (dM != 0) a.MoistureOffset[k] = (float)Units.Clamp(a.MoistureOffset[k] + dM, P.MoistureOffsetMin, P.MoistureOffsetMax);
            a.Flags[k] = (ushort)(a.Flags[k] | (int)FuelFlag.UserEdited);
            changed++; // cells the edit applies to
        }
        return changed;
    }
}
