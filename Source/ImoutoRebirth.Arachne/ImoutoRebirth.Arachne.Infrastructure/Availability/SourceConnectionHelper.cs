using System.Globalization;
using System.Net;
using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Configuration;
using Imouto.BooruParser.Extensions;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;

namespace ImoutoRebirth.Arachne.Infrastructure.Availability;

internal static class SourceConnectionHelper
{
    public const long MaxResponseBufferSize = 512 * 1024;

    public static readonly string DefaultUserAgent = $"ImoutoRebirth/{typeof(SourceConnectionHelper).Assembly.GetName().Version}";

    public static async Task<bool> IsHostAvailableAsync(
        IFlurlClientCache flurlClientCache,
        Uri domain,
        string? userAgent,
        CancellationToken ct)
    {
        try
        {
            using var response = await flurlClientCache
                .GetForDomain(domain)
                .Request()
                .WithTimeout(TimeSpan.FromSeconds(15))
                .WithHeader("User-Agent", string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent)
                .HeadAsync(cancellationToken: ct);

            return response.StatusCode / 100 == 2;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    public static IFlurlRequest CreateCheckRequest(
        IFlurlClientCache flurlClientCache,
        string url,
        string? userAgent = null)
        => flurlClientCache
            .GetForDomain(new Uri(url))
            .Request(url)
            .AllowAnyHttpStatus()
            .WithAutoRedirect(false)
            .WithHeader("Cache-Control", "no-cache, no-store")
            .WithHeader("User-Agent", string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent);

    public static async Task<string> ReadBodyAsync(IFlurlResponse response, CancellationToken ct)
    {
        var content = response.ResponseMessage.Content;
        await content.LoadIntoBufferAsync(MaxResponseBufferSize, ct);
        return await content.ReadAsStringAsync(ct);
    }

    public static async Task<SourceConnectionCheck> RunCheckAsync(
        Func<CancellationToken, Task<SourceConnectionCheck>> check,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            return await check(deadline.Token);
        }
        catch (ExHentaiMetadataProviderException)
        {
            return new(SourceConnectionState.Unavailable, "Gallery requests are paused after a server restriction.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(SourceConnectionState.Unavailable, "Connection timed out. Try again later.");
        }
        catch (FlurlHttpException ex) when (!ct.IsCancellationRequested
                                           && (deadline.IsCancellationRequested || ex is FlurlHttpTimeoutException))
        {
            return new(SourceConnectionState.Unavailable, "Connection timed out. Try again later.");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
                                   && ex is FlurlHttpException
                                       or HttpRequestException
                                       or IOException
                                       or JsonException
                                       or InvalidOperationException)
        {
            return new(
                SourceConnectionState.Unavailable,
                "Could not reach the source. Check your network or try again later.");
        }
    }

    public static (IReadOnlyDictionary<string, string>? Account, bool IsValid) ResolveCredentials(
        IReadOnlyDictionary<string, string> saved,
        IReadOnlyDictionary<string, string>? draft,
        IReadOnlyCollection<string> requiredFields,
        bool disallowColonInLogin = false)
    {
        if (draft == null)
        {
            return saved.Values.All(string.IsNullOrWhiteSpace)
                ? (null, true)
                : (saved, HasRequiredFields(saved, requiredFields, disallowColonInLogin));
        }

        if (draft.Values.All(string.IsNullOrWhiteSpace))
            return (null, true);

        var merged = new Dictionary<string, string>(saved, StringComparer.Ordinal);
        foreach (var (key, value) in draft)
            merged[key] = value;

        return (merged, HasRequiredFields(merged, requiredFields, disallowColonInLogin));
    }

    public static SourceConnectionCheck? CheckStatus(
        IFlurlResponse response,
        string body,
        bool hasAccount,
        bool isPublicOnly = false,
        bool treatBadRequestAsInvalidCredentials = false)
    {
        var status = (HttpStatusCode)response.StatusCode;
        if (status == HttpStatusCode.Forbidden
            && (response.Headers.Contains("cf-mitigated")
                || (response.Headers.Contains("CF-RAY") && body.AsSpan().TrimStart().StartsWith("<"))))
        {
            return hasAccount
                ? new(SourceConnectionState.Unavailable, "Access was blocked by the source.")
                : new(SourceConnectionState.NotConfigured, "The source requires an account for API access.");
        }

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            || treatBadRequestAsInvalidCredentials && hasAccount && status == HttpStatusCode.BadRequest)
        {
            if (isPublicOnly)
                return new(SourceConnectionState.Unavailable, "Access was denied by the source.");

            return hasAccount
                ? new(SourceConnectionState.InvalidCredentials, "Invalid credentials.")
                : new(SourceConnectionState.NotConfigured, "The source requires an account for API access.");
        }

        if (status != HttpStatusCode.OK)
            return new(SourceConnectionState.Unavailable, $"The source returned HTTP {response.StatusCode}.");

        return null;
    }

    public static async Task<SourceConnectionCheck> CheckDapiAsync(
        IFlurlClientCache flurlClientCache,
        string host,
        string? userAgent,
        IReadOnlyDictionary<string, string> saved,
        IReadOnlyDictionary<string, string>? credentials,
        bool expectPostObject,
        CancellationToken ct)
    {
        var (account, isValid) = ResolveCredentials(saved, credentials, ["UserId", "ApiKey"]);
        if (!isValid)
            return new(SourceConnectionState.NotConfigured, "The account details are incomplete or invalid.");

        return await RunCheckAsync(
            async token =>
            {
                var url = $"https://{host}/index.php?page=dapi&s=post&q=index&json=1&limit=1";
                if (account != null)
                    url += $"&user_id={account["UserId"]}&api_key={Uri.EscapeDataString(account["ApiKey"])}";

                using var response = await CreateCheckRequest(flurlClientCache, url, userAgent)
                    .GetAsync(HttpCompletionOption.ResponseHeadersRead, token);

                var body = await ReadBodyAsync(response, token);
                var statusError = CheckStatus(response, body, account != null);
                if (statusError != null)
                    return statusError;

                if (body.Contains("Missing authentication", StringComparison.OrdinalIgnoreCase)
                    || body.Contains("invalid api", StringComparison.OrdinalIgnoreCase))
                {
                    return account == null
                        ? new(SourceConnectionState.NotConfigured, "The source requires an account for API access.")
                        : new(SourceConnectionState.InvalidCredentials, "Invalid credentials.");
                }

                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                var valid = expectPostObject
                    ? root.ValueKind == JsonValueKind.Object
                      && root.TryGetProperty("post", out var posts)
                      && posts.ValueKind == JsonValueKind.Array
                    : root.ValueKind == JsonValueKind.Array;

                if (!valid)
                    return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

                return account != null
                    ? new(SourceConnectionState.Authenticated, "The API accepted your credentials.")
                    : new(SourceConnectionState.Reachable, "The public API is available.");
            },
            ct);
    }

    private static bool HasRequiredFields(
        IReadOnlyDictionary<string, string> values,
        IReadOnlyCollection<string> fields,
        bool disallowColonInLogin)
    {
        foreach (var field in fields)
        {
            if (!values.TryGetValue(field, out var value) || string.IsNullOrWhiteSpace(value))
                return false;

            if (field is "UserId" or "IpbMemberId"
                && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 1))
            {
                return false;
            }

            if (disallowColonInLogin && field == "Login" && value.Contains(':'))
                return false;
        }

        return true;
    }
}
