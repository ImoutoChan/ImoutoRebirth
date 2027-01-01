using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Flurl.Http;
using Flurl.Http.Configuration;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Availability;
using ImoutoRebirth.Common;

namespace ImoutoRebirth.Arachne.Infrastructure.Koakuma;

public interface IKoakumaMetadataProvider
{
    Task<IReadOnlyCollection<KoakumaMetadata>> SearchAsync(string galleryName);
}

public record KoakumaMetadata(
    string Title,
    IReadOnlyCollection<GalleryTag> Authors,
    string Publisher,
    IReadOnlyCollection<GalleryTag> Tags,
    IReadOnlyCollection<GalleryTag> Languages,
    int GalleryId,
    DateTimeOffset PostedAt,
    string RawTitle)
{
    public string FileIdFromSource => GalleryId.ToString(CultureInfo.InvariantCulture);
}

public partial class KoakumaMetadataProvider : IKoakumaMetadataProvider, IAvailabilityProvider, IAvailabilityChecker
{
    private const string ClientKey = "koakuma";
    private const string BaseUrl = "https://koakuma.moe";
    private const string GalleriesPath = "api/v1/galleries";
    private const string QueryParameter = "filter[q]";

    private const string AgeConfirmationCookieName = "__Host-prefs";
    private const string AgeConfirmationCookie = $"{AgeConfirmationCookieName}=eyJhZHVsdCI6dHJ1ZX0";
    private const string AgeGateErrorCode = "age-gate";

    private static readonly TimeSpan DefaultRequestRateLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan DefaultSearchRateLimit = TimeSpan.FromMilliseconds(3000);
    private static readonly TimeSpan DefaultAvailabilityCacheDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private readonly IFlurlClientCache _flurlClientCache;
    private readonly TimeSpan _requestRateLimit;
    private readonly TimeSpan _searchRateLimit;
    private readonly TimeSpan _availabilityCacheDuration;

    private readonly Throttler _requestThrottler = new();
    private readonly Throttler _searchThrottler = new();
    private readonly SemaphoreSlim _ageGateLocker = new(1, 1);

    private readonly object _cookieLocker = new();
    private string _requestCookie = AgeConfirmationCookie;
    private int _cookieVersion;
    private long? _lastAvailabilityCheck;
    private bool _isAvailable;

    public KoakumaMetadataProvider(IFlurlClientCache flurlClientCache)
        : this(
            flurlClientCache,
            DefaultRequestRateLimit,
            DefaultSearchRateLimit,
            DefaultAvailabilityCacheDuration)
    {
    }

    internal KoakumaMetadataProvider(
        IFlurlClientCache flurlClientCache,
        TimeSpan requestRateLimit,
        TimeSpan searchRateLimit,
        TimeSpan availabilityCacheDuration)
    {
        _flurlClientCache = flurlClientCache;
        _requestRateLimit = requestRateLimit;
        _searchRateLimit = searchRateLimit;
        _availabilityCacheDuration = availabilityCacheDuration;
    }

    public SearchEngineType ForType => SearchEngineType.Koakuma;

    public IAvailabilityChecker CreateAvailabilityChecker() => this;

    public async Task<bool> IsAvailable(CancellationToken ct)
    {
        if (_isAvailable
            && _lastAvailabilityCheck is { } last
            && Stopwatch.GetElapsedTime(last) < _availabilityCacheDuration)
        {
            return true;
        }

        await CheckConnection(null, ct);

        return _isAvailable;
    }

    public async Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        var check = await SourceConnectionHelper.RunCheckAsync(ProbeConnectionAsync, ct);

        _isAvailable = check.Status == SourceConnectionState.Reachable;
        _lastAvailabilityCheck = Stopwatch.GetTimestamp();

        return check;
    }

    public async Task<IReadOnlyCollection<KoakumaMetadata>> SearchAsync(string galleryName)
    {
        if (string.IsNullOrWhiteSpace(galleryName))
            return [];

        var searchTokens = CreateSearchTokens(galleryName);

        if (searchTokens.None())
            return [];

        var search = await SearchGalleryIds(searchTokens);

        if (search.QueryIsTooBroad)
        {
            var narrowedTokens = NarrowSearchTokens(searchTokens);

            search = narrowedTokens.Count == searchTokens.Count
                ? search
                : await SearchGalleryIds(narrowedTokens);

            if (search.QueryIsTooBroad)
                throw new KoakumaMetadataProviderException("The source rejects the search query as too broad.");
        }

        var galleryIds = search.GalleryIds;

        if (galleryIds.None())
            return [];

        const int maxDetailedGalleries = 12;
        var responses = new List<GalleryDetailResponse>();

        foreach (var galleryId in galleryIds.Take(maxDetailedGalleries))
        {
            var detail = await GetDetails(galleryId);

            if (detail != null)
                responses.Add(detail);
        }

        var metadata = CreateMetadata(responses);

        if (responses.Any() && metadata.None())
            throw UnexpectedResponse();

        return metadata;
    }

    private async Task<SourceConnectionCheck> ProbeConnectionAsync(CancellationToken ct)
    {
        await WaitForSendSlotAsync(isSearch: false, ct);
        var probe = await SendProbeRequestAsync(ct);

        try
        {
            if (!IsAgeGate((HttpStatusCode)probe.Response.StatusCode, probe.Body))
                return DescribeProbe(probe.Response, probe.Body);

            if (!await ConfirmAgeGateAsync(probe.CookieVersion, ct))
                return DescribeProbe(probe.Response, probe.Body);
        }
        finally
        {
            probe.Response.Dispose();
        }

        await WaitForSendSlotAsync(isSearch: false, ct);
        var confirmed = await SendProbeRequestAsync(ct);

        using (confirmed.Response)
            return DescribeProbe(confirmed.Response, confirmed.Body);
    }

    private async Task<GalleryIdSearchResult> SearchGalleryIds(IReadOnlyList<string> searchTokens)
    {
        var query = string.Join(' ', searchTokens);
        var searchResponse = await GetBodyWithRetriesAsync(
            cookie => Request(GalleriesPath, cookie).SetQueryParam(QueryParameter, query),
            isSearch: true);

        if (searchResponse.Status == HttpStatusCode.BadRequest)
        {
            if (!IsQueryTooBroad(searchResponse.Body))
                throw new KoakumaMetadataProviderException($"The source rejected the request: {DescribeError(searchResponse.Body)}");

            return new GalleryIdSearchResult(true, []);
        }

        EnsureSuccess(searchResponse.Status, searchResponse.Body);

        var search = JsonSerializer.Deserialize<GallerySearchResponse>(searchResponse.Body);

        if (search?.Data == null)
            throw UnexpectedResponse();

        var galleryIds = search.Data
            .Select(x => TryGetGalleryId(x.Id, out var id) ? id : (int?)null)
            .Where(x => x != null)
            .Select(x => x!.Value)
            .ToArray();

        if (search.Data.Any() && galleryIds.None())
            throw UnexpectedResponse();

        return new GalleryIdSearchResult(false, galleryIds);
    }

    private async Task<GalleryDetailResponse?> GetDetails(int galleryId)
    {
        var detail = await GetBodyWithRetriesAsync(
            cookie => Request(UrlForGallery(galleryId), cookie),
            isSearch: false);

        if (detail.Status == HttpStatusCode.NotFound)
            return null;

        EnsureSuccess(detail.Status, detail.Body);

        return JsonSerializer.Deserialize<GalleryDetailResponse>(detail.Body) ?? throw UnexpectedResponse();
    }

    private async Task<ResponseInfo> GetBodyWithRetriesAsync(Func<string, IFlurlRequest> createRequest, bool isSearch)
    {
        var response = await GetBodyAsync(createRequest, isSearch);

        if (IsAgeGate(response.Status, response.Body))
        {
            if (!await ConfirmAgeGateAsync(response.CookieVersion))
                return response;

            response = await GetBodyAsync(createRequest, isSearch);
        }

        if (response.Status == HttpStatusCode.TooManyRequests)
        {
            await Task.Delay(GetThrottleRetryDelay(response.Body));
            response = await GetBodyAsync(createRequest, isSearch);
        }

        return response;
    }

    private async Task<ResponseInfo> GetBodyAsync(Func<string, IFlurlRequest> createRequest, bool isSearch)
    {
        await WaitForSendSlotAsync(isSearch);

        var (cookie, cookieVersion) = CaptureCookieState();

        using var response = await createRequest(cookie)
            .WithTimeout(RequestTimeout)
            .AllowAnyHttpStatus()
            .GetAsync();

        return new ResponseInfo((HttpStatusCode)response.StatusCode, await response.GetStringAsync(), cookieVersion);
    }

    private (string Cookie, int CookieVersion) CaptureCookieState()
    {
        lock (_cookieLocker)
            return (_requestCookie, _cookieVersion);
    }

    private static KoakumaMetadataProviderException UnexpectedResponse()
        => new("The source returned an unexpected response.");

    private static bool IsAgeGate(HttpStatusCode status, string body)
        => status == HttpStatusCode.Forbidden && TryReadErrors(body).Any(x => x.Code == AgeGateErrorCode);

    private static bool IsQueryTooBroad(string body)
        => TryReadErrors(body).Any(x => x.Source?.Parameter == QueryParameter && MatchesTooBroadProblem(x));

    private static bool MatchesTooBroadProblem(ErrorEntry error)
        => error.Detail != null
           && (error.Detail.Contains("matches more than", StringComparison.OrdinalIgnoreCase)
               || error.Detail.Contains("specific terms", StringComparison.OrdinalIgnoreCase));

    private static string DescribeError(string body)
    {
        var errors = TryReadErrors(body);

        return errors.FirstOrDefault(x => x.Detail != null)?.Detail
            ?? errors.FirstOrDefault()?.Title
            ?? "the source gave no details";
    }

    private static IReadOnlyCollection<ErrorEntry> TryReadErrors(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(body)?.Errors ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void EnsureSuccess(HttpStatusCode status, string body)
    {
        if ((int)status / 100 == 2)
            return;

        throw new KoakumaMetadataProviderException($"The source returned HTTP {(int)status}: {DescribeError(body)}");
    }

    private TimeSpan GetThrottleRetryDelay(string body)
    {
        const int maxRetrySeconds = 30;

        var match = ThrottleRetryRegex().Match(body);

        if (!match.Success || !int.TryParse(match.Groups["seconds"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            return _requestRateLimit + _searchRateLimit;

        return TimeSpan.FromSeconds(Math.Clamp(seconds, 1, maxRetrySeconds));
    }

    private async Task<bool> ConfirmAgeGateAsync(int sentWithCookieVersion, CancellationToken ct = default)
    {
        await _ageGateLocker.WaitAsync(ct);

        try
        {
            lock (_cookieLocker)
            {
                if (sentWithCookieVersion != _cookieVersion)
                    return true;
            }

            await WaitForSendSlotAsync(isSearch: false, ct);

            using var response = await GetClient()
                .Request("age")
                .WithTimeout(RequestTimeout)
                .WithAutoRedirect(false)
                .AllowAnyHttpStatus()
                .PostUrlEncodedAsync(new { next = "/" }, cancellationToken: ct);

            var cookie = response.Headers
                .GetAll("Set-Cookie")
                .Select(x => x.Split(';')[0])
                .FirstOrDefault(x => x.StartsWith(AgeConfirmationCookieName + "=", StringComparison.Ordinal));

            if (cookie == null)
                return false;

            lock (_cookieLocker)
            {
                _requestCookie = cookie;
                _cookieVersion++;
            }

            return true;
        }
        finally
        {
            _ageGateLocker.Release();
        }
    }

    private async Task<ProbeResponse> SendProbeRequestAsync(CancellationToken ct)
    {
        var (cookie, cookieVersion) = CaptureCookieState();

        var response = await Request(GalleriesPath, cookie)
            .AllowAnyHttpStatus()
            .WithAutoRedirect(false)
            .WithHeader("Cache-Control", "no-cache, no-store")
            .GetAsync(HttpCompletionOption.ResponseHeadersRead, ct);

        try
        {
            var body = await SourceConnectionHelper.ReadBodyAsync(response, ct);

            return new ProbeResponse(response, body, cookieVersion);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private async Task WaitForSendSlotAsync(bool isSearch, CancellationToken ct = default)
    {
        if (isSearch)
            await _searchThrottler.UseAsync(_searchRateLimit, ct);

        await _requestThrottler.UseAsync(_requestRateLimit, ct);
    }

    private static SourceConnectionCheck DescribeProbe(IFlurlResponse response, string body)
    {
        var statusError = SourceConnectionHelper.CheckStatus(
            response,
            body,
            hasAccount: false,
            isPublicOnly: true);

        if (statusError != null)
            return statusError;

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        return root.ValueKind == JsonValueKind.Object
               && root.TryGetProperty("data", out var data)
               && data.ValueKind == JsonValueKind.Array
            ? new(SourceConnectionState.Reachable, "The API is available. No account is needed.")
            : new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");
    }

    private IFlurlClient GetClient()
        => _flurlClientCache.GetOrAdd(ClientKey, BaseUrl, y => WithCommonHeaders(y));

    private IFlurlRequest Request(string path, string cookie)
        => GetClient().Request(path).WithHeader("Cookie", cookie);

    private static IFlurlClientBuilder WithCommonHeaders(IFlurlClientBuilder builder)
    {
        const string userAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        return builder
            .WithHeader("Accept", "application/vnd.api+json")
            .WithHeader("Accept-Language", "en-US,en;q=0.9")
            .WithHeader("User-Agent", userAgent);
    }

    private static IReadOnlyList<string> CreateSearchTokens(string galleryName)
        => KoakumaWorkName.QueryTokens(galleryName);

    private static IReadOnlyList<string> NarrowSearchTokens(IReadOnlyList<string> searchTokens)
    {
        const int maxTokensPerQuery = 12;

        var numbers = searchTokens.Where(KoakumaWorkName.IsNumberToken).ToArray();

        var longestWords = searchTokens
            .Where(x => !KoakumaWorkName.IsNumberToken(x))
            .OrderByDescending(x => x.Length)
            .Take(Math.Max(0, maxTokensPerQuery - numbers.Length))
            .ToHashSet(StringComparer.Ordinal);

        return searchTokens
            .Where(x => longestWords.Contains(x) || KoakumaWorkName.IsNumberToken(x))
            .Take(maxTokensPerQuery)
            .ToArray();
    }

    private static string UrlForGallery(int galleryId)
        => $"{GalleriesPath}/{galleryId.ToString(CultureInfo.InvariantCulture)}";

    private static IReadOnlyCollection<KoakumaMetadata> CreateMetadata(IReadOnlyCollection<GalleryDetailResponse> details)
    {
        var metadata = new List<KoakumaMetadata>();

        foreach (var detail in details)
        {
            if (detail.Data?.Attributes == null || !TryGetGalleryId(detail.Data.Id, out var galleryId))
                continue;

            var attributes = detail.Data.Attributes;
            var title = ParseTitle(attributes.Title);
            var tags = CreateTags(detail);

            metadata.Add(
                new KoakumaMetadata(
                    title.Title,
                    tags.Where(y => y.Type is KoakumaType.Artist or KoakumaType.Circle).ToArray(),
                    title.Publisher,
                    tags,
                    tags.Where(y => y.Type == KoakumaType.Language).ToArray(),
                    galleryId,
                    attributes.PublishedAt,
                    attributes.Title ?? ""));
        }

        return metadata;
    }

    private static IReadOnlyCollection<GalleryTag> CreateTags(GalleryDetailResponse detail)
    {
        var included = detail.Included;

        if (included == null)
            return [];

        return included
            .Where(x => x.Type == "tags" && x.Attributes != null)
            .Select(x => x.Attributes!)
            .Where(x => !string.IsNullOrWhiteSpace(x.Name))
            .Select(x => new GalleryTag(ToKoakumaType(x.Namespace), x.Name!.ToLowerInvariant()))
            .ToArray();
    }

    private static bool TryGetGalleryId(string? id, out int galleryId)
        => int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out galleryId);

    private static KoakumaType ToKoakumaType(string? namespaceName)
        => namespaceName switch
        {
            "artist" => KoakumaType.Artist,
            "group" => KoakumaType.Circle,
            "parody" => KoakumaType.Parody,
            "magazine" => KoakumaType.Magazine,
            "character" => KoakumaType.Character,
            "cosplayer" => KoakumaType.Cosplayer,
            "uploader" => KoakumaType.Uploader,
            "male" => KoakumaType.Male,
            "female" => KoakumaType.Female,
            "mixed" => KoakumaType.Mixed,
            "language" => KoakumaType.Language,
            "other" => KoakumaType.Other,
            "reclass" => KoakumaType.Reclass,
            _ => KoakumaType.Tag,
        };

    private static (string Title, string Publisher) ParseTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return ("", "");

        var match = TitleRegex().Match(title);

        return (
            Title: match.Groups["title"].Value.Trim(),
            Publisher: match.Groups["publisher"].Success ? match.Groups["publisher"].Value : ""
        );
    }

    [GeneratedRegex(@"^\s*(?:\((?<publisher>[^)]*)\))?\s*(?:\[(?<author>[^\]]*)\])?\s*(?<title>[^\[\(]+)")]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"""retry""\s*:\s*(?<seconds>\d+)")]
    private static partial Regex ThrottleRetryRegex();

    private record GalleryIdSearchResult(bool QueryIsTooBroad, IReadOnlyCollection<int> GalleryIds);

    private record ResponseInfo(HttpStatusCode Status, string Body, int CookieVersion);

    private record ProbeResponse(IFlurlResponse Response, string Body, int CookieVersion);
}

internal record GallerySearchResponse(
    [property: JsonPropertyName("data")]
    List<GalleryResource>? Data);

internal record GalleryDetailResponse(
    [property: JsonPropertyName("data")]
    GalleryResource? Data,
    [property: JsonPropertyName("included")]
    List<IncludedResource>? Included);

internal record GalleryResource(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("attributes")] GalleryAttributes? Attributes);

internal record GalleryAttributes(
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("published_at")] DateTimeOffset PublishedAt);

internal record IncludedResource(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("attributes")] TagAttributes? Attributes);

internal record TagAttributes(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("namespace")] string? Namespace);

internal record ErrorResponse(
    [property: JsonPropertyName("errors")]
    List<ErrorEntry>? Errors);

internal record ErrorEntry(
    [property: JsonPropertyName("code")]
    string? Code,
    [property: JsonPropertyName("title")]
    string? Title,
    [property: JsonPropertyName("detail")]
    string? Detail,
    [property: JsonPropertyName("source")]
    ErrorSource? Source);

internal record ErrorSource(
    [property: JsonPropertyName("parameter")]
    string? Parameter);

public class KoakumaMetadataProviderException(string message) : Exception(message);

public enum KoakumaType
{
    Tag = 0,
    Artist = 1,
    Circle = 2,
    Parody = 3,
    Magazine = 4,
    Character = 5,
    Cosplayer = 6,
    Uploader = 7,
    Male = 8,
    Female = 9,
    Mixed = 10,
    Language = 11,
    Other = 12,
    Reclass = 13,
}

public record GalleryTag(KoakumaType Type, string Name);
