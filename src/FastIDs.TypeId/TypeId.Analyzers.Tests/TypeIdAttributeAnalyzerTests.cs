using System.Collections.Immutable;
using FastIDs.TypeId;
using FastIDs.TypeId.Analyzers;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using NUnit.Framework;

namespace TypeIdTests;

[TestFixture]
public class TypeIdAttributeAnalyzerTests
{
    private const string Entities = """
        using System;
        using System.Collections.Generic;
        using FastIDs.TypeId;

        [TypeId("user")] public class User { public TypeId<User> Id { get; set; } }
        [TypeId("")] public struct NoPrefix;
        [TypeId("animal")] public interface IAnimal;
        [TypeId("generic")] public class Generic<T>;
        public class NoAttribute;
        public class Derived : User;

        """;

    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Append(typeof(TypeId<>).Assembly.Location)
        .Distinct()
        .Select(x => MetadataReference.CreateFromFile(x))
        .ToArray<MetadataReference>();

    [TestCase("TypeId<User> id")]
    [TestCase("TypeIdDecoded<User>? id")]
    [TestCase("Dictionary<TypeId<NoPrefix>, TypeIdDecoded<IAnimal>> ids")]
    [TestCase("TypeId<Generic<int>> id")]
    [TestCase("TypeId id")]
    [TestCase("List<NoAttribute> list")]
    public void ValidEntity_NoDiagnostics(string parameter) => Verify($"class Test {{ void Run({parameter}) {{ }} }}");

    [TestCase("TypeId<NoAttribute> id", "NoAttribute")]
    [TestCase("TypeIdDecoded<NoAttribute> id", "NoAttribute")]
    [TestCase("TypeId<NoAttribute>? id", "NoAttribute")]
    [TestCase("FastIDs.TypeId.TypeId<NoAttribute> id", "NoAttribute")]
    [TestCase("List<TypeId<NoAttribute>[]> ids", "NoAttribute")]
    [TestCase("TypeId<Derived> id", "Derived")]
    [TestCase("TypeId<int> id", "int")]
    [TestCase("TypeId<User[]> id", "User[]")]
    [TestCase("TypeId<List<User>> id", "List<User>")]
    public void EntityWithoutAttribute_Reported(string parameter, string entity) =>
        Verify($"class Test {{ void Run({parameter}) {{ }} }}", $"TYPEID001: {entity}");

    [TestCase("_ = TypeId<NoAttribute>.New();")]
    [TestCase("_ = TypeId<NoAttribute>.Parse(\"\");")]
    [TestCase("_ = default(TypeIdDecoded<NoAttribute>);")]
    [TestCase("_ = typeof(TypeId<NoAttribute>);")]
    [TestCase("_ = TypeId.New(\"user\").ToGeneric<NoAttribute>();")]
    [TestCase("_ = TypeId.New(\"user\").Encode().TryToGeneric<NoAttribute>(out _);")]
    [TestCase("Func<string, object> x = id => TypeId<NoAttribute>.Parse(id);")]
    public void ExpressionWithInvalidEntity_Reported(string statement) =>
        Verify($"class Test {{ void Run() {{ {statement} }} }}", "TYPEID001: NoAttribute");

    [Test]
    public void Alias_Reported() => Verify("class Test { NoAttributeId Id; }", ["TYPEID001: NoAttribute"], "using NoAttributeId = FastIDs.TypeId.TypeId<NoAttribute>;\n");

    [Test]
    public void GenericCode_NoDiagnostics() => Verify("""
        /// <summary><see cref="TypeId{T}"/></summary>
        class Repository<T>
        {
            TypeId<T> _id;
            Type _type = typeof(TypeId<>);
            TypeId<T> Convert(TypeId id) => id.ToGeneric<T>();
            TypeIdDecoded<TEntity> Create<TEntity>() => TypeId<TEntity>.New();
        }
        """);

    [Test]
    public void OtherTypesWithSameName_NoDiagnostics() => Verify("""
        namespace Other
        {
            class TypeId<T> { public TypeId<T> ToGeneric<TOther>() => this; }
            class Test { object Run(TypeId<NoAttribute> id) => id.ToGeneric<NoAttribute>(); }
        }
        """);

    [Test]
    public void EntityFromReferencedAssembly_IsChecked()
    {
        using var assembly = new MemoryStream();
        CreateCompilation(Entities, References).Emit(assembly).Success.Should().BeTrue();
        var reference = MetadataReference.CreateFromImage(assembly.ToArray());

        var compilation = CreateCompilation("using FastIDs.TypeId; class Test { TypeId<User> Valid; TypeId<NoAttribute> Invalid; }", [.. References, reference]);

        GetDiagnostics(compilation).Should().Equal("TYPEID001: NoAttribute");
    }

    private static readonly string?[] InvalidTypes = [null, "User", "_user", "user_", "_", "us er", "usér", "user1", "user-id", new('a', 64)];

    private static readonly string[] ValidTypes = ["", "a", "user", "user_settings", "a__b", new('a', 63)];

    [TestCaseSource(nameof(InvalidTypes))]
    public void InvalidType_Reported(string? type)
    {
        var literal = type is null ? "null" : $"\"{type}\"";

        Verify($"[TypeId({literal})] class Test;", $"TYPEID002: {literal}");
        IsValidAtRuntime(type).Should().BeFalse();
    }

    [TestCaseSource(nameof(ValidTypes))]
    public void ValidType_NoDiagnostics(string type)
    {
        Verify($"[TypeId(\"{type}\")] class Test;");
        IsValidAtRuntime(type).Should().BeTrue();
    }

    [Test]
    public void InvalidType_ConstantExpression_Reported() => Verify("""
        static class Prefixes { public const string User = "User"; }
        [Serializable, TypeId(type: Prefixes.User)] class Test;
        """, "TYPEID002: Prefixes.User");

    [Test]
    public void InvalidType_StructAndInterface_Reported() =>
        Verify("[TypeId(\"A\")] struct Test; [TypeId(\"B\")] interface ITest;", "TYPEID002: \"A\"", "TYPEID002: \"B\"");

    // Makes sure that the analyzer and the library have the same rules.
    private static bool IsValidAtRuntime(string? type)
    {
        try
        {
            _ = new TypedIdPrefix(type!, typeof(TypeIdAttributeAnalyzerTests));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void Verify(string code, params string[] expected) => Verify(code, expected, "");

    private static void Verify(string code, string[] expected, string usings)
    {
        var compilation = CreateCompilation(usings + Entities + code, References);

        compilation.GetDiagnostics().Where(x => x.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        GetDiagnostics(compilation).Should().Equal(expected);
    }

    private static CSharpCompilation CreateCompilation(string code, MetadataReference[] references) => CSharpCompilation.Create(
        "Test" + Guid.NewGuid().ToString("N"),
        [CSharpSyntaxTree.ParseText(code, new(LanguageVersion.CSharp12, DocumentationMode.Diagnose))],
        references,
        new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Disable));

    private static string[] GetDiagnostics(Compilation compilation) => compilation
        .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TypeIdAttributeAnalyzer()))
        .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult()
        .OrderBy(x => x.Location.SourceSpan.Start)
        .Select(x => $"{x.Id}: {x.Location.SourceTree!.GetText().ToString(x.Location.SourceSpan)}")
        .ToArray();
}
