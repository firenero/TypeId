using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace FastIDs.TypeId;

internal static class Base32
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Encode(in Guid id, Span<char> output)
    {
        if (output.Length < Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Ssse3.IsSupported || AdvSimd.Arm64.IsSupported)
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
        EncodeScalar(hi, lo, MemoryMarshal.AsBytes(output), ScalarPairs.Utf16);
        return Base32Constants.EncodedLength;
    }

    public static int Encode(in Guid id, Span<byte> utf8Output)
    {
        if (utf8Output.Length < Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Ssse3.IsSupported || AdvSimd.Arm64.IsSupported)
        {
            EncodePairs(id, out var first, out var last);
            ref var dest = ref MemoryMarshal.GetReference(utf8Output);
            first.StoreUnsafe(ref dest);
            last.StoreUnsafe(ref dest, 10);
            return Base32Constants.EncodedLength;
        }

        GetBigEndianBits(id, out var hi, out var lo);
        EncodeScalar(hi, lo, utf8Output, ScalarPairs.Utf8);
        return Base32Constants.EncodedLength;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodePairs(in Guid id, out Vector128<byte> first, out Vector128<byte> last)
    {
        // Select two bytes per pair of digits, accounting for Guid's little-endian
        // fields. The first pair has two leading zero bits. Start again at digit 10.
        var source = Unsafe.As<Guid, Vector128<byte>>(ref Unsafe.AsRef(in id));
        var headMask = Vector128.Create((byte)3, 255, 1, 2, 0, 1, 5, 0, 4, 5, 6, 7, 8, 6, 9, 8);
        var tailMask = Vector128.Create((byte)6, 7, 8, 6, 9, 8, 10, 9, 12, 11, 13, 12, 14, 13, 15, 14);

        // Multiply by 2^shift to align each 10-bit pair at bits 15..6.
        var headScale = Vector128.Create((ushort)64, 1, 4, 16, 64, 1, 4, 16);
        var tailScale = Vector128.Create((ushort)1, 4, 16, 64, 1, 4, 16, 64);
        ref var alphabet = ref MemoryMarshal.GetReference(Base32Constants.Utf8Alphabet);
        if (Avx2.IsSupported)
        {
            // VPSHUFB operates independently in each 128-bit lane.
            var shuffled = Avx2.Shuffle(Vector256.Create(source, source), Vector256.Create(headMask, tailMask));
            var pairs = shuffled.AsUInt16() * Vector256.Create(headScale, tailScale);
            var indices = ((pairs >> 11) | ((pairs << 2) & Vector256.Create((ushort)0x1f00))).AsByte();
            var ascii = Lookup32(ref alphabet, indices);
            first = ascii.GetLower();
            last = ascii.GetUpper();
        }
        else
        {
            // .NET 8 lowers Vector128.Shuffle with a local mask to a scalar loop.
            static Vector128<byte> Shuffle(Vector128<byte> value, Vector128<byte> mask) =>
                AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.VectorTableLookup(value, mask) : Ssse3.Shuffle(value, mask);

            var a = Shuffle(source, headMask).AsUInt16() * headScale;
            var b = Shuffle(source, tailMask).AsUInt16() * tailScale;
            var lower = Vector128.LoadUnsafe(ref alphabet);
            var upper = Vector128.LoadUnsafe(ref alphabet, 16);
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
        if (AdvSimd.Arm64.IsSupported)
            return AdvSimd.Arm64.VectorTableLookup((lower, upper), indices);

        return BlendBySign(Ssse3.Shuffle(lower, indices), Ssse3.Shuffle(upper, indices),
            (indices.AsUInt16() << 3).AsByte());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> BlendBySign(Vector128<byte> lower, Vector128<byte> upper, Vector128<byte> mask) =>
        Sse41.IsSupported ? Sse41.BlendVariable(lower, upper, mask)
            : Vector128.ConditionalSelect(Vector128.LessThan(mask.AsSByte(), Vector128<sbyte>.Zero).AsByte(), upper, lower);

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

    // Each 10-bit index selects two consecutive digits, stored in native byte
    // order so both UTF-16 and UTF-8 can use the same unaligned writes.
    private static class ScalarPairs
    {
        public static readonly uint[] Utf16 = Build<char, uint>(Base32Constants.Alphabet);
        public static readonly ushort[] Utf8 = Build<byte, ushort>(Base32Constants.Utf8Alphabet);

        private static TPair[] Build<T, TPair>(ReadOnlySpan<T> alphabet)
            where T : unmanaged where TPair : unmanaged
        {
            var pairs = new TPair[1024];
            var digits = MemoryMarshal.Cast<TPair, T>(pairs.AsSpan());
            for (var i = 0; i < pairs.Length; i++)
            {
                digits[2 * i] = alphabet[i >> 5];
                digits[2 * i + 1] = alphabet[i & 31];
            }
            return pairs;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodeScalar<T>(ulong hi, ulong lo, Span<byte> output, T[] pairs) where T : unmanaged
    {
        ref var table = ref MemoryMarshal.GetArrayDataReference(pairs);
        ref var dest = ref MemoryMarshal.GetReference(output);
        // The first pair carries eight bits. Pair six straddles the two halves.
        WritePair(ref dest, 0, ref table, hi >> 56);
        WritePair(ref dest, 1, ref table, hi >> 46);
        WritePair(ref dest, 2, ref table, hi >> 36);
        WritePair(ref dest, 3, ref table, hi >> 26);
        WritePair(ref dest, 4, ref table, hi >> 16);
        WritePair(ref dest, 5, ref table, hi >> 6);
        WritePair(ref dest, 6, ref table, (hi << 4) | (lo >> 60));
        WritePair(ref dest, 7, ref table, lo >> 50);
        WritePair(ref dest, 8, ref table, lo >> 40);
        WritePair(ref dest, 9, ref table, lo >> 30);
        WritePair(ref dest, 10, ref table, lo >> 20);
        WritePair(ref dest, 11, ref table, lo >> 10);
        WritePair(ref dest, 12, ref table, lo);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePair<T>(ref byte output, int offset, ref T table, ulong bits) where T : unmanaged =>
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref output, offset * Unsafe.SizeOf<T>()), Unsafe.Add(ref table, (int)bits & 1023));

    /// <summary>
    /// Decodes an already validated suffix (see <see cref="IsValid"/>) into a UUID.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Guid DecodeValidated(ReadOnlySpan<char> input)
    {
        if (input.Length != Base32Constants.EncodedLength)
            ThrowOutputTooSmall();

        if (Ssse3.IsSupported || AdvSimd.Arm64.IsSupported)
        {
            Vector128<ulong> first, last;
            if (Avx2.IsSupported)
            {
                var groups = DecodeGroups(PackSuffix256(input));
                first = groups.GetLower();
                last = groups.GetUpper();
            }
            else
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
        var middle = DecodePair(ref s, 6);
        var hi = (DecodePair(ref s, 0) << 56) | (DecodePair(ref s, 1) << 46)
               | (DecodePair(ref s, 2) << 36) | (DecodePair(ref s, 3) << 26)
               | (DecodePair(ref s, 4) << 16) | (DecodePair(ref s, 5) << 6) | (middle >> 4);
        var lo = (middle << 60) | (DecodePair(ref s, 7) << 50) | (DecodePair(ref s, 8) << 40)
               | (DecodePair(ref s, 9) << 30) | (DecodePair(ref s, 10) << 20)
               | (DecodePair(ref s, 11) << 10) | DecodePair(ref s, 12);
        return FromBigEndianBits(hi, lo);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> PackSuffix256(ReadOnlySpan<char> input)
    {
        ref var start = ref Unsafe.As<char, short>(ref MemoryMarshal.GetReference(input));
        return Avx2.PackUnsignedSaturate(Vector256.LoadUnsafe(ref start), Vector256.LoadUnsafe(ref start, 10));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PackSuffix(ReadOnlySpan<char> input, out Vector128<byte> first, out Vector128<byte> last)
    {
        ref var start = ref Unsafe.As<char, short>(ref MemoryMarshal.GetReference(input));
        first = PackUnsignedSaturate(Vector128.LoadUnsafe(ref start), Vector128.LoadUnsafe(ref start, 8));
        last = PackUnsignedSaturate(Vector128.LoadUnsafe(ref start, 10), Vector128.LoadUnsafe(ref start, 18));
    }

    // Narrowing must not turn non-ASCII UTF-16 into valid ASCII by truncation.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> PackUnsignedSaturate(Vector128<short> a, Vector128<short> b) =>
        Sse2.IsSupported ? Sse2.PackUnsignedSaturate(a, b)
            : AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(a), b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> Lookup32(ref byte table, Vector256<byte> indices)
    {
        // VPERMB indexes by the low five bits. With AVX2, look up the low
        // nibble in each half and select by bit 4. All inputs are ASCII.
        if (Avx512Vbmi.VL.IsSupported)
            return Avx512Vbmi.VL.PermuteVar32x8(Vector256.LoadUnsafe(ref table), indices);

        var lower = Vector128.LoadUnsafe(ref table);
        var upper = Vector128.LoadUnsafe(ref table, 16);
        return Avx2.BlendVariable(Avx2.Shuffle(Vector256.Create(lower, lower), indices),
            Avx2.Shuffle(Vector256.Create(upper, upper), indices), (indices.AsUInt16() << 3).AsByte());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ulong> DecodeGroups(Vector256<byte> ascii)
    {
        ref var table = ref MemoryMarshal.GetReference(Base32Constants.DecodingTable);
        var letters = Lookup32(ref Unsafe.Add(ref table, 96), ascii);
        var digits = Avx2.BlendVariable(ascii - Vector256.Create((byte)'0'), letters, (ascii.AsUInt16() << 1).AsByte());
        // Weights [32, 1] and [1024, 1] concatenate 5-bit digits and 10-bit pairs.
        var pairs = Avx2.MultiplyAddAdjacent(digits, Vector256.Create((short)0x0120).AsSByte());
        var quads = Avx2.MultiplyAddAdjacent(pairs, Vector256.Create(0x00010400).AsInt16()).AsUInt64();
        var groups = ((quads & Vector256.Create(0xfffffUL)) << 20) | (quads >>> 32);
        // PACKUSWB interleaves groups starting at digits 0, 10, 8, 18.
        return Avx2.Permute4x64(groups, 0xd8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ulong> DecodeGroups(Vector128<byte> ascii)
    {
        // Join adjacent 5-bit digits into 10-, 20- and finally 40-bit groups.
        Vector128<ulong> quads;
        if (AdvSimd.Arm64.IsSupported)
        {
            var words = LookupLetters(ascii, ascii - Vector128.Create((byte)'0')).AsUInt16();
            var lanes = (((words & Vector128.Create((ushort)31)) << 5) | (words >> 8)).AsUInt32();
            quads = (((lanes & Vector128.Create(1023u)) << 10) | (lanes >> 16)).AsUInt64();
        }
        else
        {
            // For validated ASCII, bit 4 selects the letter table and bit 6
            // distinguishes letters from digits. Blend reads the sign bit.
            ref var table = ref MemoryMarshal.GetReference(Base32Constants.DecodingTable);
            var lower = Ssse3.Shuffle(Vector128.LoadUnsafe(ref table, 96), ascii);
            var upper = Ssse3.Shuffle(Vector128.LoadUnsafe(ref table, 112), ascii);
            var letters = BlendBySign(lower, upper, (ascii.AsUInt16() << 3).AsByte());
            var digits = BlendBySign(ascii - Vector128.Create((byte)'0'), letters, (ascii.AsUInt16() << 1).AsByte());
            var pairs = Ssse3.MultiplyAddAdjacent(digits, Vector128.Create((short)0x0120).AsSByte());
            quads = Sse2.MultiplyAddAdjacent(pairs, Vector128.Create(0x00010400).AsInt16()).AsUInt64();
        }
        // Explicit logical shift avoids scalar shifts on .NET 8 without AVX-512.
        return ((quads & Vector128.Create(0xfffffUL)) << 20) | (quads >>> 32);
    }

    // TBX replaces lanes in the range 96..127 with the decoding table entry.
    // Other lanes keep their numeric value (decode) or validity mask (validation).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> LookupLetters(Vector128<byte> ascii, Vector128<byte> fallback)
    {
        ref var table = ref MemoryMarshal.GetReference(Base32Constants.DecodingTable);
        return AdvSimd.Arm64.VectorTableLookupExtension(fallback,
            (Vector128.LoadUnsafe(ref table, 96), Vector128.LoadUnsafe(ref table, 112)),
            ascii - Vector128.Create((byte)96));
    }

    private static class ScalarDecoder
    {
        public static readonly ushort[] Pairs = Build();

        private static ushort[] Build()
        {
            var pairs = new ushort[128 * 128];
            Array.Fill(pairs, ushort.MaxValue);
            var alphabet = Base32Constants.Alphabet;
            for (var i = 0; i < 1024; i++)
                pairs[alphabet[i >> 5] | (alphabet[i & 31] << 7)] = (ushort)i;
            return pairs;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong DecodePair(ref char start, int index)
    {
        ref var chars = ref Unsafe.Add(ref start, index * 2);
        var word = Unsafe.ReadUnaligned<uint>(ref Unsafe.As<char, byte>(ref chars));
        if (!BitConverter.IsLittleEndian)
            word = (word >> 16) | (word << 16);
        // Close the nine-bit gap between the two seven-bit ASCII codes.
        return ScalarDecoder.Pairs[(word | (word >> 9)) & 0x3fff];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValid(ReadOnlySpan<char> input)
    {
        if (input.Length != Base32Constants.EncodedLength)
            return false;

        if (AdvSimd.Arm64.IsSupported)
        {
            static Vector128<byte> Validate(Vector128<byte> ascii) =>
                LookupLetters(ascii, Vector128.GreaterThan(ascii - Vector128.Create((byte)'0'), Vector128.Create((byte)9)));

            PackSuffix(input, out var first, out var last);
            // Invalid lanes are 0xff, valid ones are at most 31.
            return Vector128.LessThanAll(Validate(first) | Validate(last), Vector128.Create((byte)32));
        }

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

            var ascii = PackSuffix256(input);
            var high = (ascii.AsUInt16() >> 4).AsByte() & Vector256.Create((byte)15);
            var matches = Avx2.Shuffle(Vector256.Create(allowed, allowed), ascii)
                        & Avx2.Shuffle(Vector256.Create(groups, groups), high);
            return Vector256.Equals(matches, Vector256<byte>.Zero) == Vector256<byte>.Zero;
        }

        // Check all four UTF-16 lanes for non-ASCII bits before packing pairs.
        // The last read overlaps the previous one by two chars.
        ref var bytes = ref Unsafe.As<char, byte>(ref MemoryMarshal.GetReference(input));
        var all = Unsafe.ReadUnaligned<ulong>(ref bytes)
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 8))
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 16))
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 24))
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 32))
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 40))
                | Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref bytes, 44));
        if ((all & 0xff80ff80ff80ff80UL) != 0)
            return false;

        ref var s = ref MemoryMarshal.GetReference(input);
        var values = DecodePair(ref s, 0) | DecodePair(ref s, 1) | DecodePair(ref s, 2)
                   | DecodePair(ref s, 3) | DecodePair(ref s, 4) | DecodePair(ref s, 5)
                   | DecodePair(ref s, 6) | DecodePair(ref s, 7) | DecodePair(ref s, 8)
                   | DecodePair(ref s, 9) | DecodePair(ref s, 10) | DecodePair(ref s, 11) | DecodePair(ref s, 12);
        return values < 1024;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> InvalidDigits(Vector128<byte> ascii, Vector128<byte> allowed, Vector128<byte> groups)
    {
        var high = (ascii.AsUInt16() >> 4).AsByte() & Vector128.Create((byte)15);
        var matches = Ssse3.Shuffle(allowed, ascii) & Ssse3.Shuffle(groups, high);
        return Vector128.Equals(matches, Vector128<byte>.Zero);
    }
}
