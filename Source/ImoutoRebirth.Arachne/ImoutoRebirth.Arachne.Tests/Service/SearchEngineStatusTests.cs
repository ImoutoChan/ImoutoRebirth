using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Arachne.Service;
using ImoutoRebirth.Arachne.Service.Consumers;
using ImoutoRebirth.Arachne.Service.SearchEngineHistory;
using MassTransit;
using Moq;
using Xunit;
using CoreEngine = ImoutoRebirth.Arachne.Core.Models.SearchEngineType;

namespace ImoutoRebirth.Arachne.Tests.Service;

public class SearchEngineStatusTests
{
    [Fact]
    public async Task GetSearchEngineStatesReportsAvailabilityParsingAndHistoryFlags()
    {
        // arrange
        var availability = new SearchEngineAvailability();
        availability.Set(CoreEngine.Danbooru, true);
        availability.Set(CoreEngine.Yandere, false);

        var activity = new SearchActivity();
        var tags = new TagsSearchEngineHistoryAccessor();
        tags.GainAccess(CoreEngine.Danbooru);
        var notes = new NotesSearchEngineHistoryAccessor();
        var consumer = new GetSearchEngineStatesConsumer(availability, activity, tags, notes);

        SearchEngineStates? response = null;
        var context = new Mock<ConsumeContext<GetSearchEngineStates>>();
        context.Setup(x => x.RespondAsync(It.IsAny<SearchEngineStates>()))
            .Callback<SearchEngineStates>(x => response = x)
            .Returns(Task.CompletedTask);

        // act
        await consumer.Consume(context.Object);

        // assert
        response.Should().NotBeNull();
        var danbooru = response!.Sources.Single(x => x.SourceId == (int)CoreEngine.Danbooru);
        var yandere = response.Sources.Single(x => x.SourceId == (int)CoreEngine.Yandere);
        var koakuma = response.Sources.Single(x => x.SourceId == (int)CoreEngine.Koakuma);

        danbooru.IsAvailable.Should().BeTrue();
        danbooru.IsReadingTagHistory.Should().BeTrue();
        danbooru.IsReadingNoteHistory.Should().BeFalse();
        yandere.IsAvailable.Should().BeFalse();
        koakuma.IsAvailable.Should().BeNull();
    }

    [Fact]
    public async Task CheckSourceConnectionConsumerDelegatesToAvailabilityProvider()
    {
        // arrange
        var checker = new Mock<IAvailabilityChecker>();
        checker.Setup(x => x.CheckConnection(
                It.Is<IReadOnlyDictionary<string, string>?>(d => d != null && d["Login"] == "bob" && d["ApiKey"] == "secret"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceConnectionCheck(SourceConnectionState.Authenticated, "OK"));
        var provider = new Mock<IAvailabilityProvider>();
        provider.SetupGet(x => x.ForType).Returns(CoreEngine.Danbooru);
        provider.Setup(x => x.CreateAvailabilityChecker()).Returns(checker.Object);
        var consumer = new CheckSourceConnectionConsumer([provider.Object]);

        var protectedPayload = OperatingSystem.IsWindows()
            ? Convert.ToBase64String(
                ProtectedData.Protect(
                    JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string>
                    {
                        ["Login"] = "bob",
                        ["ApiKey"] = "secret"
                    }),
                    null,
                    DataProtectionScope.LocalMachine))
            : null;

        SourceConnectionResult? single = null;
        var context = new Mock<ConsumeContext<CheckSourceConnection>>();
        context.SetupGet(x => x.Message).Returns(new CheckSourceConnection(SearchEngineType.Danbooru, protectedPayload));
        context.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);
        context.Setup(x => x.RespondAsync(It.IsAny<SourceConnectionResult>()))
            .Callback<SourceConnectionResult>(x => single = x)
            .Returns(Task.CompletedTask);

        if (!OperatingSystem.IsWindows())
            return;

        // act
        await consumer.Consume(context.Object);

        // assert
        single.Should().BeEquivalentTo(new SourceConnectionResult((int)CoreEngine.Danbooru, SourceConnectionStatus.Authenticated, "OK"));
    }

    [Fact]
    public async Task RequestsSentUnderThePreviousSourceNameAreSearchedInTheCurrentSource()
    {
        // arrange
        var handler = new Mock<ISearchMetadataCommandHandler>();
        var context = new Mock<ConsumeContext<SchaleSearchMetadataCommand>>();
        context.SetupGet(x => x.Message).Returns(new SchaleSearchMetadataCommand("d41d8cd98f00b204e9800998ecf8427e", Guid.NewGuid(), "gallery.cbz"));
        var consumer = new SchaleSearchMetadataCommandConsumer(handler.Object);

        // act
        await consumer.Consume(context.Object);

        // assert
        handler.Verify(x => x.Search(context.Object, CoreEngine.Koakuma), Times.Once);
    }
}
