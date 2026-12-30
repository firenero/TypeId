using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FastIDs.TypeId.Analyzers;

/// <summary>
/// Checks that entities of <c>TypeId&lt;T&gt;</c> and <c>TypeIdDecoded&lt;T&gt;</c> have a valid <c>[TypeId]</c> attribute.
/// Without it, parsing and formatting of these IDs fail at run time.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TypeIdAttributeAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Usage";
    private const string HelpLink = "https://github.com/firenero/TypeId#generic-typeid-typeidt-and-typeiddecodedt";

    public static readonly DiagnosticDescriptor MissingAttribute = new(
        "TYPEID001",
        "Entity of a generic TypeId doesn't have the [TypeId] attribute",
        "'{0}' can't be used as an entity of a generic TypeId because it doesn't have the [TypeId] attribute",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        "TypeId<T> and TypeIdDecoded<T> get the type part of the ID from the [TypeId] attribute of T. " +
        "If it's missing, parsing and formatting of the ID throw TypeInitializationException. The attribute is not inherited from the base class.",
        HelpLink);

    public static readonly DiagnosticDescriptor InvalidType = new(
        "TYPEID002",
        "[TypeId] attribute has an invalid type",
        "TypeId type is invalid: {0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        "The type can contain only lowercase ASCII letters and underscores, can't start or end with an underscore and can be at most 63 characters long. " +
        "If it's invalid, parsing and formatting of the ID throw TypeInitializationException.",
        HelpLink);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(MissingAttribute, InvalidType);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("FastIDs.TypeId.TypeIdAttribute") is not { } attribute)
                return;

            start.RegisterSyntaxNodeAction(x => AnalyzeGenericName(x, attribute), SyntaxKind.GenericName);
            start.RegisterSymbolAction(x => AnalyzeDeclaration(x, attribute), SymbolKind.NamedType);
        });
    }

    private static void AnalyzeGenericName(SyntaxNodeAnalysisContext context, INamedTypeSymbol attribute)
    {
        var name = (GenericNameSyntax)context.Node;
        // Generic types and methods can't be renamed by an alias, so other names don't need the expensive binding.
        if (name.Identifier.ValueText is not ("TypeId" or "TypeIdDecoded" or "ToGeneric" or "TryToGeneric") || name.IsUnboundGenericName)
            return;

        var symbol = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol;
        var (declaringType, typeArguments) = symbol switch
        {
            INamedTypeSymbol type => (type, type.TypeArguments),
            IMethodSymbol method => (method.ContainingType, method.TypeArguments),
            _ => (null, ImmutableArray<ITypeSymbol>.Empty)
        };
        if (typeArguments.Length != 1 || !IsTypeId(declaringType, attribute))
            return;

        // The entity is not known if it's a type parameter of generic code.
        var entity = typeArguments[0];
        if (entity.TypeKind is TypeKind.TypeParameter or TypeKind.Error || GetAttribute(entity, attribute) is not null)
            return;

        context.ReportDiagnostic(Diagnostic.Create(MissingAttribute, name.TypeArgumentList.Arguments[0].GetLocation(),
            entity.ToMinimalDisplayString(context.SemanticModel, name.SpanStart)));
    }

    private static void AnalyzeDeclaration(SymbolAnalysisContext context, INamedTypeSymbol attribute)
    {
        // The kind is different if the argument doesn't compile.
        if (GetAttribute(context.Symbol, attribute) is not { ConstructorArguments.Length: 1 } data || data.ConstructorArguments[0].Kind != TypedConstantKind.Primitive)
            return;
        if (GetError((string?)data.ConstructorArguments[0].Value) is not { } error)
            return;

        var syntax = data.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken) as AttributeSyntax;
        var location = syntax?.ArgumentList?.Arguments.FirstOrDefault()?.Expression.GetLocation() ?? context.Symbol.Locations.FirstOrDefault();
        context.ReportDiagnostic(Diagnostic.Create(InvalidType, location, error));
    }

    private static bool IsTypeId(INamedTypeSymbol? type, INamedTypeSymbol attribute) =>
        type is { Name: "TypeId" or "TypeIdDecoded" } && SymbolEqualityComparer.Default.Equals(type.ContainingNamespace, attribute.ContainingNamespace);

    private static AttributeData? GetAttribute(ISymbol symbol, INamedTypeSymbol attribute) =>
        symbol.GetAttributes().FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.AttributeClass, attribute));

    // The same rules as in TypeIdPrefix. TypeId.Core can't be referenced from here.
    internal static string? GetError(string? type)
    {
        if (type is null)
            return "it can't be null";
        if (type.Length == 0)
            return null;
        if (type.Length > 63)
            return "it can be at most 63 characters long";
        if (type[0] == '_')
            return "it can't start with an underscore";
        if (type[type.Length - 1] == '_')
            return "it can't end with an underscore";

        foreach (var c in type)
        {
            if (c is not (>= 'a' and <= 'z' or '_'))
                return $"it can contain only lowercase ASCII letters and underscores, but contains '{c}'";
        }

        return null;
    }
}
