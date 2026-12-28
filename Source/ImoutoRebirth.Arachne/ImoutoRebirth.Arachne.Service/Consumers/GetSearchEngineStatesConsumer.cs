using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Arachne.Service.SearchEngineHistory;
using MassTransit;
using SearchEngineType = ImoutoRebirth.Arachne.Core.Models.SearchEngineType;

namespace ImoutoRebirth.Arachne.Service.Consumers;

public class GetSearchEngineStatesConsumer : IConsumer<GetSearchEngineStates>
{
    private readonly SearchEngineAvailability _availability;
    private readonly SearchActivity _activity;
    private readonly TagsSearchEngineHistoryAccessor _tags;
    private readonly NotesSearchEngineHistoryAccessor _notes;

    public GetSearchEngineStatesConsumer(
        SearchEngineAvailability availability,
        SearchActivity activity,
        TagsSearchEngineHistoryAccessor tags,
        NotesSearchEngineHistoryAccessor notes)
    {
        _availability = availability;
        _activity = activity;
        _tags = tags;
        _notes = notes;
    }

    public Task Consume(ConsumeContext<GetSearchEngineStates> context)
        => context.RespondAsync(new SearchEngineStates(Enum.GetValues<SearchEngineType>().Select(GetState).ToArray()));

    private SearchEngineState GetState(SearchEngineType source)
        => new(
            (int)source,
            _availability.GetStatus(source),
            _activity.IsParsing(source),
            _tags.IsLoading(source),
            _notes.IsLoading(source));
}
