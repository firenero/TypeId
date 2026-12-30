using System.Text.Json;

namespace FastIDs.TypeId.Serialization.SystemTextJson;

public static class Extensions
{
    public static JsonSerializerOptions ConfigureForTypeId(this JsonSerializerOptions options)
    {
        options.Converters.Add(new TypeIdConverter());
        options.Converters.Add(new TypeIdDecodedConverter());
        options.Converters.Add(new GenericTypeIdConverterFactory());
        return options;
    }
}