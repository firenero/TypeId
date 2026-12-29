using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FastIDs.TypeId.EntityFramework;

/// <summary>
/// Converts <see cref="TypeId{T}"/> to and from its canonical string representation (<c>user_01h455vb4pex5vsknk084sn02q</c>).
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// The column is the same as for <see cref="TypeIdToStringConverter"/>, so <see cref="TypeId"/> can be replaced
/// with <see cref="TypeId{T}"/> without a migration. The default value is stored as <c>NULL</c>.
/// Reading validates the stored value, including its type.
/// </remarks>
public sealed class TypeIdToStringConverter<T> : ValueConverter<TypeId<T>, string>
{
    /// <summary>
    /// Creates a converter with default mapping hints (max length 90, non-unicode).
    /// </summary>
    public TypeIdToStringConverter() : this(null)
    {
    }

    /// <summary>
    /// Creates a converter with the specified mapping hints.
    /// </summary>
    /// <param name="mappingHints">Mapping hints or <c>null</c> to use the default ones (max length 90, non-unicode).</param>
    public TypeIdToStringConverter(ConverterMappingHints? mappingHints)
        : base(
            // An empty string would be impossible to read back.
            id => id == default(TypeId<T>) ? null! : id.ToString(),
            value => TypeId<T>.Parse(value),
            mappingHints ?? StringMappingHints.Default)
    {
    }
}

/// <summary>
/// Converts <see cref="TypeIdDecoded{T}"/> to and from its canonical string representation (<c>user_01h455vb4pex5vsknk084sn02q</c>).
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// The column is the same as for <see cref="TypeIdDecodedToStringConverter"/>, so <see cref="TypeIdDecoded"/> can be replaced
/// with <see cref="TypeIdDecoded{T}"/> without a migration. The default value, which is the same as an ID with <see cref="Guid.Empty"/>,
/// is stored as <c>NULL</c>. Reading validates the stored value, including its type.
/// </remarks>
public sealed class TypeIdDecodedToStringConverter<T> : ValueConverter<TypeIdDecoded<T>, string>
{
    /// <summary>
    /// Creates a converter with default mapping hints (max length 90, non-unicode).
    /// </summary>
    public TypeIdDecodedToStringConverter() : this(null)
    {
    }

    /// <summary>
    /// Creates a converter with the specified mapping hints.
    /// </summary>
    /// <param name="mappingHints">Mapping hints or <c>null</c> to use the default ones (max length 90, non-unicode).</param>
    public TypeIdDecodedToStringConverter(ConverterMappingHints? mappingHints)
        : base(
            // It would look like a valid ID otherwise.
            id => id == default(TypeIdDecoded<T>) ? null! : id.ToString(),
            value => TypeId<T>.Parse(value).Decode(),
            mappingHints ?? StringMappingHints.Default)
    {
    }
}

/// <summary>
/// Converts <see cref="TypeId{T}"/> to and from the UUID part only, so it can be stored in a native UUID column.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// See <see cref="TypeIdToGuidConverter"/> for the trade-offs of storing TypeIds as UUIDs.
/// The type is known at compile time, so an ID of another type can't be written to the column.
/// Writing the default value throws <see cref="InvalidOperationException"/>.
/// </remarks>
public sealed class TypeIdToGuidConverter<T> : ValueConverter<TypeId<T>, Guid>
{
    /// <summary>
    /// Creates the converter.
    /// </summary>
    public TypeIdToGuidConverter()
        : base(id => id.Decode().Id, value => TypeId<T>.FromUuidV7(value).Encode())
    {
    }
}

/// <summary>
/// Converts <see cref="TypeIdDecoded{T}"/> to and from the UUID part only, so it can be stored in a native UUID column.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
/// <remarks>
/// See <see cref="TypeIdToGuidConverter"/> for the trade-offs of storing TypeIds as UUIDs.
/// The type is known at compile time, so an ID of another type can't be written to the column.
/// Writing the default value, which is the same as an ID with <see cref="Guid.Empty"/>, throws <see cref="InvalidOperationException"/>.
/// </remarks>
public sealed class TypeIdDecodedToGuidConverter<T> : ValueConverter<TypeIdDecoded<T>, Guid>
{
    /// <summary>
    /// Creates the converter.
    /// </summary>
    public TypeIdDecodedToGuidConverter()
        : base(id => TypeIdConversions.TypeIdDecodedToGuid(id), value => TypeId<T>.FromUuidV7(value))
    {
    }
}
