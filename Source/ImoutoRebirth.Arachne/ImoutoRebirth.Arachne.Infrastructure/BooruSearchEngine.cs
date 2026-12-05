using System.Net;
using Flurl.Http;
using Imouto.BooruParser;
using Imouto.BooruParser.Extensions;
using Imouto.BooruParser.Implementations;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Abstract;
using Mackiovello.Maybe;
using Microsoft.Extensions.Logging;
using SearchResult = ImoutoRebirth.Arachne.Core.Models.SearchResult;

namespace ImoutoRebirth.Arachne.Infrastructure;

internal class BooruSearchEngine : ISearchEngine
{
    private const int DanbooruHistoryPageSize = 1000;
    private const int DanbooruHistoryPagesPerBatch = 2;
    private static readonly TimeSpan DanbooruRateLimitFallback = TimeSpan.FromMinutes(1);

    private readonly IBooruApiLoader _booruLoader;
    private readonly IBooruPostConverter _postConverter;
    private readonly ILogger<BooruSearchEngine> _logger;
    private DateTimeOffset _danbooruHistoryRetryAt;

    public SearchEngineType SearchEngineType { get; }

    public BooruSearchEngine(
        IBooruApiLoader loader, 
        SearchEngineType searchEngineType,
        IBooruPostConverter postConverter,
        ILogger<BooruSearchEngine> logger)
    {
        _postConverter = postConverter;
        _logger = logger;
        SearchEngineType = searchEngineType;
        _booruLoader = loader;
    }

    public async Task<SearchResult> Search(Image image)
    {
        try
        {
            var post = await FindPost(image.Md5);

            return post.SelectOrElse(
                x => _postConverter.Convert(x, image, SearchEngineType),
                () => Metadata.NotFound(image, SearchEngineType));
        }
        catch (Exception e)
        {
            return new SearchError(image, SearchEngineType, e.ToString());
        }
    }

    public async Task<LoadedTagsHistory> LoadChangesForTagsSinceHistoryId(int historyId, CancellationToken ct)
    {
        try
        {
            var (history, hasMore) = await LoadTagHistory(historyId, ct);

            var first = history.FirstOrDefault();
            if (first != null)
            {
                var lastHistoryId = history.MaxBy(x => x.HistoryId)!.HistoryId;
                var postIds = history.Select(x => x.PostId).ToArray();
                var parentPostIds = history
                    .Where(x => x.ParentChanged && !string.IsNullOrWhiteSpace(x.ParentId))
                    .Select(x => x.ParentId!)
                    .ToArray();

                var changedPostIds = postIds.Union(parentPostIds).ToList();

                _logger.LogInformation(
                    "Requested tags history loaded with {PostTagUpdatesCount} for {SearchEngine} with last history id {LastHistoryId}",
                    history.Count,
                    SearchEngineType,
                    lastHistoryId);

                return new LoadedTagsHistory(changedPostIds, lastHistoryId) { HasMore = hasMore };
            }
                
            _logger.LogDebug("No tag history changes for {SearchEngine} after {HistoryId}", SearchEngineType, historyId);
            return new LoadedTagsHistory([], historyId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load tag history for {SearchEngine}", SearchEngineType);
            throw;
        }
    }

    public async Task<LoadedNotesHistory> LoadChangesForNotesSince(DateTimeOffset lastProcessedNoteUpdateAt)
    {
        try
        {
            var history = await LoadNoteHistory(lastProcessedNoteUpdateAt);

            var first = history.FirstOrDefault();
            if (first != null)
            {
                var lastDate = history.MaxBy(x => x.UpdatedAt)!.UpdatedAt;
                var postIds = history.Select(x => x.PostId).ToArray();

                _logger.LogInformation(
                    "Requested notes history loaded with {PostTagUpdatesCount} for {SearchEngine}",
                    history.Count,
                    SearchEngineType);

                return new LoadedNotesHistory(postIds, lastDate);
            }

            _logger.LogDebug("No note history changes for {SearchEngine}", SearchEngineType);
            return new LoadedNotesHistory([], lastProcessedNoteUpdateAt);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Exception occured while loading notes history update");
            throw;
        }
    }

    private Task<IReadOnlyCollection<NoteHistoryEntry>> LoadNoteHistory(DateTimeOffset lastProcessedNoteUpdateAt)
        => _booruLoader.GetNoteHistoryToDateTimeAsync(lastProcessedNoteUpdateAt).ToListAsync();

    private async Task<(IReadOnlyCollection<TagHistoryEntry> History, bool HasMore)> LoadTagHistory(
        int historyId,
        CancellationToken ct)
    {
        if (SearchEngineType == SearchEngineType.Danbooru)
            return await LoadDanbooruTagHistory(historyId, ct);

        var history = historyId == 0
            ? await _booruLoader.GetTagHistoryFirstPageAsync(ct: ct)
            : await _booruLoader.GetTagHistoryFromIdToPresentAsync(historyId, ct: ct).ToListAsync();

        return (history, false);
    }

    private async Task<(IReadOnlyCollection<TagHistoryEntry> History, bool HasMore)> LoadDanbooruTagHistory(
        int historyId,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (DateTimeOffset.UtcNow < _danbooruHistoryRetryAt)
        {
            _logger.LogDebug("Danbooru tag history is paused until {RetryAt}", _danbooruHistoryRetryAt);
            return ([], false);
        }

        var history = new List<TagHistoryEntry>();
        try
        {
            if (historyId == 0)
                return (await _booruLoader.GetTagHistoryFirstPageAsync(ct: ct), false);

            for (var pageNumber = 0; pageNumber < DanbooruHistoryPagesPerBatch; pageNumber++)
            {
                ct.ThrowIfCancellationRequested();

                var page = await _booruLoader.GetTagHistoryPageAsync(
                    new SearchToken($"a{historyId}"),
                    DanbooruHistoryPageSize,
                    ct);
                var newEntries = page.Results.Where(x => x.HistoryId > historyId).ToArray();
                if (newEntries.Length == 0)
                    return (history, false);

                history.AddRange(newEntries);
                historyId = newEntries.Max(x => x.HistoryId);

                if (page.NextToken == null)
                    return (history, false);
            }

            return (history, true);
        }
        catch (FlurlHttpException e) when (e.StatusCode == (int)HttpStatusCode.TooManyRequests)
        {
            var retryAfter = e.Call.Response.ResponseMessage.Headers.RetryAfter;
            var now = DateTimeOffset.UtcNow;
            var retryAt = retryAfter?.Date ?? now + (retryAfter?.Delta ?? DanbooruRateLimitFallback);
            _danbooruHistoryRetryAt = retryAt > now ? retryAt : now + DanbooruRateLimitFallback;
            _logger.LogInformation("Danbooru rate-limited tag history. Pausing until {RetryAt}", _danbooruHistoryRetryAt);

            return (history, false);
        }
    }

    private async Task<Maybe<Post>> FindPost(string md5)
    {
        var post = await _booruLoader.GetPostByMd5Async(md5);
        return post!.ToMaybe();
    }

    public interface IFactory
    {
        BooruSearchEngine Create(
            IBooruApiLoader loader,
            SearchEngineType  searchEngineType);
    }
}
