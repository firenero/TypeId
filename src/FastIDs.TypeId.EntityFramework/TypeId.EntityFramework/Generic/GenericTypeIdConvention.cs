using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace FastIDs.TypeId.EntityFramework;

/// <summary>
/// Maps <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> properties of every entity to a string column.
/// </summary>
/// <remarks>
/// EF Core can apply a configuration to all constructed types of a generic type, but the converter must be a closed type.
/// This convention creates one for every property.
/// </remarks>
internal sealed class GenericTypeIdConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
            ConfigureProperties(entityType);
    }

    private static void ConfigureProperties(IConventionTypeBase type)
    {
        foreach (var property in type.GetDeclaredProperties())
        {
            // A foreign key without its own converter uses the one of the principal key, so it's stored in the same way.
            if (GetConverterType(property.ClrType) is { } converterType && property.GetValueConverter() is null)
                property.Builder.HasConverter(converterType);
        }

        foreach (var complexProperty in type.GetDeclaredComplexProperties())
            ConfigureProperties(complexProperty.ComplexType);
    }

    private static Type? GetConverterType(Type propertyType)
    {
        var type = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        if (!type.IsGenericType)
            return null;

        var definition = type.GetGenericTypeDefinition();
        if (definition == typeof(TypeId<>))
            return typeof(TypeIdToStringConverter<>).MakeGenericType(type.GetGenericArguments());
        if (definition == typeof(TypeIdDecoded<>))
            return typeof(TypeIdDecodedToStringConverter<>).MakeGenericType(type.GetGenericArguments());

        return null;
    }
}
