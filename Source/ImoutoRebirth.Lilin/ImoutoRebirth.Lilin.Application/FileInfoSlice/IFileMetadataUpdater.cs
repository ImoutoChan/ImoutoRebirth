using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice;

public interface IFileMetadataUpdater
{
    Task<bool> ApplyAlternatives(FileInfo original, AlternativeMetadata? update, CancellationToken ct);

    Task<DomainResult> UpdateMetadata(FileInfo file, SourceMetadata metadata, CancellationToken ct);

    Task<DomainResult> UpdateLocationTags(
        FileInfo file,
        IReadOnlyCollection<string> tags,
        CancellationToken ct);
}
