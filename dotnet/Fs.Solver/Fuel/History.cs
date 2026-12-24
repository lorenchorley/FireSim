// src/fuel/history.ts: fire history records and their raster.
using System.Text.Json;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

public sealed class HistoryRaster
{
    public required float[] TimeSinceFire { get; set; }
    public required byte[] LastFireKind { get; set; }
    public required byte[] FireCount30 { get; set; }
    public required byte[] FireCountTfi { get; set; }
    public required FuelHistoryCompact Compact { get; set; }
    public required List<FireHistoryRecord> Included { get; set; }
    public required List<FireHistoryRecord> ActiveFires { get; set; }
    public required List<string> Warnings { get; set; }
    public string? Source { get; set; }
}

public sealed class ParsedFireHistory
{
    public required List<FireHistoryRecord> Records { get; set; }
    public double? VerDate { get; set; }
    public required int Skipped { get; set; }
}

public enum InclusionStatus
{
    [Wire("included")] Included,
    [Wire("active")] Active,
    [Wire("future")] Future,
    [Wire("undatedCurrentSeason")] UndatedCurrentSeason,
}

public sealed class IncludedFires
{
    public required List<FireHistoryRecord> Included { get; set; }
    public required List<FireHistoryRecord> ActiveFires { get; set; }
    public required List<string> Warnings { get; set; }
}

public sealed class RasteriseHistoryOptions
{
    public Action<FuelParams>? Params { get; set; }
    public double? VerDate { get; set; }
    public byte[]? ClassId { get; set; }
}

public static class History
{
    /// <summary>Kind code of the synthetic "burnt some years ago" record of a setTimeSinceFire edit.</summary>
    public const int FireKindUserBurn = 3;

    const double AestMs = 10 * 3.6e6;

    static (double Y, double M, double D) DateParts(string d)
    {
        static double Part(string s, int a, int b) => JsRules.Number(a >= s.Length ? "" : s[a..Math.Min(b, s.Length)]);
        return (Part(d, 0, 4), Part(d, 5, 7), Part(d, 8, 10));
    }

    /// <summary>Unix ms of hh:00 AEST (UTC+10) on local date 'yyyy-mm-dd'.</summary>
    public static double AestTime(string date, double hour)
    {
        var (y, m, d) = DateParts(date);
        return JsRules.DateUtc(y, m - 1, d, hour) - AestMs;
    }

    /// <summary>'yyyy-mm-dd' plus n days.</summary>
    public static string AddDays(string date, int n)
    {
        var (y, m, d) = DateParts(date);
        return JsRules.IsoDate(JsRules.DateUtc(y, m - 1, d + n));
    }

    /// <summary>Mid-point of an undated season: 1 January (season + 1), 12:00 AEST.</summary>
    public static double SeasonMid(double season) => JsRules.DateUtc(season + 1, 0, 1, 12) - AestMs;

    static string KindName(FireHistoryKind k) => k == FireHistoryKind.Wildfire ? "Wildfire" : k == FireHistoryKind.PrescribedBurn ? "Prescribed Burn" : "Fire";

    /// <summary>Burn time of a record.</summary>
    public static double BurnTime(FireHistoryRecord r) => r.EndTime ?? r.StartTime;

    /// <summary>NPWS GeoJSON to one record per polygon part, with the latest VerDate and the number of skipped features.</summary>
    public static ParsedFireHistory ParseFireHistoryWithMeta(JsonElement geojson, Action<FuelParams>? @params = null)
    {
        FuelParams P = FuelParams.ResolveFuelParams(@params);
        JsonElement feats = Json.Get(geojson, "features");
        var records = new List<FireHistoryRecord>();
        double? verDate = null;
        int skipped = 0;
        if (feats.ValueKind != JsonValueKind.Array) return new ParsedFireHistory { Records = records, VerDate = verDate, Skipped = skipped };
        foreach (JsonElement f in feats.EnumerateArray())
        {
            JsonElement p = Json.Get(f, "properties");
            JsonElement g = Json.Get(f, "geometry");
            double? vd = Json.Num(Json.Get(p, "VerDate"));
            if (vd != null && (verDate == null || vd > verDate)) verDate = vd;
            if (!Json.Truthy(g) || !Json.Truthy(Json.Get(g, "coordinates")))
            {
                skipped++;
                continue;
            }
            double? ft = Json.Num(Json.Get(p, "FireType"));
            FireHistoryKind kind = ft == 1 ? FireHistoryKind.Wildfire : ft == 2 ? FireHistoryKind.PrescribedBurn : FireHistoryKind.Unknown;
            double? sMs = Json.Num(Json.Get(p, "StartDate"));
            double? eMs = Json.Num(Json.Get(p, "EndDate"));
            string? startDate = sMs is { } s ? Physics.LocalDate(s) : null;
            string? endDate = eMs is { } e ? Physics.LocalDate(e) : startDate != null ? AddDays(startDate, FsConv.ToInt32(P.EndDateDefaultDays)) : null;
            // A burn time before the start would make the fire "included" on its own start date: clamp to the start.
            if (startDate != null && endDate != null && string.CompareOrdinal(endDate, startDate) < 0) endDate = startDate;
            double? fy = Json.Num(Json.Get(p, "FireYear"));
            double? season = fy is { } year ? (year >= 10000 ? Math.Floor(year / 100) : year)
                : startDate != null ? Physics.Season(AestTime(startDate, 12)) : null;
            if (season is not { } sn)
            {
                skipped++;
                continue;
            }
            bool datesKnown = startDate != null;
            double mid = SeasonMid(sn);
            double startTime = datesKnown ? AestTime(startDate!, 0) : mid;
            // A published EndDate with no StartDate is still the best burn time.
            double endTime = endDate != null && (datesKnown || eMs != null) ? AestTime(endDate, 12) : mid;
            string label = Json.Str(Json.Get(p, "Label")) ?? $"{JsRules.Text(sn)}-{JsRules.Text((sn + 1) % 100).PadLeft(2, '0')} {KindName(kind)}";
            string? name = Json.Str(Json.Get(p, "FireName"));
            double? area = Json.Num(Json.Get(p, "AreaHa"));
            bool any = false;
            foreach (JsonElement poly in Json.Polygons(g))
            {
                var rings = Json.Rings(poly);
                if (rings == null) continue;
                records.Add(new FireHistoryRecord
                {
                    Kind = kind, Label = label, StartTime = startTime, EndTime = endTime, Rings = rings, Season = sn, DatesKnown = datesKnown,
                    Name = name, AreaHa = area, StartDate = startDate, EndDate = endDate,
                });
                any = true;
            }
            if (!any) skipped++;
        }
        return new ParsedFireHistory { Records = records, VerDate = verDate, Skipped = skipped };
    }

    public static List<FireHistoryRecord> ParseFireHistory(JsonElement geojson) => ParseFireHistoryWithMeta(geojson).Records;

    /// <summary>The inclusion rule for one record at scenario start t0.</summary>
    public static InclusionStatus InclusionAt(FireHistoryRecord r, double t0, Action<FuelParams>? @params = null)
    {
        FuelParams P = FuelParams.ResolveFuelParams(@params);
        string d0 = Physics.LocalDate(t0);
        bool known = r.DatesKnown ?? r.StartDate != null;
        if (known)
        {
            string sd = r.StartDate ?? Physics.LocalDate(r.StartTime);
            string ed = r.EndDate ?? Physics.LocalDate(BurnTime(r));
            if (string.CompareOrdinal(sd, d0) > 0) return InclusionStatus.Future;
            if (string.CompareOrdinal(d0, AddDays(ed, FsConv.ToInt32(P.ActiveGraceDays))) <= 0) return InclusionStatus.Active;
            return InclusionStatus.Included;
        }
        double s0 = Physics.Season(t0);
        double s = r.Season ?? Physics.Season(r.StartTime);
        if (s == s0) return InclusionStatus.UndatedCurrentSeason;
        if (s > s0) return InclusionStatus.Future;
        // A published EndDate after t0 on an earlier season would give a negative time since fire.
        if (BurnTime(r) > t0) return InclusionStatus.Future;
        return InclusionStatus.Included;
    }

    /// <summary>Applies the inclusion rules to all records.</summary>
    public static IncludedFires SelectFires(IReadOnlyList<FireHistoryRecord> recs, double t0, Action<FuelParams>? @params = null)
    {
        var included = new List<FireHistoryRecord>();
        var activeFires = new List<FireHistoryRecord>();
        var undated = new List<string>();
        foreach (FireHistoryRecord r in recs)
        {
            InclusionStatus st = InclusionAt(r, t0, @params);
            if (st == InclusionStatus.Included) included.Add(r);
            else if (st == InclusionStatus.Active) activeFires.Add(r);
            else if (st == InclusionStatus.UndatedCurrentSeason) undated.Add(r.Label);
        }
        // Stable, like the TypeScript sort.
        included = included.OrderBy(BurnTime, Comparer<double>.Create((a, b) => a - b < 0 ? -1 : a - b > 0 ? 1 : 0)).ToList();
        var warnings = new List<string>();
        static string Unique(IEnumerable<string> a) => string.Join(", ", a.Distinct(StringComparer.Ordinal));
        if (undated.Count > 0) warnings.Add($"Undated fire in the current season (not used for fuel): {Unique(undated)}");
        if (activeFires.Count > 0)
        {
            string names = Unique(activeFires.Select(r => r.Name ?? r.Label));
            warnings.Add($"Fire active at the start (this fire was burning at the scenario date; its area keeps pre-fire fuel): {names}");
        }
        if (included.Count == 0) warnings.Add("No fire record: steady-state fuel assumed");
        return new IncludedFires { Included = included, ActiveFires = activeFires, Warnings = warnings };
    }

    /// <summary>
    /// Rasterises the included records onto the cell centres of <c>grid</c>. Records of the same kind within the
    /// dedupe window in one cell are merged.
    /// </summary>
    public static HistoryRaster RasteriseFireHistory(GridSpec grid, IReadOnlyList<FireHistoryRecord> recs, double t0, RasteriseHistoryOptions? opts = null)
    {
        FuelParams P = FuelParams.ResolveFuelParams(opts?.Params);
        IncludedFires fires = SelectFires(recs, t0, opts?.Params);
        List<FireHistoryRecord> included = fires.Included;
        int n = grid.Nx * grid.Ny;
        int nr = included.Count;
        var tb = new double[nr];
        var kind = new byte[nr];
        for (int r = 0; r < nr; r++)
        {
            tb[r] = BurnTime(included[r]);
            kind[r] = (byte)included[r].Kind;
        }

        // (cell, record) pairs in record order, then a stable counting sort by cell.
        var proj = new LocalProjection(grid.Origin);
        Lattice lat = Polygon.CellCentreLattice(grid);
        var ras = new ScanlineRasteriser();
        var pairCell = new List<int>(1 << 14);
        var pairRec = new List<int>(1 << 14);
        int nx = grid.Nx;
        for (int r = 0; r < nr; r++)
        {
            double[][] rings = Polygon.ProjectRings(included[r].Rings, proj, 4);
            int rec = r;
            ras.Rasterise(rings, lat, (j, i0, i1) =>
            {
                for (int i = i0; i <= i1; i++)
                {
                    pairCell.Add(j * nx + i);
                    pairRec.Add(rec);
                }
            });
        }
        var recStart = new int[n + 1];
        int np = pairCell.Count;
        for (int q = 0; q < np; q++) recStart[pairCell[q] + 1]++;
        for (int k = 0; k < n; k++) recStart[k + 1] += recStart[k];
        int[] fillPos = recStart[..n];
        var recIndexRaw = new uint[np];
        for (int q = 0; q < np; q++) recIndexRaw[fillPos[pairCell[q]]++] = (uint)pairRec[q];

        // Dedupe consecutive same-kind records within the window, compacting in place.
        double dedupeMs = P.RecordDedupeDays * FuelParams.DayMs;
        var recIndex = new uint[np];
        var outStart = new uint[n + 1];
        int w = 0;
        for (int k = 0; k < n; k++)
        {
            outStart[k] = (uint)w;
            int a = recStart[k];
            int b = recStart[k + 1];
            for (int q = a; q < b; q++)
            {
                int r = (int)recIndexRaw[q];
                if (w > (int)outStart[k])
                {
                    int prev = (int)recIndex[w - 1];
                    if (kind[prev] == kind[r] && Math.Abs(tb[r] - tb[prev]) <= dedupeMs) continue;
                }
                recIndex[w++] = (uint)r;
            }
        }
        outStart[n] = (uint)w;
        var compact = new FuelHistoryCompact { RecStart = outStart, RecIndex = w == np ? recIndex : recIndex[..w], Tb = tb, Kind = kind };

        var timeSinceFire = new float[n];
        var lastFireKind = new byte[n];
        var fireCount30 = new byte[n];
        var fireCountTfi = new byte[n];
        double win = P.FireCountWindowYears * FuelParams.YearMs;
        for (int k = 0; k < n; k++)
        {
            int a = (int)outStart[k];
            int b = (int)outStart[k + 1];
            if (a == b)
            {
                timeSinceFire[k] = JsRules.NaNf;
                continue;
            }
            int last = (int)compact.RecIndex[b - 1];
            timeSinceFire[k] = (float)((t0 - tb[last]) / FuelParams.YearMs);
            lastFireKind[k] = kind[last] == FireKindUserBurn ? (byte)FireHistoryKind.PrescribedBurn : kind[last];
            int c30 = 0;
            for (int q = a; q < b; q++) if (t0 - tb[(int)compact.RecIndex[q]] <= win) c30++;
            fireCount30[k] = (byte)Math.Min(255, c30);
            double tfi = opts?.ClassId != null
                ? Catalogue.TfiMinYears(Catalogue.ResolveClass(opts.ClassId[k]), P.TfiThreshold, P.TfiAvoidYears)
                : P.TfiDefaultMinYears;
            fireCountTfi[k] = (byte)CountShortIntervals(compact, k, tfi);
        }
        string source = opts?.VerDate is { } ver ? $"NPWS Fire History current to {JsRules.IsoDate(ver)}" : "NPWS Fire History";
        return new HistoryRaster
        {
            TimeSinceFire = timeSinceFire,
            LastFireKind = lastFireKind,
            FireCount30 = fireCount30,
            FireCountTfi = fireCountTfi,
            Compact = compact,
            Included = included,
            ActiveFires = fires.ActiveFires,
            Warnings = fires.Warnings,
            Source = source,
        };
    }

    /// <summary>Number of consecutive record pairs of cell k closer than <c>tfiYears</c> (NaN gives 0).</summary>
    public static int CountShortIntervals(FuelHistoryCompact h, int k, double tfiYears)
    {
        if (!(tfiYears > 0)) return 0;
        int a = (int)h.RecStart[k];
        int b = (int)h.RecStart[k + 1];
        double lim = tfiYears * FuelParams.YearMs;
        int c = 0;
        for (int q = a + 1; q < b; q++) if (h.Tb[(int)h.RecIndex[q]] - h.Tb[(int)h.RecIndex[q - 1]] < lim) c++;
        return Math.Min(255, c);
    }

    /// <summary>An empty history: steady-state fuel everywhere.</summary>
    public static HistoryRaster EmptyHistory(GridSpec grid)
    {
        int n = grid.Nx * grid.Ny;
        var timeSinceFire = new float[n];
        Array.Fill(timeSinceFire, JsRules.NaNf);
        return new HistoryRaster
        {
            TimeSinceFire = timeSinceFire,
            LastFireKind = new byte[n],
            FireCount30 = new byte[n],
            FireCountTfi = new byte[n],
            Compact = new FuelHistoryCompact { RecStart = new uint[n + 1], RecIndex = [], Tb = [], Kind = [] },
            Included = [],
            ActiveFires = [],
            Warnings = ["No fire record: steady-state fuel assumed"],
        };
    }
}
