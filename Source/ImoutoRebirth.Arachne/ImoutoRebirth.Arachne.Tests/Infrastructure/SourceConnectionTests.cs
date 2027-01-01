using System.Net;
using System.Text;
using AwesomeAssertions;
using Flurl.Http;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using Imouto.BooruParser.Implementations.Sankaku;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;
using ImoutoRebirth.Arachne.Infrastructure.LoaderFabrics;
using ImoutoRebirth.Arachne.Infrastructure.Models.Settings;
using ImoutoRebirth.Arachne.Infrastructure.Koakuma;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using SankakuSettings = ImoutoRebirth.Arachne.Infrastructure.Models.Settings.SankakuSettings;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure;

public class SourceConnectionTests
{
    private readonly IFlurlClientCache _clients = new FlurlClientCache();

    [Fact]
    public async Task DanbooruVerifiesPostsApiUsingSavedCredentialsAndBotUserAgent()
    {
        using var http = new HttpTest();
        http.RespondWith("""[{"id":1}]""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        var provider = CreateDanbooru();

        var result = await provider.CheckConnection(null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Authenticated);
        var call = http.CallLog.Should().ContainSingle().Subject;
        call.Request.Url.Path.Should().Be("/posts.json");
        call.Request.Url.Query.Should().Be("limit=1&only=id");
        var auth = call.Request.Headers.First(x => x.Name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)).Value;
        auth.Should().StartWith("Basic ");
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(auth["Basic ".Length..]));
        decoded.Should().Be("alice user:saved-key");
        call.Request.Headers.First(x => x.Name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)).Value
            .Should().Contain("Test/1.0; user #42");
    }

    [Fact]
    public async Task DanbooruMergesPartialDraftWithSavedSecret()
    {
        using var http = new HttpTest();
        http.RespondWith("""[{"id":1}]""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        var provider = CreateDanbooru();

        var result = await provider.CheckConnection(
            new Dictionary<string, string> { ["Login"] = "new alice", ["UserId"] = "42" },
            CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Authenticated);
        var call = http.CallLog.Should().ContainSingle().Subject;
        var auth = call.Request.Headers.First(x => x.Name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)).Value;
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(auth["Basic ".Length..]));
        decoded.Should().Be("new alice:saved-key");
    }

    [Fact]
    public async Task DanbooruRejectsUnauthorizedAndTreatsCloudflareBlockAsUnavailable()
    {
        using var http = new HttpTest();
        http.RespondWith("", 401);
        http.RespondWith(
            "<!DOCTYPE html><html></html>",
            403,
            new Dictionary<string, string>
            {
                ["Content-Type"] = "text/html",
                ["CF-RAY"] = "test-ray"
            });
        var provider = CreateDanbooru();

        var rejected = await provider.CheckConnection(null, CancellationToken.None);
        var blocked = await provider.CheckConnection(null, CancellationToken.None);

        rejected.Status.Should().Be(SourceConnectionState.InvalidCredentials);
        blocked.Status.Should().Be(SourceConnectionState.Unavailable);
    }

    [Fact]
    public async Task EmptyDraftChecksGuestApi()
    {
        using var http = new HttpTest();
        http.RespondWith("""[{"id":1}]""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        var provider = CreateDanbooru();

        var result = await provider.CheckConnection(
            new Dictionary<string, string> { ["Login"] = "", ["ApiKey"] = "", ["UserId"] = "" },
            CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Reachable);
        var call = http.CallLog.Should().ContainSingle().Subject;
        call.Request.Url.Path.Should().Be("/posts.json");
        call.Request.Url.Query.Should().Be("limit=1&only=id");
        call.Request.Headers.Contains("Authorization").Should().BeFalse();
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(503, false)]
    public async Task YandereChecksAvailabilityDirectlyOnPostsApi(int statusCode, bool expectedAvailability)
    {
        using var http = new HttpTest();
        http.RespondWith("", statusCode);
        var provider = new YandereLoaderFabric(
            _clients,
            new YandereSettings
            {
                Login = "alice",
                ApiKey = "saved-key",
                BotUserAgent = "Test/1.0"
            });

        var available = await provider.IsAvailable(CancellationToken.None);

        available.Should().Be(expectedAvailability);
        var request = http.CallLog.Should().ContainSingle().Subject.Request;
        request.Verb.Should().Be(HttpMethod.Head);
        request.Url.ToString().Should().Be("https://yande.re/post.json?limit=1");
        request.Headers.FirstOrDefault("User-Agent").Should().Be("Test/1.0");
    }

    [Fact]
    public async Task YandereAuthenticatesSavedCredentialsAndMergesPartialDraft()
    {
        using var http = new HttpTest();
        http.RespondWith(
            """[{"id":1}]""",
            200,
            new Dictionary<string, string>
            {
                ["Content-Type"] = "application/json",
                ["Set-Cookie"] = "user_info=123%3Btoken; path=/"
            });
        http.RespondWith(
            """[{"id":1}]""",
            200,
            new Dictionary<string, string>
            {
                ["Content-Type"] = "application/json",
                ["Set-Cookie"] = "user_info=123%3Btoken; path=/"
            });
        var provider = new YandereLoaderFabric(
            _clients,
            new YandereSettings
            {
                Login = "alice",
                ApiKey = "saved-key",
                BotUserAgent = "Test/1.0"
            });

        var savedResult = await provider.CheckConnection(null, CancellationToken.None);
        var draftResult = await provider.CheckConnection(
            new Dictionary<string, string> { ["Login"] = "bob" },
            CancellationToken.None);

        savedResult.Status.Should().Be(SourceConnectionState.Authenticated);
        draftResult.Status.Should().Be(SourceConnectionState.Authenticated);
        http.CallLog[0].Request.Url.Query.Should().Be("limit=1&username=alice&api_key=saved-key");
        http.CallLog[1].Request.Url.Query.Should().Be("limit=1&username=bob&api_key=saved-key");
    }

    [Fact]
    public async Task YandereFallsBackToPasswordHashOnForbiddenHtml()
    {
        using var http = new HttpTest();
        http.RespondWith(
            "<!DOCTYPE html><html></html>",
            403,
            new Dictionary<string, string> { ["Content-Type"] = "text/html" });
        http.RespondWith(
            """[{"id":1}]""",
            200,
            new Dictionary<string, string>
            {
                ["Content-Type"] = "application/json",
                ["Set-Cookie"] = "user_info=123%3Btoken; path=/"
            });
        http.RespondWith(
            "<!DOCTYPE html><html></html>",
            403,
            new Dictionary<string, string> { ["Content-Type"] = "text/html" });
        http.RespondWith(
            """[{"id":1}]""",
            200,
            new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        var provider = new YandereLoaderFabric(
            _clients,
            new YandereSettings
            {
                Login = "alice",
                ApiKey = "legacy-hash",
                BotUserAgent = "Test/1.0"
            });

        var accepted = await provider.CheckConnection(null, CancellationToken.None);
        var rejected = await provider.CheckConnection(null, CancellationToken.None);

        accepted.Status.Should().Be(SourceConnectionState.Authenticated);
        rejected.Status.Should().Be(SourceConnectionState.InvalidCredentials);
        http.CallLog[1].Request.Url.Query.Should().Be("limit=1&login=alice&password_hash=legacy-hash");
        http.CallLog[3].Request.Url.Query.Should().Be("limit=1&login=alice&password_hash=legacy-hash");
    }

    [Fact]
    public async Task YandereGuestCheckReturnsReachable()
    {
        using var http = new HttpTest();
        http.RespondWith("""[{"id":1}]""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        var provider = new YandereLoaderFabric(_clients, new YandereSettings { BotUserAgent = "Test/1.0" });

        var result = await provider.CheckConnection(null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Reachable);
    }

    [Fact]
    public async Task GelbooruAndRule34ValidateResponsesAndMissingAuth()
    {
        using var http = new HttpTest();
        http.ForCallsTo("https://gelbooru.com/*")
            .RespondWith("""{"post":[{"id":1}]}""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        http.ForCallsTo("https://api.rule34.xxx/*")
            .RespondWith(
                """{"success":false,"message":"Missing authentication"}""",
                200,
                new Dictionary<string, string> { ["Content-Type"] = "application/json" });

        var gelbooru = new GelbooruLoaderFabric(new GelbooruSettings { UserId = "", ApiKey = "" }, _clients);
        var rule34 = new Rule34LoaderFabric(new Rule34Settings { UserId = "", ApiKey = "", BotUserAgent = "Test/1.0" }, _clients);

        var gelbooruResult = await gelbooru.CheckConnection(null, CancellationToken.None);
        var rule34Result = await rule34.CheckConnection(null, CancellationToken.None);

        gelbooruResult.Status.Should().Be(SourceConnectionState.Reachable);
        rule34Result.Status.Should().Be(SourceConnectionState.NotConfigured);
    }

    [Fact]
    public async Task SankakuAcceptsAccessTokenRejectsBadRequestAndSupportsGuest()
    {
        using var http = new HttpTest();
        http.ForCallsTo("https://sankakuapi.com/*")
            .RespondWith("""[{"id":1}]""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        http.ForCallsTo("https://login.sankakucomplex.com/*")
            .RespondWith("""{"access_token":"abc"}""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/json" })
            .RespondWith("", 400);

        var provider = new SankakuLoaderFabric(
            new SankakuSettings { Login = "", Password = "" },
            Mock.Of<ISankakuAuthManager>(),
            _clients);

        var guestResult = await provider.CheckConnection(null, CancellationToken.None);
        var okResult = await provider.CheckConnection(
            new Dictionary<string, string> { ["Login"] = "alice", ["Password"] = "secret" },
            CancellationToken.None);
        var badResult = await provider.CheckConnection(
            new Dictionary<string, string> { ["Login"] = "alice", ["Password"] = "wrong" },
            CancellationToken.None);

        guestResult.Status.Should().Be(SourceConnectionState.Reachable);
        okResult.Status.Should().Be(SourceConnectionState.Authenticated);
        badResult.Status.Should().Be(SourceConnectionState.InvalidCredentials);
    }

    [Fact]
    public async Task ExHentaiDetectsSadPandaAndSharesLimiterPause()
    {
        using var http = new HttpTest();
        http.RespondWith("Sad Panda", 200, new Dictionary<string, string> { ["Content-Type"] = "text/html" });
        var sadPanda = new ExHentaiMetadataProvider(
            _clients,
            new ExHentaiAuthConfig("", "", "", ""),
            NullLogger<ExHentaiMetadataProvider>.Instance,
            new ExHentaiRequestLimiter());

        var draft = new Dictionary<string, string>
        {
            ["IpbMemberId"] = "123",
            ["IpbPassHash"] = "hash",
            ["Igneous"] = "ign",
            ["UserAgent"] = "Mozilla/5.0"
        };
        var rejected = await sadPanda.CheckConnection(draft, CancellationToken.None);
        rejected.Status.Should().Be(SourceConnectionState.InvalidCredentials);

        http.RespondWith("", 429);
        var banLimiter = new ExHentaiRequestLimiter();
        var banned = new ExHentaiMetadataProvider(
            _clients,
            new ExHentaiAuthConfig("", "", "", ""),
            NullLogger<ExHentaiMetadataProvider>.Instance,
            banLimiter);

        var paused = await banned.CheckConnection(null, CancellationToken.None);

        paused.Status.Should().Be(SourceConnectionState.Unavailable);
        banLimiter.IsPaused.Should().BeTrue();
    }

    [Fact]
    public async Task KoakumaChecksGalleriesArray()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith("""{"data":[{"type":"galleries","id":"1"}]}""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/vnd.api+json" });
        var provider = new KoakumaMetadataProvider(_clients);

        // act
        var result = await provider.CheckConnection(null, CancellationToken.None);

        // assert
        result.Status.Should().Be(SourceConnectionState.Reachable);
        http.CallLog.Should().HaveCount(1);
    }

    [Fact]
    public async Task KoakumaConfirmsAgeGateBeforeReportingConnection()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(
            """{"errors":[{"status":"403","code":"age-gate","title":"Age confirmation needed"}]}""",
            403,
            new Dictionary<string, string> { ["Content-Type"] = "application/vnd.api+json" });
        http.RespondWith("", 303, new Dictionary<string, string> { ["Set-Cookie"] = "__Host-prefs=eyJhZHVsdCI6dHJ1ZX0; Path=/" });
        http.RespondWith("""{"data":[]}""", 200, new Dictionary<string, string> { ["Content-Type"] = "application/vnd.api+json" });
        var provider = new KoakumaMetadataProvider(_clients);

        // act
        var result = await provider.CheckConnection(null, CancellationToken.None);

        // assert
        result.Status.Should().Be(SourceConnectionState.Reachable);
        http.CallLog.Should().HaveCount(3);
        http.CallLog[1].Request.Verb.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task KoakumaReportsDeniedAccessWhenAgeGateStaysClosed()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(
            """{"errors":[{"status":"403","code":"age-gate","title":"Age confirmation needed"}]}""",
            403,
            new Dictionary<string, string> { ["Content-Type"] = "application/vnd.api+json" });
        http.RespondWith(
            """{"errors":[{"status":"403","code":"age-gate","title":"Age confirmation needed"}]}""",
            403,
            new Dictionary<string, string> { ["Content-Type"] = "application/vnd.api+json" });
        var provider = new KoakumaMetadataProvider(_clients);

        // act
        var result = await provider.CheckConnection(null, CancellationToken.None);

        // assert
        result.Status.Should().Be(SourceConnectionState.Unavailable);
        result.Message.Should().Be("Access was denied by the source.");
    }

    [Fact]
    public async Task CancelledExHentaiBodyReadReleasesLimiter()
    {
        var limiter = new ExHentaiRequestLimiter();
        using var cts = new CancellationTokenSource();

        var stalledMessage = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new BlockingStream())
        };
        var stalledResponse = new Mock<IFlurlResponse>();
        stalledResponse.SetupGet(x => x.StatusCode).Returns((int)HttpStatusCode.OK);
        stalledResponse.SetupGet(x => x.ResponseMessage).Returns(stalledMessage);

        var stalled = limiter.SendAsync(
            () => Task.FromResult(stalledResponse.Object),
            cts.Token,
            512 * 1024);

        await Task.Delay(50);
        cts.Cancel();

        var act = async () => await stalled;
        await act.Should().ThrowAsync<OperationCanceledException>();

        var secondCompleted = false;
        using var followUpCts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var okMessage = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("f_search")
        };
        var okResponse = new Mock<IFlurlResponse>();
        okResponse.SetupGet(x => x.StatusCode).Returns((int)HttpStatusCode.OK);
        okResponse.SetupGet(x => x.ResponseMessage).Returns(okMessage);

        using var response = await limiter.SendAsync(
            () =>
            {
                secondCompleted = true;
                return Task.FromResult(okResponse.Object);
            },
            followUpCts.Token,
            512 * 1024);

        secondCompleted.Should().BeTrue();
    }

    private DanbooruLoaderFabric CreateDanbooru()
        => new(
            new DanbooruSettings
            {
                Login = "alice user",
                ApiKey = "saved-key",
                UserId = "42",
                BotUserAgent = "Test/1.0"
            },
            _clients);

    private class BlockingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
