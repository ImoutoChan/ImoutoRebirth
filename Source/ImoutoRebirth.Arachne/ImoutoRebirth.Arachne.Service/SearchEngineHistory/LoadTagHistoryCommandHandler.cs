using ImoutoRebirth.Arachne.Core;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Arachne.Service.SearchEngineHistory;

public class LoadTagHistoryCommandHandler
{
    private readonly ILogger<LoadTagHistoryCommandHandler> _logger;
    private readonly IArachneSearchService _arachneSearchService;
    private readonly TagsSearchEngineHistoryAccessor _searchEngineHistoryAccessor;
    private readonly SearchEngineAvailability _availability;

    public LoadTagHistoryCommandHandler(
        ILogger<LoadTagHistoryCommandHandler> logger,
        IArachneSearchService arachneSearchService,
        TagsSearchEngineHistoryAccessor searchEngineHistoryAccessor,
        SearchEngineAvailability availability)
    {
        _logger = logger;
        _arachneSearchService = arachneSearchService;
        _searchEngineHistoryAccessor = searchEngineHistoryAccessor;
        _availability = availability;
    }

    public async Task Handle(ConsumeContext context, SearchEngineType searchEngineType, int lastProcessedTagHistoryId)
    {
        var expired = (DateTime.UtcNow - context.SentTime) > TimeSpan.FromMinutes(1);
        if (expired)
        {
            _logger.LogDebug("Tag history request for {SearchEngine} expired", searchEngineType);
            return;
        }

        if (!_availability.IsAvailable(searchEngineType))
        {
            _logger.LogTrace("Skipping history request for unavailable {SearchEngine}", searchEngineType);
            return;
        }

        if (!_searchEngineHistoryAccessor.GainAccess(searchEngineType))
        {
            _logger.LogDebug("Tag history is already loading for {SearchEngine}", searchEngineType);
            return;
        }

        try
        {
            var history = await _arachneSearchService.LoadChangesForTagsSinceHistoryId(
                lastProcessedTagHistoryId,
                searchEngineType,
                context.CancellationToken);

            if (history.LastHistoryId <= lastProcessedTagHistoryId)
                return;

            var command = new TagsUpdatedCommand(
                (int)searchEngineType,
                history.ChangedPostIds.ToArray(),
                history.LastHistoryId)
            {
                ExpectedHistoryId = lastProcessedTagHistoryId,
                HasMore = history.HasMore
            };

            await context.Send(command, context.CancellationToken);
        }
        finally
        {
            _searchEngineHistoryAccessor.ReleaseAccess(searchEngineType);
        }
    }
}
