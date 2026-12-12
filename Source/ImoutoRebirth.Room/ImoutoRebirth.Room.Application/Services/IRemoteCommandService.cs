namespace ImoutoRebirth.Room.Application.Services;

public record AlternativeHash(Guid Id, string Md5);

public interface IRemoteCommandService
{
    Task UpdateFileAlternatives(Guid fileId, IReadOnlyCollection<AlternativeHash> alternatives, CancellationToken ct);

    Task RequestMetadataUpdate(Guid fileId, string md5, string fileName);

    Task RequestMetadataUpdateForRenamedFile(Guid fileId, string md5, string newFileName);

    Task SaveLocationTags(Guid fileId, IReadOnlyCollection<string> tags);

    Task UpdateFileMetadataRequest(Guid fileId, string fullName);
}
