using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace FastIDs.TypeId;

internal class TypeIdTypeConverterBase : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
    
    public override bool CanConvertTo(ITypeDescriptorContext? context, [NotNullWhen(true)] Type? destinationType) => 
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);
}

internal sealed class TypeIdTypeConverter : TypeIdTypeConverterBase
{
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text
            ? TypeId.Parse(text)
            : base.ConvertFrom(context, culture, value);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        value is TypeId typeId
            ? typeId.ToString()
            : base.ConvertTo(context, culture, value, destinationType);
}

internal sealed class TypeIdDecodedTypeConverter : TypeIdTypeConverterBase
{
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text
            ? TypeId.Parse(text).Decode()
            : base.ConvertFrom(context, culture, value);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        value is TypeIdDecoded typeIdDecoded
            ? typeIdDecoded.ToString()
            : base.ConvertTo(context, culture, value, destinationType);
}

/// <summary>
/// Implemented by <see cref="TypeId{T}"/> and <see cref="TypeIdDecoded{T}"/> to parse a value when T is not known at compile time.
/// </summary>
internal interface ITypedIdParser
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
internal sealed class TypedIdTypeConverter : TypeIdTypeConverterBase
{
    private readonly ITypedIdParser _parser;

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "The type is always a struct, so its default value is created without calling a constructor.")]
    public TypedIdTypeConverter(Type type)
    {
        _parser = (ITypedIdParser)RuntimeHelpers.GetUninitializedObject(type);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
        value is string text
            ? _parser.Parse(text)
            : base.ConvertFrom(context, culture, value);
}
