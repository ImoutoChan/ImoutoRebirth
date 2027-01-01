using AwesomeAssertions;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using Imouto.BooruParser;
using Imouto.BooruParser.Implementations.Danbooru;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure;
using ImoutoRebirth.Arachne.Infrastructure.Abstract;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure;

public class DanbooruTagHistoryTests
{
    [Fact]
    public async Task NextBatchStartsAtTheGreatestHistoryIdInThePreviousBatch()
    {
        // arrange
        var loader = new Mock<IBooruApiLoader>();
        loader.Setup(x => x.GetTagHistoryPageAsync(It.IsAny<SearchToken?>(), 1000, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SearchToken? token, int limit, CancellationToken ct) =>
            {
                var historyId = int.Parse(token!.Page[1..]);
                var last = historyId + limit;
                var entries = Enumerable.Range(historyId + 1, limit)
                    .Reverse()
                    .Select(id => new TagHistoryEntry(id, default, id.ToString(), "parent", id == last))
                    .ToArray();

                return new HistorySearchResult<TagHistoryEntry>(entries, new SearchToken($"a{last}"));
            });

        var engine = CreateEngine(loader.Object);

        // act
        var firstBatch = await engine.LoadChangesForTagsSinceHistoryId(50, CancellationToken.None);
        var nextBatch = await engine.LoadChangesForTagsSinceHistoryId(firstBatch.LastHistoryId, CancellationToken.None);

        // assert
        firstBatch.LastHistoryId.Should().Be(2050);
        firstBatch.HasMore.Should().BeTrue();
        firstBatch.ChangedPostIds.Should().HaveCount(2001).And.Contain("parent");
        nextBatch.LastHistoryId.Should().Be(4050);
        nextBatch.ChangedPostIds.Should().Contain("2051").And.NotContain("2050");
        loader.Verify(x => x.GetTagHistoryPageAsync(new SearchToken("a2050"), 1000, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RateLimitKeepsCompletedPagesAndResumesFromTheirCursorAfterRetryAfter()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith("""[{"id":11,"post_id":20,"updated_at":"2026-01-02T03:04:05Z","parent_changed":false}]""")
            .RespondWith("{}", 429, new Dictionary<string, string> { ["Retry-After"] = "1" })
            .RespondWith("""[{"id":12,"post_id":21,"updated_at":"2026-01-02T03:04:06Z","parent_changed":false}]""")
            .RespondWith("[]");

        var engine = CreateEngine(new DanbooruApiLoader(
            new FlurlClientCache(),
            Options.Create(new DanbooruSettings { PauseBetweenRequestsInMs = 0, BotUserAgent = "Test" })));

        // act
        var partial = await engine.LoadChangesForTagsSinceHistoryId(10, CancellationToken.None);
        var paused = await engine.LoadChangesForTagsSinceHistoryId(partial.LastHistoryId, CancellationToken.None);

        // assert
        partial.LastHistoryId.Should().Be(11);
        partial.ChangedPostIds.Should().ContainSingle().Which.Should().Be("20");
        partial.HasMore.Should().BeFalse();
        paused.ChangedPostIds.Should().BeEmpty();
        paused.LastHistoryId.Should().Be(11);
        http.CallLog.Should().HaveCount(2);

        // act
        await Task.Delay(TimeSpan.FromMilliseconds(1100));
        var resumed = await engine.LoadChangesForTagsSinceHistoryId(paused.LastHistoryId, CancellationToken.None);

        // assert
        resumed.LastHistoryId.Should().Be(12);
        resumed.ChangedPostIds.Should().ContainSingle().Which.Should().Be("21");
        http.ShouldHaveCalled("https://danbooru.donmai.us/post_versions.json*")
            .WithQueryParam("page", "a11")
            .WithQueryParam("limit", 1000)
            .Times(2);
    }

    private static BooruSearchEngine CreateEngine(IBooruApiLoader loader)
        => new(
            loader,
            SearchEngineType.Danbooru,
            Mock.Of<IBooruPostConverter>(),
            NullLogger<BooruSearchEngine>.Instance);
}
