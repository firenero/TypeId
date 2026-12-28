namespace FastIDs.TypeId;

/// <summary>
/// Declares the TypeId type (prefix) used by <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/>.
/// </summary>
/// <remarks>
/// <code>
/// [TypeId("user")]
/// public class User
/// {
///     public TypeId&lt;User&gt; Id { get; init; }
/// }
/// </code>
/// The attribute is not inherited: IDs of a derived class are not interchangeable with IDs of its base class, so it needs its own type.
/// <br/><br/>
/// The attribute is read and validated once, when the type is needed for the first time. If it's missing or invalid, every operation that needs the type
/// throws <see cref="TypeInitializationException"/> with the reason in <see cref="Exception.InnerException"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, Inherited = false)]
public sealed class TypeIdAttribute : Attribute
{
    /// <summary>
    /// The type part of the TypeId without the separator, e.g. <c>user</c>.
    /// </summary>
    public string Type { get; }

    /// <summary>
    /// Declares the TypeId type of the entity.
    /// </summary>
    /// <param name="type">
    /// The type part of the TypeId without the separator, e.g. <c>user</c>. Can be empty.
    /// Must contain only lowercase ASCII letters and underscores, can't start or end with an underscore and can be at most 63 characters long.
    /// </param>
    public TypeIdAttribute(string type)
    {
        Type = type;
    }
}
