using System;
using System.Buffers.Binary;
using System.Text;
using FastIDs.TypeId;

namespace TypeIdTests.TypeIdTests;

[TestFixture]
public class CodecTests
{
    [Test]
    public void DecodedValues_KeepDistinctPrefixesAcrossReads()
    {
        var left = TypeId.FromUuidV7("line_item", Guid.Empty).Encode().Decode();
        var right = TypeId.FromUuidV7("line_user", Guid.Empty).Encode().Decode();
        Assert.AreEqual("line_item", left.Type);
        Assert.AreEqual("line_user", right.Type);
        Assert.AreEqual("line_item", left.Type);
        Assert.IsTrue(left.HasType("line_item"));
        Assert.IsFalse(left.HasType("line_user".AsSpan()));
        Assert.AreNotEqual(left, right);
        Assert.Less(TypeIdDecoded.Comparers.Lex.Compare(left, right), 0);
        Assert.Less(TypeIdDecoded.Comparers.Timestamp.Compare(left, right), 0);
        Assert.AreNotEqual(default(TypeIdDecoded), TypeId.FromUuidV7("", Guid.Empty).Encode().Decode());
    }

    [Test]
    public void Prefix_OnlyAcceptsLettersAndInternalUnderscores()
    {
        var chars = TypeId.FromUuidV7(new string('a', 17), Guid.Empty).ToString().ToCharArray();
        for (var i = 0; i <= char.MaxValue; i++)
        {
            chars[6] = (char)i;
            var valid = i is >= 'a' and <= 'z' or '_';
            if (TypeId.TryParse(new string(chars), out _) != valid)
                Assert.Fail($"Unexpected result for U+{i:X4}");
        }
    }

    [Test]
    public void DecodedValues_WithChangingPrefixes_FormatIntoCallerBuffers()
    {
        Span<char> chars = stackalloc char[90];
        Span<byte> bytes = stackalloc byte[90];
        for (var i = 0; i <= 63; i++)
        {
            var original = TypeId.FromUuidV7(new string('x', i), Guid.NewGuid());
            var text = original.ToString();
            var decoded = TypeId.Parse(text).Decode();
            Assert.AreEqual(original.Id, decoded.Id);
            Assert.AreEqual(original, decoded);
            Assert.AreEqual(original.GetHashCode(), decoded.GetHashCode());
            Assert.IsTrue(decoded.TryFormat(chars, out var count, default, null));
            Assert.AreEqual(text, chars[..count].ToString());
            Assert.IsTrue(decoded.TryFormat(bytes, out count, default, null));
            Assert.AreEqual(text, Encoding.ASCII.GetString(bytes[..count]));
        }
    }

    [Test]
    public void SuffixWrites_StayInsideUnalignedDestinations()
    {
        var id = TypeId.FromUuidV7("line_item", new Guid("01890a5d-ac96-774b-bcce-b302099a8057"));
        var expected = "!" + id.GetSuffix() + "!";
        Span<byte> bytes = stackalloc byte[28];
        Span<char> chars = stackalloc char[28];
        bytes.Fill((byte)'!');
        chars.Fill('!');

        Assert.AreEqual(26, id.GetSuffix(bytes[1..^1]));
        Assert.AreEqual(26, id.GetSuffix(chars[1..^1]));
        Assert.AreEqual(expected, Encoding.ASCII.GetString(bytes));
        Assert.AreEqual(expected, chars.ToString());
    }

    [Test]
    public void DecodedId_ReencodesFromPrefixAndGuid()
    {
        var original = TypeId.FromUuidV7("line_item", Guid.Empty);
        var text = original.ToString();
        var decoded = TypeId.Parse(text).Decode();

        Assert.AreEqual(text, decoded.ToString());
        var reencoded = decoded.Encode().ToString();
        Assert.AreEqual(text, reencoded);
        Assert.AreNotSame(text, reencoded);
        Assert.AreEqual(original, decoded);
        Assert.AreEqual(original.GetHashCode(), decoded.GetHashCode());
    }

    [Test]
    public void EveryPrefixLength_RoundTripsRandomBits()
    {
        var random = new Random(42);
        Span<byte> bytes = stackalloc byte[16];
        Span<byte> suffix = stackalloc byte[26];
        Span<char> reference = stackalloc char[26];
        for (var i = 0; i < 2048; i++)
        {
            random.NextBytes(bytes);
            var id = new Guid(bytes);
            var length = i % 64;
            var prefix = length < 3 ? new string('z', length) : "a" + new string('_', length - 2) + "z";
            var value = TypeId.FromUuidV7(prefix, id);
            value.GetSuffix(suffix);
            id.TryWriteBytes(bytes, bigEndian: true, out _);
            var bits = BinaryPrimitives.ReadUInt128BigEndian(bytes);
            for (var j = 25; j >= 0; j--)
            {
                reference[j] = "0123456789abcdefghjkmnpqrstvwxyz"[(int)(bits & 31)];
                bits >>= 5;
            }
            Assert.AreEqual(reference.ToString(), Encoding.ASCII.GetString(suffix));
            var expected = (prefix.Length == 0 ? "" : prefix + "_") + reference.ToString();
            Assert.AreEqual(expected, value.ToString());
            var decoded = TypeId.Parse(expected).Decode();
            Assert.AreEqual(id, decoded.Id);
            Assert.AreEqual(prefix, decoded.Type);
            Assert.AreEqual(expected, decoded.ToString());
        }
    }

    [Test]
    public void Suffix_OnlyAcceptsBase32Characters()
    {
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var chars = new string('0', 26).ToCharArray();
        for (var i = 0; i <= char.MaxValue; i++)
        {
            chars[13] = (char)i;
            if (TypeId.TryParse(new string(chars), out _) != alphabet.Contains((char)i))
                Assert.Fail($"Unexpected result for U+{i:X4}");
        }
    }

    [Test]
    public void InvalidCharacters_AreRejectedAtEveryPosition()
    {
        for (var length = 0; length <= 63; length++)
        {
            var text = TypeId.FromUuidV7(new string('a', length), Guid.Empty).ToString();
            for (var i = 0; i < text.Length; i++)
            {
                var invalid = text.ToCharArray();
                invalid[i] = '\u0161';
                Assert.IsFalse(TypeId.TryParse(new string(invalid), out _));
            }
        }
    }
}
