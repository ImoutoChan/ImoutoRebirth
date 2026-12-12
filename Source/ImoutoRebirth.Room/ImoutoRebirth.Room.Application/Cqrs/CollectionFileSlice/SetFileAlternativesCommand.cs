using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Room.Application.Services;

namespace ImoutoRebirth.Room.Application.Cqrs.CollectionFileSlice;

public record SetFileAlternativesCommand(Guid FileId, IReadOnlyCollection<string> Alternatives) : ICommand;

internal class SetFileAlternativesCommandHandler : ICommandHandler<SetFileAlternativesCommand>
{
    private readonly ICollectionFileRepository _collectionFileRepository;
    private readonly IRemoteCommandService _remoteCommandService;

    public SetFileAlternativesCommandHandler(
        ICollectionFileRepository collectionFileRepository,
        IRemoteCommandService remoteCommandService)
    {
        _collectionFileRepository = collectionFileRepository;
        _remoteCommandService = remoteCommandService;
    }

    public async Task Handle(SetFileAlternativesCommand command, CancellationToken ct)
    {
        var file = await _collectionFileRepository
            .GetByIdForUpdate(command.FileId, ct)
            .GetAggregateOrThrow(command.FileId);

        var hashes = file.NormalizeAlternativeMd5s(command.Alternatives);
        var result = await _collectionFileRepository.SetAlternatives(file.Id, hashes, ct);

        if (result.Changed)
            await _remoteCommandService.UpdateFileAlternatives(file.Id, result.Alternatives, ct);
    }
}
