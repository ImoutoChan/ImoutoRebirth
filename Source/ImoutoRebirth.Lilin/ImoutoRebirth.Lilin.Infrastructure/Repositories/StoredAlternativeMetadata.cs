using System.Text.Json;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.TagAggregate;

namespace ImoutoRebirth.Lilin.Infrastructure.Repositories;

internal record StoredAlternativeMetadata(
    IReadOnlyCollection<StoredAlternativeMetadata.Tag> Tags,
    IReadOnlyCollection<StoredAlternativeMetadata.Note> Notes)
{
    public record Tag(string Type, string Name, string? Value, IReadOnlyCollection<string>? Synonyms, int Options);

    public record Note(string? SourceId, string Label, int PositionFromLeft, int PositionFromTop, int Width, int Height);

    public static string Serialize(SourceMetadata metadata)
    {
        var tags = metadata.Tags
            .Select(x => new Tag(x.Type, x.Name, x.Value, x.Synonyms, (int)x.Options))
            .ToArray();
        var notes = metadata.Notes
            .Select(x => new Note(x.SourceId, x.Label, x.PositionFromLeft, x.PositionFromTop, x.Width, x.Height))
            .ToArray();

        return JsonSerializer.Serialize(new StoredAlternativeMetadata(tags, notes));
    }

    public static SourceMetadata Deserialize(int source, string json)
    {
        var metadata = JsonSerializer.Deserialize<StoredAlternativeMetadata>(json)
                       ?? throw new JsonException($"Missing alternative metadata for source {source}.");

        var tags = metadata.Tags
            .Select(x => new ActualizeTag(x.Type, x.Name, x.Value, x.Synonyms, (TagOptions)x.Options))
            .ToArray();
        var notes = metadata.Notes
            .Select(x => new ActualizeNote(x.SourceId, x.Label, x.PositionFromLeft, x.PositionFromTop, x.Width, x.Height))
            .ToArray();

        return new SourceMetadata(source, tags, notes);
    }
}
