using System.Text.Json.Nodes;
using NodaTime;

namespace ImoutoRebirth.Common.WebApi.NodaTime;

public class NodaTimeSchemaSettings
{
    public Func<string, string> ResolvePropertyName { get; }

    public Func<object, IList<JsonNode>> FormatToJsonNodes { get; }

    public IDateTimeZoneProvider DateTimeZoneProvider { get; }

    public bool ShouldGenerateExamples { get; }

    public SchemaExamples SchemaExamples { get; }

    /// <param name="resolvePropertyName">Function that resolves property name by proper naming strategy.</param>
    /// <param name="formatToJsonNodes">Function that formats object as json.</param>
    /// <param name="shouldGenerateExamples">Should the example node be generated.</param>
    /// <param name="schemaExamples"><see cref="SchemaExamples"/> for schema example values.</param>
    /// <param name="dateTimeZoneProvider"><see cref="IDateTimeZoneProvider"/> configured in Startup.</param>
    public NodaTimeSchemaSettings(
        Func<string, string> resolvePropertyName,
        Func<object, IList<JsonNode>> formatToJsonNodes,
        bool shouldGenerateExamples,
        SchemaExamples? schemaExamples = null,
        IDateTimeZoneProvider? dateTimeZoneProvider = null)
    {
        ResolvePropertyName = resolvePropertyName;
        FormatToJsonNodes = formatToJsonNodes;

        DateTimeZoneProvider = dateTimeZoneProvider ?? DateTimeZoneProviders.Tzdb;

        ShouldGenerateExamples = shouldGenerateExamples;
        SchemaExamples = schemaExamples ?? new SchemaExamples(
            DateTimeZoneProvider,
            dateTimeUtc: null,
            dateTimeZone: null);
    }
}
