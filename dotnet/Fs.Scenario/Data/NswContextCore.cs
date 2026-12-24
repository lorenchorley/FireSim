// src/data/nswContextCore.ts: which NSW layers are queried, how features are classified and packed into the context file.
using System.Text.Json;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum ContextQueryId
{
    [Wire("roads")] Roads,
    [Wire("fireTrails")] FireTrails,
    [Wire("homes")] Homes,
    [Wire("zones")] Zones,
    [Wire("places")] Places,
    [Wire("suburbs")] Suburbs,
}

public sealed record ContextQuery(ContextQueryId Id, ServiceId Service, string Path, string OutFields, string Where, double Offset, int Chunk, double TimeoutMs);

public sealed class EsriGeometry
{
    public double? X { get; set; }
    public double? Y { get; set; }
    public double[][][]? Paths { get; set; }
    public double[][][]? Rings { get; set; }
}

public sealed class EsriFeature
{
    public Dictionary<string, JsonElement> Attributes { get; set; } = [];
    public EsriGeometry? Geometry { get; set; }
}

/// <summary>Partial&lt;Record&lt;ContextQueryId, EsriFeature[]&gt;&gt;.</summary>
public sealed class ContextFeatures : Dictionary<ContextQueryId, IReadOnlyList<EsriFeature>>;

/// <summary>An envelope is a double[] of west, south, east, north (degrees), the TypeScript <c>BBox</c> tuple.</summary>
public static class NswContextCore
{
    public const string NswSpatialBase = "https://portal.spatial.nsw.gov.au";
    public const string NswPlanningBase = "https://mapprod3.environment.nsw.gov.au";
    public const double ContextMarginM = 400;
    public const double ContextQ = 1e5;

    public static IReadOnlyDictionary<ContextQueryId, ContextQuery> ContextQueries => throw new NotImplementedException();
    public static IReadOnlyList<ContextQueryId> ContextQueryIds => throw new NotImplementedException();
    public static IReadOnlyDictionary<int, RoadClass> RoadClasses => throw new NotImplementedException();
    public static string ContextLayerUrl(ContextQuery q) => throw new NotImplementedException();
    public static ContextSourceId SourceOfQuery(ContextQueryId id) => throw new NotImplementedException();
    public static double[] ContextBBox(double lat, double lon, double extentM, double marginM = ContextMarginM) => throw new NotImplementedException();
    public static string EnvelopeParam(double[] b) => throw new NotImplementedException();
    public static OrderedDictionary<string, string> IdsQueryForm(ContextQuery q, double[] bbox) => throw new NotImplementedException();
    public static OrderedDictionary<string, string> FeaturesQueryForm(ContextQuery q, IReadOnlyList<long> ids) => throw new NotImplementedException();
    public static RoadClass RoadClassOf(object? functionHierarchy) => throw new NotImplementedException();
    public static int SurfaceOf(object? surface) => throw new NotImplementedException();
    public static string TitleCase(string s) => throw new NotImplementedException();
    public static string? RoadName(IReadOnlyDictionary<string, JsonElement> a) => throw new NotImplementedException();
    public static ZoneKind? ZoneKindOf(string code) => throw new NotImplementedException();
    public static PlaceKind PlaceKindOf(object? placetype) => throw new NotImplementedException();
    public static int[] EncodeLine(IReadOnlyList<double[]> points) => throw new NotImplementedException();
    public static (double X, double Y) RingCentroid(IReadOnlyList<double[]> ring) => throw new NotImplementedException();
    public static double[] SuburbLabelBox(double[] b) => throw new NotImplementedException();
    public static ContextSource[] ContextSources(string fetched) => throw new NotImplementedException();
    public static ContextFileV1 BuildContextFile(string id, double[] bbox, string fetched, ContextFeatures features) => throw new NotImplementedException();
}
