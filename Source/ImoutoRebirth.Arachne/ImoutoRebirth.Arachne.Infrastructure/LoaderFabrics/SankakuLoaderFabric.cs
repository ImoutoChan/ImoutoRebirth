using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Configuration;
using Imouto.BooruParser;
using Imouto.BooruParser.Implementations.Sankaku;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Abstract;
using ImoutoRebirth.Arachne.Infrastructure.Availability;
using Microsoft.Extensions.Options;
using SankakuSettings = ImoutoRebirth.Arachne.Infrastructure.Models.Settings.SankakuSettings;

namespace ImoutoRebirth.Arachne.Infrastructure.LoaderFabrics;

internal class SankakuLoaderFabric : IBooruLoaderFabric, IAvailabilityProvider, IAvailabilityChecker
{
    private readonly SankakuSettings _settings;
    private readonly ISankakuAuthManager _sankakuAuthManager;
    private readonly IFlurlClientCache _flurlClientCache;

    public SearchEngineType ForType => SearchEngineType.Sankaku;

    public SankakuLoaderFabric(
        SankakuSettings settings,
        ISankakuAuthManager sankakuAuthManager,
        IFlurlClientCache flurlClientCache)
    {
        _settings = settings;
        _sankakuAuthManager = sankakuAuthManager;
        _flurlClientCache = flurlClientCache;
    }

    public IBooruApiLoader Create() => new SankakuApiLoader(
        _flurlClientCache,
        Options.Create(new Imouto.BooruParser.Implementations.Sankaku.SankakuSettings
        {
            PauseBetweenRequestsInMs = _settings.Delay,
            Login = _settings.Login,
            Password = _settings.Password
        }),
        _sankakuAuthManager);

    public IAvailabilityChecker CreateAvailabilityChecker() => this;

    public Task<bool> IsAvailable(CancellationToken ct)
        => SourceConnectionHelper.IsHostAvailableAsync(
            _flurlClientCache,
            new Uri("https://chan.sankakucomplex.com"),
            null,
            ct);

    public async Task<SourceConnectionCheck> CheckConnection(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        var saved = new Dictionary<string, string>
        {
            ["Login"] = _settings.Login,
            ["Password"] = _settings.Password
        };

        var (account, isValid) = SourceConnectionHelper.ResolveCredentials(
            saved,
            credentials,
            ["Login", "Password"]);
        if (!isValid)
            return new(SourceConnectionState.NotConfigured, "The account details are incomplete or invalid.");

        return await SourceConnectionHelper.RunCheckAsync(
            async token =>
            {
                using var response = account == null
                    ? await SourceConnectionHelper
                        .CreateCheckRequest(_flurlClientCache, "https://sankakuapi.com/posts?limit=1")
                        .GetAsync(HttpCompletionOption.ResponseHeadersRead, token)
                    : await SourceConnectionHelper
                        .CreateCheckRequest(_flurlClientCache, "https://login.sankakucomplex.com/auth/token")
                        .PostJsonAsync(
                            new { login = account["Login"], password = account["Password"] },
                            HttpCompletionOption.ResponseHeadersRead,
                            token);

                var body = await SourceConnectionHelper.ReadBodyAsync(response, token);
                var statusError = SourceConnectionHelper.CheckStatus(
                    response,
                    body,
                    account != null,
                    treatBadRequestAsInvalidCredentials: true);
                if (statusError != null)
                    return statusError;

                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (account == null)
                {
                    return root.ValueKind == JsonValueKind.Array
                        ? new(SourceConnectionState.Reachable, "The public API is available.")
                        : new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");
                }

                return root.ValueKind == JsonValueKind.Object
                       && root.TryGetProperty("access_token", out var accessToken)
                       && !string.IsNullOrWhiteSpace(accessToken.GetString())
                    ? new(SourceConnectionState.Authenticated, "The source confirmed access to the account.")
                    : new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");
            },
            ct);
    }
}
