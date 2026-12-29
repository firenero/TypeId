using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace FastIDs.TypeId.EntityFramework;

/// <summary>
/// Generates new <see cref="TypeId{T}"/> values on the client side.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
public sealed class TypeIdValueGenerator<T> : ValueGenerator<TypeId<T>>
{
    /// <inheritdoc />
    public override bool GeneratesTemporaryValues => false;

    /// <inheritdoc />
    public override TypeId<T> Next(EntityEntry entry) => TypeId<T>.New().Encode();
}

/// <summary>
/// Generates new <see cref="TypeIdDecoded{T}"/> values on the client side.
/// </summary>
/// <typeparam name="T">Entity the ID belongs to.</typeparam>
public sealed class TypeIdDecodedValueGenerator<T> : ValueGenerator<TypeIdDecoded<T>>
{
    /// <inheritdoc />
    public override bool GeneratesTemporaryValues => false;

    /// <inheritdoc />
    public override TypeIdDecoded<T> Next(EntityEntry entry) => TypeId<T>.New();
}
