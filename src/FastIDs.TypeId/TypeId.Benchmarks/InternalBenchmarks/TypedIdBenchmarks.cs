using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace FastIDs.TypeId.Benchmarks.InternalBenchmarks;

/// <summary>
/// Compares <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> with their untyped counterparts (baseline).
/// </summary>
/// <remarks>
/// The entity is a class because this is the common case and the most difficult one: the runtime shares generic code between
/// reference types, so everything that depends on T needs a runtime lookup unless the code is inlined into a non-generic caller.
/// "InGenericCode" benchmarks measure calls from such shared code, e.g. from a generic repository.
/// </remarks>
[MemoryDiagnoser]
[MarkdownExporterAttribute.GitHub]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory, BenchmarkLogicalGroupRule.ByParams)]
[CategoriesColumn]
[HideColumns("Error", "StdDev", "Median", "RatioSD", "Alloc Ratio")]
public class TypedIdBenchmarks
{
    [Params(5, 15, 63)]
    public int PrefixLength;

    private string _string = "";
    private Guid _uuid;

    private TypeId _untyped, _untypedCopy, _untypedNext;
    private TypeId<Entity> _typed, _typedCopy, _typedNext;
    private TypeIdDecoded _untypedDecoded, _untypedDecodedCopy, _untypedDecodedNext;
    private TypeIdDecoded<Entity> _typedDecoded, _typedDecodedCopy, _typedDecodedNext;

    private readonly Dictionary<TypeId, int> _untypedMap = new();
    private readonly Dictionary<TypeId<Entity>, int> _typedMap = new();
    private readonly Dictionary<TypeIdDecoded, int> _untypedDecodedMap = new();
    private readonly Dictionary<TypeIdDecoded<Entity>, int> _typedDecodedMap = new();

    private readonly char[] _chars = new char[128];
    private readonly byte[] _bytes = new byte[128];

    public class Entity : ITypeIdEntity
    {
        // Set once per process, before the typed IDs are used for the first time.
        public static string TypeIdPrefix { get; set; } = "";
    }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(42);
        var prefix = string.Create(PrefixLength, random, static (span, random) =>
        {
            foreach (ref var c in span)
                c = (char)random.Next('a', 'z' + 1);
        });
        Entity.TypeIdPrefix = prefix;

        _untypedDecoded = TypeId.New(prefix);
        // The type is usually a different string instance, e.g. when the ID comes from Decode().
        _untypedDecodedCopy = TypeId.FromUuidV7(new string(prefix), _untypedDecoded.Id);
        _untypedDecodedNext = TypeId.New(new string(prefix));
        _untyped = _untypedDecoded.Encode();
        _untypedCopy = _untypedDecoded.Encode();
        _untypedNext = _untypedDecodedNext.Encode();

        _typedDecoded = _untypedDecoded.ToTyped<Entity>();
        _typedDecodedCopy = _untypedDecodedCopy.ToTyped<Entity>();
        _typedDecodedNext = _untypedDecodedNext.ToTyped<Entity>();
        _typed = _untyped.ToTyped<Entity>();
        _typedCopy = _untypedCopy.ToTyped<Entity>();
        _typedNext = _untypedNext.ToTyped<Entity>();

        _string = _untyped.ToString();
        _uuid = _untypedDecoded.Id;

        for (var i = 0; i < 1000; i++)
        {
            var id = i == 0 ? _typedDecoded : TypeId<Entity>.New();
            _typedDecodedMap.Add(id, i);
            _untypedDecodedMap.Add(id.ToUntyped(), i);
            _typedMap.Add(id.Encode(), i);
            _untypedMap.Add(id.ToUntyped().Encode(), i);
        }
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Parse")]
    public TypeId Parse_Untyped() => TypeId.Parse(_string);

    // Provides the same guarantee as parsing of the typed ID.
    [Benchmark, BenchmarkCategory("Parse")]
    public bool Parse_Untyped_HasType() => TypeId.Parse(_string).HasType(Entity.TypeIdPrefix);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Typed() => TypeId<Entity>.Parse(_string);

    [Benchmark, BenchmarkCategory("Parse")]
    public TypeId<Entity> Parse_Typed_InGenericCode() => ParseGeneric<Entity>(_string);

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
    public TypeIdDecoded New_Untyped() => TypeId.New(Entity.TypeIdPrefix);

    [Benchmark, BenchmarkCategory("New")]
    public TypeIdDecoded<Entity> New_Typed() => TypeId<Entity>.New();

    [Benchmark(Baseline = true), BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded FromUuidV7_Untyped() => TypeId.FromUuidV7(Entity.TypeIdPrefix, _uuid);

    [Benchmark, BenchmarkCategory("FromUuidV7")]
    public TypeIdDecoded<Entity> FromUuidV7_Typed() => TypeId<Entity>.FromUuidV7(_uuid);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode")]
    public TypeId Encode_Untyped() => _untypedDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Typed() => _typedDecoded.Encode();

    [Benchmark, BenchmarkCategory("Encode")]
    public TypeId<Entity> Encode_Typed_InGenericCode() => EncodeGeneric(_typedDecoded);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Untyped() => _untypedDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Typed() => _typedDecoded.TryFormat(_chars, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat")]
    public bool TryFormat_Typed_InGenericCode() => TryFormatGeneric(_typedDecoded, _chars);

    [Benchmark(Baseline = true), BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_Untyped() => _untypedDecoded.TryFormat(_bytes, out _, default, null);

    [Benchmark, BenchmarkCategory("Decoded TryFormat UTF-8")]
    public bool TryFormatUtf8_Typed() => _typedDecoded.TryFormat(_bytes, out _, default, null);

    // The interpolated string handler is generic, so the typed ID is formatted from shared code.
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
    private static TypeId<T> ParseGeneric<T>(string value) where T : ITypeIdEntity => TypeId<T>.Parse(value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TypeIdDecoded<T> DecodeGeneric<T>(TypeId<T> id) where T : ITypeIdEntity => id.Decode();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TypeId<T> EncodeGeneric<T>(TypeIdDecoded<T> id) where T : ITypeIdEntity => id.Encode();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormatGeneric<T>(TypeIdDecoded<T> id, Span<char> destination) where T : ITypeIdEntity =>
        id.TryFormat(destination, out _, default, null);
}
