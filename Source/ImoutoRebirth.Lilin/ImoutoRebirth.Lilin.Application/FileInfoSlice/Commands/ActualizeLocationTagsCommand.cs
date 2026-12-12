using System.Data;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.Persistence;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record ActualizeLocationTagsCommand(
    Guid FileId,
    IReadOnlyCollection<string> LocationTags) : ICommand;

internal class ActualizeLocationTagsCommandHandler : ICommandHandler<ActualizeLocationTagsCommand>
{
    private readonly IFileInfoRepository _fileInfoRepository;
    private readonly IFileMetadataUpdater _metadataUpdater;
    private readonly IEventStorage _eventStorage;

    public ActualizeLocationTagsCommandHandler(
        IFileInfoRepository fileInfoRepository,
        IFileMetadataUpdater metadataUpdater,
        IEventStorage eventStorage)
    {
        _fileInfoRepository = fileInfoRepository;
        _metadataUpdater = metadataUpdater;
        _eventStorage = eventStorage;
    }

    public async Task Handle(ActualizeLocationTagsCommand command, CancellationToken ct)
    {
        var file = await _fileInfoRepository.Get(command.FileId, ct);
        var result = await _metadataUpdater.UpdateLocationTags(file, command.LocationTags, ct);

        _eventStorage.AddRange(result);
        await _fileInfoRepository.Save(file);
    }
}
