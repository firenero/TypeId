using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using FastIDs.TypeId;
using FluentAssertions;

namespace TypeIdTests.TypeIdTests;

[TypeId("user")]
public class User;

[TypeId("user_settings")]
public class UserSettings;

[TypeId("order")]
public class Order;

[TypeId("zeroid")]
public class ZeroId;

[TypeId("maxid")]
public class MaxId;

[TypeId("prefix")]
public class PrefixId;

// Generic code is shared between classes, but it's compiled separately for every struct.
[TypeId("type")]
public struct StructId;

[TypeId("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
public class LongestId;

[TypeId("pre_fix")]
public class UnderscoreId;

[TypeId("")]
public class NoPrefix;

[TypeId("Invalid")]
public class InvalidPrefix;

public class NoAttribute;

public class DerivedUser : User;

[TypeId("admin")]
public class Admin : User;

[TypeId("animal")]
public interface IAnimal;

/// <summary>
/// Runs the shared test cases through the generic TypeIds. Every fixture covers the cases of its type.
/// </summary>
[TestFixture(typeof(NoPrefix))]
[TestFixture(typeof(ZeroId))]
[TestFixture(typeof(MaxId))]
[TestFixture(typeof(PrefixId))]
[TestFixture(typeof(StructId))]
[TestFixture(typeof(LongestId))]
[TestFixture(typeof(UnderscoreId))]
public class GenericTypeIdSpecTests<T>
{
    private static readonly string EntityType = typeof(T).GetCustomAttribute<TypeIdAttribute>()!.Type;

    private static IEnumerable<TestCaseData> ValidIds => TestCases.ValidIds.Where(x => (string)x.Arguments[2]! == EntityType);

    private static IEnumerable<TestCaseData> OtherTypeIds => TestCases.ValidIds.Where(x => (string)x.Arguments[2]! != EntityType);

    [TestCaseSource(nameof(ValidIds))]
    public void Parse_ValidId(string typeIdStr, Guid expectedGuid, string expectedType)
    {
        var typeId = TypeId<T>.Parse(typeIdStr);
        TypeId<T>.TryParse(typeIdStr, out var tryParsed).Should().BeTrue();

        tryParsed.Should().Be(typeId);
        typeId.ToString().Should().Be(typeIdStr);
        typeId.Type.Should().Be(expectedType);
        typeId.Suffix.ToString().Should().Be(typeIdStr[^26..]);
        typeId.Decode().Id.Should().Be(expectedGuid);
    }

    [TestCaseSource(nameof(OtherTypeIds))]
    public void Parse_OtherType(string typeIdStr, Guid expectedGuid, string actualType)
    {
        TypeId<T>.TryParse(typeIdStr, out var typeId).Should().BeFalse();
        typeId.Should().Be(default(TypeId<T>));

        FluentActions.Invoking(() => TypeId<T>.Parse(typeIdStr)).Should().Throw<FormatException>()
            .WithMessage($"Expected TypeId of type '{EntityType}' but got '{actualType}'.");
    }

    [TestCaseSource(typeof(TestCases), nameof(TestCases.InvalidIds))]
    public void Parse_InvalidId(string typeIdStr)
    {
        TypeId<T>.TryParse(typeIdStr, out var typeId).Should().BeFalse();
        typeId.Should().Be(default(TypeId<T>));

        var genericError = FluentActions.Invoking(() => TypeId<T>.Parse(typeIdStr)).Should().Throw<FormatException>().Which;
        var nonGenericError = FluentActions.Invoking(() => TypeId.Parse(typeIdStr)).Should().Throw<FormatException>().Which;
        genericError.Message.Should().Be(nonGenericError.Message);
    }

    [TestCaseSource(nameof(ValidIds))]
    public void Encoded_Format(string typeIdStr, Guid expectedGuid, string expectedType) => VerifyFormat(TypeId<T>.Parse(typeIdStr), typeIdStr);

    [TestCaseSource(nameof(ValidIds))]
    public void Decoded_Format(string typeIdStr, Guid expectedGuid, string expectedType) => VerifyFormat(TypeId<T>.FromUuidV7(expectedGuid), typeIdStr);

    private static void VerifyFormat<TId>(TId id, string expected) where TId : ISpanFormattable, IUtf8SpanFormattable
    {
        id.ToString().Should().Be(expected);
        id.ToString("", null).Should().Be(expected);
        $"{id}".Should().Be(expected);

        var chars = new char[expected.Length];
        id.TryFormat(chars, out var charsWritten, "", null).Should().BeTrue();
        charsWritten.Should().Be(expected.Length);
        new string(chars).Should().Be(expected);
        id.TryFormat(chars.AsSpan(1), out charsWritten, "", null).Should().BeFalse();
        charsWritten.Should().Be(0);

        var bytes = new byte[expected.Length];
        id.TryFormat(bytes, out var bytesWritten, "", null).Should().BeTrue();
        bytesWritten.Should().Be(expected.Length);
        Encoding.UTF8.GetString(bytes).Should().Be(expected);
        id.TryFormat(bytes.AsSpan(1), out bytesWritten, "", null).Should().BeFalse();
        bytesWritten.Should().Be(0);
    }

    [TestCaseSource(nameof(ValidIds))]
    public void Decoded_Components(string typeIdStr, Guid expectedGuid, string expectedType)
    {
        var decoded = TypeIdDecoded<T>.FromUuidV7(expectedGuid);
        var suffix = typeIdStr[^26..];

        decoded.Type.Should().Be(expectedType);
        decoded.Id.Should().Be(expectedGuid);
        decoded.GetSuffix().Should().Be(suffix);

        var chars = new char[26];
        decoded.GetSuffix(chars).Should().Be(26);
        new string(chars).Should().Be(suffix);

        var bytes = new byte[26];
        decoded.GetSuffix(bytes).Should().Be(26);
        Encoding.UTF8.GetString(bytes).Should().Be(suffix);

        decoded.Encode().Should().Be(TypeId<T>.Parse(typeIdStr));
    }

    [TestCaseSource(nameof(ValidIds))]
    public void NonGeneric_RoundTrip(string typeIdStr, Guid expectedGuid, string expectedType)
    {
        var nonGeneric = TypeId.Parse(typeIdStr);
        nonGeneric.ToGeneric<T>().ToNonGeneric().Should().Be(nonGeneric);
        nonGeneric.TryToGeneric<T>(out var generic).Should().BeTrue();
        generic.ToString().Should().Be(typeIdStr);

        var nonGenericDecoded = nonGeneric.Decode();
        nonGenericDecoded.ToGeneric<T>().ToNonGeneric().Should().Be(nonGenericDecoded);
        nonGenericDecoded.TryToGeneric<T>(out var genericDecoded).Should().BeTrue();
        genericDecoded.ToString().Should().Be(typeIdStr);
    }

    [TestCaseSource(nameof(OtherTypeIds))]
    public void NonGeneric_OtherType(string typeIdStr, Guid expectedGuid, string expectedType)
    {
        var nonGeneric = TypeId.Parse(typeIdStr);
        nonGeneric.TryToGeneric<T>(out var generic).Should().BeFalse();
        generic.Should().Be(default(TypeId<T>));
        FluentActions.Invoking(() => nonGeneric.ToGeneric<T>()).Should().Throw<InvalidOperationException>().WithMessage($"*{typeIdStr}*");

        var nonGenericDecoded = nonGeneric.Decode();
        nonGenericDecoded.TryToGeneric<T>(out var genericDecoded).Should().BeFalse();
        genericDecoded.Should().Be(default(TypeIdDecoded<T>));
        FluentActions.Invoking(() => nonGenericDecoded.ToGeneric<T>()).Should().Throw<InvalidOperationException>().WithMessage($"*{typeIdStr}*");
    }

    [Test]
    public void New_CreatesUniqueIncreasingIds()
    {
        var first = TypeId<T>.New();
        var second = TypeIdDecoded<T>.New();

        first.GetTimestamp().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1));
        first.Should().BeLessThan(second);
        first.Encode().Should().BeLessThan(second.Encode());
    }

    [TestCaseSource(nameof(ValidIds))]
    public void TypeConverter_RoundTrip(string typeIdStr, Guid expectedGuid, string expectedType)
    {
        var converter = TypeDescriptor.GetConverter(typeof(TypeId<T>));
        converter.CanConvertFrom(typeof(string)).Should().BeTrue();
        converter.CanConvertTo(typeof(string)).Should().BeTrue();
        converter.ConvertFromInvariantString(typeIdStr).Should().Be(TypeId<T>.Parse(typeIdStr));
        converter.ConvertToInvariantString(TypeId<T>.Parse(typeIdStr)).Should().Be(typeIdStr);

        converter = TypeDescriptor.GetConverter(typeof(TypeIdDecoded<T>));
        converter.CanConvertFrom(typeof(string)).Should().BeTrue();
        converter.CanConvertTo(typeof(string)).Should().BeTrue();
        converter.ConvertFromInvariantString(typeIdStr).Should().Be(TypeId<T>.FromUuidV7(expectedGuid));
        converter.ConvertToInvariantString(TypeId<T>.FromUuidV7(expectedGuid)).Should().Be(typeIdStr);
    }
}

[TestFixture]
public class GenericTypeIdTests
{
    private const string Suffix = "01h455vb4pex5vsknk084sn02q";

    [TestCase("user_settings_" + Suffix)]
    [TestCase("use_" + Suffix)]
    [TestCase("users_" + Suffix)]
    [TestCase("usex_" + Suffix)]
    [TestCase("ser_" + Suffix)]
    [TestCase(Suffix)]
    public void Parse_SimilarType_Rejected(string input)
    {
        TypeId<User>.TryParse(input, out _).Should().BeFalse();
        TypeId.Parse(input).TryToGeneric<User>(out _).Should().BeFalse();
        TypeId.Parse(input).Decode().TryToGeneric<User>(out _).Should().BeFalse();
    }

    [Test]
    public void Parse_PrefixOfTheType_Rejected() => TypeId<UserSettings>.TryParse("user_" + Suffix, out _).Should().BeFalse();

    [Test]
    public void Parse_Null()
    {
        TypeId<User>.TryParse(null, out _).Should().BeFalse();
        FluentActions.Invoking(() => TypeId<User>.Parse(null!)).Should().Throw<ArgumentNullException>();
    }

    [Test]
    public void InvalidPrefix_ExplainsTheProblem()
    {
        FluentActions.Invoking(() => TypeId<InvalidPrefix>.Parse("user_" + Suffix)).Should().Throw<TypeInitializationException>()
            .WithInnerException<FormatException>().WithMessage("*attribute of *InvalidPrefix has an invalid type. Type must contain only*");
        FluentActions.Invoking(() => TypeIdDecoded<InvalidPrefix>.New().ToString()).Should().Throw<TypeInitializationException>()
            .WithInnerException<FormatException>();
    }

    [Test]
    public void NoAttribute_ExplainsTheProblem()
    {
        VerifyNoAttribute<NoAttribute>();
        VerifyNoAttribute<int>();
        // IDs of the derived class would have the same prefix as IDs of the base class but a different type.
        VerifyNoAttribute<DerivedUser>();

        static void VerifyNoAttribute<T>()
        {
            var expected = $"{typeof(T)} doesn't declare its TypeId type.*";
            Verify(() => TypeId<T>.Parse("user_" + Suffix));
            Verify(() => TypeId<T>.TryParse("user_" + Suffix, out _));
            Verify(() => TypeId<T>.New().ToString());
            Verify(() => TypeId.Parse("user_" + Suffix).ToGeneric<T>());
            Verify(() => TypeId.Parse("user_" + Suffix).Decode().TryToGeneric<T>(out _));

            void Verify(Action action) => FluentActions.Invoking(action).Should().Throw<TypeInitializationException>()
                .WithInnerException<InvalidOperationException>().WithMessage(expected);
        }
    }

    [Test]
    public void DerivedClass_UsesItsOwnAttribute()
    {
        TypeId<Admin>.Parse("admin_" + Suffix).Type.Should().Be("admin");
        TypeId<Admin>.TryParse("user_" + Suffix, out _).Should().BeFalse();
    }

    [Test]
    public void Interface_CanHaveIds() => TypeId<IAnimal>.Parse("animal_" + Suffix).Type.Should().Be("animal");

    [TestCase(null)]
    [TestCase("User")]
    [TestCase("_user")]
    [TestCase("user_")]
    [TestCase("usér")]
    [TestCase("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijkl")]
    public void Prefix_InvalidType_Throws(string? type) =>
        FluentActions.Invoking(() => new TypeIdPrefix(type!, typeof(User))).Should().Throw<FormatException>().WithMessage("*attribute of *User has an invalid type.*");

    // The prefix is compared and copied by whole vectors, so check that every length works and nothing around the ID is affected.
    [Test]
    public void Prefix_EveryLength([Range(0, 63)] int typeLength)
    {
        var type = new string(Enumerable.Range(0, typeLength).Select(i => (char)('a' + i % 26)).ToArray());
        var id = new Guid("01890a5d-ac96-774b-bcce-b302099a8057");
        var expected = typeLength == 0 ? Suffix : $"{type}_{Suffix}";
        var prefix = new TypeIdPrefix(type, typeof(User));

        prefix.Matches(expected).Should().BeTrue();
        prefix.Matches(expected + "0").Should().BeFalse();
        prefix.Matches("a" + expected).Should().BeFalse();
        prefix.Matches(expected[1..]).Should().BeFalse();
        for (var i = 0; i < prefix.Length; i++)
        {
            // The second character has the same low byte.
            foreach (var other in new[] { 'z', (char)(expected[i] + 0x100) })
            {
                if (other == expected[i])
                    continue;
                var changed = expected.ToCharArray();
                changed[i] = other;
                prefix.Matches(new string(changed)).Should().BeFalse();
            }
        }

        prefix.Format(id).Should().Be(expected);

        const int margin = 40;
        var chars = Enumerable.Repeat('#', expected.Length + 2 * margin).ToArray();
        prefix.TryFormat(id, chars.AsSpan(margin, expected.Length), out var charsWritten).Should().BeTrue();
        charsWritten.Should().Be(expected.Length);
        new string(chars).Should().Be(new string('#', margin) + expected + new string('#', margin));

        var bytes = Enumerable.Repeat((byte)'#', expected.Length + 2 * margin).ToArray();
        prefix.TryFormat(id, bytes.AsSpan(margin, expected.Length), out var bytesWritten).Should().BeTrue();
        bytesWritten.Should().Be(expected.Length);
        Encoding.ASCII.GetString(bytes).Should().Be(new string('#', margin) + expected + new string('#', margin));

        prefix.TryFormat(id, new char[expected.Length - 1], out _).Should().BeFalse();
        prefix.TryFormat(id, new byte[expected.Length - 1], out _).Should().BeFalse();
    }

    // Differences in every byte of the UUID are differences in every position of the suffix.
    [Test]
    public void EqualityAndComparison_SameAsNonGeneric()
    {
        var random = new Random(42);
        for (var bit = 0; bit < 128; bit++)
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            var left = TypeId<User>.FromUuidV7(new Guid(bytes, true));
            bytes[bit / 8] ^= (byte)(1 << (bit % 8));
            var right = TypeId<User>.FromUuidV7(new Guid(bytes, true));

            Verify(left, right, Math.Sign(left.ToNonGeneric().CompareTo(right.ToNonGeneric())));
            Verify(left, TypeId<User>.FromUuidV7(left.Id), 0);
        }

        static void Verify(TypeIdDecoded<User> left, TypeIdDecoded<User> right, int order)
        {
            var (encodedLeft, encodedRight) = (left.Encode(), right.Encode());

            Math.Sign(left.CompareTo(right)).Should().Be(order);
            Math.Sign(left.CompareTo((object)right)).Should().Be(order);
            Math.Sign(encodedLeft.CompareTo(encodedRight)).Should().Be(order);
            Math.Sign(encodedLeft.CompareTo((object)encodedRight)).Should().Be(order);
            Math.Sign(encodedLeft.ToNonGeneric().CompareTo(encodedRight.ToNonGeneric())).Should().Be(order);

            (left == right, left != right, left.Equals((object)right)).Should().Be((order == 0, order != 0, order == 0));
            (left < right, left <= right, left > right, left >= right).Should().Be((order < 0, order <= 0, order > 0, order >= 0));
            (encodedLeft == encodedRight, encodedLeft != encodedRight, encodedLeft.Equals((object)encodedRight)).Should().Be((order == 0, order != 0, order == 0));
            (encodedLeft < encodedRight, encodedLeft <= encodedRight, encodedLeft > encodedRight, encodedLeft >= encodedRight)
                .Should().Be((order < 0, order <= 0, order > 0, order >= 0));

            if (order == 0)
            {
                left.GetHashCode().Should().Be(right.GetHashCode());
                encodedLeft.GetHashCode().Should().Be(encodedRight.GetHashCode());
            }
        }
    }

    [Test]
    public void OtherEntity_NotEqual()
    {
        var id = Guid.NewGuid();

        TypeId<User>.FromUuidV7(id).Equals((object)TypeId<Order>.FromUuidV7(id)).Should().BeFalse();
        TypeId<User>.FromUuidV7(id).Encode().Equals((object)TypeId<Order>.FromUuidV7(id).Encode()).Should().BeFalse();
        FluentActions.Invoking(() => TypeId<User>.FromUuidV7(id).CompareTo(TypeId<Order>.FromUuidV7(id))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => TypeId<User>.FromUuidV7(id).Encode().CompareTo(TypeId<Order>.FromUuidV7(id).Encode())).Should().Throw<ArgumentException>();
        TypeId<User>.FromUuidV7(id).CompareTo(null).Should().Be(1);
        TypeId<User>.FromUuidV7(id).Encode().CompareTo(null).Should().Be(1);
    }

    [Test]
    public void DictionaryKey()
    {
        var ids = Enumerable.Range(0, 1000).Select(_ => TypeId<User>.New()).ToArray();
        var decoded = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var encoded = ids.Select((id, i) => (id: id.Encode(), i)).ToDictionary(x => x.id, x => x.i);
        encoded.Add(default, -1);

        for (var i = 0; i < ids.Length; i++)
        {
            decoded[TypeId<User>.FromUuidV7(ids[i].Id)].Should().Be(i);
            encoded[TypeId<User>.Parse(ids[i].ToString())].Should().Be(i);
        }
        encoded[default].Should().Be(-1);
    }

    [Test]
    public void GetHashCode_IdsWithSameGuidHashCode_AreDifferent()
    {
        var ids = Enumerable.Range(0, 1000).Select(i => TypeId<User>.FromUuidV7(new Guid(i, 0, 0, BitConverter.GetBytes((long)i)))).ToArray();
        ids.Select(x => x.Id.GetHashCode()).Distinct().Should().HaveCount(1);

        ids.Select(x => x.GetHashCode()).Distinct().Should().HaveCountGreaterThan(990);
        ids.Select(x => x.Encode().GetHashCode()).Distinct().Should().HaveCountGreaterThan(990);
    }

    [Test]
    public void Default_Encoded()
    {
        var id = default(TypeId<User>);

        id.ToString().Should().BeEmpty();
        $"{id}".Should().BeEmpty();
        id.TryFormat(new byte[1], out var bytesWritten, "", null).Should().BeTrue();
        bytesWritten.Should().Be(0);
        id.Type.Should().Be("user");
        id.ToNonGeneric().Should().Be(default(TypeId));
        id.GetHashCode().Should().Be(0);
        FluentActions.Invoking(() => id.Decode()).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => id.Suffix.Length).Should().Throw<InvalidOperationException>();

        var other = TypeId<User>.New().Encode();
        (id == default).Should().BeTrue();
        (id == other).Should().BeFalse();
        (other == id).Should().BeFalse();
        (id < other).Should().BeTrue();
        (other > id).Should().BeTrue();
        id.CompareTo(default).Should().Be(0);
    }

    [Test]
    public void Default_Decoded_IsZeroUuid()
    {
        default(TypeIdDecoded<User>).ToString().Should().Be("user_00000000000000000000000000");
        Unsafe.SizeOf<TypeIdDecoded<User>>().Should().Be(Unsafe.SizeOf<Guid>());
    }

    [Test]
    public void Default_NonGeneric_CannotBeConverted()
    {
        default(TypeId).TryToGeneric<User>(out _).Should().BeFalse();
        default(TypeId).TryToGeneric<NoPrefix>(out _).Should().BeFalse();
        default(TypeIdDecoded).TryToGeneric<User>(out _).Should().BeFalse();
        default(TypeIdDecoded).TryToGeneric<NoPrefix>(out _).Should().BeFalse();
        FluentActions.Invoking(() => default(TypeId).ToGeneric<User>()).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => default(TypeIdDecoded).ToGeneric<User>()).Should().Throw<InvalidOperationException>();
    }
}
