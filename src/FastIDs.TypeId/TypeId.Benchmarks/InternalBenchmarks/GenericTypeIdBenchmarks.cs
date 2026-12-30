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

    private TypeId _nonGeneric, _nonGenericCopy, _nonGenericNext;
    private TypeId<Entity> _generic, _genericCopy, _genericNext;
    private TypeIdDecoded _nonGenericDecoded, _nonGenericDecodedCopy, _nonGenericDecodedNext;
    private TypeIdDecoded<Entity> _genericDecoded, _genericDecodedCopy, _genericDecodedNext;
    private TypeIdDecoded _nonGenericLong;
    private TypeIdDecoded<LongPrefixEntity> _genericLong;

    private readonly Dictionary<TypeId, int> _nonGenericMap = new();
    private readonly Dictionary<TypeId<Entity>, int> _genericMap = new();
    private readonly Dictionary<TypeIdDecoded, int> _nonGenericDecodedMap = new();
    private readonly Dictionary<TypeIdDecoded<Entity>, int> _genericDecodedMap = new();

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

        _nonGenericDecoded = TypeId.New(_type);
        // The type is usually a different string instance, e.g. when the ID comes from Decode().
        _nonGenericDecodedCopy = TypeId.FromUuidV7(new string(_type.AsSpan()), _nonGenericDecoded.Id);
        _nonGenericDecodedNext = TypeId.New(new string(_type.AsSpan()));
        _nonGeneric = _nonGenericDecoded.Encode();
        _nonGenericCopy = _nonGenericDecoded.Encode();
        _nonGenericNext = _nonGenericDecodedNext.Encode();

        _genericDecoded = _nonGenericDecoded.ToGeneric<Entity>();
        _genericDecodedCopy = _nonGenericDecodedCopy.ToGeneric<Entity>();
        _genericDecodedNext = _nonGenericDecodedNext.ToGeneric<Entity>();
        _generic = _nonGeneric.ToGeneric<Entity>();
        _genericCopy = _nonGenericCopy.ToGeneric<Entity>();
        _genericNext = _nonGenericNext.ToGeneric<Entity>();

        _string = _nonGeneric.ToString();
        _uuid = _nonGenericDecoded.Id;

        _genericLong = TypeId<LongPrefixEntity>.New();
        _nonGenericLong = _genericLong.ToNonGeneric();
        _longString = _genericLong.ToString();

        for (var i = 0; i < 1000; i++)
        {
            var id = i == 0 ? _genericDecoded : TypeId<Entity>.New();
            _genericDecodedMap.Add(id, i);
            _nonGenericDecodedMap.Add(id.ToNonGeneric(), i);
            _genericMap.Add(id.Encode(), i);
            _nonGenericMap.Add(id.ToNonGeneric().Encode(), i);
        }
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Parse")]
    public TypeId Parse_NonGeneric() => TypeId.Parse(_string);

    // Provides the same guarantee as parsing of the generic TypeId.
    [Benchmark, BenchmarkCategory("Parse")]
    public bool Parse_NonGeneric_HasType() => TypeId.Parse(_string).HasType(_type);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Generic() => TypeId<Entity>.Parse(_string);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Generic_InGenericCode() => ParseGeneric<Entity>(_string);

    [Benchmark(Baseline = true), BenchmarkCategory("Parse, long prefix")]
    public TypeId ParseLongPrefix_NonGeneric() => TypeId.Parse(_longString);

    [Benchmark, BenchmarkCategory("Parse, long prefix")]
    public TypeId<LongPrefixEntity> ParseLongPrefix_Generic() => TypeId<LongPrefixEntity>.Parse(_longString);

    [Benchmark(Baseline = true), BenchmarkCategory("TryParse")]
    public bool TryParse_NonGeneric() => TypeId.TryParse(_string, out _);

    [Benchmark, BenchmarkCategory("TryParse")]
    public bool TryParse_Generic() => TypeId<Entity>.TryParse(_string, out _);

    [Benchmark(Baseline = true), BenchmarkCategory("Parse + Decode")]
    public TypeIdDecoded ParseDecode_NonGeneric() => TypeId.Parse(_string).Decode();

    [Benchmark, BenchmarkCategory("Parse + Decode")]
    public TypeIdDecoded<Entity> ParseDecode_Generic() => TypeId<Entity>.Parse(_string).Decode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decode")]
    public TypeIdDecoded Decode_NonGeneric() => _nonGeneric.Decode();

    [Benchmark, BenchmarkCategory("Decode")]
    public TypeIdDecoded<Entity> Decode_Generic() => _generic.Decode();

    [Benchmark, BenchmarkCategory("Decode")]
    public TypeIdDecoded<Entity> Decode_Generic_InGenericCode() => DecodeGeneric(_generic);

    [Benchmark(Baseline = true), BenchmarkCategory("New")]
    public TypeIdDecoded New_NonGeneric() => TypeId.New(_type);

    [Benchmark, BenchmarkCategory("New")]
    public TypeIdDecoded<Entity> New_Generic() => TypeId<Entity>.New();

    [Benchmark(Baseline = true), BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded FromUuidV7_NonGeneric() => TypeId.FromUuidV7(_type, _uuid);

    [Benchmark, BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded<Entity> FromUuidV7_Generic() => TypeId<Entity>.FromUuidV7(_uuid);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode")]
    public TypeId Encode_NonGeneric() => _nonGenericDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Generic() => _genericDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Generic_InGenericCode() => EncodeGeneric(_genericDecoded);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode, long prefix")]
    public TypeId EncodeLongPrefix_NonGeneric() => _nonGenericLong.Encode();

    [Benchmark, BenchmarkCategory("Encode, long prefix")]
    public TypeId<LongPrefixEntity> EncodeLongPrefix_Generic() => _genericLong.Encode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_NonGeneric() => _nonGenericDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Generic() => _genericDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Generic_InGenericCode() => TryFormatGeneric(_genericDecoded, _chars);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat, long prefix")]
    public bool TryFormatLongPrefix_NonGeneric() => _nonGenericLong.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat, long prefix")]
    public bool TryFormatLongPrefix_Generic() => _genericLong.TryFormat(_chars, out _, default, null);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_NonGeneric() => _nonGenericDecoded.TryFormat(_bytes, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_Generic() => _genericDecoded.TryFormat(_bytes, out _, default, null);

    // The interpolated string handler is generic, so the generic TypeId is formatted from shared code.
    [Benchmark(Baseline = true), BenchmarkCategory("Decoded interpolation")]
    public string Interpolation_NonGeneric() => $"id: {_nonGenericDecoded}";

    [Benchmark, BenchmarkCategory("Decoded interpolation")]
    public string Interpolation_Generic() => $"id: {_genericDecoded}";

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded TryFormat")]
    public bool EncodedTryFormat_NonGeneric() => _nonGeneric.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Encoded TryFormat")]
    public bool EncodedTryFormat_Generic() => _generic.TryFormat(_chars, out _, default, null);

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded ToString")]
    public string EncodedToString_NonGeneric() => _nonGeneric.ToString();

    [Benchmark, BenchmarkCategory("Encoded ToString")]
    public string EncodedToString_Generic() => _generic.ToString();

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded Equals")]
    public bool Equals_NonGeneric() => _nonGeneric == _nonGenericCopy;

    [Benchmark, BenchmarkCategory("Encoded Equals")]
    public bool Equals_Generic() => _generic == _genericCopy;

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded Equals")]
    public bool DecodedEquals_NonGeneric() => _nonGenericDecoded == _nonGenericDecodedCopy;

    [Benchmark, BenchmarkCategory("Decoded Equals")]
    public bool DecodedEquals_Generic() => _genericDecoded == _genericDecodedCopy;

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded GetHashCode")]
    public int GetHashCode_NonGeneric() => _nonGeneric.GetHashCode();

    [Benchmark, BenchmarkCategory("Encoded GetHashCode")]
    public int GetHashCode_Generic() => _generic.GetHashCode();

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded GetHashCode")]
    public int DecodedGetHashCode_NonGeneric() => _nonGenericDecoded.GetHashCode();

    [Benchmark, BenchmarkCategory("Decoded GetHashCode")]
    public int DecodedGetHashCode_Generic() => _genericDecoded.GetHashCode();

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded CompareTo")]
    public int CompareTo_NonGeneric() => _nonGeneric.CompareTo(_nonGenericNext);

    [Benchmark, BenchmarkCategory("Encoded CompareTo")]
    public int CompareTo_Generic() => _generic.CompareTo(_genericNext);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded CompareTo")]
    public int DecodedCompareTo_NonGeneric() => _nonGenericDecoded.CompareTo(_nonGenericDecodedNext);

    [Benchmark, BenchmarkCategory("Decoded CompareTo")]
    public int DecodedCompareTo_Generic() => _genericDecoded.CompareTo(_genericDecodedNext);

    [Benchmark(Baseline = true), BenchmarkCategory("Encoded Dictionary")]
    public int Dictionary_NonGeneric() => _nonGenericMap[_nonGenericCopy];

    [Benchmark, BenchmarkCategory("Encoded Dictionary")]
    public int Dictionary_Generic() => _genericMap[_genericCopy];

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded Dictionary")]
    public int DecodedDictionary_NonGeneric() => _nonGenericDecodedMap[_nonGenericDecodedCopy];

    [Benchmark, BenchmarkCategory("Decoded Dictionary")]
    public int DecodedDictionary_Generic() => _genericDecodedMap[_genericDecodedCopy];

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
