using System.Net;
using System.Text;
using AwesomeAssertions;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;
using ImoutoRebirth.Arachne.Infrastructure.Models.Settings;
using Xunit;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure;

public class SourceConnectionTesterTests
{
    [Fact]
    public async Task DanbooruVerifiesProfileUsingSavedCredentials()
    {
        HttpRequestMessage? sent = null;
        using var tester = CreateTester(request =>
        {
            sent = request;
            return Json("""{"id":42,"name":"alice_user"}""");
        });

        var result = await tester.TestAsync(SearchEngineType.Danbooru, null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Authenticated);
        sent!.RequestUri!.PathAndQuery.Should().Be("/profile.json?only=id,name");
        sent.Headers.Authorization!.Scheme.Should().Be("Basic");
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(sent.Headers.Authorization.Parameter!));
        decoded.Should().Be("alice user:saved-key");
    }

    [Fact]
    public async Task DanbooruMergesPartialDraftWithSavedSecret()
    {
        HttpRequestMessage? sent = null;
        using var tester = CreateTester(request =>
        {
            sent = request;
            return Json("""{"id":42,"name":"new_alice"}""");
        });

        var result = await tester.TestAsync(
            SearchEngineType.Danbooru,
            new Dictionary<string, string> { ["Login"] = "new alice", ["UserId"] = "42" },
            CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Authenticated);
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(sent!.Headers.Authorization!.Parameter!));
        decoded.Should().Be("new alice:saved-key");
    }

    [Fact]
    public async Task DanbooruRejectsMismatchedUserId()
    {
        using var tester = CreateTester(_ => Json("""{"id":99,"name":"alice_user"}"""));

        var result = await tester.TestAsync(SearchEngineType.Danbooru, null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.InvalidCredentials);
    }

    [Fact]
    public async Task EmptyDraftChecksGuestApi()
    {
        HttpRequestMessage? sent = null;
        using var tester = CreateTester(request =>
        {
            sent = request;
            return Json("""[{"id":1}]""");
        });

        var result = await tester.TestAsync(
            SearchEngineType.Danbooru,
            new Dictionary<string, string> { ["Login"] = "", ["ApiKey"] = "", ["UserId"] = "" },
            CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Reachable);
        sent!.RequestUri!.PathAndQuery.Should().Be("/posts.json?limit=1&only=id");
        sent.Headers.Authorization.Should().BeNull();
    }

    [Fact]
    public async Task YandereDetectsAuthenticatedCookie()
    {
        using var tester = CreateTester(_ =>
        {
            var response = Json("""[{"id":1}]""");
            response.Headers.Add("Set-Cookie", "user_info=123%3Btoken; path=/");
            return response;
        });

        var result = await tester.TestAsync(
            SearchEngineType.Yandere,
            new Dictionary<string, string> { ["Login"] = "alice", ["ApiKey"] = "key" },
            CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Authenticated);
    }

    [Fact]
    public async Task GelbooruAndRule34ValidateResponsesAndMissingAuth()
    {
        using var gelbooru = CreateTester(_ => Json("""{"post":[{"id":1}]}"""));
        var gelbooruResult = await gelbooru.TestAsync(SearchEngineType.Gelbooru, null, CancellationToken.None);
        gelbooruResult.Status.Should().Be(SourceConnectionState.Reachable);

        using var rule34 = CreateTester(_ => Json("""{"success":false,"message":"Missing authentication"}"""));
        var rule34Result = await rule34.TestAsync(SearchEngineType.Rule34, null, CancellationToken.None);
        rule34Result.Status.Should().Be(SourceConnectionState.NotConfigured);
    }

    [Fact]
    public async Task SankakuAcceptsAccessTokenAndRejectsBadRequest()
    {
        using var ok = CreateTester(_ => Json("""{"access_token":"abc"}"""));
        var okResult = await ok.TestAsync(
            SearchEngineType.Sankaku,
            new Dictionary<string, string> { ["Login"] = "alice", ["Password"] = "secret" },
            CancellationToken.None);
        okResult.Status.Should().Be(SourceConnectionState.Authenticated);

        using var bad = CreateTester(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        var badResult = await bad.TestAsync(
            SearchEngineType.Sankaku,
            new Dictionary<string, string> { ["Login"] = "alice", ["Password"] = "wrong" },
            CancellationToken.None);
        badResult.Status.Should().Be(SourceConnectionState.InvalidCredentials);
    }

    [Fact]
    public async Task ExHentaiDetectsSadPandaAndSharesLimiterPause()
    {
        var limiter = new ExHentaiRequestLimiter();
        using var sadPanda = CreateTester(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("Sad Panda", Encoding.UTF8, "text/html")
            },
            limiter);

        var draft = new Dictionary<string, string>
        {
            ["IpbMemberId"] = "123",
            ["IpbPassHash"] = "hash",
            ["Igneous"] = "ign",
            ["UserAgent"] = "Mozilla/5.0"
        };
        var rejected = await sadPanda.TestAsync(SearchEngineType.ExHentai, draft, CancellationToken.None);
        rejected.Status.Should().Be(SourceConnectionState.InvalidCredentials);

        var banLimiter = new ExHentaiRequestLimiter();
        using var banned = CreateTester(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests), banLimiter);
        var paused = await banned.TestAsync(SearchEngineType.ExHentai, null, CancellationToken.None);
        paused.Status.Should().Be(SourceConnectionState.Unavailable);
        banLimiter.IsPaused.Should().BeTrue();
    }

    [Fact]
    public async Task SchaleChecksEntriesArray()
    {
        using var tester = CreateTester(_ => Json("""{"entries":[{"id":1}]}"""));

        var result = await tester.TestAsync(SearchEngineType.Schale, null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Reachable);
    }

    [Fact]
    public async Task YandereGuestCheckMentionsHarpyFavorites()
    {
        using var tester = CreateTester(_ => Json("""[{"id":1}]"""));

        var result = await tester.TestAsync(SearchEngineType.Yandere, null, CancellationToken.None);

        result.Status.Should().Be(SourceConnectionState.Reachable);
        result.Message.Should().Contain("Harpy");
    }

    [Fact]
    public async Task CancelledExHentaiBodyReadReleasesLimiter()
    {
        var limiter = new ExHentaiRequestLimiter();
        using var cts = new CancellationTokenSource();

        var stalled = limiter.SendHttpAsync(
            () => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new BlockingStream())
            }),
            512 * 1024,
            cts.Token);

        await Task.Delay(50);
        cts.Cancel();

        var act = async () => await stalled;
        await act.Should().ThrowAsync<OperationCanceledException>();

        var secondCompleted = false;
        using var followUpCts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var response = await limiter.SendHttpAsync(
            () =>
            {
                secondCompleted = true;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("f_search")
                });
            },
            512 * 1024,
            followUpCts.Token);

        secondCompleted.Should().BeTrue();
    }

    private static SourceConnectionTester CreateTester(
        Func<HttpRequestMessage, HttpResponseMessage> respond,
        ExHentaiRequestLimiter? limiter = null)
        => new(
            new DanbooruSettings
            {
                Login = "alice user",
                ApiKey = "saved-key",
                UserId = "42",
                BotUserAgent = "Test/1.0"
            },
            new GelbooruSettings { UserId = "", ApiKey = "" },
            new Rule34Settings { UserId = "", ApiKey = "", BotUserAgent = "Test/1.0" },
            new SankakuSettings { Login = "", Password = "" },
            new ExHentaiAuthConfig("", "", "", ""),
            limiter ?? new ExHentaiRequestLimiter(),
            new StubHandler(respond));

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(_respond(request));
    }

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
