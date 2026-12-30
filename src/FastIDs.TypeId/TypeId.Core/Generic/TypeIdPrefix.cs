using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace FastIDs.TypeId;

/// <summary>
/// Everything that precedes the suffix in IDs of one entity: the type and the separator, or nothing if the type is empty.
/// </summary>
/// <remarks>
/// It's not generic on purpose. The runtime shares generic code between all reference type arguments, so every access
/// to something that depends on T needs a runtime lookup there. The generic structs only have to look up the instance of this class.
/// <br/><br/>
/// The prefix is always followed by the 26 characters of the suffix, both in the input and in the output. This makes it possible
/// to compare and copy whole vectors of up to 26 elements without handling the tail. The prefix is padded to support it.
/// </remarks>
internal sealed class TypeIdPrefix
{
    private const int MaxLength = TypeIdConstants.MaxTypeLength + 1;

    [InlineArray(MaxLength)]
    private struct Chars
    {
        private ushort _first;
    }

    [InlineArray(MaxLength)]
    private struct Bytes
    {
        private byte _first;
    }

    public readonly string Type;

    /// <summary>
    /// Length of the type and the separator.
    /// </summary>
    public readonly int Length;

    // The vectors are read past the end of the prefix, but never past the end of these buffers.
    // Their size is a multiple of the vector size.
    private readonly Chars _utf16;
    private readonly Chars _utf16Mask;
    private readonly Bytes _utf8;

    public TypeIdPrefix(string type, Type entity)
    {
        Validate(type, entity);

        Type = type;
        Length = type.Length == 0 ? 0 : type.Length + 1;
        for (var i = 0; i < Length; i++)
        {
            var c = i < type.Length ? type[i] : '_';
            _utf16[i] = c;
            _utf16Mask[i] = ushort.MaxValue;
            _utf8[i] = (byte)c;
        }
    }

    /// <summary>
    /// Creates the prefix declared by <see cref="TypeIdAttribute"/> of the entity.
    /// </summary>
    public static TypeIdPrefix Of(Type entity)
    {
        var attribute = entity.GetCustomAttribute<TypeIdAttribute>(inherit: false)
            ?? throw new InvalidOperationException($"{entity} doesn't declare its TypeId type. Add [TypeId(\"...\")] attribute to it.");

        return new(attribute.Type, entity);
    }

    private static void Validate(string? type, Type entity)
    {
        string? error = null;
        if (type is null)
            error = "Type can't be null.";
        else if (type.Length > TypeIdConstants.MaxTypeLength)
            error = $"Type can be at most {TypeIdConstants.MaxTypeLength} characters long.";
        else if (TypeIdParser.ValidateType(type) is var typeError and not TypeIdParser.TypeError.None)
            error = typeError.ToErrorMessage();

        if (error is not null)
            throw new FormatException($"[TypeId] attribute of {entity} has an invalid type. {error}");
    }

    /// <summary>
    /// Checks that <paramref name="input"/> is a valid ID with the prefix.
    /// </summary>
    /// <remarks>
    /// It's static on purpose: an instance method makes parsing in shared generic code about 2 times slower on .NET 10.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValid([NotNullWhen(true)] string? input, TypeIdPrefix prefix)
    {
        // The type of the entity is already validated, so comparing it is enough.
        if (input is null || !prefix.Matches(input))
            return false;

        var suffix = TypeIdSuffix.GetSuffix(input);
        return suffix[0] <= '7' && Base32.IsValid(suffix);
    }

    /// <summary>
    /// Throws an exception that explains why <see cref="IsValid"/> returned false.
    /// </summary>
    [DoesNotReturn]
    public static void ThrowParseError(string? input, TypeIdPrefix prefix)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (TypeId.TryParse(input, out var typeId))
            throw new FormatException($"Expected TypeId of type '{prefix.Type}' but got '{typeId.Type}'.");

        TypeId.ThrowParseError(input);
    }

    /// <summary>
    /// Checks that <paramref name="value"/> consists of the prefix and 26 more characters.
    /// </summary>
    /// <remarks>
    /// There is no loop on purpose: it makes parsing of IDs with long prefixes slower if AVX-512 is not available.
    /// Short prefixes are compared from the start, and the mask excludes the suffix. Long prefixes don't need the mask because
    /// they are covered by blocks counted from both the start and the end. These blocks can overlap.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Matches(string value)
    {
        var length = Length;
        if (value.Length != length + TypeIdConstants.IdLength)
            return false;

        ref var start = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(value.AsSpan()));
        ref var prefix = ref Unsafe.As<Chars, ushort>(ref Unsafe.AsRef(in _utf16));
        ref var mask = ref Unsafe.As<Chars, ushort>(ref Unsafe.AsRef(in _utf16Mask));

        if (Vector512.IsHardwareAccelerated && length >= 32)
        {
            var last = (nuint)length - 32;
            var difference = Difference512(ref start, ref prefix, 0) | Difference512(ref start, ref prefix, last);
            return difference == Vector512<ushort>.Zero;
        }

        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<ushort> difference;
            // Such prefixes are already handled if 512-bit vectors are available.
            if (!Vector512.IsHardwareAccelerated && length >= 32)
            {
                var last = (nuint)length - 16;
                difference = Difference256(ref start, ref prefix, 0) | Difference256(ref start, ref prefix, 16)
                           | Difference256(ref start, ref prefix, last - 16) | Difference256(ref start, ref prefix, last);
            }
            else
            {
                difference = Difference256(ref start, ref prefix, 0) & Vector256.LoadUnsafe(ref mask);
                if (length > 16)
                    difference |= Difference256(ref start, ref prefix, 16) & Vector256.LoadUnsafe(ref mask, 16);
            }
            return difference == Vector256<ushort>.Zero;
        }

        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<ushort> difference;
            if (length <= 16)
            {
                difference = (Difference128(ref start, ref prefix, 0) & Vector128.LoadUnsafe(ref mask))
                           | (Difference128(ref start, ref prefix, 8) & Vector128.LoadUnsafe(ref mask, 8));
            }
            else
            {
                var last = (nuint)length - 8;
                difference = Difference128(ref start, ref prefix, 0) | Difference128(ref start, ref prefix, 8)
                           | Difference128(ref start, ref prefix, last - 8) | Difference128(ref start, ref prefix, last);
                if (length > 32)
                {
                    difference |= Difference128(ref start, ref prefix, 16) | Difference128(ref start, ref prefix, 24)
                                | Difference128(ref start, ref prefix, last - 24) | Difference128(ref start, ref prefix, last - 16);
                }
            }
            return difference == Vector128<ushort>.Zero;
        }

        return MemoryMarshal.CreateReadOnlySpan(ref start, length).SequenceEqual(MemoryMarshal.CreateReadOnlySpan(ref prefix, length));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<ushort> Difference512(ref ushort left, ref ushort right, nuint offset) =>
        Vector512.LoadUnsafe(ref left, offset) ^ Vector512.LoadUnsafe(ref right, offset);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> Difference256(ref ushort left, ref ushort right, nuint offset) =>
        Vector256.LoadUnsafe(ref left, offset) ^ Vector256.LoadUnsafe(ref right, offset);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Difference128(ref ushort left, ref ushort right, nuint offset) =>
        Vector128.LoadUnsafe(ref left, offset) ^ Vector128.LoadUnsafe(ref right, offset);

    /// <summary>
    /// Writes the prefix. Elements after the prefix that belong to the suffix can be overwritten with garbage, so the suffix must be written later.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CopyTo(ref char destination)
    {
        ref var output = ref Unsafe.As<char, ushort>(ref destination);
        ref var prefix = ref Unsafe.As<Chars, ushort>(ref Unsafe.AsRef(in _utf16));
        if (Vector512.IsHardwareAccelerated && Length >= 32)
        {
            var last = (nuint)Length - 32;
            Vector512.LoadUnsafe(ref prefix).StoreUnsafe(ref output);
            Vector512.LoadUnsafe(ref prefix, last).StoreUnsafe(ref output, last);
            return;
        }

        for (nuint i = 0; i < (uint)Length; i += 16)
        {
            if (Vector256.IsHardwareAccelerated)
            {
                Vector256.LoadUnsafe(ref prefix, i).StoreUnsafe(ref output, i);
            }
            else
            {
                Vector128.LoadUnsafe(ref prefix, i).StoreUnsafe(ref output, i);
                Vector128.LoadUnsafe(ref prefix, i + 8).StoreUnsafe(ref output, i + 8);
            }
        }
    }

    /// <inheritdoc cref="CopyTo(ref char)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CopyTo(ref byte utf8Destination)
    {
        ref var prefix = ref Unsafe.As<Bytes, byte>(ref Unsafe.AsRef(in _utf8));
        for (nuint i = 0; i < (uint)Length; i += 16)
            Vector128.LoadUnsafe(ref prefix, i).StoreUnsafe(ref utf8Destination, i);
    }

    public string Format(Guid id) =>
        string.Create(Length + Base32Constants.EncodedLength, new FormatState(this, id), static (span, state) => state.Prefix.Write(state.Id, span));

    // A tuple with a reference type would make string.Create use shared generic code.
    private readonly struct FormatState(TypeIdPrefix prefix, Guid id)
    {
        public readonly TypeIdPrefix Prefix = prefix;
        public readonly Guid Id = id;
    }

    public bool TryFormat(in Guid id, Span<char> destination, out int charsWritten)
    {
        if (destination.Length < Length + Base32Constants.EncodedLength)
        {
            charsWritten = 0;
            return false;
        }

        Write(id, destination);
        charsWritten = Length + Base32Constants.EncodedLength;
        return true;
    }

    public bool TryFormat(in Guid id, Span<byte> utf8Destination, out int bytesWritten)
    {
        if (utf8Destination.Length < Length + Base32Constants.EncodedLength)
        {
            bytesWritten = 0;
            return false;
        }

        CopyTo(ref MemoryMarshal.GetReference(utf8Destination));
        Base32.Encode(id, utf8Destination[Length..]);
        bytesWritten = Length + Base32Constants.EncodedLength;
        return true;
    }

    // The length of the destination must be checked by the caller.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Write(in Guid id, Span<char> destination)
    {
        CopyTo(ref MemoryMarshal.GetReference(destination));
        Base32.Encode(id, destination[Length..]);
    }
}
