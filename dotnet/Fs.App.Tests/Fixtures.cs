// Reads the data-set fixtures of tests/fixtures/datasets (made by the TypeScript builders) into the C# records.
using System.Text.Json;
using System.Text.Json.Serialization;
using Fs.Solver;

namespace Fs.App.Tests;

internal sealed class DatasetsFile
{
    public required int Schema { get; set; }
    public DatasetSummary? Summary { get; set; }
    public required DatasetRecord[] Datasets { get; set; }
}

internal static class Fixtures
{
    private sealed class WireEnum<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Wire<T>.Parse(reader.GetString()!);
        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Wire<T>.Parse(reader.GetString()!);
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(Wire<T>.Name(value));
        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WritePropertyName(Wire<T>.Name(value));
    }

    private sealed class WireEnums : JsonConverterFactory
    {
        public override bool CanConvert(Type type) => type.IsEnum;
        public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(WireEnum<>).MakeGenericType(type))!;
    }

    private sealed class Box : JsonConverter<(double West, double South, double East, double North)>
    {
        public override (double West, double South, double East, double North) Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var v = JsonSerializer.Deserialize<double[]>(ref reader)!;
            return (v[0], v[1], v[2], v[3]);
        }

        public override void Write(Utf8JsonWriter writer, (double West, double South, double East, double North) value, JsonSerializerOptions options) => throw new NotSupportedException();
    }

    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new WireEnums(), new Box() },
    };

    public static string Text(string name) => Repo.Read(Path.Combine("tests", "fixtures", "datasets", name)).Replace("\r\n", "\n");

    public static DatasetsFile Load(string name) => JsonSerializer.Deserialize<DatasetsFile>(Text(name), Options)!;
}
