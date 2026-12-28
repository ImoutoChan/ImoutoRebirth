using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Configuration;
using Imouto.BooruParser;
using Imouto.BooruParser.Implementations.Danbooru;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Abstract;
using ImoutoRebirth.Arachne.Infrastructure.Availability;
using Microsoft.Extensions.Options;
using DanbooruSettings = ImoutoRebirth.Arachne.Infrastructure.Models.Settings.DanbooruSettings;

namespace ImoutoRebirth.Arachne.Infrastructure.LoaderFabrics;

internal class DanbooruLoaderFabric : IBooruLoaderFabric, IAvailabilityProvider, IAvailabilityChecker
{
    private readonly DanbooruSettings _settings;
    private readonly IFlurlClientCache _flurlClientCache;

    public SearchEngineType ForType => SearchEngineType.Danbooru;

    public DanbooruLoaderFabric(DanbooruSettings settings, IFlurlClientCache flurlClientCache)
    {
        _settings = settings;
        _flurlClientCache = flurlClientCache;
    }

    public IBooruApiLoader Create() => new DanbooruApiLoader(
        _flurlClientCache,
        Options.Create(new Imouto.BooruParser.Implementations.Danbooru.DanbooruSettings()
        {
            ApiKey = _settings.ApiKey,
            Login = _settings.Login,
            PauseBetweenRequestsInMs = _settings.Delay,
            BotUserAgent = _settings.GetUserAgent()
        }));

    public IAvailabilityChecker CreateAvailabilityChecker() => this;

    public Task<bool> IsAvailable(CancellationToken ct)
        => SourceConnectionHelper.IsHostAvailableAsync(
            _flurlClientCache,
            new Uri("https://danbooru.donmai.us"),
            _settings.GetUserAgent(),
            ct);

    public async Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        var saved = new Dictionary<string, string>
        {
            ["Login"] = _settings.Login,
            ["ApiKey"] = _settings.ApiKey,
            ["UserId"] = _settings.UserId
        };

        var (account, isValid) = SourceConnectionHelper.ResolveCredentials(
            saved,
            credentials,
            ["Login", "ApiKey", "UserId"],
            disallowColonInLogin: true);
        if (!isValid)
            return new(SourceConnectionState.NotConfigured, "The account details are incomplete or invalid.");

        return await SourceConnectionHelper.RunCheckAsync(
            async token =>
            {
                var botAgent = string.IsNullOrWhiteSpace(_settings.BotUserAgent)
                    ? SourceConnectionHelper.DefaultUserAgent
                    : _settings.BotUserAgent;
                var userAgent = account == null ? botAgent : $"{botAgent}; user #{account["UserId"]}";
                var request = SourceConnectionHelper.CreateCheckRequest(
                    _flurlClientCache,
                    "https://danbooru.donmai.us/posts.json?limit=1&only=id",
                    userAgent);

                if (account != null)
                    request = request.WithBasicAuth(account["Login"], account["ApiKey"]);

                using var response = await request.GetAsync(HttpCompletionOption.ResponseHeadersRead, token);
                var body = await SourceConnectionHelper.ReadBodyAsync(response, token);
                var statusError = SourceConnectionHelper.CheckStatus(response, body, account != null);
                if (statusError != null)
                    return statusError;

                using var document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

                return account != null
                    ? new(SourceConnectionState.Authenticated, "The API accepted your credentials.")
                    : new(SourceConnectionState.Reachable, "The public API is available.");
            },
            ct);
    }
}
