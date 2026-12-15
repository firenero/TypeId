using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace FastIDs.TypeId;

internal static class Base32
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Encode(in Guid id, Span<char> output)
    {
        if (output.Length < Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Sse41.IsSupported)
        {
            EncodePairs(id, out var first, out var last);
            ref var dest = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(output));
            if (Vector256.IsHardwareAccelerated)
            {
                // WidenLower only reads the initialized 128 bits.
                Vector256.WidenLower(first.ToVector256Unsafe()).StoreUnsafe(ref dest);
                Vector256.WidenLower(last.ToVector256Unsafe()).StoreUnsafe(ref dest, 10);
            }
            else
            {
                Vector128.WidenLower(first).StoreUnsafe(ref dest);
                Vector128.WidenUpper(first).StoreUnsafe(ref dest, 8);
                Vector128.WidenLower(last).StoreUnsafe(ref dest, 10);
                Vector128.WidenUpper(last).StoreUnsafe(ref dest, 18);
            }
            return Base32Constants.EncodedLength;
        }

        GetBigEndianBits(id, out var hi, out var lo);
        EncodeImpl(hi, lo, ref MemoryMarshal.GetReference(output), ref MemoryMarshal.GetReference(Base32Constants.Alphabet.AsSpan()));
        return Base32Constants.EncodedLength;
    }

    public static int Encode(in Guid id, Span<byte> utf8Output)
    {
        if (utf8Output.Length < Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Sse41.IsSupported)
        {
            EncodePairs(id, out var first, out var last);
            ref var dest = ref MemoryMarshal.GetReference(utf8Output);
            first.StoreUnsafe(ref dest);
            last.StoreUnsafe(ref dest, 10);
            return Base32Constants.EncodedLength;
        }

        GetBigEndianBits(id, out var hi, out var lo);
        EncodeImpl(hi, lo, ref MemoryMarshal.GetReference(utf8Output), ref MemoryMarshal.GetReference(Base32Constants.Utf8Alphabet));
        return Base32Constants.EncodedLength;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodePairs(in Guid id, out Vector128<byte> first, out Vector128<byte> last)
    {
        // Select two bytes per pair of digits, accounting for Guid's little-endian
        // fields. The first pair has two leading zero bits. Start again at digit 10.
        var source = Unsafe.As<Guid, Vector128<byte>>(ref Unsafe.AsRef(in id));
        // Multiply by 2^shift to align each 10-bit pair at bits 15..6.
        // Keep the masks inline so the .NET 8 JIT recognizes constant shuffles.
        var headScale = Vector128.Create((ushort)64, 1, 4, 16, 64, 1, 4, 16);
        var tailScale = Vector128.Create((ushort)1, 4, 16, 64, 1, 4, 16, 64);
        var a = Vector128.Shuffle(source, Vector128.Create(
            (byte)3, 255, 1, 2, 0, 1, 5, 0, 4, 5, 6, 7, 8, 6, 9, 8)).AsUInt16() * headScale;
        var b = Vector128.Shuffle(source, Vector128.Create(
            (byte)6, 7, 8, 6, 9, 8, 10, 9, 12, 11, 13, 12, 14, 13, 15, 14)).AsUInt16() * tailScale;
        ref var alphabet = ref MemoryMarshal.GetReference(Base32Constants.Utf8Alphabet);
        var lower = Vector128.LoadUnsafe(ref alphabet);
        var upper = Vector128.LoadUnsafe(ref alphabet, 16);
        if (Avx2.IsSupported)
        {
            var pairs = Vector256.Create(a, b);
            var indices = ((pairs >> 11) | ((pairs << 2) & Vector256.Create((ushort)0x1f00))).AsByte();
#if NET10_0_OR_GREATER
            // All indices are in 0..31, so VPERMB can select from the entire alphabet.
            if (Avx512Vbmi.VL.IsSupported)
            {
                var mapped = Vector256.ShuffleNative(Vector256.LoadUnsafe(ref alphabet), indices);
                first = mapped.GetLower();
                last = mapped.GetUpper();
                return;
            }
#endif
            var ascii = Avx2.BlendVariable(Avx2.Shuffle(Vector256.Create(lower, lower), indices),
                Avx2.Shuffle(Vector256.Create(upper, upper), indices), (indices.AsUInt16() << 3).AsByte());
            first = ascii.GetLower();
            last = ascii.GetUpper();
        }
        else
        {
            first = LookupPairs(a, lower, upper);
            last = LookupPairs(b, lower, upper);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> LookupPairs(Vector128<ushort> pairs, Vector128<byte> lower, Vector128<byte> upper)
    {
        // Each word has two digits in bits 15..11 and 10..6. Place one in each
        // byte, then use bit 4 to choose between the two halves of the alphabet.
        var indices = ((pairs >> 11) | ((pairs << 2) & Vector128.Create((ushort)0x1f00))).AsByte();
        return Sse41.BlendVariable(Ssse3.Shuffle(lower, indices), Ssse3.Shuffle(upper, indices),
            (indices.AsUInt16() << 3).AsByte());
    }

    private static void ThrowOutputTooSmall() =>
        throw new FormatException($"Output must be at least {Base32Constants.EncodedLength} chars long.");

    /// <summary>
    /// Reads the UUID as a 128-bit big-endian (RFC 9562 byte order) number split into two halves.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void GetBigEndianBits(in Guid id, out ulong hi, out ulong lo)
    {
        // Guid layout: int _a; short _b; short _c; byte _d.._k.
        // _a, _b, _c are stored in native endianness, _d.._k are stored in RFC order.
        // Two 8-byte loads only: narrower loads at offsets 4/6 can miss store-to-load forwarding
        // when the Guid was just copied with a 16-byte vector store (measurable stall on AMD Zen).
        ref var p = ref Unsafe.As<Guid, byte>(ref Unsafe.AsRef(in id));
        var q0 = Unsafe.ReadUnaligned<ulong>(ref p);
        var q1 = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref p, 8));
        if (BitConverter.IsLittleEndian)
        {
            // q0 = _a | _b << 32 | _c << 48  ->  hi = _a << 32 | _b << 16 | _c
            hi = (q0 << 32) | ((q0 >> 16) & 0xFFFF_0000) | (q0 >> 48);
            lo = BinaryPrimitives.ReverseEndianness(q1);
        }
        else
        {
            hi = q0;
            lo = q1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Guid FromBigEndianBits(ulong hi, ulong lo) =>
        new((uint)(hi >> 32), (ushort)(hi >> 16), (ushort)hi,
            (byte)(lo >> 56), (byte)(lo >> 48), (byte)(lo >> 40), (byte)(lo >> 32),
            (byte)(lo >> 24), (byte)(lo >> 16), (byte)(lo >> 8), (byte)lo);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodeImpl<TChar>(ulong hi, ulong lo, ref TChar o, ref TChar alpha) where TChar : unmanaged
    {
        // alpha points to a 32-entry alphabet and every index below is masked to 0..31.
        // Note: avoid generic-math conversions (TChar.CreateTruncating) here - they don't get inlined in a method this size.

        // 128 bits are encoded as 26 chars: first char holds 3 bits, the rest hold 5 bits each.
        o = Unsafe.Add(ref alpha, (int)(hi >> 61));
        Unsafe.Add(ref o, 1) = Unsafe.Add(ref alpha, (int)(hi >> 56) & 31);
        Unsafe.Add(ref o, 2) = Unsafe.Add(ref alpha, (int)(hi >> 51) & 31);
        Unsafe.Add(ref o, 3) = Unsafe.Add(ref alpha, (int)(hi >> 46) & 31);
        Unsafe.Add(ref o, 4) = Unsafe.Add(ref alpha, (int)(hi >> 41) & 31);
        Unsafe.Add(ref o, 5) = Unsafe.Add(ref alpha, (int)(hi >> 36) & 31);
        Unsafe.Add(ref o, 6) = Unsafe.Add(ref alpha, (int)(hi >> 31) & 31);
        Unsafe.Add(ref o, 7) = Unsafe.Add(ref alpha, (int)(hi >> 26) & 31);
        Unsafe.Add(ref o, 8) = Unsafe.Add(ref alpha, (int)(hi >> 21) & 31);
        Unsafe.Add(ref o, 9) = Unsafe.Add(ref alpha, (int)(hi >> 16) & 31);
        Unsafe.Add(ref o, 10) = Unsafe.Add(ref alpha, (int)(hi >> 11) & 31);
        Unsafe.Add(ref o, 11) = Unsafe.Add(ref alpha, (int)(hi >> 6) & 31);
        Unsafe.Add(ref o, 12) = Unsafe.Add(ref alpha, (int)(hi >> 1) & 31);
        Unsafe.Add(ref o, 13) = Unsafe.Add(ref alpha, (int)((hi << 4) | (lo >> 60)) & 31);
        Unsafe.Add(ref o, 14) = Unsafe.Add(ref alpha, (int)(lo >> 55) & 31);
        Unsafe.Add(ref o, 15) = Unsafe.Add(ref alpha, (int)(lo >> 50) & 31);
        Unsafe.Add(ref o, 16) = Unsafe.Add(ref alpha, (int)(lo >> 45) & 31);
        Unsafe.Add(ref o, 17) = Unsafe.Add(ref alpha, (int)(lo >> 40) & 31);
        Unsafe.Add(ref o, 18) = Unsafe.Add(ref alpha, (int)(lo >> 35) & 31);
        Unsafe.Add(ref o, 19) = Unsafe.Add(ref alpha, (int)(lo >> 30) & 31);
        Unsafe.Add(ref o, 20) = Unsafe.Add(ref alpha, (int)(lo >> 25) & 31);
        Unsafe.Add(ref o, 21) = Unsafe.Add(ref alpha, (int)(lo >> 20) & 31);
        Unsafe.Add(ref o, 22) = Unsafe.Add(ref alpha, (int)(lo >> 15) & 31);
        Unsafe.Add(ref o, 23) = Unsafe.Add(ref alpha, (int)(lo >> 10) & 31);
        Unsafe.Add(ref o, 24) = Unsafe.Add(ref alpha, (int)(lo >> 5) & 31);
        Unsafe.Add(ref o, 25) = Unsafe.Add(ref alpha, (int)lo & 31);
    }

    /// <summary>
    /// Decodes an already validated suffix (see <see cref="IsValid"/>) into a UUID.
    /// </summary>
    public static Guid DecodeValidated(ReadOnlySpan<char> input)
    {
        if (input.Length != Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Sse41.IsSupported)
        {
            Vector128<ulong> first, last;
#if NET10_0_OR_GREATER
            if (Avx512Vbmi.VL.IsSupported)
            {
                // Validated ASCII can be narrowed without saturation. The two
                // overlapping loads cover digits 0..15 and 10..25.
                ref var src = ref Unsafe.As<char, ushort>(ref MemoryMarshal.GetReference(input));
                var ascii = Vector256.Narrow(Vector256.LoadUnsafe(ref src), Vector256.LoadUnsafe(ref src, 10));
                ref var table = ref MemoryMarshal.GetReference(Base32Constants.DecodingTable);
                var letters = Vector256.ShuffleNative(Vector256.LoadUnsafe(ref table, 96), ascii & Vector256.Create((byte)31));
                var digits = Vector256.ConditionalSelect(
                    Vector256.GreaterThan(ascii.AsSByte(), Vector256.Create((sbyte)'9')).AsByte(),
                    letters, ascii - Vector256.Create((byte)'0'));

                // Merge adjacent 5-bit values into 10-, 20- and 40-bit groups.
                var words = digits.AsUInt16();
                var pairs = ((words & Vector256.Create((ushort)31)) << 5) | (words >> 8);
                var lanes = pairs.AsUInt32();
                var quads = (((lanes & Vector256.Create(1023u)) << 10) | (lanes >> 16)).AsUInt64();
                var groups = ((quads & Vector256.Create(0xfffffUL)) << 20) | (quads >>> 32);
                first = groups.GetLower();
                last = groups.GetUpper();
            }
            else
#endif
            {
                PackSuffix(input, out var head, out var tail);
                first = DecodeGroups(head);
                last = DecodeGroups(tail);
            }

            // Each vector holds two 40-bit groups. Take 38 + 26 bits from
            // first (skip two padding bits) and 24 + 40 from last (skip overlap).
            // After shifting, high[0] and high[13] share Guid byte 5. Index 255
            // zeroes unused positions so the shuffles can be ORed in Guid order.
            var high = (first << 2).AsByte();
            var bytes = Vector128.Shuffle(high, Vector128.Create(
                            (byte)1, 2, 3, 4, 12, 0, 10, 11, 255, 255, 255, 255, 255, 255, 255, 255))
                      | Vector128.Shuffle(high, Vector128.Create(
                            (byte)255, 255, 255, 255, 255, 13, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255))
                      | Vector128.Shuffle(last.AsByte(), Vector128.Create(
                            (byte)255, 255, 255, 255, 255, 255, 255, 255, 2, 1, 0, 12, 11, 10, 9, 8));
            return Unsafe.As<Vector128<byte>, Guid>(ref bytes);
        }

        ref var s = ref MemoryMarshal.GetReference(input);
        var d13 = Dec(ref s, 13);
        var hi = (Dec(ref s, 0) << 61) | (Dec(ref s, 1) << 56) | (Dec(ref s, 2) << 51) | (Dec(ref s, 3) << 46)
                 | (Dec(ref s, 4) << 41) | (Dec(ref s, 5) << 36) | (Dec(ref s, 6) << 31) | (Dec(ref s, 7) << 26)
                 | (Dec(ref s, 8) << 21) | (Dec(ref s, 9) << 16) | (Dec(ref s, 10) << 11) | (Dec(ref s, 11) << 6)
                 | (Dec(ref s, 12) << 1) | (d13 >> 4);
        var lo = (d13 << 60) | (Dec(ref s, 14) << 55) | (Dec(ref s, 15) << 50) | (Dec(ref s, 16) << 45)
                 | (Dec(ref s, 17) << 40) | (Dec(ref s, 18) << 35) | (Dec(ref s, 19) << 30) | (Dec(ref s, 20) << 25)
                 | (Dec(ref s, 21) << 20) | (Dec(ref s, 22) << 15) | (Dec(ref s, 23) << 10) | (Dec(ref s, 24) << 5)
                 | Dec(ref s, 25);

        return FromBigEndianBits(hi, lo);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PackSuffix(ReadOnlySpan<char> input, out Vector128<byte> first, out Vector128<byte> last)
    {
        ref var start = ref Unsafe.As<char, short>(ref MemoryMarshal.GetReference(input));
        first = Sse2.PackUnsignedSaturate(Vector128.LoadUnsafe(ref start), Vector128.LoadUnsafe(ref start, 8));
        last = Sse2.PackUnsignedSaturate(Vector128.LoadUnsafe(ref start, 10), Vector128.LoadUnsafe(ref start, 18));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ulong> DecodeGroups(Vector128<byte> ascii)
    {
        // For validated ASCII, bit 4 selects the letter table and bit 6
        // distinguishes letters from digits. Blend reads the sign bit.
        ref var table = ref MemoryMarshal.GetReference(Base32Constants.DecodingTable);
        var lower = Ssse3.Shuffle(Vector128.LoadUnsafe(ref table, 96), ascii);
        var upper = Ssse3.Shuffle(Vector128.LoadUnsafe(ref table, 112), ascii);
        var letters = Sse41.BlendVariable(lower, upper, (ascii.AsUInt16() << 3).AsByte());
        var digits = Sse41.BlendVariable(ascii - Vector128.Create((byte)'0'), letters, (ascii.AsUInt16() << 1).AsByte());

        // Join adjacent 5-bit digits into 10-, 20- and finally 40-bit groups.
        var pairs = Ssse3.MultiplyAddAdjacent(digits, Vector128.Create((short)0x0120).AsSByte());
        var quads = Sse2.MultiplyAddAdjacent(pairs, Vector128.Create(0x00010400).AsInt16()).AsUInt64();
        // Explicit logical shift avoids scalar shifts on .NET 8 without AVX-512.
        return ((quads & Vector128.Create(0xfffffUL)) << 20) | (quads >>> 32);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Dec(ref char s, int i) => Base32Constants.DecodingTable[(byte)Unsafe.Add(ref s, i)];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValid(ReadOnlySpan<char> input)
    {
        if (input.Length != Base32Constants.EncodedLength)
            return false;

        if (Ssse3.IsSupported)
        {
            // Overlapping loads cover the suffix. Saturation maps non-ASCII UTF-16
            // to either a non-ASCII byte or zero, both rejected by the tables.
            // Each low nibble allows a subset of high nibbles 3, 6, 7 (bits 1, 2, 4).
            var allowed = Vector128.Create((byte)5, 7, 7, 7, 7, 3, 7, 7, 7, 5, 6, 2, 0, 2, 2, 0);
            var groups = Vector128.Create((byte)0, 0, 0, 1, 0, 0, 2, 4, 0, 0, 0, 0, 0, 0, 0, 0);
            if (!Avx2.IsSupported)
            {
                PackSuffix(input, out var first, out var last);
                return (InvalidDigits(first, allowed, groups) | InvalidDigits(last, allowed, groups)) == Vector128<byte>.Zero;
            }

            ref var suffix = ref Unsafe.As<char, short>(ref MemoryMarshal.GetReference(input));
            var ascii = Avx2.PackUnsignedSaturate(Vector256.LoadUnsafe(ref suffix), Vector256.LoadUnsafe(ref suffix, 10));
            var high = (ascii.AsUInt16() >> 4).AsByte() & Vector256.Create((byte)15);
            var matches = Avx2.Shuffle(Vector256.Create(allowed, allowed), ascii)
                        & Avx2.Shuffle(Vector256.Create(groups, groups), high);
            return Vector256.Equals(matches, Vector256<byte>.Zero) == Vector256<byte>.Zero;
        }

        return !input.ContainsAnyExcept(Base32Constants.AlphabetValues);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> InvalidDigits(Vector128<byte> ascii, Vector128<byte> allowed, Vector128<byte> groups)
    {
        var high = (ascii.AsUInt16() >> 4).AsByte() & Vector128.Create((byte)15);
        var matches = Ssse3.Shuffle(allowed, ascii) & Ssse3.Shuffle(groups, high);
        return Vector128.Equals(matches, Vector128<byte>.Zero);
    }
}
