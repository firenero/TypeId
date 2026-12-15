using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace FastIDs.TypeId;

internal static class TypeIdParser
{
    private static readonly SearchValues<char> Alphabet = SearchValues.Create("_abcdefghijklmnopqrstuvwxyz");

    public static TypeError ValidateType(ReadOnlySpan<char> type)
    {
        if (type.Length == 0)
            return TypeError.None;
        
        if (type[0] == '_')
            return TypeError.StartsWithUnderscore;
        if (type[^1] == '_')
            return TypeError.EndsWithUnderscore;
        
        // Vectorized version is faster for strings with length >= 8.
        const int vectorizedThreshold = 8;
        if (Vector128.IsHardwareAccelerated && type.Length >= vectorizedThreshold)
            return type.ContainsAnyExcept(Alphabet) ? TypeError.InvalidChar : TypeError.None;
        
        // Fallback to scalar version for strings with length < 8 or when hardware intrinsics are not available.
        foreach (var c in type)
        {
            var isValidChar = c is >= 'a' and <= 'z' or '_';
            if (!isValidChar)
                return TypeError.InvalidChar;
        }

        return TypeError.None;
    }

    private static bool IsValidScalar(ReadOnlySpan<char> type)
    {
        if (type.Length < 4)
            return ValidateType(type) == TypeError.None;
        if (type[0] == '_' || type[^1] == '_')
            return false;

        ref var start = ref Unsafe.As<char, byte>(ref MemoryMarshal.GetReference(type));
        if (type.Length < 8)
            return InvalidLetters(ref start, (type.Length - 4) * 2) == 0;

        var last = (type.Length - 8) * 2;
        ulong invalid = 0;
        for (var i = 0; i < last; i += 16)
            invalid |= InvalidLetters(ref Unsafe.Add(ref start, i), 8);
        return (invalid | InvalidLetters(ref Unsafe.Add(ref start, last), 8)) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong InvalidLetters(ref byte start, int offset)
    {
        var a = Unsafe.ReadUnaligned<ulong>(ref start);
        var b = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref start, offset));
        var nonAscii = (a | b) & 0xff80ff80ff80ff80UL;
        var chars = a | (b << 8);
        // Eight independent ASCII lanes. The inclusive range '_'..'z' has
        // exactly one hole. Subtracting one flags any zero byte after XOR.
        const ulong ones = 0x0101010101010101UL;
        var outside = ~(chars + ones * (128 - '_')) | (chars + ones * (127 - 'z'));
        var backtick = (chars ^ (ones * '`')) - ones;
        return nonAscii | ((outside | backtick) & (ones * 128));
    }

    public enum TypeError
    {
        None,
        StartsWithUnderscore,
        EndsWithUnderscore,
        InvalidChar,
    }
    
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ToErrorMessage(this TypeError error) => error switch
    {
        TypeError.None => "",
        TypeError.StartsWithUnderscore => "Type can't start with an underscore.",
        TypeError.EndsWithUnderscore => "Type can't end with an underscore.",
        TypeError.InvalidChar => "Type must contain only lowercase letters and underscores.",
        _ => "Unknown type error."
    };

    // Called after checking the separator and suffix length. The suffix provides
    // enough space for a full vector load even with a one-character prefix.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValidPrefix(string input, int length)
    {
        if (!Vector256.IsHardwareAccelerated && !Sse2.IsSupported && !AdvSimd.Arm64.IsSupported)
            return IsValidScalar(input.AsSpan(0, length));

        if (input[0] == '_' || input[length - 1] == '_')
            return false;

        ref var start = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(input.AsSpan()));
        if (!Vector256.IsHardwareAccelerated)
        {
            for (var i = 0; ; i += 16)
            {
                var a = Vector128.LoadUnsafe(ref start, (nuint)i);
                var b = Vector128.LoadUnsafe(ref start, (nuint)(i + 8));
                var bytes = Base32.PackUnsignedSaturate(a.AsInt16(), b.AsInt16());
                var letters = Vector128.LessThanOrEqual(bytes - Vector128.Create((byte)'a'), Vector128.Create((byte)25));
                var valid = letters | Vector128.Equals(bytes, Vector128.Create((byte)'_'));
                var remaining = length - i;
                if (remaining <= 16)
                {
                    if (AdvSimd.Arm64.IsSupported)
                    {
                        // Ignore the separator and suffix without emulating an x86 movemask.
                        var indices = Vector128.Create((byte)0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);
                        return (valid | Vector128.GreaterThanOrEqual(indices, Vector128.Create((byte)remaining))) == Vector128<byte>.AllBitsSet;
                    }
                    return (~valid.ExtractMostSignificantBits() & ((1u << remaining) - 1)) == 0;
                }
                if (valid != Vector128<byte>.AllBitsSet)
                    return false;
            }
        }

        if (Avx512BW.IsSupported && length >= 32)
        {
            // Two overlapping blocks cover every legal prefix up to 63 chars.
            var first = Vector512.LoadUnsafe(ref start);
            var last = Vector512.LoadUnsafe(ref start, (nuint)(length - 32));
            var bytes = Avx512BW.PackUnsignedSaturate(first.AsInt16(), last.AsInt16());
            var letters = Vector512.LessThanOrEqual(bytes - Vector512.Create((byte)'a'), Vector512.Create((byte)25));
            return (letters | Vector512.Equals(bytes, Vector512.Create((byte)'_'))) == Vector512<byte>.AllBitsSet;
        }

        // Cover 33..63 characters with overlapping blocks and no tail mask.
        if (!Avx512BW.IsSupported && length > 32)
        {
            static Vector256<ushort> Valid(Vector256<ushort> x) =>
                Vector256.LessThanOrEqual(x - Vector256.Create((ushort)'a'), Vector256.Create((ushort)25))
                | Vector256.Equals(x, Vector256.Create((ushort)'_'));

            var first = Valid(Vector256.LoadUnsafe(ref start)) & Valid(Vector256.LoadUnsafe(ref start, 16));
            var last = Valid(Vector256.LoadUnsafe(ref start, (nuint)(length - 16)));
            if (length > 48)
                last &= Valid(Vector256.LoadUnsafe(ref start, 32));
            return (first & last) == Vector256<ushort>.AllBitsSet;
        }

        var offset = 0;
        while (true)
        {
            var chars = Vector256.LoadUnsafe(ref start, (nuint)offset);
            var valid = Vector256.LessThanOrEqual(chars - Vector256.Create((ushort)'a'), Vector256.Create((ushort)25))
                      | Vector256.Equals(chars, Vector256.Create((ushort)'_'));
            if (length <= 16)
                return (~valid.ExtractMostSignificantBits() & ((1u << length) - 1)) == 0;
            if (valid != Vector256<ushort>.AllBitsSet)
                return false;
            offset += 16;
            length -= 16;
        }
    }
}
