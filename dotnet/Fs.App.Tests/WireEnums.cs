// Reads the data set records of the TypeScript fixtures: their enums are written with the [Wire] strings.
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fs.Solver;

namespace Fs.App.Tests;

internal sealed class WireEnums : JsonConverterFactory
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new WireEnums() } };

    public override bool CanConvert(Type type) => type.IsEnum && type.GetFields().Any(f => f.GetCustomAttribute<WireAttribute>() is not null);

    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(type))!;

    private sealed class Converter<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Wire<T>.Parse(reader.GetString()!);

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(Wire<T>.Name(value));
    }
}
