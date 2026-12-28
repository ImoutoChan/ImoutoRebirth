namespace ImoutoRebirth.Arachne.MessageContracts;

public record GetSearchEngineStates;

public record SearchEngineStates(IReadOnlyCollection<SearchEngineState> Sources);

public record SearchEngineState(
    int SourceId,
    bool? IsAvailable,
    bool IsParsing,
    bool IsReadingTagHistory,
    bool IsReadingNoteHistory);
