using System.Net;
using AwesomeAssertions;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Koakuma;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure.Koakuma;

public class KoakumaMetadataProviderTests
{
    private const string GalleriesUrl = "https://koakuma.moe/api/v1/galleries";
    private const string GalleryName = "[Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting 5";

    private const string SearchResponse = """
        {
          "data": [
            {
              "type": "galleries",
              "id": "15516",
              "attributes": {
                "title": "[Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting 5",
                "published_at": "2025-02-02T01:11:28Z"
              }
            }
          ],
          "meta": { "page": { "number": 1, "size": 48, "total": 1 } }
        }
        """;

    private const string SearchResponseWithTwoEntries = """
        {
          "data": [
            {
              "type": "galleries",
              "id": "140092",
              "attributes": {
                "title": "(C109) [Atelier Hinata (Hinata Yuu)] Gohoubi wa, Sensei to. (Blue Archive) [Chinese]",
                "published_at": "2027-01-01T12:10:00Z"
              }
            },
            {
              "type": "galleries",
              "id": "15516",
              "attributes": {
                "title": "[Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting 5",
                "published_at": "2025-02-02T01:11:28Z"
              }
            }
          ],
          "meta": { "page": { "number": 1, "size": 48, "total": 2 } }
        }
        """;

    private const string GalleryDetailResponse = """
        {
          "data": { "type": "galleries", "id": "15516", "attributes": { "title": "[Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting 5", "published_at": "2025-02-02T01:11:28Z" } },
          "included": [
            { "type": "tags", "id": "11", "attributes": { "name": "english", "namespace": "language" } },
            { "type": "tags", "id": "27", "attributes": { "name": "translated", "namespace": "language" } },
            { "type": "tags", "id": "10847", "attributes": { "name": "ootori mahiro", "namespace": "artist" } },
            { "type": "tags", "id": "209776", "attributes": { "name": "yabitsu touge", "namespace": "group" } },
            { "type": "tags", "id": "77559", "attributes": { "name": "original work", "namespace": "parody" } },
            { "type": "tags", "id": "112", "attributes": { "name": "big breasts", "namespace": "female" } },
            { "type": "tags", "id": "147", "attributes": { "name": "business suit", "namespace": "female" } },
            { "type": "tags", "id": "77616", "attributes": { "name": "busty", "namespace": "female" } },
            { "type": "tags", "id": "327", "attributes": { "name": "harem", "namespace": "female" } },
            { "type": "tags", "id": "351", "attributes": { "name": "impregnation", "namespace": "female" } },
            { "type": "tags", "id": "412", "attributes": { "name": "milf", "namespace": "female" } },
            { "type": "tags", "id": "475", "attributes": { "name": "paizuri", "namespace": "female" } },
            { "type": "tags", "id": "80406", "attributes": { "name": "fffm foursome", "namespace": "mixed" } },
            { "type": "tags", "id": "1345", "attributes": { "name": "group", "namespace": "mixed" } },
            { "type": "tags", "id": "77599", "attributes": { "name": "ahegao", "namespace": "tag" } },
            { "type": "tags", "id": "78239", "attributes": { "name": "bathroom", "namespace": "tag" } },
            { "type": "tags", "id": "79816", "attributes": { "name": "big penis", "namespace": "tag" } },
            { "type": "tags", "id": "77570", "attributes": { "name": "blowjob", "namespace": "tag" } },
            { "type": "tags", "id": "77713", "attributes": { "name": "booty", "namespace": "tag" } },
            { "type": "tags", "id": "77960", "attributes": { "name": "bukkake", "namespace": "tag" } },
            { "type": "tags", "id": "78822", "attributes": { "name": "deepthroat", "namespace": "tag" } },
            { "type": "tags", "id": "78055", "attributes": { "name": "fingering", "namespace": "tag" } },
            { "type": "tags", "id": "212109", "attributes": { "name": "fivesome plus", "namespace": "tag" } },
            { "type": "tags", "id": "77607", "attributes": { "name": "light hair", "namespace": "tag" } },
            { "type": "tags", "id": "77954", "attributes": { "name": "lingerie", "namespace": "tag" } },
            { "type": "tags", "id": "77602", "attributes": { "name": "masturbation", "namespace": "tag" } },
            { "type": "tags", "id": "211927", "attributes": { "name": "nakadashi", "namespace": "tag" } },
            { "type": "tags", "id": "77861", "attributes": { "name": "ponytail", "namespace": "tag" } },
            { "type": "tags", "id": "77695", "attributes": { "name": "short hair", "namespace": "tag" } },
            { "type": "tags", "id": "77556", "attributes": { "name": "twintails", "namespace": "tag" } },
            { "type": "tags", "id": "81682", "attributes": { "name": "very long hair", "namespace": "tag" } },
            { "type": "tags", "id": "77575", "attributes": { "name": "x-ray", "namespace": "tag" } },
            { "type": "tags", "id": "1411", "attributes": { "name": "story arc", "namespace": "other" } },
            { "type": "tags", "id": "1415", "attributes": { "name": "uncensored", "namespace": "other" } },
            { "type": "members", "id": "45957657-4aed-48c0-bb4b-9f0fd04d1e22", "attributes": { "name": "Patchouli Knowledge" } }
          ]
        }
        """;

    private const string AgeGateError = """
        { "errors": [{ "status": "403", "code": "age-gate", "title": "Age confirmation needed" }] }
        """;

    private const string NotFound = """
        { "errors": [{ "status": "404", "code": "not-found", "title": "Not Found" }] }
        """;

    private const string TooManyRequests = """
        { "errors": [{ "status": "429", "code": "too-many-requests", "title": "Too Many Requests", "detail": "You can search once every 3 seconds. Try again in 3 seconds.", "meta": { "instance": "/api/v1/galleries", "retry": 1 } }] }
        """;

    private const string TooBroad = """
        { "errors": [{ "status": "400", "code": "bad-request", "title": "Bad Request", "detail": "This search matches more than 2,500 tags. Use fewer or more specific terms." }] }
        """;

    private static readonly string[] TagsFromPreviousKoakumaSource =
    [
        "Language:english",
        "Language:translated",
        "Artist:ootori mahiro",
        "Female:busty",
        "Female:harem",
        "Female:impregnation",
        "Female:milf",
        "Female:paizuri",
        "Mixed:group",
        "Tag:ahegao",
        "Tag:big penis",
        "Tag:blowjob",
        "Tag:bukkake",
        "Tag:fingering",
        "Tag:lingerie",
        "Tag:masturbation",
        "Tag:nakadashi",
    ];

    private readonly IFlurlClientCache _flurlClientCache = new FlurlClientCache();

    [Fact]
    public async Task SearchAsync_SendsAgeConfirmedSearchAndParsesGallery()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(SearchResponse, 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync("(C100) [Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting 5 [English]");

        // assert
        var gallery = result.Should().ContainSingle().Subject;
        gallery.GalleryId.Should().Be(15516);
        gallery.FileIdFromSource.Should().Be("15516");
        gallery.Title.Should().Be("My Wife Started Experimenting 5");
        gallery.Publisher.Should().BeEmpty();
        gallery.PostedAt.Should().Be(new DateTimeOffset(2025, 2, 2, 1, 11, 28, TimeSpan.Zero));
        gallery.Authors.Select(x => x.Name).Should().BeEquivalentTo("ootori mahiro", "yabitsu touge");
        gallery.Languages.Select(x => x.Name).Should().BeEquivalentTo("english", "translated");

        gallery.Tags.Select(x => $"{x.Type}:{x.Name}").Should().BeEquivalentTo(
            "Language:english",
            "Language:translated",
            "Artist:ootori mahiro",
            "Circle:yabitsu touge",
            "Parody:original work",
            "Female:big breasts",
            "Female:business suit",
            "Female:busty",
            "Female:harem",
            "Female:impregnation",
            "Female:milf",
            "Female:paizuri",
            "Mixed:fffm foursome",
            "Mixed:group",
            "Tag:ahegao",
            "Tag:bathroom",
            "Tag:big penis",
            "Tag:blowjob",
            "Tag:booty",
            "Tag:bukkake",
            "Tag:deepthroat",
            "Tag:fingering",
            "Tag:fivesome plus",
            "Tag:light hair",
            "Tag:lingerie",
            "Tag:masturbation",
            "Tag:nakadashi",
            "Tag:ponytail",
            "Tag:short hair",
            "Tag:twintails",
            "Tag:very long hair",
            "Tag:x-ray",
            "Other:story arc",
            "Other:uncensored");

        var searchCall = http.CallLog[0].Request;
        searchCall.Url.Path.Should().Be("/api/v1/galleries");
        Uri.UnescapeDataString(searchCall.Url.Query)
            .Should()
            .Be("filter[q]=C100 Yabitsu Touge Mahiro Ootori Wife Started Experimenting 5 English");
        searchCall.Headers.GetAll("Cookie")
            .Should().ContainSingle().Which.Should().Be("__Host-prefs=eyJhZHVsdCI6dHJ1ZX0");
        searchCall.Headers.GetAll("Accept")
            .Should().ContainSingle().Which.Should().Be("application/vnd.api+json");
    }

    [Fact]
    public async Task SearchAsync_ReturnsTagsThatThePreviousSourceHadForTheSameGallery()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(SearchResponse, 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        var tags = result.Single().Tags.Select(x => $"{x.Type}:{x.Name}");
        tags.Should().Contain(TagsFromPreviousKoakumaSource);
    }

    [Fact]
    public async Task SearchAsync_ConfirmsAgeGateAndRepeatsTheRequestWithReturnedCookie()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(AgeGateError, (int)HttpStatusCode.Forbidden, JsonApiHeaders());
        http.RespondWith("", (int)HttpStatusCode.SeeOther, new Dictionary<string, string>
        {
            ["Set-Cookie"] = "__Host-prefs=eyJhZHVsdCI6ZmFsc2V9; Path=/; Max-Age=31536000"
        });
        http.RespondWith("""{ "data": [] }""", 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        result.Should().BeEmpty();
        http.CallLog.Should().HaveCount(3);
        http.CallLog[0].Request.Url.Path.Should().Be("/api/v1/galleries");
        http.CallLog[1].Request.Url.Path.Should().Be("/age");
        http.CallLog[1].Request.Verb.Should().Be(HttpMethod.Post);
        http.CallLog[2].Request.Url.Path.Should().Be("/api/v1/galleries");
        http.CallLog[2].Request.Headers.GetAll("Cookie")
            .Should().ContainSingle().Which.Should().Be("__Host-prefs=eyJhZHVsdCI6ZmFsc2V9");
    }

    [Fact]
    public async Task SearchAsync_FailsWhenAgeConfirmationIsRefused()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(AgeGateError, (int)HttpStatusCode.Forbidden, JsonApiHeaders());
        http.RespondWith(AgeGateError, (int)HttpStatusCode.Forbidden, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var act = async () => await provider.SearchAsync(GalleryName);

        // assert
        await act.Should().ThrowAsync<KoakumaMetadataProviderException>().WithMessage("The source returned HTTP 403.");
        http.CallLog.Should().HaveCount(2);
        http.CallLog[1].Request.Verb.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task SearchAsync_SkipsGalleryRemovedBetweenSearchAndDetails()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(SearchResponseWithTwoEntries, 200, JsonApiHeaders());
        http.RespondWith(NotFound, (int)HttpStatusCode.NotFound, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        result.Should().ContainSingle().Which.GalleryId.Should().Be(15516);
    }

    [Fact]
    public async Task SearchAsync_RetriesThrottledSearchOnceAndSucceeds()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(TooManyRequests, (int)HttpStatusCode.TooManyRequests, JsonApiHeaders());
        http.RespondWith(SearchResponse, 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        result.Should().ContainSingle().Which.GalleryId.Should().Be(15516);
        http.CallLog.Should().HaveCount(3);
    }

    [Fact]
    public async Task SearchAsync_FailsWhenSourceKeepsThrottlingSearch()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(TooManyRequests, (int)HttpStatusCode.TooManyRequests, JsonApiHeaders());
        http.RespondWith(TooManyRequests, (int)HttpStatusCode.TooManyRequests, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var act = async () => await provider.SearchAsync(GalleryName);

        // assert
        await act.Should().ThrowAsync<KoakumaMetadataProviderException>().WithMessage("The source returned HTTP 429.");
        http.CallLog.Should().HaveCount(2);
    }

    [Fact]
    public async Task SearchAsync_RetriesThrottledSearchWithoutRetryHintWithOwnDelay()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(
            """{ "errors": [{ "status": "429", "code": "too-many-requests", "title": "Too Many Requests" }] }""",
            (int)HttpStatusCode.TooManyRequests,
            JsonApiHeaders());
        http.RespondWith(SearchResponse, 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        result.Should().ContainSingle().Which.GalleryId.Should().Be(15516);
        http.CallLog.Should().HaveCount(3);
    }

    [Fact]
    public async Task SearchAsync_RequestsDetailsOnlyForFirstGalleries()
    {
        // arrange
        var foundEntries = string.Join(
            ",",
            Enumerable.Range(1, 13).Select(x => $$"""{ "type": "galleries", "id": "{{x}}" }"""));

        using var http = new HttpTest();
        http.RespondWith($$"""{ "data": [{{foundEntries}}] }""", 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        result.Should().HaveCount(12);
        http.CallLog.Should().HaveCount(13);
    }

    [Fact]
    public async Task SearchAsync_RetriesTooBroadQueryWithLongestWords()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(TooBroad, (int)HttpStatusCode.BadRequest, JsonApiHeaders());
        http.RespondWith(SearchResponse, 200, JsonApiHeaders());
        http.RespondWith(GalleryDetailResponse, 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(
            "the short words Started Experimenting more token here alpha beta gamma delta epsilon zeta");

        // assert
        result.Should().ContainSingle().Which.GalleryId.Should().Be(15516);
        http.CallLog.Should().HaveCount(3);

        var firstQuery = Uri.UnescapeDataString(http.CallLog[0].Request.Url.Query)["filter[q]=".Length..];
        var secondQuery = Uri.UnescapeDataString(http.CallLog[1].Request.Url.Query)["filter[q]=".Length..];

        firstQuery.Split(' ').Should().HaveCount(14);
        secondQuery.Split(' ').Should().HaveCount(12).And.Contain("Experimenting").And.Contain("Started");
    }

    [Fact]
    public async Task SearchAsync_FailsWhenNarrowedQueryIsStillTooBroad()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(TooBroad, (int)HttpStatusCode.BadRequest, JsonApiHeaders());
        http.RespondWith(TooBroad, (int)HttpStatusCode.BadRequest, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var act = async () => await provider.SearchAsync(GalleryName);

        // assert
        await act.Should()
            .ThrowAsync<KoakumaMetadataProviderException>()
            .WithMessage("The source rejects the search query as too broad.");
    }

    [Fact]
    public async Task IsAvailable_ProbesGalleriesWithHeadRequest()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith("", 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var available = await provider.IsAvailable(CancellationToken.None);

        // assert
        available.Should().BeTrue();
        var call = http.CallLog.Should().ContainSingle().Subject;
        call.Request.Verb.Should().Be(HttpMethod.Head);
        call.Request.Url.ToString().Should().Be(GalleriesUrl);
    }

    [Fact]
    public async Task IsAvailable_ConfirmsAgeGateAndProbesGalleriesAgain()
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(AgeGateError, (int)HttpStatusCode.Forbidden, JsonApiHeaders());
        http.RespondWith("", (int)HttpStatusCode.SeeOther, new Dictionary<string, string> { ["Set-Cookie"] = "__Host-prefs=eyJhZHVsdCI6dHJ1ZX0; Path=/" });
        http.RespondWith("", 200, JsonApiHeaders());

        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var available = await provider.IsAvailable(CancellationToken.None);

        // assert
        available.Should().BeTrue();
        http.CallLog.Should().HaveCount(3);
        http.CallLog[0].Request.Verb.Should().Be(HttpMethod.Head);
        http.CallLog[1].Request.Verb.Should().Be(HttpMethod.Post);
        http.CallLog[1].Request.Url.Path.Should().Be("/age");
        http.CallLog[2].Request.Verb.Should().Be(HttpMethod.Head);
    }

    /// <summary>
    /// Works only with vpn from dev pc.
    /// </summary>
    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task AvailabilityChecker_ShouldReturnAvailable()
    {
        // arrange
        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var available = await provider.IsAvailable(CancellationToken.None);

        // assert
        available.Should().BeTrue();
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task MetadataProvider_WithSearchString_ReturnsGallery()
    {
        // arrange
        var provider = new KoakumaMetadataProvider(_flurlClientCache);

        // act
        var result = await provider.SearchAsync(GalleryName);

        // assert
        await Verify(result.Single());
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task SearchEngine_WithSearchString_ReturnsGallery()
    {
        // arrange
        AssertionConfiguration.Current.Formatting.MaxLines = int.MaxValue;

        var provider = new KoakumaMetadataProvider(_flurlClientCache);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(new Image("", $"{GalleryName}.cbz"));

        // assert
        var metadata = FoundMetadata(result);
        metadata.FileIdFromSource.Should().Be("15516");
        metadata.IsFound.Should().BeTrue();

        await Verify(metadata.Tags);
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task SearchEngine_SameGalleryInSeveralLanguages_PicksTheMatchingOne()
    {
        // arrange
        var provider = new KoakumaMetadataProvider(_flurlClientCache);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(
            new Image(
                "",
                "(C109) [Atelier Hinata (Hinata Yuu)] Gohoubi wa, Sensei to. | 奖励嘛，就是和老师在一起 (Blue Archive) [Chinese] [个人AI渣翻].cbz"));

        // assert
        var metadata = FoundMetadata(result);
        metadata.IsFound.Should().BeTrue();
        metadata.FileIdFromSource.Should().Be("140092");
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task SearchMetadataAsync_ValidResponse_ReturnsParsedMetadata5()
    {
        // arrange
        var provider = new KoakumaMetadataProvider(_flurlClientCache);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(
            new Image(
                "",
                "(C94) [Castella Tamago (Piyopiyo)] Albedo wa Goshujin-sama no Yume o Miru ka Do Albedo Dream of Master (Overlord) [English] [Digital].cbz"));

        // assert
        var metadata = FoundMetadata(result);
        metadata.IsFound.Should().BeFalse();
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Koakuma")]
    public async Task SearchMetadataAsync_ValidResponse_ReturnsParsedMetadata6()
    {
        // arrange
        var provider = new KoakumaMetadataProvider(_flurlClientCache);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(
            new Image(
                "",
                "(C81) [NIKOPONDO (Aoyama Reo)] DG - Daddy’s Girl Vol. 8 [English] [Whale].cbz"));

        // assert
        var metadata = FoundMetadata(result);
        metadata.IsFound.Should().BeFalse();
    }

    private static Dictionary<string, string> JsonApiHeaders()
        => new() { ["Content-Type"] = "application/vnd.api+json" };

    private static Metadata FoundMetadata(SearchResult result)
        => result
            .Should()
            .BeOfType<Metadata>("the source should answer the search, but it reported: {0}", (result as SearchError)?.Error)
            .Subject;
}
