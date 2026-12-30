using System.Text.Json;
using System.Text.Json.Serialization;

namespace AklatKamay.Shared.Common;

public static class AppJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}
