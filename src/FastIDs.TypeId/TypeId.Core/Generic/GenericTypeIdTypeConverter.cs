using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace FastIDs.TypeId;

/// <summary>
/// Implemented by <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> to parse a value when T is not known at compile time.
/// </summary>
internal interface IGenericTypeIdParser
{
    object Parse(string input);
}

/// <summary>
/// Converts <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> of any T.
/// </summary>
/// <remarks>
/// An attribute can't refer to a converter that depends on T, so <see cref="TypeDescriptor"/> passes the type to convert to the constructor.
/// The conversion to string is implemented in the base class.
/// </remarks>
internal sealed class GenericTypeIdTypeConverter : TypeIdTypeConverterBase
{
    private readonly IGenericTypeIdParser _parser;

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "The type is always a struct, so its default value is created without calling a constructor.")]
    public GenericTypeIdTypeConverter(Type type)
    {
        _parser = (IGenericTypeIdParser)RuntimeHelpers.GetUninitializedObject(type);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text
            ? _parser.Parse(text)
            : base.ConvertFrom(context, culture, value);
}
