namespace ImoutoRebirth.Meido.MessageContracts;

public record GetSourceParsingStates;

public record SourceParsingStates(IReadOnlyCollection<SourceParsingInfo> Sources);

public record SourceParsingInfo(
    int SourceId,
    long Pending,
    bool HistoryEnabled,
    int? LastTagHistoryId,
    DateTimeOffset? LastTagUpdateAt,
    DateTimeOffset? LastNoteUpdateAt);
