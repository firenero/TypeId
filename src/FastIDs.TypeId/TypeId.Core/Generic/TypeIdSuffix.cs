using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace FastIDs.TypeId;

/// <summary>
/// Operations of <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> that only need the suffix. See <see cref="TypeIdPrefix"/> for the rest.
/// </summary>
/// <remarks>
/// IDs of the same entity have the same prefix, so it's enough to look at the suffixes. A null string is the default value.
/// <br/><br/>
/// It's not a part of the generic structs on purpose, see the remarks of <see cref="TypeIdPrefix"/>.
/// </remarks>
internal static class TypeIdSuffix
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ReadOnlySpan<char> GetSuffix(string? value)
    {
        if (value is null)
            ThrowDefaultValue();

        return value.AsSpan(value.Length - TypeIdConstants.IdLength, TypeIdConstants.IdLength);
    }

    [DoesNotReturn]
    private static void ThrowDefaultValue() =>
        throw new InvalidOperationException("The default TypeId doesn't contain an ID.");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Equals(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null)
            return false;

        return GetSuffix(left).SequenceEqual(GetSuffix(right));
    }

    public static int Compare(string? left, string? right)
    {
        if (!Vector256.IsHardwareAccelerated || left is null || right is null)
            return string.CompareOrdinal(left, right);

        ref var x = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(GetSuffix(left)));
        ref var y = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(GetSuffix(right)));

        // Two overlapping blocks cover the suffix. Find the first difference.
        const int lastBlock = TypeIdConstants.IdLength - 16;
        var offset = 0;
        var equal = Vector256.Equals(Vector256.LoadUnsafe(ref x), Vector256.LoadUnsafe(ref y)).ExtractMostSignificantBits();
        if (equal == ushort.MaxValue)
        {
            offset = lastBlock;
            equal = Vector256.Equals(Vector256.LoadUnsafe(ref x, lastBlock), Vector256.LoadUnsafe(ref y, lastBlock)).ExtractMostSignificantBits();
            if (equal == ushort.MaxValue)
                return 0;
        }

        offset += BitOperations.TrailingZeroCount(~equal);
        return Unsafe.Add(ref x, offset) - Unsafe.Add(ref y, offset);
    }

    // Decoding and hashing the UUID is faster than hashing 26 characters.
    public static int GetHashCode(string? value) => value is null ? 0 : GetHashCode(Base32.DecodeValidated(GetSuffix(value)));

    // Guid.GetHashCode is a XOR of the same integers, so it's trivial to create many IDs with the same hash code.
    // IDs often come from user input, so use HashCode that is seeded per process.
    public static int GetHashCode(in Guid id)
    {
        ref var parts = ref Unsafe.As<Guid, int>(ref Unsafe.AsRef(in id));
        return HashCode.Combine(parts, Unsafe.Add(ref parts, 1), Unsafe.Add(ref parts, 2), Unsafe.Add(ref parts, 3));
    }
}
