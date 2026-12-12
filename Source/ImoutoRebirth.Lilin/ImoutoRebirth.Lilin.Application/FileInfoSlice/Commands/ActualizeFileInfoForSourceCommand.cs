using System.Data;
using ImoutoRebirth.Common.Application;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Meido.MessageContracts;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record ActualizeFileInfoForSourceCommand(
    Guid FileId,
    int SourceId,
    IReadOnlyCollection<ActualizeTag> Tags,
    IReadOnlyCollection<ActualizeNote> Notes) : ICommand;

public record ActualizeTag(
    string Type,
    string Name,
    string? Value,
    IReadOnlyCollection<string>? Synonyms,
    TagOptions Options);

public record ActualizeNote(
    string? SourceId,
    string Label,
    int PositionFromLeft,
    int PositionFromTop,
    int Width,
    int Height);

internal class ActualizeFileInfoForSourceCommandHandler
    : ICommandHandler<ActualizeFileInfoForSourceCommand>
{
    private readonly IFileAlternativesRepository _alternatives;
    private readonly IDistributedCommandBus _bus;
    private readonly IFileMetadataUpdater _metadataUpdater;
    private readonly IEventStorage _eventStorage;
    private readonly IFileInfoRepository _fileInfoRepository;

    public ActualizeFileInfoForSourceCommandHandler(
        IFileAlternativesRepository alternatives,
        IDistributedCommandBus bus,
        IFileMetadataUpdater metadataUpdater,
        IEventStorage eventStorage,
        IFileInfoRepository fileInfoRepository)
    {
        _alternatives = alternatives;
        _bus = bus;
        _metadataUpdater = metadataUpdater;
        _eventStorage = eventStorage;
        _fileInfoRepository = fileInfoRepository;
    }

    public async Task Handle(ActualizeFileInfoForSourceCommand forSourceCommand, CancellationToken ct)
    {
        var (fileId, source, tags, notes) = forSourceCommand;
        WellKnownTagSources.ValidateId(source);

        var metadata = new SourceMetadata(source, tags, notes);
        var trackedByMeido = WellKnownTagSources.IsTrackedByMeido(source);
        var owner = trackedByMeido ? await _alternatives.GetOwner(fileId, ct) : null;

        if (owner != null)
        {
            if (owner.IsActive)
                await ApplyAlternative(owner.FileId, new AlternativeMetadata(fileId, metadata), ct);

            await _bus.SendAsync(new SavedCommand(fileId, source), ct);
            return;
        }

        var fileInfo = await _fileInfoRepository.Get(fileId, ct);

        if (trackedByMeido)
            await _alternatives.SetOrigin(fileId, source, null, ct);

        var result = await _metadataUpdater.UpdateMetadata(fileInfo, metadata, ct);

        _eventStorage.AddRange(result);
        await _fileInfoRepository.Save(fileInfo);
    }

    private async Task ApplyAlternative(Guid fileId, AlternativeMetadata update, CancellationToken ct)
    {
        var original = await _fileInfoRepository.Get(fileId, ct);
        await _alternatives.Store(update, ct);

        if (await _metadataUpdater.ApplyAlternatives(original, update, ct))
            await _fileInfoRepository.Save(original);
    }
}
