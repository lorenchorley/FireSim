// src/fuel/svtm.ts: the NSW vegetation map (SVTM) to fuel classes.
using System.Text;
using System.Text.Json;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class VegetationRaster
{
    public required byte[] ClassId { get; set; }
    public required byte[] MinorityWet { get; set; }
}

public static class Svtm
{
    public const string SvtmSource = "SVTM C2.0 via NSW DCCEEW (CC BY 4.0)";

    /// <summary>Trim, lower case, runs of white space to one space.</summary>
    static string Norm(string? s)
    {
        string t = JsRules.Trim(s ?? "").ToLowerInvariant();
        var b = new StringBuilder(t.Length);
        bool space = false;
        foreach (char c in t)
        {
            if (JsRules.IsSpace(c))
            {
                if (!space) b.Append(' ');
                space = true;
            }
            else
            {
                b.Append(c);
                space = false;
            }
        }
        return b.ToString();
    }

    /// <summary>Exact vegClass names (normalised) to class id. Class 31 takes every rainforest class.</summary>
    static readonly Dictionary<string, int> VegClassToId = BuildVegClasses();

    static Dictionary<string, int> BuildVegClasses()
    {
        var m = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (FuelClassInfo c in Catalogue.FuelClasses) if (c.Id >= 13 && c.Id <= 46) m[Norm(c.Name)] = c.Id;
        (string Name, int Id)[] extra =
        [
            ("Cool Temperate Rainforests", 31),
            ("Dry Rainforests", 31),
            ("Northern Warm Temperate Rainforests", 31),
            ("Southern Warm Temperate Rainforests", 31),
            ("Subtropical Rainforests", 31),
            ("Littoral Rainforests", 31),
            ("Montane Bogs and Fens", 35),
            ("Alpine Bogs and Fens", 35),
            ("Coastal Valley Grassy Woodlands", 41),
            ("Tableland Clay Grassy Woodlands", 41),
            ("Western Slopes Grassy Woodlands", 41),
            ("Coastal Floodplain Wetlands", 43),
        ];
        foreach (var (name, id) in extra) m[Norm(name)] = id;
        m.Remove(Norm("Rainforests"));
        m.Remove(Norm("Montane and Alpine Bogs and Fens"));
        return m;
    }

    /// <summary>vegForm fallback. Freshwater Wetlands depends on elevation and is handled in code.</summary>
    static readonly Dictionary<string, int> VegFormToId = new(StringComparer.Ordinal)
    {
        [Norm("Rainforests")] = 31,
        [Norm("Wet Sclerophyll Forests (Shrubby sub-formation)")] = (int)FuelType.WetForest,
        [Norm("Wet Sclerophyll Forests (Grassy sub-formation)")] = 47,
        [Norm("Dry Sclerophyll Forests (Shrubby sub-formation)")] = (int)FuelType.DryForestShrubby,
        [Norm("Dry Sclerophyll Forests (Shrub/grass sub-formation)")] = (int)FuelType.DryForestGrassy,
        [Norm("Grassy Woodlands")] = (int)FuelType.GrassyWoodland,
        [Norm("Grasslands")] = 46,
        [Norm("Heathlands")] = (int)FuelType.Heath,
        [Norm("Alpine Complex")] = 38,
        [Norm("Forested Wetlands")] = 43,
        [Norm("Saline Wetlands")] = 48,
    };

    static readonly string Freshwater = Norm("Freshwater Wetlands");
    static readonly string NotClassified = Norm("Not classified");

    /// <summary>Fuel class of an SVTM polygon; 255 = no class (infer). Never throws.</summary>
    public static int SvtmToClass(string vegForm, string vegClass, double elevationM)
    {
        string c = Norm(vegClass);
        if (c.Length > 0 && c != NotClassified && VegClassToId.TryGetValue(c, out int byClass)) return byClass;
        string f = Norm(vegForm);
        if (f.Length == 0 || f == NotClassified) return Catalogue.ClassInfer;
        if (VegFormToId.TryGetValue(f, out int id)) return id;
        if (f == Freshwater) return elevationM < FuelParams.Default.FreshwaterWetlandSplitM ? 34 : 35;
        if (f.StartsWith("semi-arid woodlands", StringComparison.Ordinal)) return 45;
        if (f.StartsWith("arid shrublands", StringComparison.Ordinal)) return (int)FuelType.Heath;
        return Catalogue.ClassInfer;
    }

    /// <summary>True when the class depends on the elevation (only the Freshwater Wetlands fallback).</summary>
    static bool ElevationDependent(string vegForm, string vegClass) => SvtmToClass(vegForm, vegClass, -1e4) != SvtmToClass(vegForm, vegClass, 1e4);

    /// <summary>SVTM GeoJSON to one record per polygon part; features without geometry are skipped.</summary>
    public static List<VegetationRecord> ParseVegetation(JsonElement geojson)
    {
        JsonElement feats = Json.Get(geojson, "features");
        var @out = new List<VegetationRecord>();
        if (feats.ValueKind != JsonValueKind.Array) return @out;
        foreach (JsonElement f in feats.EnumerateArray())
        {
            JsonElement g = Json.Get(f, "geometry");
            if (!Json.Truthy(g) || !Json.Truthy(Json.Get(g, "coordinates"))) continue;
            JsonElement p = Json.Get(f, "properties");
            JsonElement vegForm = Json.Get(p, "vegForm");
            JsonElement vegClass = Json.Get(p, "vegClass");
            string formation = JsRules.Trim(Json.IsNullish(vegForm) ? "Not classified" : vegForm.GetString()!);
            string className = JsRules.Trim(Json.IsNullish(vegClass) ? "" : vegClass.GetString()!);
            JsonElement pct = Json.Get(p, "PCTID");
            foreach (JsonElement poly in Json.Polygons(g))
            {
                // Without a usable outer ring the holes would be filled as polygons (even-odd), so skip.
                var rings = Json.Rings(poly);
                if (rings == null) continue;
                var rec = new VegetationRecord { Formation = formation, ClassName = className, Rings = rings };
                if (pct.ValueKind == JsonValueKind.Number) rec.PctId = pct.GetDouble();
                if (!ElevationDependent(formation, className))
                {
                    int id = SvtmToClass(formation, className, 0);
                    if (id != Catalogue.ClassInfer)
                    {
                        rec.FuelClass = id;
                        rec.FuelType = Catalogue.ResolveClass(id).Id;
                    }
                }
                @out.Add(rec);
            }
        }
        return @out;
    }

    /// <summary>Wetness rank of a class for mode ties: Rainforest, then WetForest, then others; 255 lowest.</summary>
    static int WetRank(int classId)
    {
        if (classId == Catalogue.ClassInfer) return -1;
        FuelType t = Catalogue.ResolveClass(classId).Id;
        return t == FuelType.Rainforest ? 2 : t == FuelType.WetForest ? 1 : 0;
    }

    static readonly int[] WetRanks = Enumerable.Range(0, 256).Select(WetRank).ToArray();

    /// <summary>
    /// Rasterises SVTM polygons onto the fire grid with 3x3 sub-points per cell. Later records overwrite earlier ones.
    /// </summary>
    public static VegetationRaster RasteriseVegetation(GridSpec grid, IReadOnlyList<VegetationRecord> recs, Terrain terrain)
    {
        const int S = 3;
        Lattice lat = Polygon.SubPointLattice(grid, S);
        var sub = new byte[lat.Nx * lat.Ny];
        Array.Fill(sub, (byte)Catalogue.ClassInfer);
        var proj = new LocalProjection(grid.Origin);
        var ras = new ScanlineRasteriser();
        GridSpec tg = terrain.Grid;
        float[] elev = terrain.Elevation;
        int snx = lat.Nx;
        foreach (VegetationRecord rec in recs)
        {
            double[][] rings = Polygon.ProjectRings(rec.Rings, proj, 4);
            if (rings.Length == 0) continue;
            string form = rec.Formation ?? "";
            string cls = rec.ClassName ?? "";
            if (ElevationDependent(form, cls))
            {
                // Two candidates split at one height.
                byte lo = (byte)SvtmToClass(form, cls, -1e4);
                byte hi = (byte)SvtmToClass(form, cls, 1e4);
                double zSplit = FuelParams.Default.FreshwaterWetlandSplitM;
                ras.Rasterise(rings, lat, (j, i0, i1) =>
                {
                    double y = lat.Y0 + j * lat.Step;
                    int row = j * snx;
                    for (int i = i0; i <= i1; i++) sub[row + i] = Grid.SampleBilinear(tg, elev, lat.X0 + i * lat.Step, y) < zSplit ? lo : hi;
                });
            }
            else
            {
                byte id = (byte)(rec.FuelClass ?? SvtmToClass(form, cls, 0));
                ras.Rasterise(rings, lat, (j, i0, i1) => Array.Fill(sub, id, j * snx + i0, i1 - i0 + 1));
            }
        }

        // Mode per cell over its sub-points.
        int nx = grid.Nx, ny = grid.Ny;
        var classId = new byte[nx * ny];
        var minorityWet = new byte[nx * ny];
        var counts = new byte[256];
        var seen = new byte[S * S];
        const int centreOff = (S - 1) >> 1;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int nSeen = 0;
                bool anyWet = false;
                for (int b = 0; b < S; b++)
                {
                    int row = (j * S + b) * snx + i * S;
                    for (int a = 0; a < S; a++)
                    {
                        int c = sub[row + a];
                        if (counts[c] == 0) seen[nSeen++] = (byte)c;
                        counts[c]++;
                        if (WetRanks[c] > 0) anyWet = true;
                    }
                }
                int centre = sub[(j * S + centreOff) * snx + i * S + centreOff];
                int best = seen[0];
                for (int q = 1; q < nSeen; q++)
                {
                    int c = seen[q];
                    int dc = counts[c] - counts[best];
                    if (dc > 0) best = c;
                    else if (dc == 0)
                    {
                        int dw = WetRanks[c] - WetRanks[best];
                        if (dw > 0 || (dw == 0 && (c == centre || (best != centre && c < best)))) best = c;
                    }
                }
                for (int q = 0; q < nSeen; q++) counts[seen[q]] = 0;
                int k = j * nx + i;
                classId[k] = (byte)best;
                if (anyWet && WetRanks[best] <= 0) minorityWet[k] = 1;
            }
        }
        return new VegetationRaster { ClassId = classId, MinorityWet = minorityWet };
    }
}
