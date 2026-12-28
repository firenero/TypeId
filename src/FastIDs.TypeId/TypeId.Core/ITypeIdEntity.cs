namespace FastIDs.TypeId;

/// <summary>
/// Declares the TypeId type (prefix) used by <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/>.
/// </summary>
/// <remarks>
/// <code>
/// public class User : ITypeIdEntity
/// {
///     public static string TypeIdPrefix => "user";
///
///     public TypeId&lt;User&gt; Id { get; init; }
/// }
/// </code>
/// </remarks>
public interface ITypeIdEntity
{
    /// <summary>
    /// The type part of the TypeId without the separator, e.g. <c>user</c>. Can be empty.
    /// </summary>
    /// <remarks>
    /// Must contain only lowercase ASCII letters and underscores, can't start or end with an underscore and can be at most 63 characters long.
    /// The value is read and validated once, so it must not change. Using an invalid type throws
    /// <see cref="TypeInitializationException"/> with the reason in <see cref="Exception.InnerException"/>.
    /// </remarks>
    static abstract string TypeIdPrefix { get; }
}
