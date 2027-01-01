using AwesomeAssertions;
using Flurl.Http;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure.ExHentai;

public class ExHentaiRequestTests
{
    [Fact]
    public async Task SearchApiAndAvailabilityShareOneIntervalAcrossProviders()
    {
        // arrange
        using var http = new HttpTest();
        http.ForCallsTo("https://exhentai.org/*").RespondWith("/g/123/abc/");
        http.ForCallsTo("https://api.e-hentai.org/*").RespondWithJson(new { gmetadata = Array.Empty<object>() });
        http.ForCallsTo("https://e-hentai.org/*").RespondWith("");
        var clients = new FlurlClientCache();
        var limiter = new ExHentaiRequestLimiter();
        var search = CreateProvider(clients, limiter, new ExHentaiAuthConfig("1", "hash", "cookie", "Browser/1.0"));
        var checker = CreateProvider(clients, limiter);

        // act
        var result = search.DeepSearchMetadataAsync("sample");
        var available = checker.IsAvailable(CancellationToken.None);
        await Task.WhenAll(result, available);

        // assert
        (await result).Should().BeEmpty();
        (await available).Should().BeTrue();
        (await checker.IsAvailable(CancellationToken.None)).Should().BeTrue();
        http.ShouldHaveCalled("https://exhentai.org/*").WithVerb(HttpMethod.Get).Times(1);
        http.ShouldHaveCalled("https://api.e-hentai.org/api.php").WithVerb(HttpMethod.Post).Times(1);
        http.ShouldHaveCalled("https://e-hentai.org/*").WithVerb(HttpMethod.Head).Times(1);

        var calls = http.CallLog.ToArray();
        for (var i = 1; i < calls.Length; i++)
            (calls[i].StartedUtc - calls[i - 1].EndedUtc!.Value).Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(4.5));
    }

    [Theory]
    [InlineData(429, "Too many requests")]
    [InlineData(403, "Forbidden")]
    [InlineData(509, "Limit exceeded")]
    [InlineData(503, "Unavailable")]
    [InlineData(200, "Your IP address has been temporarily banned for excessive pageloads")]
    public async Task RestrictionStopsSearchAndAvailabilityAcrossProviders(int status, string body)
    {
        // arrange
        using var http = new HttpTest();
        http.RespondWith(body, status);
        var clients = new FlurlClientCache();
        var limiter = new ExHentaiRequestLimiter();
        var first = CreateProvider(clients, limiter);
        var second = CreateProvider(clients, limiter);

        // act
        var error = await Record.ExceptionAsync(() => first.DeepSearchMetadataAsync("sample"));
        var available = await second.IsAvailable(CancellationToken.None);

        // assert
        error.Should().NotBeNull();
        available.Should().BeFalse();
        await Assert.ThrowsAsync<ExHentaiMetadataProviderException>(() => second.GetGalleryIds("another"));
        http.CallLog.Should().ContainSingle();
    }

    private static ExHentaiMetadataProvider CreateProvider(
        IFlurlClientCache clients,
        ExHentaiRequestLimiter limiter,
        ExHentaiAuthConfig? auth = null)
        => new(
            clients,
            auth ?? new ExHentaiAuthConfig(null, null, null, null),
            NullLogger<ExHentaiMetadataProvider>.Instance,
            limiter);
}
