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
    DateTimeOffset PostedAt)
{
    public string FileIdFromSource => GalleryId.ToString(CultureInfo.InvariantCulture);
}

public partial class KoakumaMetadataProvider : IKoakumaMetadataProvider, IAvailabilityProvider, IAvailabilityChecker
{
    private const string ClientKey = "koakuma";
    private const string BaseUrl = "https://koakuma.moe";
    private const string GalleriesPath = "api/v1/galleries";

    private const string AgeConfirmationCookieName = "__Host-prefs";
    private const string AgeConfirmationCookie = $"{AgeConfirmationCookieName}=eyJhZHVsdCI6dHJ1ZX0";

    private static readonly TimeSpan RequestRateLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan SearchRateLimit = TimeSpan.FromMilliseconds(3000);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private static readonly SemaphoreSlim AgeGateLocker = new(1, 1);

    private readonly IFlurlClientCache _flurlClientCache;

    public KoakumaMetadataProvider(IFlurlClientCache flurlClientCache)
        => _flurlClientCache = flurlClientCache;

    public SearchEngineType ForType => SearchEngineType.Koakuma;

    public IAvailabilityChecker CreateAvailabilityChecker() => this;

    public async Task<bool> IsAvailable(CancellationToken ct)
    {
        try
        {
            using var response = await GetClient()
                .Request(GalleriesPath)
                .WithTimeout(RequestTimeout)
                .AllowAnyHttpStatus()
                .HeadAsync(cancellationToken: ct);

            if ((HttpStatusCode)response.StatusCode != HttpStatusCode.Forbidden)
                return response.StatusCode / 100 == 2;

            return await ConfirmAgeGateAsync(ct) && await IsReachableAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    public Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
        => SourceConnectionHelper.RunCheckAsync(
            async token =>
            {
                using var response = await CreateProbeRequest()
                    .GetAsync(HttpCompletionOption.ResponseHeadersRead, token);

                var body = await SourceConnectionHelper.ReadBodyAsync(response, token);

                if (!IsAgeGate(response, body) || !await ConfirmAgeGateAsync(token))
                    return DescribeProbe(response, body);

                using var confirmed = await CreateProbeRequest()
                    .GetAsync(HttpCompletionOption.ResponseHeadersRead, token);

                return DescribeProbe(confirmed, await SourceConnectionHelper.ReadBodyAsync(confirmed, token));
            },
            ct);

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
            search = await SearchGalleryIds(NarrowSearchTokens(searchTokens));

            if (search.QueryIsTooBroad)
                throw new KoakumaMetadataProviderException("The source rejects the search query as too broad.");
        }

        var galleryIds = search.GalleryIds;

        if (galleryIds.None())
            return [];

        const int maxDetailedGalleries = 12;

        var detailsTasks = galleryIds
            .Take(maxDetailedGalleries)
            .Select(x => GetDetails(x))
            .ToList();

        var details = await Task.WhenAll(detailsTasks);

        return CreateMetadata(details.OfType<GalleryDetailResponse>().ToArray());
    }

    private async Task<GalleryIdSearchResult> SearchGalleryIds(IReadOnlyList<string> searchTokens)
    {
        const string searchThrottlerKey = "koakuma-search";

        await Throttler.Get(searchThrottlerKey).UseAsync(SearchRateLimit);

        var query = string.Join(' ', searchTokens);
        var (status, body) = await GetBodyWithRetriesAsync(
            () => GetClient()
                .Request(GalleriesPath)
                .SetQueryParam("filter[q]", query));

        if (status == HttpStatusCode.BadRequest)
            return new GalleryIdSearchResult(true, []);

        EnsureSuccess(status);

        var search = JsonSerializer.Deserialize<GallerySearchResponse>(body);

        var galleryIds = search?.Data?
                           .Select(x => TryGetGalleryId(x.Id, out var id) ? id : (int?)null)
                           .Where(x => x != null)
                           .Select(x => x!.Value)
                           .ToArray()
                       ?? [];

        return new GalleryIdSearchResult(false, galleryIds);
    }

    private async Task<GalleryDetailResponse?> GetDetails(int galleryId)
    {
        var (status, body) = await GetBodyWithRetriesAsync(
            () => GetClient().Request(UrlForGallery(galleryId)));

        if (status == HttpStatusCode.NotFound)
            return null;

        EnsureSuccess(status);

        return JsonSerializer.Deserialize<GalleryDetailResponse>(body);
    }

    private async Task<(HttpStatusCode Status, string Body)> GetBodyWithRetriesAsync(Func<IFlurlRequest> createRequest)
    {
        var (status, body) = await GetBodyAsync(createRequest);

        if (status == HttpStatusCode.Forbidden)
        {
            if (!await ConfirmAgeGateAsync())
                return (status, body);

            (status, body) = await GetBodyAsync(createRequest);
        }

        if (status == HttpStatusCode.TooManyRequests)
        {
            await Task.Delay(GetThrottleRetryDelay(body));
            (status, body) = await GetBodyAsync(createRequest);
        }

        return (status, body);
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetBodyAsync(Func<IFlurlRequest> createRequest)
    {
        using var response = await createRequest()
            .WithTimeout(RequestTimeout)
            .AllowAnyHttpStatus()
            .GetAsync();

        return ((HttpStatusCode)response.StatusCode, await response.GetStringAsync());
    }

    private static void EnsureSuccess(HttpStatusCode status)
    {
        if ((int)status / 100 == 2)
            return;

        throw new KoakumaMetadataProviderException($"The source returned HTTP {(int)status}.");
    }

    private static TimeSpan GetThrottleRetryDelay(string body)
    {
        const int maxRetrySeconds = 30;

        var match = ThrottleRetryRegex().Match(body);

        if (!match.Success || !int.TryParse(match.Groups["seconds"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            return RequestRateLimit + SearchRateLimit;

        return TimeSpan.FromSeconds(Math.Clamp(seconds, 1, maxRetrySeconds));
    }

    private async Task<bool> ConfirmAgeGateAsync(CancellationToken ct = default)
    {
        await AgeGateLocker.WaitAsync(ct);
        try
        {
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

            GetClient().WithHeader("Cookie", cookie);
            return true;
        }
        finally
        {
            AgeGateLocker.Release();
        }
    }

    private async Task<bool> IsReachableAsync(CancellationToken ct)
    {
        using var response = await GetClient()
            .Request(GalleriesPath)
            .WithTimeout(RequestTimeout)
            .AllowAnyHttpStatus()
            .HeadAsync(cancellationToken: ct);

        return response.StatusCode / 100 == 2;
    }

    private IFlurlRequest CreateProbeRequest()
        => GetClient()
            .Request(GalleriesPath)
            .AllowAnyHttpStatus()
            .WithAutoRedirect(false)
            .WithHeader("Cache-Control", "no-cache, no-store");

    private static bool IsAgeGate(IFlurlResponse response, string body)
        => (HttpStatusCode)response.StatusCode == HttpStatusCode.Forbidden
           && body.Contains("\"age-gate\"", StringComparison.Ordinal);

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
    {
        const string userAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

        return _flurlClientCache.GetOrAdd(
            ClientKey,
            BaseUrl,
            y => y
                .WithHeader("Accept", "application/vnd.api+json")
                .WithHeader("Accept-Language", "en-US,en;q=0.9")
                .WithHeader("Cookie", AgeConfirmationCookie)
                .WithHeader("User-Agent", userAgent)
                .BeforeCall(async _ => await Throttler.Get(ClientKey).UseAsync(RequestRateLimit)));
    }

    private static IReadOnlyList<string> CreateSearchTokens(string galleryName)
        => SearchTermRegex()
            .Matches(galleryName)
            .Select(x => x.Value)
            .Where(IsSearchableToken)
            .ToArray();

    private static IReadOnlyList<string> NarrowSearchTokens(IReadOnlyList<string> searchTokens)
    {
        const int longestWordsToKeep = 12;

        return searchTokens
            .OrderByDescending(x => x.Length)
            .Take(longestWordsToKeep)
            .ToArray();
    }

    private static bool IsSearchableToken(string token)
    {
        const int minLatinTokenLength = 3;

        return IsNumberToken(token) || !IsLatinScript(token) || token.Length >= minLatinTokenLength;
    }

    private static bool IsNumberToken(string token)
        => token.All(char.IsAsciiDigit);

    private static bool IsLatinScript(string token)
        => token.All(char.IsAscii);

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
                    attributes.PublishedAt
                ));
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

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex SearchTermRegex();

    [GeneratedRegex(@"""retry""\s*:\s*(?<seconds>\d+)")]
    private static partial Regex ThrottleRetryRegex();

    private record GalleryIdSearchResult(bool QueryIsTooBroad, IReadOnlyCollection<int> GalleryIds);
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
