using FluentAssertions;
using Newtonsoft.Json;

namespace FastIDs.TypeId.Serialization.JsonNet.Tests;

[TestFixture]
public class GenericTypeIdTests
{
    private const string Suffix = "01h455vb4pex5vsknk084sn02q";
    private const string UserIdStr = "user_" + Suffix;
    private const string PointIdStr = "point_" + Suffix;
    private static readonly TypeId<User> UserId = TypeId<User>.Parse(UserIdStr);
    private static readonly TypeId<Point> PointId = TypeId<Point>.Parse(PointIdStr);

    private readonly JsonSerializerSettings _settings = new JsonSerializerSettings().ConfigureForTypeId();

    [TypeId("user")]
    public class User;

    [TypeId("point")]
    public struct Point;

    private record Encoded(TypeId<User> Id, TypeId<User>? Optional, TypeId<Point>[] Items);

    private record Decoded(TypeIdDecoded<User> Id, TypeIdDecoded<User>? Optional, TypeIdDecoded<Point>[] Items);

    [Test]
    public void Plain_RoundTrip()
    {
        VerifyRoundTrip(UserId, $"\"{UserIdStr}\"");
        VerifyRoundTrip(UserId.Decode(), $"\"{UserIdStr}\"");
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
    public void SameJsonAsNonGeneric()
    {
        JsonConvert.SerializeObject(UserId, _settings).Should().Be(JsonConvert.SerializeObject(UserId.ToNonGeneric(), _settings));
        JsonConvert.SerializeObject(UserId.Decode(), _settings).Should().Be(JsonConvert.SerializeObject(UserId.Decode().ToNonGeneric(), _settings));
        JsonConvert.SerializeObject(default(TypeId<User>), _settings).Should().Be(JsonConvert.SerializeObject(default(TypeId), _settings));
    }

    [Test]
    public void Default_IsNull()
    {
        VerifyRoundTrip(default(TypeId<User>), "null");
        VerifyRoundTrip(default(TypeIdDecoded<User>), "null");
        VerifyRoundTrip(default(TypeIdDecoded<Point>), "null");
        JsonConvert.SerializeObject(new Decoded(default, default(TypeIdDecoded<User>), [default]), _settings).Should().Be("""{"Id":null,"Optional":null,"Items":[null]}""");
    }

    [Test]
    public void EmptyUuid_IsOnlyDefaultWhenDecoded()
    {
        const string json = "\"user_00000000000000000000000000\"";

        JsonConvert.DeserializeObject<TypeIdDecoded<User>>(json, _settings).Should().Be(default(TypeIdDecoded<User>));
        VerifyRoundTrip(TypeId<User>.Parse("user_00000000000000000000000000"), json);
    }

    [TestCase("Id", "\"order_" + Suffix + "\"", "Expected TypeId of type 'user' but got 'order'. Path 'Id', line 2*")]
    [TestCase("Optional", "\"order_" + Suffix + "\"", "Expected TypeId of type 'user' but got 'order'. Path 'Optional', line 2*")]
    [TestCase("Id", "\"user_01h455vb4pex5vsknk084sn02L\"", null)]
    [TestCase("Id", "\"\"", null)]
    [TestCase("Id", "5", "Unexpected token Integer*")]
    [TestCase("Id", "{}", "Unexpected token StartObject*")]
    public void InvalidValue_ThrowsJsonSerializationExceptionWithLineInfo(string property, string value, string? message)
    {
        var json = $"{{\n\"{property}\": {value}}}";

        Verify(() => JsonConvert.DeserializeObject<Encoded>(json, _settings));
        Verify(() => JsonConvert.DeserializeObject<Decoded>(json, _settings));

        void Verify(Action action) => action.Should().Throw<JsonSerializationException>()
            .Where(x => x.LineNumber == 2 && x.LinePosition > 0 && x.Path == property)
            .WithMessage(message ?? "*");
    }

    [Test]
    public void Converter_OnlyConvertsGenericTypeIds()
    {
        var converter = new GenericTypeIdConverter();

        converter.CanConvert(typeof(TypeId<User>)).Should().BeTrue();
        converter.CanConvert(typeof(TypeIdDecoded<User>)).Should().BeTrue();
        converter.CanConvert(typeof(TypeId<User>?)).Should().BeTrue();
        converter.CanConvert(typeof(TypeId)).Should().BeFalse();
        converter.CanConvert(typeof(List<User>)).Should().BeFalse();
    }

    private void VerifyRoundTrip<T>(T value, string expectedJson)
    {
        JsonConvert.SerializeObject(value, _settings).Should().Be(expectedJson);
        JsonConvert.DeserializeObject<T>(expectedJson, _settings).Should().BeEquivalentTo(value, x => x.ComparingByValue<TypeId<User>>()
            .ComparingByValue<TypeIdDecoded<User>>().ComparingByValue<TypeId<Point>>().ComparingByValue<TypeIdDecoded<Point>>());
    }
}
