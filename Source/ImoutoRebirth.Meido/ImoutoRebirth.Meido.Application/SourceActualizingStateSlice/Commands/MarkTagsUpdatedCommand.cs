using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using NodaTime;

namespace ImoutoRebirth.Meido.Application.SourceActualizingStateSlice.Commands;

public record MarkTagsUpdatedCommand(
        MetadataSource Source,
        IReadOnlyCollection<string> PostIds,
        int LastHistoryId,
        int? ExpectedHistoryId,
        bool RetryContinuation = false)
    : ICommand<bool>;

internal class MarkTagsUpdatedCommandHandler : ICommandHandler<MarkTagsUpdatedCommand, bool>
{
    private readonly IEventStorage _eventStorage;
    private readonly ISourceActualizingStateRepository _sourceActualizingStateRepository;
    private readonly IClock _clock;

    public MarkTagsUpdatedCommandHandler(
        ISourceActualizingStateRepository sourceActualizingStateRepository,
        IEventStorage eventStorage,
        IClock clock)
    {
        _sourceActualizingStateRepository = sourceActualizingStateRepository;
        _eventStorage = eventStorage;
        _clock = clock;
    }

    public async Task<bool> Handle(MarkTagsUpdatedCommand request, CancellationToken ct)
    {
        var (source, postIds, lastHistoryId, expectedHistoryId, retryContinuation) = request;
        if (source == MetadataSource.Danbooru && expectedHistoryId == null)
            return false;

        var state = await _sourceActualizingStateRepository.GetForUpdate(source, ct);
        var currentHistoryId = state.LastProcessedTagHistoryId;
        if (lastHistoryId == currentHistoryId)
            return retryContinuation && expectedHistoryId < lastHistoryId;

        if (lastHistoryId < currentHistoryId || expectedHistoryId.HasValue && expectedHistoryId != currentHistoryId)
            return false;

        var result = state.MarkTagsUpdated(lastHistoryId, postIds, _clock.GetCurrentInstant());
        _eventStorage.AddRange(result.EventsCollection);

        return true;
    }
}
