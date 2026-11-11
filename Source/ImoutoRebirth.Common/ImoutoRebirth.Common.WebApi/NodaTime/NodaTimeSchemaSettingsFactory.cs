using System.Text.Json;
using System.Text.Json.Nodes;

namespace ImoutoRebirth.Common.WebApi.NodaTime;

public static class NodaTimeSchemaSettingsFactory
{
    public static NodaTimeSchemaSettings CreateNodaTimeSchemaSettings(
        this JsonSerializerOptions jsonSerializerOptions)
    {
        return new NodaTimeSchemaSettings(ResolvePropertyName, FormatToJsonNodes, true);

        string ResolvePropertyName(string propertyName)
            => jsonSerializerOptions.PropertyNamingPolicy?.ConvertName(propertyName) ?? propertyName;

        static IList<JsonNode> FormatToJsonNodes(object value)
        {
            if (value is IList<JsonNode> nodes)
                return nodes;

            if (value is JsonArray array)
                return array.Select(x => x!).ToList();

            var node = JsonSerializer.SerializeToNode(value);

            return node switch
            {
                JsonArray jsonArray => jsonArray.Select(x => x!).ToList(),
                null => [],
                _ => [node]
            };
        }
    }
}
