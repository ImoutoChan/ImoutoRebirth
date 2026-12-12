using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;

namespace ImoutoRebirth.Lilin.Application.Persistence;

public interface IFileAlternativesRepository
{
    Task<AlternativeOwner?> GetOwner(Guid alternativeId, CancellationToken ct);

    Task<IReadOnlyCollection<AlternativeFile>> Synchronize(
        Guid fileId,
        IReadOnlyList<AlternativeFile> alternatives,
        CancellationToken ct);

    Task MarkSearchSent(Guid alternativeFileId, CancellationToken ct);

    Task Store(AlternativeMetadata result, CancellationToken ct);

    Task SetOrigin(Guid fileId, int source, Guid? alternativeFileId, CancellationToken ct);

    Task<FileAlternativeSources> GetSources(Guid fileId, int? source, CancellationToken ct);

    Task<IReadOnlyCollection<SourceMetadata>> GetMetadata(
        IReadOnlyCollection<AlternativeChange> changes,
        CancellationToken ct);
}

public record AlternativeOwner(Guid FileId, bool IsActive);

public record AlternativeMetadata(Guid AlternativeFileId, SourceMetadata Metadata);

public record SourceMetadata(int Source, IReadOnlyCollection<ActualizeTag> Tags, IReadOnlyCollection<ActualizeNote> Notes);
