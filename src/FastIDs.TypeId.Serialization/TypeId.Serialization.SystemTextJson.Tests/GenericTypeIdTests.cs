using System.Text.Json;
using FluentAssertions;

namespace FastIDs.TypeId.Serialization.SystemTextJson.Tests;

[TestFixture]
public class GenericTypeIdTests
{
    private const string Suffix = "01h455vb4pex5vsknk084sn02q";
    private const string UserIdStr = "user_" + Suffix;
    private const string PointIdStr = "point_" + Suffix;
    private static readonly TypeId<User> UserId = TypeId<User>.Parse(UserIdStr);
    private static readonly TypeId<Point> PointId = TypeId<Point>.Parse(PointIdStr);

    private readonly JsonSerializerOptions _options = new JsonSerializerOptions().ConfigureForTypeId();

    [TypeId("user")]
    public class User;

    [TypeId("order")]
    public class Order;

    [TypeId("point")]
    public struct Point;

    [TypeId("")]
    public class NoPrefix;

    [TypeId("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijk")]
    public class LongestPrefix;

    private record Encoded(TypeId<User> Id, TypeId<User>? Optional, TypeId<Point>[] Items);

    private record Decoded(TypeIdDecoded<User> Id, TypeIdDecoded<User>? Optional, TypeIdDecoded<Point>[] Items);

    [Test]
    public void Plain_RoundTrip()
    {
        VerifyRoundTrip(UserId, $"\"{UserIdStr}\"");
        VerifyRoundTrip(UserId.Decode(), $"\"{UserIdStr}\"");
    }

    [Test]
    public void NoPrefix_RoundTrip()
    {
        VerifyRoundTrip(TypeId<NoPrefix>.Parse(Suffix), $"\"{Suffix}\"");
        VerifyRoundTrip(TypeId<NoPrefix>.Parse(Suffix).Decode(), $"\"{Suffix}\"");
    }

    [Test]
    public void LongestPrefix_RoundTrip()
    {
        var id = TypeId<LongestPrefix>.New();

        VerifyRoundTrip(id, $"\"{id}\"");
        VerifyRoundTrip(id.Encode(), $"\"{id}\"");
        VerifyRoundTrip(new Dictionary<TypeIdDecoded<LongestPrefix>, int> { [id] = 1 }, $"{{\"{id}\":1}}");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Properties_RoundTrip(bool hasValue)
    {
        var json = $$"""{"Id":"{{UserIdStr}}","Optional":{{(hasValue ? $"\"{UserIdStr}\"" : "null")}},"Items":["{{PointIdStr}}"]}""";

        VerifyRoundTrip(new Encoded(UserId, hasValue ? UserId : null, [PointId]), json);
        VerifyRoundTrip(new Decoded(UserId.Decode(), hasValue ? UserId.Decode() : null, [PointId.Decode()]), json);
    }

    [Test]
    public void DictionaryKey_RoundTrip()
    {
        VerifyRoundTrip(new Dictionary<TypeId<User>, int> { [UserId] = 1 }, $"{{\"{UserIdStr}\":1}}");
        VerifyRoundTrip(new Dictionary<TypeIdDecoded<User>, int> { [UserId.Decode()] = 1 }, $"{{\"{UserIdStr}\":1}}");
    }

    [Test]
    public void ExplicitConverters_WorkWithoutFactory()
    {
        var options = new JsonSerializerOptions { Converters = { new TypeIdConverter<Point>(), new TypeIdDecodedConverter<Point>() } };

        JsonSerializer.Serialize(PointId, options).Should().Be($"\"{PointIdStr}\"");
        JsonSerializer.Deserialize<TypeIdDecoded<Point>>($"\"{PointIdStr}\"", options).Should().Be(PointId.Decode());
    }

    [Test]
    public void SameJsonAsNonGeneric()
    {
        JsonSerializer.Serialize(UserId, _options).Should().Be(JsonSerializer.Serialize(UserId.ToNonGeneric(), _options));
        JsonSerializer.Serialize(UserId.Decode(), _options).Should().Be(JsonSerializer.Serialize(UserId.Decode().ToNonGeneric(), _options));
        JsonSerializer.Serialize(default(TypeId<User>), _options).Should().Be(JsonSerializer.Serialize(default(TypeId), _options));
    }

    [Test]
    public void Default_IsNull()
    {
        VerifyRoundTrip(default(TypeId<User>), "null");
        VerifyRoundTrip(default(TypeIdDecoded<User>), "null");
        VerifyRoundTrip(default(TypeIdDecoded<NoPrefix>), "null");
        JsonSerializer.Serialize(new Decoded(default, default(TypeIdDecoded<User>), [default]), _options).Should().Be("""{"Id":null,"Optional":null,"Items":[null]}""");
    }

    [Test]
    public void Default_CannotBePropertyName()
    {
        Verify(new Dictionary<TypeId<User>, int> { [default] = 1 });
        Verify(new Dictionary<TypeIdDecoded<User>, int> { [default] = 1 });

        void Verify<T>(T value) => FluentActions.Invoking(() => JsonSerializer.Serialize(value, _options)).Should().Throw<JsonException>().WithMessage("*default*");
    }

    [Test]
    public void EmptyUuid_IsReadAsDefault() =>
        JsonSerializer.Deserialize<TypeIdDecoded<User>>("\"user_00000000000000000000000000\"", _options).Should().Be(default(TypeIdDecoded<User>));

    [TestCase("\"order_" + Suffix + "\"", "Expected TypeId of type 'user' but got 'order'.*")]
    [TestCase("\"user_01h455vb4pex5vsknk084sn02L\"", null)]
    [TestCase("\"" + Suffix + "\"", null)]
    [TestCase("\"\"", null)]
    [TestCase("5", null)]
    [TestCase("{}", null)]
    public void InvalidValue_ThrowsJsonExceptionWithPath(string value, string? message)
    {
        var json = $"{{\n\"Id\": {value}}}";

        Verify(() => JsonSerializer.Deserialize<Encoded>(json, _options));
        Verify(() => JsonSerializer.Deserialize<Decoded>(json, _options));

        void Verify(Action action) => action.Should().Throw<JsonException>()
            .Where(x => x.LineNumber == 1 && x.BytePositionInLine != null && x.Path == "$.Id")
            .WithMessage(message ?? "*");
    }

    [Test]
    public void InvalidPropertyName_ThrowsJsonExceptionWithPath()
    {
        const string json = $"{{\"order_{Suffix}\": 1}}";

        Verify(() => JsonSerializer.Deserialize<Dictionary<TypeId<User>, int>>(json, _options));
        Verify(() => JsonSerializer.Deserialize<Dictionary<TypeIdDecoded<User>, int>>(json, _options));

        static void Verify(Action action) => action.Should().Throw<JsonException>()
            .Where(x => x.Path == $"$.order_{Suffix}")
            .WithInnerException<FormatException>();
    }

    [Test]
    public void Factory_OnlyConvertsGenericTypeIds()
    {
        var factory = new GenericTypeIdConverterFactory();

        factory.CanConvert(typeof(TypeId<Order>)).Should().BeTrue();
        factory.CanConvert(typeof(TypeIdDecoded<Order>)).Should().BeTrue();
        factory.CanConvert(typeof(TypeId)).Should().BeFalse();
        factory.CanConvert(typeof(List<Order>)).Should().BeFalse();
        factory.CreateConverter(typeof(TypeId<Order>), _options).Should().BeOfType<TypeIdConverter<Order>>();
        factory.CreateConverter(typeof(TypeIdDecoded<Point>), _options).Should().BeOfType<TypeIdDecodedConverter<Point>>();
    }

    private void VerifyRoundTrip<T>(T value, string expectedJson)
    {
        JsonSerializer.Serialize(value, _options).Should().Be(expectedJson);
        JsonSerializer.Deserialize<T>(expectedJson, _options).Should().BeEquivalentTo(value, x => x.ComparingByValue<TypeId<User>>()
            .ComparingByValue<TypeIdDecoded<User>>().ComparingByValue<TypeId<Point>>().ComparingByValue<TypeIdDecoded<Point>>());
    }
}
