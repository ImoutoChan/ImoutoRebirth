using ImoutoRebirth.Room.Domain;

namespace ImoutoRebirth.Room.Application.Services;

public record SetAlternativesResult(bool Changed, IReadOnlyCollection<AlternativeHash> Alternatives);

public interface ICollectionFileRepository
{
    Task<CollectionFile?> GetById(Guid id);

    Task<CollectionFile?> GetByIdForUpdate(Guid fileId, CancellationToken ct);

    Task<SetAlternativesResult> SetAlternatives(
        Guid fileId,
        IReadOnlyCollection<string> hashes,
        CancellationToken ct);

    Task Create(CollectionFile collectionFile);

    Task Update(CollectionFile file);

    Task<IReadOnlyCollection<string>> FilterOutExistingPaths(
        Guid collectionId,
        IReadOnlyCollection<string> inputPaths,
        CancellationToken ct = default);

    Task Remove(Guid id);

    Task<bool> HasOtherReference(Guid fileId, string path, CancellationToken ct);

    Task<string?> GetWithMd5(
        Guid collectionId,
        string md5,
        string path,
        CancellationToken ct = default);
}
