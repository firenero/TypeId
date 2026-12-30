using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace FastIDs.TypeId.Serialization.JsonNet;

/// <summary>
/// Converts <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> of any entity to and from a JSON string.
/// The default value is written as <c>null</c>.
/// </summary>
/// <remarks>
/// <see cref="TypeIdDecoded{T}"/> with <see cref="Guid.Empty"/> is the default value, so it's written as <c>null</c> too.
/// </remarks>
public sealed class GenericTypeIdConverter : JsonConverter
{
    private const string EmptyUuidSuffix = "00000000000000000000000000";

    // The entity is not known at compile time, so IDs are parsed by the type converters that they declare.
    private static readonly ConcurrentDictionary<Type, TypeConverter> Parsers = new();

    public override bool CanConvert(Type objectType)
    {
        var type = Nullable.GetUnderlyingType(objectType) ?? objectType;
        if (!type.IsGenericType)
            return false;

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(TypeId<>) || definition == typeof(TypeIdDecoded<>);
    }

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        var typeId = value?.ToString();
        // The default TypeId<T> is formatted as an empty string and the default TypeIdDecoded<T> as an ID with the empty UUID.
        if (string.IsNullOrEmpty(typeId) || (typeId.EndsWith(EmptyUuidSuffix, StringComparison.Ordinal) && IsDefault(value!)))
            writer.WriteNull();
        else
            writer.WriteValue(typeId);
    }

    // TypeId<T> with the empty UUID is not the default value because it contains a string.
    private static bool IsDefault(object value) => value.Equals(RuntimeHelpers.GetUninitializedObject(value.GetType()));

    public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        var underlyingType = Nullable.GetUnderlyingType(objectType);
        var type = underlyingType ?? objectType;
        if (reader.TokenType == JsonToken.Null)
            return underlyingType is null ? RuntimeHelpers.GetUninitializedObject(type) : null;

        if (reader.Value is not string val)
            throw JsonSerializationExceptionFactory.Create(reader, $"Unexpected token {reader.TokenType} when reading a TypeId. Expected a string.", null);

        try
        {
            return Parsers.GetOrAdd(type, static x => TypeDescriptor.GetConverter(x)).ConvertFromInvariantString(val);
        }
        catch (FormatException ex)
        {
            throw JsonSerializationExceptionFactory.Create(reader, ex.Message, ex);
        }
    }
}
