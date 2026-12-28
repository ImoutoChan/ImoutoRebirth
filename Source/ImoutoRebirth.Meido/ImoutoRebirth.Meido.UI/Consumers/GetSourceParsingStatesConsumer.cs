using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit;
using Microsoft.Extensions.Options;

namespace ImoutoRebirth.Meido.UI.Consumers;

public class GetSourceParsingStatesConsumer : IConsumer<GetSourceParsingStates>
{
    private readonly IParsingStatusRepository _parsingStatusRepository;
    private readonly ISourceActualizingStateRepository _sourceActualizingStateRepository;
    private readonly IOptions<MetadataActualizerSettings> _settings;

    public GetSourceParsingStatesConsumer(
        IParsingStatusRepository parsingStatusRepository,
        ISourceActualizingStateRepository sourceActualizingStateRepository,
        IOptions<MetadataActualizerSettings> settings)
    {
        _parsingStatusRepository = parsingStatusRepository;
        _sourceActualizingStateRepository = sourceActualizingStateRepository;
        _settings = settings;
    }

    public async Task Consume(ConsumeContext<GetSourceParsingStates> context)
    {
        var ct = context.CancellationToken;
        var counts = await _parsingStatusRepository.GetCounts(ct);
        var actualizing = await _sourceActualizingStateRepository.GetAll(ct);
        var activeSources = _settings.Value.ActiveSources ?? [];

        var states = Enum.GetValues<MetadataSource>()
            .Select(source =>
            {
                var state = actualizing.FirstOrDefault(x => x.Source == source);
                var sourceCounts = counts.GetValueOrDefault(source);
                var historyEnabled = source is MetadataSource.Danbooru or MetadataSource.Yandere
                                     && activeSources.Contains(source);

                return new SourceParsingInfo(
                    (int)source,
                    sourceCounts?.Pending ?? 0,
                    sourceCounts?.Errors ?? 0,
                    historyEnabled,
                    state is { LastProcessedTagHistoryId: > 0 } ? state.LastProcessedTagHistoryId : null,
                    state?.LastProcessedTagUpdateAt.ToDateTimeOffset(),
                    state?.LastProcessedNoteUpdateAt.ToDateTimeOffset());
            })
            .ToArray();

        await context.RespondAsync(new SourceParsingStates(states));
    }
}

public class GetSourceParsingStatesConsumerDefinition : ConsumerDefinition<GetSourceParsingStatesConsumer>
{
    public GetSourceParsingStatesConsumerDefinition() => Endpoint(x => x.Temporary = true);
}
