using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace FastIDs.TypeId;

/// <summary>
/// <see cref="TypeId"/> that can only contain IDs of <typeparamref name="T"/>. IDs of different entities can't be mixed up at compile time.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to. It must declare the type part of the ID with <see cref="TypeIdAttribute"/>.</typeparam>
/// <remarks>
/// Example TypeId format:
/// <code>
///   user_2x4y6z8a0b1c2d3e4f5g6h7j8k
///   └──┘ └────────────────────────┘
///   type    uuid suffix (base32)
/// </code>
/// The default value contains no ID. It's formatted as an empty string.
/// </remarks>
[TypeConverter(typeof(GenericTypeIdTypeConverter))]
[StructLayout(LayoutKind.Auto)]
public readonly struct TypeId<T> : IEquatable<TypeId<T>>, ISpanFormattable, IUtf8SpanFormattable, IComparable<TypeId<T>>, IComparable, IGenericTypeIdParser
{
    // Statics of this type are cheaper to access from shared generic code than statics of another generic type.
    private static readonly TypeIdPrefix Prefix = TypeIdPrefix.Of(typeof(T));

    private readonly string? _str;

    internal TypeId(string? str)
    {
        _str = str;
    }

    /// <summary>
    /// A type component of the TypeId. It's the same for all IDs of <typeparamref name="T"/>.
    /// </summary>
    public string Type => Prefix.Type;

    /// <summary>
    /// An encoded UUIDv7 component of the TypeId.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the TypeId is the default value.</exception>
    public ReadOnlySpan<char> Suffix => TypeIdSuffix.GetSuffix(_str);

    /// <summary>
    /// Decodes the TypeId into <see cref="TypeIdDecoded{T}"/> struct.
    /// </summary>
    /// <returns>Decoded TypeId.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the TypeId is the default value.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TypeIdDecoded<T> Decode() => new(Base32.DecodeValidated(TypeIdSuffix.GetSuffix(_str)));

    /// <summary>
    /// Converts the TypeId to <see cref="TypeId"/> that can contain IDs of any type.
    /// </summary>
    /// <returns>The same TypeId without compile-time information about its type.</returns>
    public TypeId ToNonGeneric() => new(_str!);

    /// <summary>
    /// Returns a string representation of the TypeId.
    /// </summary>
    /// <returns>A string representation of the TypeId.</returns>
    public override string ToString() => _str ?? "";

    /// <summary>
    /// Returns a string representation of the TypeId.
    /// </summary>
    /// <param name="format">Format string. Can be empty.</param>
    /// <param name="formatProvider">Format provider. Can be null.</param>
    /// <returns>Formatted string representation of the TypeId.</returns>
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
        new TypeId(ToString()).TryFormat(destination, out charsWritten, format, provider);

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
        new TypeId(ToString()).TryFormat(utf8Destination, out bytesWritten, format, provider);

    /// <summary>
    /// Generates new TypeId with a random UUIDv7.
    /// </summary>
    /// <returns>New TypeId of <typeparamref name="T"/> with a random UUIDv7.</returns>
    public static TypeIdDecoded<T> New() => TypeIdDecoded<T>.New();

    /// <summary>
    /// Creates TypeId with the specified UUIDv7.
    /// </summary>
    /// <param name="uuidV7">UUIDv7 ID part of the TypeId.</param>
    /// <returns>TypeId of <typeparamref name="T"/> with the specified UUIDv7.</returns>
    /// <remarks>
    /// <paramref name="uuidV7"/> must be a valid UUIDv7. <see cref="Guid.NewGuid"/> method generates UUIDv4 which is not valid UUIDv7.
    /// </remarks>
    public static TypeIdDecoded<T> FromUuidV7(Guid uuidV7) => TypeIdDecoded<T>.FromUuidV7(uuidV7);

    /// <summary>
    /// Parses the specified string into a TypeId.
    /// </summary>
    /// <param name="input">String representation of the TypeId.</param>
    /// <returns>TypeId instance.</returns>
    /// <exception cref="FormatException">Thrown when the specified string is not a valid TypeId or has a type different from the type of <typeparamref name="T"/>.</exception>
    /// <remarks>
    /// Example TypeId format:
    /// <code>
    ///   user_2x4y6z8a0b1c2d3e4f5g6h7j8k
    ///   └──┘ └────────────────────────┘
    ///   type    uuid suffix (base32)
    /// </code>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TypeId<T> Parse(string input)
    {
        if (!TypeIdPrefix.IsValid(input, Prefix))
            TypeIdPrefix.ThrowParseError(input, Prefix);

        return new(input);
    }

    /// <summary>
    /// Tries to parse the specified string into a TypeId.
    /// </summary>
    /// <param name="input">String representation of the TypeId.</param>
    /// <param name="result">Contains parsed TypeId if the method returns true.</param>
    /// <returns>True if the specified string is a valid TypeId and has the type of <typeparamref name="T"/>; otherwise, false.</returns>
    /// <remarks>
    /// Example TypeId format:
    /// <code>
    ///   user_2x4y6z8a0b1c2d3e4f5g6h7j8k
    ///   └──┘ └────────────────────────┘
    ///   type    uuid suffix (base32)
    /// </code>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryParse([NotNullWhen(true)] string? input, out TypeId<T> result)
    {
        var isValid = TypeIdPrefix.IsValid(input, Prefix);
        result = new(isValid ? input : null);
        return isValid;
    }

    public bool Equals(TypeId<T> other) => TypeIdSuffix.Equals(_str, other._str);

    public override bool Equals(object? obj) => obj is TypeId<T> other && Equals(other);

    public override int GetHashCode() => TypeIdSuffix.GetHashCode(_str);

    public static bool operator ==(TypeId<T> left, TypeId<T> right) => left.Equals(right);

    public static bool operator !=(TypeId<T> left, TypeId<T> right) => !left.Equals(right);

    public static bool operator <(TypeId<T> left, TypeId<T> right) => left.CompareTo(right) < 0;

    public static bool operator <=(TypeId<T> left, TypeId<T> right) => left.CompareTo(right) <= 0;

    public static bool operator >(TypeId<T> left, TypeId<T> right) => left.CompareTo(right) > 0;

    public static bool operator >=(TypeId<T> left, TypeId<T> right) => left.CompareTo(right) >= 0;

    public int CompareTo(TypeId<T> other) => TypeIdSuffix.Compare(_str, other._str);

    public int CompareTo(object? obj)
    {
        if (obj is null)
            return 1;

        return obj is TypeId<T> other
            ? CompareTo(other)
            : throw new ArgumentException($"Object must be of type {typeof(TypeId<T>)}");
    }

    internal static bool TryConvert(string? value, out TypeId<T> result)
    {
        var isSameType = value is not null && Prefix.Matches(value);
        result = new(isSameType ? value : null);
        return isSameType;
    }

    object IGenericTypeIdParser.Parse(string input) => Parse(input);
}
