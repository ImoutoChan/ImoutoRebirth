using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;
using ImoutoRebirth.Arachne.Infrastructure.Models.Settings;

namespace ImoutoRebirth.Arachne.Infrastructure;

public class SourceConnectionTester : ISourceConnectionTester, IDisposable
{
    private static readonly string UserAgent = $"ImoutoRebirth/{typeof(SourceConnectionTester).Assembly.GetName().Version}";

    private readonly HttpClient _client;
    private readonly ExHentaiRequestLimiter _exHentaiLimiter;
    private readonly DanbooruSettings _danbooru;
    private readonly GelbooruSettings _gelbooru;
    private readonly Rule34Settings _rule34;
    private readonly SankakuSettings _sankaku;
    private readonly ExHentaiAuthConfig _exHentai;

    public SourceConnectionTester(
        DanbooruSettings danbooru,
        GelbooruSettings gelbooru,
        Rule34Settings rule34,
        SankakuSettings sankaku,
        ExHentaiAuthConfig exHentai,
        ExHentaiRequestLimiter exHentaiLimiter,
        HttpMessageHandler? handler = null)
    {
        _danbooru = danbooru;
        _gelbooru = gelbooru;
        _rule34 = rule34;
        _sankaku = sankaku;
        _exHentai = exHentai;
        _exHentaiLimiter = exHentaiLimiter;

        var transport = handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        _client = new HttpClient(transport) { MaxResponseContentBufferSize = 512 * 1024 };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
    }

    public async Task<SourceConnectionCheck> TestAsync(
        SearchEngineType source,
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (!Enum.IsDefined(source))
            return new(SourceConnectionState.NotConfigured, "Unknown source.");

        var (account, isValid) = ResolveCredentials(source, credentials);
        if (!isValid)
            return new(SourceConnectionState.NotConfigured, "The account details are incomplete or invalid.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            if (source == SearchEngineType.ExHentai)
                return await ProbeExHentaiAsync(account, deadline.Token);

            using var request = CreateRequest(source, account);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            await response.Content.LoadIntoBufferAsync(_client.MaxResponseContentBufferSize, deadline.Token);
            var body = await response.Content.ReadAsStringAsync(deadline.Token);

            return ReadResponse(source, account, response, body);
        }
        catch (ExHentaiMetadataProviderException)
        {
            return new(SourceConnectionState.Unavailable, "Gallery requests are paused after a server restriction.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(SourceConnectionState.Unavailable, "Connection timed out. Try again later.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            return new(SourceConnectionState.Unavailable, "Could not reach the source. Check your network or try again later.");
        }
    }

    public void Dispose() => _client.Dispose();

    private async Task<SourceConnectionCheck> ProbeExHentaiAsync(
        IReadOnlyDictionary<string, string>? account,
        CancellationToken ct)
    {
        if (_exHentaiLimiter.IsPaused)
            return new(SourceConnectionState.Unavailable, "Gallery requests are paused after a server restriction.");

        using var response = await _exHentaiLimiter.SendHttpAsync(
            () =>
            {
                var request = CreateExHentaiRequest(account);
                return _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            },
            _client.MaxResponseContentBufferSize,
            ct);

        var body = await response.Content.ReadAsStringAsync(ct);
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (account != null && (string.IsNullOrWhiteSpace(body)
                                || body.Contains("Sad Panda", StringComparison.OrdinalIgnoreCase)
                                || mediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true))
        {
            return new(SourceConnectionState.InvalidCredentials, "Gallery sign-in failed. Check your cookies.");
        }

        if (response.StatusCode != HttpStatusCode.OK)
            return new(SourceConnectionState.Unavailable, $"The source returned HTTP {(int)response.StatusCode}.");

        if (!body.Contains("f_search", StringComparison.OrdinalIgnoreCase))
            return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

        return account != null
            ? new(SourceConnectionState.Authenticated, "The gallery accepted the session cookies.")
            : new(SourceConnectionState.Reachable, "Public E-Hentai search works. ExHentai needs an account.");
    }

    private (IReadOnlyDictionary<string, string>? Account, bool IsValid) ResolveCredentials(
        SearchEngineType source,
        IReadOnlyDictionary<string, string>? draft)
    {
        if (source is SearchEngineType.Schale)
            return (null, true);

        var saved = GetSavedCredentials(source);
        if (source == SearchEngineType.Yandere)
        {
            if (draft == null || draft.Values.All(string.IsNullOrWhiteSpace))
                return (null, true);

            return (draft, HasRequiredFields(source, draft, ["Login", "ApiKey"]));
        }

        if (draft == null)
            return saved.Values.All(string.IsNullOrWhiteSpace) ? (null, true) : (saved, IsValid(source, saved));

        if (draft.Values.All(string.IsNullOrWhiteSpace))
            return (null, true);

        var merged = new Dictionary<string, string>(saved, StringComparer.Ordinal);
        foreach (var (key, value) in draft)
            merged[key] = value;

        return (merged, IsValid(source, merged));
    }

    private Dictionary<string, string> GetSavedCredentials(SearchEngineType source) => source switch
    {
        SearchEngineType.Danbooru => new Dictionary<string, string>
        {
            ["Login"] = _danbooru.Login,
            ["ApiKey"] = _danbooru.ApiKey,
            ["UserId"] = _danbooru.UserId
        },
        SearchEngineType.Gelbooru => new Dictionary<string, string>
        {
            ["UserId"] = _gelbooru.UserId,
            ["ApiKey"] = _gelbooru.ApiKey
        },
        SearchEngineType.Rule34 => new Dictionary<string, string>
        {
            ["UserId"] = _rule34.UserId,
            ["ApiKey"] = _rule34.ApiKey
        },
        SearchEngineType.Sankaku => new Dictionary<string, string>
        {
            ["Login"] = _sankaku.Login,
            ["Password"] = _sankaku.Password
        },
        SearchEngineType.ExHentai => new Dictionary<string, string>
        {
            ["IpbMemberId"] = _exHentai.IpbMemberId ?? "",
            ["IpbPassHash"] = _exHentai.IpbPassHash ?? "",
            ["Igneous"] = _exHentai.Igneous ?? "",
            ["UserAgent"] = _exHentai.UserAgent ?? ""
        },
        _ => new Dictionary<string, string>()
    };

    private static bool IsValid(SearchEngineType source, IReadOnlyDictionary<string, string> values)
        => source switch
        {
            SearchEngineType.Danbooru => HasRequiredFields(source, values, ["Login", "ApiKey", "UserId"]),
            SearchEngineType.Gelbooru or SearchEngineType.Rule34 => HasRequiredFields(source, values, ["UserId", "ApiKey"]),
            SearchEngineType.Sankaku => HasRequiredFields(source, values, ["Login", "Password"]),
            SearchEngineType.ExHentai => HasRequiredFields(source, values, ["IpbMemberId", "IpbPassHash", "Igneous", "UserAgent"]),
            _ => true
        };

    private static bool HasRequiredFields(
        SearchEngineType source,
        IReadOnlyDictionary<string, string> values,
        IReadOnlyCollection<string> fields)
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

            if (field == "Login" && source == SearchEngineType.Danbooru && value.Contains(':'))
                return false;
        }

        return true;
    }

    private static HttpRequestMessage CreateRequest(
        SearchEngineType source,
        IReadOnlyDictionary<string, string>? account)
        => source switch
        {
            SearchEngineType.Danbooru => CreateDanbooruRequest(account),
            SearchEngineType.Yandere => CreateYandereRequest(account),
            SearchEngineType.Gelbooru => CreateDapiRequest("gelbooru.com", account),
            SearchEngineType.Rule34 => CreateDapiRequest("api.rule34.xxx", account),
            SearchEngineType.Sankaku => CreateSankakuRequest(account),
            SearchEngineType.Schale => CreateSchaleRequest(),
            _ => throw new ArgumentOutOfRangeException(nameof(source))
        };

    private static HttpRequestMessage CreateDanbooruRequest(IReadOnlyDictionary<string, string>? account)
    {
        if (account == null)
            return new HttpRequestMessage(HttpMethod.Get, "https://danbooru.donmai.us/posts.json?limit=1&only=id");

        var request = new HttpRequestMessage(HttpMethod.Get, "https://danbooru.donmai.us/profile.json?only=id,name");
        var raw = $"{account["Login"]}:{account["ApiKey"]}";
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)));
        request.Headers.TryAddWithoutValidation("User-Agent", $"{UserAgent}; user #{account["UserId"]}");
        return request;
    }

    private static HttpRequestMessage CreateYandereRequest(IReadOnlyDictionary<string, string>? account)
    {
        var url = "https://yande.re/post.json?limit=1";
        if (account != null)
            url += $"&username={Uri.EscapeDataString(account["Login"])}&api_key={Uri.EscapeDataString(account["ApiKey"])}";

        return new HttpRequestMessage(HttpMethod.Get, url);
    }

    private static HttpRequestMessage CreateDapiRequest(string host, IReadOnlyDictionary<string, string>? account)
    {
        var url = $"https://{host}/index.php?page=dapi&s=post&q=index&json=1&limit=1";
        if (account != null)
            url += $"&user_id={account["UserId"]}&api_key={Uri.EscapeDataString(account["ApiKey"])}";

        return new HttpRequestMessage(HttpMethod.Get, url);
    }

    private static HttpRequestMessage CreateSankakuRequest(IReadOnlyDictionary<string, string>? account)
    {
        if (account == null)
            return new HttpRequestMessage(HttpMethod.Get, "https://sankakuapi.com/posts?limit=1");

        return new HttpRequestMessage(HttpMethod.Post, "https://login.sankakucomplex.com/auth/token")
        {
            Content = JsonContent.Create(new { login = account["Login"], password = account["Password"] })
        };
    }

    private static HttpRequestMessage CreateExHentaiRequest(IReadOnlyDictionary<string, string>? account)
    {
        var host = account == null ? "e-hentai.org" : "exhentai.org";
        var request = new HttpRequestMessage(HttpMethod.Get, $"https://{host}/?f_search=imoutorebirth&f_apply=Search");
        if (account == null)
            return request;

        request.Headers.Add(
            "Cookie",
            $"ipb_member_id={account["IpbMemberId"]}; ipb_pass_hash={account["IpbPassHash"]}; igneous={account["Igneous"]}");
        request.Headers.TryAddWithoutValidation("User-Agent", account["UserAgent"]);
        return request;
    }

    private static HttpRequestMessage CreateSchaleRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.schale.network/books");
        request.Headers.Add("Origin", "https://niyaniya.moe");
        request.Headers.Referrer = new Uri("https://niyaniya.moe/");
        return request;
    }

    private static SourceConnectionCheck ReadResponse(
        SearchEngineType source,
        IReadOnlyDictionary<string, string>? account,
        HttpResponseMessage response,
        string body)
    {
        var status = response.StatusCode;
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            || source == SearchEngineType.Sankaku && account != null && status == HttpStatusCode.BadRequest)
        {
            if (source == SearchEngineType.Schale)
                return new(SourceConnectionState.Unavailable, "Access was denied by the source.");

            return account == null
                ? new(SourceConnectionState.NotConfigured, "The source requires an account for API access.")
                : new(SourceConnectionState.InvalidCredentials, "Invalid credentials.");
        }

        if (status != HttpStatusCode.OK)
            return new(SourceConnectionState.Unavailable, $"The source returned HTTP {(int)status}.");

        if (source is SearchEngineType.Gelbooru or SearchEngineType.Rule34
            && (body.Contains("Missing authentication", StringComparison.OrdinalIgnoreCase)
                || body.Contains("invalid api", StringComparison.OrdinalIgnoreCase)))
        {
            return account == null
                ? new(SourceConnectionState.NotConfigured, "The source requires an account for API access.")
                : new(SourceConnectionState.InvalidCredentials, "Invalid credentials.");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        return source switch
        {
            SearchEngineType.Danbooru when account != null => CheckDanbooruProfile(root, account),
            SearchEngineType.Yandere when account != null => CheckYandereSession(root, response),
            SearchEngineType.Sankaku when account != null =>
                root.ValueKind == JsonValueKind.Object && root.TryGetProperty("access_token", out var token)
                && !string.IsNullOrWhiteSpace(token.GetString())
                    ? new(SourceConnectionState.Authenticated, "The source confirmed access to the account.")
                    : new(SourceConnectionState.Unavailable, "The source returned an unexpected response."),
            SearchEngineType.Gelbooru =>
                root.ValueKind == JsonValueKind.Object && root.TryGetProperty("post", out var posts)
                && posts.ValueKind == JsonValueKind.Array
                    ? new(
                        account != null ? SourceConnectionState.Authenticated : SourceConnectionState.Reachable,
                        account != null ? "The API accepted your credentials." : "The public API is available.")
                    : new(SourceConnectionState.Unavailable, "The source returned an unexpected response."),
            SearchEngineType.Schale =>
                root.ValueKind == JsonValueKind.Object && root.TryGetProperty("entries", out var entries)
                && entries.ValueKind == JsonValueKind.Array
                    ? new(SourceConnectionState.Reachable, "The API is available. No account is needed.")
                    : new(SourceConnectionState.Unavailable, "The source returned an unexpected response."),
            _ => root.ValueKind == JsonValueKind.Array
                ? new(
                    account != null ? SourceConnectionState.Authenticated : SourceConnectionState.Reachable,
                    account != null
                        ? "The API accepted your credentials."
                        : source == SearchEngineType.Yandere
                            ? "Public API is available. Account is used by Harpy for favorites."
                            : "The public API is available.")
                : new(SourceConnectionState.Unavailable, "The source returned an unexpected response.")
        };
    }

    private static SourceConnectionCheck CheckDanbooruProfile(
        JsonElement root,
        IReadOnlyDictionary<string, string> account)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("name", out var nameElement)
            || !root.TryGetProperty("id", out var idElement)
            || !idElement.TryGetInt32(out var id))
        {
            return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");
        }

        var expectedName = account["Login"].Replace(' ', '_');
        if (!expectedName.Equals(nameElement.GetString(), StringComparison.OrdinalIgnoreCase))
            return new(SourceConnectionState.InvalidCredentials, "Invalid credentials.");

        if (!int.TryParse(account["UserId"], out var expectedId) || id != expectedId)
            return new(SourceConnectionState.InvalidCredentials, "The user ID does not match the signed-in account.");

        return new(SourceConnectionState.Authenticated, "The source confirmed access to the account.");
    }

    private static SourceConnectionCheck CheckYandereSession(JsonElement root, HttpResponseMessage response)
    {
        if (root.ValueKind != JsonValueKind.Array)
            return new(SourceConnectionState.Unavailable, "The source returned an unexpected response.");

        var hasUserCookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
                            && cookies.Any(cookie =>
                            {
                                const string prefix = "user_info=";
                                if (!cookie.StartsWith(prefix, StringComparison.Ordinal))
                                    return false;

                                var parts = Uri.UnescapeDataString(cookie[prefix.Length..]).Split(';');
                                return int.TryParse(parts[0], out var userId) && userId > 0;
                            });

        return hasUserCookie
            ? new(SourceConnectionState.Authenticated, "The source confirmed access to the account.")
            : new(SourceConnectionState.Reachable, "The posts API is available. Sign-in could not be confirmed.");
    }
}
