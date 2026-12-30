using System.ComponentModel;
using System.Runtime.InteropServices;
using FastIDs.TypeId.Uuid;

namespace FastIDs.TypeId;

/// <summary>
/// <see cref="TypeIdDecoded"/> that can only contain IDs of <typeparamref name="T"/>. IDs of different entities can't be mixed up at compile time.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to. It must declare the type part of the ID with <see cref="TypeIdAttribute"/>.</typeparam>
/// <remarks>
/// Only the UUID is stored, so it has the same size as <see cref="Guid"/> and contains no references.
/// </remarks>
[TypeConverter(typeof(GenericTypeIdTypeConverter))]
[StructLayout(LayoutKind.Auto)]
public readonly struct TypeIdDecoded<T> : IEquatable<TypeIdDecoded<T>>, ISpanFormattable, IUtf8SpanFormattable, IComparable<TypeIdDecoded<T>>, IComparable, IGenericTypeIdParser
{
    // Statics of this type are cheaper to access from shared generic code than statics of another generic type.
    private static readonly TypeIdPrefix Prefix = TypeIdPrefix.Of(typeof(T));

    /// <summary>
    /// The type part of the TypeId. It's the same for all IDs of <typeparamref name="T"/>.
    /// </summary>
    public string Type => Prefix.Type;

    /// <summary>
    /// The ID part of the TypeId.
    /// </summary>
    public Guid Id { get; }

    internal TypeIdDecoded(Guid id)
    {
        Id = id;
    }

    /// <summary>
    /// Returns the ID part of the TypeId as an encoded string.
    /// </summary>
    /// <returns>ID part of the TypeId as an encoded string.</returns>
    public string GetSuffix() => new TypeIdDecoded("", Id).GetSuffix();

    /// <summary>
    /// Returns the ID part of the TypeId as an encoded string.
    /// </summary>
    /// <param name="output">When this method returns, <paramref name="output"/> contains the encoded ID part of the TypeId.</param>
    /// <returns>Number of characters written to <paramref name="output"/>.</returns>
    public int GetSuffix(Span<char> output) => Base32.Encode(Id, output);

    /// <summary>
    /// Returns the ID part of the TypeId as an encoded UTF-8 string.
    /// </summary>
    /// <param name="utf8Output">When this method returns, <paramref name="utf8Output"/> contains the encoded ID part of the TypeId.</param>
    /// <returns>Number of bytes written to <paramref name="utf8Output"/>.</returns>
    public int GetSuffix(Span<byte> utf8Output) => Base32.Encode(Id, utf8Output);

    /// <summary>
    /// Returns the ID generation timestamp.
    /// </summary>
    /// <returns>DateTimeOffset representing the ID generation timestamp.</returns>
    public DateTimeOffset GetTimestamp() => DateTimeOffset.FromUnixTimeMilliseconds(UuidDecoder.DecodeTimestamp(Id));

    /// <summary>
    /// Encodes the TypeId components into a <see cref="TypeId{T}"/> struct.
    /// </summary>
    /// <returns>A TypeId struct that contains the encoded TypeId.</returns>
    public TypeId<T> Encode() => new(ToString());

    /// <summary>
    /// Converts the TypeId to <see cref="TypeIdDecoded"/> that can contain IDs of any type.
    /// </summary>
    /// <returns>The same TypeId without compile-time information about its type.</returns>
    public TypeIdDecoded ToNonGeneric() => new(Prefix.Type, Id);

    /// <summary>
    /// Returns a string that represents the TypeId value.
    /// </summary>
    /// <returns>Formatted string.</returns>
    public override string ToString() => Prefix.Format(Id);

    /// <summary>
    /// Returns a string that represents the TypeId value.
    /// </summary>
    /// <param name="format">Format string. Can be empty.</param>
    /// <param name="formatProvider">Format provider. Can be null.</param>
    /// <returns>Formatted string.</returns>
    /// <remarks>
    /// This method ignores <paramref name="format"/> and <paramref name="formatProvider"/> parameters and outputs the same result as <see cref="ToString()"/>.
    /// </remarks>
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <summary>
    /// Tries to format the value of the current instance into the provided span of characters.
    /// </summary>
    /// <param name="destination">The span in which to write this instance's value formatted as a span of characters.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters that were written in <paramref name="destination"/>.</param>
    /// <param name="format">A span containing the characters that represent a standard or custom format string. Can be empty.</param>
    /// <param name="provider">Format provider. Can be null.</param>
    /// <returns><c>true</c> if the formatting was successful; otherwise, <c>false</c>.</returns>
    /// <remarks>
    /// This method ignores <paramref name="format"/> and <paramref name="provider"/> parameters.
    /// </remarks>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        Prefix.TryFormat(Id, destination, out charsWritten);

    /// <summary>
    /// Tries to format the value of the current instance into the provided span of bytes in UTF-8 encoding.
    /// </summary>
    /// <param name="utf8Destination">The span in which to write this instance's value formatted as a span of bytes in UTF-8 encoding.</param>
    /// <param name="bytesWritten">When this method returns, contains the number of bytes that were written in <paramref name="utf8Destination"/>.</param>
    /// <param name="format">A span containing the characters that represent a standard or custom format string. Can be empty.</param>
    /// <param name="provider">Format provider. Can be null.</param>
    /// <returns><c>true</c> if the formatting was successful; otherwise, <c>false</c>.</returns>
    /// <remarks>
    /// This method ignores <paramref name="format"/> and <paramref name="provider"/> parameters.
    /// </remarks>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        Prefix.TryFormat(Id, utf8Destination, out bytesWritten);

    /// <summary>
    /// Generates new TypeId with a random UUIDv7.
    /// </summary>
    /// <returns>New TypeId of <typeparamref name="T"/> with a random UUIDv7.</returns>
    public static TypeIdDecoded<T> New() => new(TypeIdDecoded.UuidGenerator.New());

    /// <summary>
    /// Creates TypeId with the specified UUIDv7.
    /// </summary>
    /// <param name="uuidV7">UUIDv7 ID part of the TypeId.</param>
    /// <returns>TypeId of <typeparamref name="T"/> with the specified UUIDv7.</returns>
    /// <remarks>
    /// <paramref name="uuidV7"/> must be a valid UUIDv7. <see cref="Guid.NewGuid"/> method generates UUIDv4 which is not valid UUIDv7.
    /// </remarks>
    public static TypeIdDecoded<T> FromUuidV7(Guid uuidV7) => new(uuidV7);

    public bool Equals(TypeIdDecoded<T> other) => Id == other.Id;

    public override bool Equals(object? obj) => obj is TypeIdDecoded<T> other && Equals(other);

    public override int GetHashCode() => TypeIdSuffix.GetHashCode(Id);

    public static bool operator ==(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => left.Equals(right);

    public static bool operator !=(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => !left.Equals(right);

    public static bool operator <(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => left.CompareTo(right) < 0;

    public static bool operator <=(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => left.CompareTo(right) <= 0;

    public static bool operator >(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => left.CompareTo(right) > 0;

    public static bool operator >=(TypeIdDecoded<T> left, TypeIdDecoded<T> right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Compares UUIDs of the TypeIds, i.e. the timestamps and then the random parts.
    /// </summary>
    /// <remarks>
    /// All IDs of <typeparamref name="T"/> have the same type, so <see cref="TypeIdDecoded.Comparers.Lex"/> and
    /// <see cref="TypeIdDecoded.Comparers.Timestamp"/> would give the same order. <see cref="TypeIdDecoded.Comparers.Default"/> isn't used.
    /// </remarks>
    public int CompareTo(TypeIdDecoded<T> other) => UuidComparer.Instance.Compare(Id, other.Id);

    public int CompareTo(object? obj)
    {
        if (obj is null)
            return 1;

        return obj is TypeIdDecoded<T> other
            ? CompareTo(other)
            : throw new ArgumentException($"Object must be of type {typeof(TypeIdDecoded<T>)}");
    }

    internal static bool TryConvert(TypeIdDecoded value, out TypeIdDecoded<T> result)
    {
        var isSameType = value.HasType(Prefix.Type);
        result = isSameType ? new(value.Id) : default;
        return isSameType;
    }

    object IGenericTypeIdParser.Parse(string input) => TypeId<T>.Parse(input).Decode();
}
