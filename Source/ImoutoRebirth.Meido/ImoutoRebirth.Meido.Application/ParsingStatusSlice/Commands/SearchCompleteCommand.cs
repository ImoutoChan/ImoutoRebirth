using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.Domain.ParsingStatusAggregate;
using NodaTime;

namespace ImoutoRebirth.Meido.Application.ParsingStatusSlice.Commands;

[CommandQuery(System.Data.IsolationLevel.RepeatableRead)]
public record SaveCompletedSearchCommand(
    MetadataSource Source,
    Guid FileId,
    SearchStatus ResultStatus,
    string? ErrorText,
    string? FileIdFromSource) : ICommand;

internal class SaveCompletedSearchCommandHandler : ICommandHandler<SaveCompletedSearchCommand>
{
    private readonly IClock _clock;
    private readonly IEventStorage _eventStorage;
    private readonly IParsingStatusRepository _parsingStatusRepository;

    public SaveCompletedSearchCommandHandler(
        IParsingStatusRepository parsingStatusRepository,
        IEventStorage eventStorage,
        IClock clock)
    {
        _parsingStatusRepository = parsingStatusRepository;
        _eventStorage = eventStorage;
        _clock = clock;
    }

    public async Task Handle(SaveCompletedSearchCommand request, CancellationToken ct)
    {
        var (source, fileId, searchStatus, errorText, fileIdFromSource) = request;

        var parsingStatus = await _parsingStatusRepository
            .Get(fileId, source)
            .GetAggregateOrThrow($"{fileId}, {source}");

        var now = _clock.GetCurrentInstant();
        if (searchStatus != SearchStatus.NotFound || parsingStatus.Status != Status.SearchNotFound)
        {
            var result = parsingStatus.SetSearchResult(searchStatus, fileIdFromSource, errorText, now);
            _eventStorage.AddRange(result.EventsCollection);
        }

        if (searchStatus != SearchStatus.NotFound || parsingStatus.Status != Status.SearchNotFound)
            return;

        if (source == MetadataSource.Danbooru)
            await CreateFallbackParsingStatus(parsingStatus, MetadataSource.Gelbooru, now, ct);

        if (source == MetadataSource.Gelbooru)
            await CreateFallbackParsingStatus(parsingStatus, MetadataSource.Rule34, now, ct);

        if (source == MetadataSource.ExHentai)
            await CreateKoakumaParsingStatus(parsingStatus, now);
    }

    private async Task CreateFallbackParsingStatus(
        ParsingStatus sourceStatus,
        MetadataSource fallbackSource,
        Instant now,
        CancellationToken ct)
    {
        if (await _parsingStatusRepository.Get(sourceStatus.FileId, fallbackSource) != null)
            return;

        var result = ParsingStatus.Create(
            sourceStatus.FileId,
            sourceStatus.Md5,
            sourceStatus.FileName,
            fallbackSource,
            now);

        if (await _parsingStatusRepository.TryAddFallback(result.Result, ct))
            _eventStorage.AddRange(result.EventsCollection);
    }

    private async Task CreateKoakumaParsingStatus(ParsingStatus status, Instant now)
    {
        var existing = await _parsingStatusRepository.Get(status.FileId, MetadataSource.Koakuma);
        if (existing != null)
        {
            if (existing.FileName != status.FileName || existing.Md5 != status.Md5)
                _eventStorage.AddRange(existing.Update(status.Md5, status.FileName, now).EventsCollection);
            return;
        }

        var result = ParsingStatus.Create(
            status.FileId,
            status.Md5,
            status.FileName,
            MetadataSource.Koakuma,
            now);

        await _parsingStatusRepository.Add(result.Result);
        _eventStorage.AddRange(result.EventsCollection);
    }
}
