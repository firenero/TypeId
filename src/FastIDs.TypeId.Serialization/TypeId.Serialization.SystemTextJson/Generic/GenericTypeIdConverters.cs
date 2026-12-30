using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FastIDs.TypeId.Serialization.SystemTextJson;

/// <summary>
/// Converts <see cref="TypeId{T}"/> to and from a JSON string. The default value is written as <c>null</c>.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// <see cref="Extensions.ConfigureForTypeId"/> creates this converter for every entity automatically.
/// </remarks>
public sealed class TypeIdConverter<T> : JsonConverter<TypeId<T>>
{
    public override TypeId<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => ReadTypeId(ref reader);

    public override TypeId<T> ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => ReadTypeId(ref reader);

    public override void Write(Utf8JsonWriter writer, TypeId<T> value, JsonSerializerOptions options)
    {
        if (value == default)
            writer.WriteNullValue();
        else
            writer.WriteStringValue(value.ToString());
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, TypeId<T> value, JsonSerializerOptions options)
    {
        if (value == default)
            throw new JsonException("The default TypeId can't be used as a property name.");

        writer.WritePropertyName(value.ToString());
    }

    internal static TypeId<T> ReadTypeId(ref Utf8JsonReader reader)
    {
        var val = reader.GetString();
        try
        {
            return val is not null ? TypeId<T>.Parse(val) : default;
        }
        catch (FormatException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }
}

/// <summary>
/// Converts <see cref="TypeIdDecoded{T}"/> to and from a JSON string. The default value is written as <c>null</c>.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// An ID with <see cref="Guid.Empty"/> is the default value, so it's written as <c>null</c> too.
/// <see cref="Extensions.ConfigureForTypeId"/> creates this converter for every entity automatically.
/// </remarks>
public sealed class TypeIdDecodedConverter<T> : JsonConverter<TypeIdDecoded<T>>
{
    // 63 characters of the type, the separator and 26 characters of the suffix.
    private const int MaxLength = 63 + 1 + 26;

    public override TypeIdDecoded<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => ReadTypeId(ref reader);

    public override TypeIdDecoded<T> ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => ReadTypeId(ref reader);

    public override void Write(Utf8JsonWriter writer, TypeIdDecoded<T> value, JsonSerializerOptions options)
    {
        if (value == default)
        {
            writer.WriteNullValue();
            return;
        }

        Span<byte> buffer = stackalloc byte[MaxLength];
        value.TryFormat(buffer, out var length, default, null);
        writer.WriteStringValue(buffer[..length]);
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, TypeIdDecoded<T> value, JsonSerializerOptions options)
    {
        if (value == default)
            throw new JsonException("The default TypeId can't be used as a property name.");

        Span<byte> buffer = stackalloc byte[MaxLength];
        value.TryFormat(buffer, out var length, default, null);
        writer.WritePropertyName(buffer[..length]);
    }

    private static TypeIdDecoded<T> ReadTypeId(ref Utf8JsonReader reader)
    {
        var typeId = TypeIdConverter<T>.ReadTypeId(ref reader);
        return typeId == default ? default : typeId.Decode();
    }
}

/// <summary>
/// Creates converters for <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> of any entity.
/// </summary>
/// <remarks>
/// Native AOT: entities that are classes work without any setup. If an entity is a struct, its converters can't be created at run time,
/// so add them explicitly: <c>options.Converters.Add(new TypeIdConverter&lt;MyStruct&gt;())</c>.
/// </remarks>
public sealed class GenericTypeIdConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => GetConverterDefinition(typeToConvert) is not null;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(TypeIdConverter<>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(TypeIdDecodedConverter<>))]
    [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = "The type parameter of the converters has no requirements.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The constructors are preserved by DynamicDependency.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Classes share the code that is always generated. Structs get an exception that explains what to do.")]
    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var definition = GetConverterDefinition(typeToConvert);
        if (definition is null)
            return null;

        try
        {
            return (JsonConverter?)Activator.CreateInstance(definition.MakeGenericType(typeToConvert.GetGenericArguments()));
        }
        catch (NotSupportedException ex)
        {
            throw new NotSupportedException(
                $"Can't create a JSON converter for {typeToConvert} because its entity is a struct and the app is compiled with Native AOT. " +
                "Add the converter to JsonSerializerOptions explicitly, e.g. options.Converters.Add(new TypeIdConverter<MyStruct>()).", ex);
        }
    }

    private static Type? GetConverterDefinition(Type type)
    {
        if (!type.IsGenericType)
            return null;

        var definition = type.GetGenericTypeDefinition();
        if (definition == typeof(TypeId<>))
            return typeof(TypeIdConverter<>);
        if (definition == typeof(TypeIdDecoded<>))
            return typeof(TypeIdDecodedConverter<>);

        return null;
    }
}
