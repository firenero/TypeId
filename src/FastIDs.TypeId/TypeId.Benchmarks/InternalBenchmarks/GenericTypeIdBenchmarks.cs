using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace FastIDs.TypeId.Benchmarks.InternalBenchmarks;

/// <summary>
/// Compares <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> with their non-generic counterparts (baseline).
/// </summary>
/// <remarks>
/// The entity is a class because this is the common case and the most difficult one: the runtime shares generic code between
/// reference types, so everything that depends on T needs a runtime lookup unless the code is inlined into a non-generic caller.
/// "InGenericCode" benchmarks measure calls from such shared code, e.g. from a generic repository.
/// </remarks>
[MemoryDiagnoser]
[MarkdownExporterAttribute.GitHub]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
[HideColumns("Error", "StdDev", "Median", "RatioSD", "Alloc Ratio")]
public class GenericTypeIdBenchmarks
{
    // The length of the prefix changes how it's compared and copied, so the affected operations are also measured with the longest one.
    private const string LongPrefix = "abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijk";

    private string _type = "", _string = "", _longString = "";
    private Guid _uuid;

    private TypeId _untyped, _untypedCopy, _untypedNext;
    private TypeId<Entity> _typed, _typedCopy, _typedNext;
    private TypeIdDecoded _untypedDecoded, _untypedDecodedCopy, _untypedDecodedNext;
    private TypeIdDecoded<Entity> _typedDecoded, _typedDecodedCopy, _typedDecodedNext;
    private TypeIdDecoded _untypedLong;
    private TypeIdDecoded<LongPrefixEntity> _typedLong;

    private readonly Dictionary<TypeId, int> _untypedMap = new();
    private readonly Dictionary<TypeId<Entity>, int> _typedMap = new();
    private readonly Dictionary<TypeIdDecoded, int> _untypedDecodedMap = new();
    private readonly Dictionary<TypeIdDecoded<Entity>, int> _typedDecodedMap = new();

    private readonly char[] _chars = new char[128];
    private readonly byte[] _bytes = new byte[128];

    [TypeId("order")]
    public class Entity;

    [TypeId(LongPrefix)]
    public class LongPrefixEntity;

    [GlobalSetup]
    public void Setup()
    {
        _type = TypeId<Entity>.New().Type;

        _untypedDecoded = TypeId.New(_type);
        // The type is usually a different string instance, e.g. when the ID comes from Decode().
        _untypedDecodedCopy = TypeId.FromUuidV7(new string(_type.AsSpan()), _untypedDecoded.Id);
        _untypedDecodedNext = TypeId.New(new string(_type.AsSpan()));
        _untyped = _untypedDecoded.Encode();
        _untypedCopy = _untypedDecoded.Encode();
        _untypedNext = _untypedDecodedNext.Encode();

        _typedDecoded = _untypedDecoded.ToGeneric<Entity>();
        _typedDecodedCopy = _untypedDecodedCopy.ToGeneric<Entity>();
        _typedDecodedNext = _untypedDecodedNext.ToGeneric<Entity>();
        _typed = _untyped.ToGeneric<Entity>();
        _typedCopy = _untypedCopy.ToGeneric<Entity>();
        _typedNext = _untypedNext.ToGeneric<Entity>();

        _string = _untyped.ToString();
        _uuid = _untypedDecoded.Id;

        _typedLong = TypeId<LongPrefixEntity>.New();
        _untypedLong = _typedLong.ToNonGeneric();
        _longString = _typedLong.ToString();

        for (var i = 0; i < 1000; i++)
        {
            var id = i == 0 ? _typedDecoded : TypeId<Entity>.New();
            _typedDecodedMap.Add(id, i);
            _untypedDecodedMap.Add(id.ToNonGeneric(), i);
            _typedMap.Add(id.Encode(), i);
            _untypedMap.Add(id.ToNonGeneric().Encode(), i);
        }
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Parse")]
    public TypeId Parse_Untyped() => TypeId.Parse(_string);

    // Provides the same guarantee as parsing of the generic TypeId.
    [Benchmark, BenchmarkCategory("Parse")]
    public bool Parse_Untyped_HasType() => TypeId.Parse(_string).HasType(_type);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Typed() => TypeId<Entity>.Parse(_string);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Typed_InGenericCode() => ParseGeneric<Entity>(_string);

    [Benchmark(Baseline = true), BenchmarkCategory("Parse, long prefix")]
    public TypeId ParseLongPrefix_Untyped() => TypeId.Parse(_longString);

    [Benchmark, BenchmarkCategory("Parse, long prefix")]
    public TypeId<LongPrefixEntity> ParseLongPrefix_Typed() => TypeId<LongPrefixEntity>.Parse(_longString);

    [Benchmark(Baseline = true), BenchmarkCategory("TryParse")]
    public bool TryParse_Untyped() => TypeId.TryParse(_string, out _);

    [Benchmark, BenchmarkCategory("TryParse")]
    public bool TryParse_Typed() => TypeId<Entity>.TryParse(_string, out _);

    [Benchmark(Baseline = true), BenchmarkCategory("Parse + Decode")]
    public TypeIdDecoded ParseDecode_Untyped() => TypeId.Parse(_string).Decode();

    [Benchmark, BenchmarkCategory("Parse + Decode")]
    public TypeIdDecoded<Entity> ParseDecode_Typed() => TypeId<Entity>.Parse(_string).Decode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decode")]
    public TypeIdDecoded Decode_Untyped() => _untyped.Decode();

    [Benchmark, BenchmarkCategory("Decode")]
    public TypeIdDecoded<Entity> Decode_Typed() => _typed.Decode();

    [Benchmark, BenchmarkCategory("Decode")]
    public TypeIdDecoded<Entity> Decode_Typed_InGenericCode() => DecodeGeneric(_typed);

    [Benchmark(Baseline = true), BenchmarkCategory("New")]
    public TypeIdDecoded New_Untyped() => TypeId.New(_type);

    [Benchmark, BenchmarkCategory("New")]
    public TypeIdDecoded<Entity> New_Typed() => TypeId<Entity>.New();

    [Benchmark(Baseline = true), BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded FromUuidV7_Untyped() => TypeId.FromUuidV7(_type, _uuid);

    [Benchmark, BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded<Entity> FromUuidV7_Typed() => TypeId<Entity>.FromUuidV7(_uuid);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode")]
    public TypeId Encode_Untyped() => _untypedDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Typed() => _typedDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Typed_InGenericCode() => EncodeGeneric(_typedDecoded);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode, long prefix")]
    public TypeId EncodeLongPrefix_Untyped() => _untypedLong.Encode();

    [Benchmark, BenchmarkCategory("Encode, long prefix")]
    public TypeId<LongPrefixEntity> EncodeLongPrefix_Typed() => _typedLong.Encode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Untyped() => _untypedDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Typed() => _typedDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Typed_InGenericCode() => TryFormatGeneric(_typedDecoded, _chars);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat, long prefix")]
    public bool TryFormatLongPrefix_Untyped() => _untypedLong.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat, long prefix")]
    public bool TryFormatLongPrefix_Typed() => _typedLong.TryFormat(_chars, out _, default, null);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_Untyped() => _untypedDecoded.TryFormat(_bytes, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_Typed() => _typedDecoded.TryFormat(_bytes, out _, default, null);

    // The interpolated string handler is generic, so the generic TypeId is formatted from shared code.
    [Benchmark(Baseline = true), BenchmarkCategory("Decoded interpolation")]
    public string Interpolation_Untyped() => $"id: {_untypedDecoded}";

    [Benchmark, BenchmarkCategory("Decoded interpolation")]
    public string Interpolation_Typed() => $"id: {_typedDecoded}";

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded TryFormat")]
    public bool EncodedTryFormat_Untyped() => _untyped.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Encoded TryFormat")]
    public bool EncodedTryFormat_Typed() => _typed.TryFormat(_chars, out _, default, null);

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded ToString")]
    public string EncodedToString_Untyped() => _untyped.ToString();

    [Benchmark, BenchmarkCategory("Encoded ToString")]
    public string EncodedToString_Typed() => _typed.ToString();

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded Equals")]
    public bool Equals_Untyped() => _untyped == _untypedCopy;

    [Benchmark, BenchmarkCategory("Encoded Equals")]
    public bool Equals_Typed() => _typed == _typedCopy;

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded Equals")]
    public bool DecodedEquals_Untyped() => _untypedDecoded == _untypedDecodedCopy;

    [Benchmark, BenchmarkCategory("Decoded Equals")]
    public bool DecodedEquals_Typed() => _typedDecoded == _typedDecodedCopy;

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded GetHashCode")]
    public int GetHashCode_Untyped() => _untyped.GetHashCode();

    [Benchmark, BenchmarkCategory("Encoded GetHashCode")]
    public int GetHashCode_Typed() => _typed.GetHashCode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded GetHashCode")]
    public int DecodedGetHashCode_Untyped() => _untypedDecoded.GetHashCode();

    [Benchmark, BenchmarkCategory("Decoded GetHashCode")]
    public int DecodedGetHashCode_Typed() => _typedDecoded.GetHashCode();

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded CompareTo")]
    public int CompareTo_Untyped() => _untyped.CompareTo(_untypedNext);

    [Benchmark, BenchmarkCategory("Encoded CompareTo")]
    public int CompareTo_Typed() => _typed.CompareTo(_typedNext);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded CompareTo")]
    public int DecodedCompareTo_Untyped() => _untypedDecoded.CompareTo(_untypedDecodedNext);

    [Benchmark, BenchmarkCategory("Decoded CompareTo")]
    public int DecodedCompareTo_Typed() => _typedDecoded.CompareTo(_typedDecodedNext);

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded Dictionary")]
    public int Dictionary_Untyped() => _untypedMap[_untypedCopy];

    [Benchmark, BenchmarkCategory("Encoded Dictionary")]
    public int Dictionary_Typed() => _typedMap[_typedCopy];

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded Dictionary")]
    public int DecodedDictionary_Untyped() => _untypedDecodedMap[_untypedDecodedCopy];

    [Benchmark, BenchmarkCategory("Decoded Dictionary")]
    public int DecodedDictionary_Typed() => _typedDecodedMap[_typedDecodedCopy];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TypeId<T> ParseGeneric<T>(string value) => TypeId<T>.Parse(value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TypeIdDecoded<T> DecodeGeneric<T>(TypeId<T> id) => id.Decode();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TypeId<T> EncodeGeneric<T>(TypeIdDecoded<T> id) => id.Encode();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormatGeneric<T>(TypeIdDecoded<T> id, Span<char> destination) =>
        id.TryFormat(destination, out _, default, null);
}
