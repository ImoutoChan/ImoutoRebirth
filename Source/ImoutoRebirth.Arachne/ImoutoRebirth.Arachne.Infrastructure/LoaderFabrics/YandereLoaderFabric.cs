using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Configuration;
using Imouto.BooruParser;
using Imouto.BooruParser.Implementations.Yandere;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Abstract;
using ImoutoRebirth.Arachne.Infrastructure.Availability;
using Microsoft.Extensions.Options;
using YandereSettings = ImoutoRebirth.Arachne.Infrastructure.Models.Settings.YandereSettings;

namespace ImoutoRebirth.Arachne.Infrastructure.LoaderFabrics;

internal class YandereLoaderFabric : IBooruLoaderFabric, IAvailabilityProvider, IAvailabilityChecker
{
    private const string PostsCheckUrl = "https://yande.re/post.json?limit=1";

    private readonly IFlurlClientCache _flurlClientCache;
    private readonly YandereSettings _settings;

    public SearchEngineType ForType => SearchEngineType.Yandere;

    public YandereLoaderFabric(IFlurlClientCache flurlClientCache, YandereSettings settings)
    {
        _flurlClientCache = flurlClientCache;
        _settings = settings;
    }

    public IBooruApiLoader Create()
    {
        var hasAccount = !string.IsNullOrWhiteSpace(_settings.Login)
                         && !string.IsNullOrWhiteSpace(_settings.ApiKey);

        return new YandereApiLoader(
            _flurlClientCache,
            Options.Create(new Imouto.BooruParser.Implementations.Yandere.YandereSettings()
            {
                Login = hasAccount ? _settings.Login : null,
                PasswordHash = hasAccount ? _settings.ApiKey : null,
                PauseBetweenRequestsInMs = _settings.Delay,
                BotUserAgent = _settings.BotUserAgent
            }));
    }

    public IAvailabilityChecker CreateAvailabilityChecker() => this;

    public Task<bool> IsAvailable(CancellationToken ct)
        => SourceConnectionHelper.IsHostAvailableAsync(
            _flurlClientCache,
            new Uri(PostsCheckUrl),
            _settings.BotUserAgent,
            ct);

    public async Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        var saved = new Dictionary<string, string>
        {
            ["Login"] = _settings.Login,
            ["ApiKey"] = _settings.ApiKey
        };

        var (account, isValid) = SourceConnectionHelper.ResolveCredentials(saved, credentials, ["Login", "ApiKey"]);
        if (!isValid)
            return new(SourceConnectionState.NotConfigured, "The account details are incomplete or invalid.");

        return await SourceConnectionHelper.RunCheckAsync(
            async token =>
            {
                if (account == null)
                    return await CheckGuestAsync(token);

                return await CheckAccountAsync(account, token);
            },
            ct);
    }

    private async Task<SourceConnectionCheck> CheckGuestAsync(CancellationToken ct)
    {
        using var response = await SourceConnectionHelper
            .CreateCheckRequest(_flurlClientCache, PostsCheckUrl, _settings.BotUserAgent)
            .GetAsync(HttpCompletionOption.ResponseHeadersRead, ct);

        var body = await SourceConnectionHelper.ReadBodyAsync(response, ct);
        var statusError = SourceConnectionHelper.CheckStatus(response, body, hasAccount: false);
        if (statusError != null)
            return statusError;

        return IsJsonArray(body)
            ? new(SourceConnectionState.Reachable, "The public API is available.")
            : new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");
    }

    private async Task<SourceConnectionCheck> CheckAccountAsync(
        IReadOnlyDictionary<string, string> account,
        CancellationToken ct)
    {
        var login = Uri.EscapeDataString(account["Login"]);
        var key = Uri.EscapeDataString(account["ApiKey"]);
        var url = $"{PostsCheckUrl}&username={login}&api_key={key}";

        using var response = await SourceConnectionHelper
            .CreateCheckRequest(_flurlClientCache, url, _settings.BotUserAgent)
            .GetAsync(HttpCompletionOption.ResponseHeadersRead, ct);

        var body = await SourceConnectionHelper.ReadBodyAsync(response, ct);
        var statusError = SourceConnectionHelper.CheckStatus(response, body, hasAccount: true);
        if (statusError?.Status == SourceConnectionState.InvalidCredentials)
            return await CheckPasswordHashFallbackAsync(login, key, ct);

        if (statusError != null)
            return statusError;

        if (!IsJsonArray(body))
            return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

        return HasUserCookie(response)
            ? new(SourceConnectionState.Authenticated, "The API accepted your credentials.")
            : new(SourceConnectionState.Reachable, "The posts API is available. Sign-in could not be confirmed.");
    }

    private async Task<SourceConnectionCheck> CheckPasswordHashFallbackAsync(
        string login,
        string key,
        CancellationToken ct)
    {
        var url = $"{PostsCheckUrl}&login={login}&password_hash={key}";
        using var fallback = await SourceConnectionHelper
            .CreateCheckRequest(_flurlClientCache, url, _settings.BotUserAgent)
            .GetAsync(HttpCompletionOption.ResponseHeadersRead, ct);

        var fallbackBody = await SourceConnectionHelper.ReadBodyAsync(fallback, ct);
        var fallbackError = SourceConnectionHelper.CheckStatus(fallback, fallbackBody, hasAccount: true);
        if (fallbackError != null)
            return fallbackError;

        if (!IsJsonArray(fallbackBody))
            return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

        return HasUserCookie(fallback)
            ? new(SourceConnectionState.Authenticated, "The API accepted your credentials.")
            : new(SourceConnectionState.InvalidCredentials, "Invalid credentials.");
    }

    private static bool IsJsonArray(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.ValueKind == JsonValueKind.Array;
    }

    private static bool HasUserCookie(IFlurlResponse response)
        => response.Headers.GetAll("Set-Cookie").Any(cookie =>
        {
            const string prefix = "user_info=";
            if (!cookie.StartsWith(prefix, StringComparison.Ordinal))
                return false;

            var parts = Uri.UnescapeDataString(cookie[prefix.Length..]).Split(';');
            return int.TryParse(parts[0], out var userId) && userId > 0;
        });
}
