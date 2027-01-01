using ImoutoRebirth.Meido.Application.Infrastructure;
using ImoutoRebirth.Meido.Domain;
using ImoutoRebirth.Meido.Domain.SourceActualizingStateAggregate;
using ImoutoRebirth.Meido.MessageContracts;
using ImoutoRebirth.Meido.UI;
using ImoutoRebirth.Meido.UI.Consumers;
using MassTransit;
using Microsoft.Extensions.Options;
using Moq;
using NodaTime;

namespace ImoutoRebirth.Meido.Tests;

public class SourceParsingTests
{
    [Fact]
    public async Task ConsumerMapsPendingCountsAndActualizingState()
    {
        // arrange
        var now = new DateTimeOffset(2026, 1, 3, 2, 0, 0, TimeSpan.Zero);
        var lastNote = now.AddDays(-2);

        var danbooruState = SourceActualizingState.Create(MetadataSource.Danbooru, Instant.FromDateTimeOffset(lastNote));
        danbooruState.RequestActualization(Instant.FromDateTimeOffset(now.AddMinutes(-1)));
        danbooruState.MarkTagsUpdated(120, [], Instant.FromDateTimeOffset(now));

        var parsingRepo = new Mock<IParsingStatusRepository>();
        parsingRepo.Setup(x => x.GetCounts(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MetadataSource, ParsingCounts> { [MetadataSource.Danbooru] = new(42, 7) });

        var actualizingRepo = new Mock<ISourceActualizingStateRepository>();
        actualizingRepo.Setup(x => x.GetAll(It.IsAny<CancellationToken>()))
            .ReturnsAsync([danbooruState]);

        var settings = Options.Create(new MetadataActualizerSettings
        {
            ActiveSources = [MetadataSource.Danbooru]
        });

        var consumer = new GetSourceParsingStatesConsumer(parsingRepo.Object, actualizingRepo.Object, settings);

        SourceParsingStates? response = null;
        var context = new Mock<ConsumeContext<GetSourceParsingStates>>();
        context.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);
        context.Setup(x => x.RespondAsync(It.IsAny<SourceParsingStates>()))
            .Callback<SourceParsingStates>(x => response = x)
            .Returns(Task.CompletedTask);

        // act
        await consumer.Consume(context.Object);

        // assert
        response.Should().NotBeNull();
        var danbooru = response!.Sources.Single(x => x.SourceId == (int)MetadataSource.Danbooru);
        var yandere = response.Sources.Single(x => x.SourceId == (int)MetadataSource.Yandere);
        var koakuma = response.Sources.Single(x => x.SourceId == (int)MetadataSource.Koakuma);

        danbooru.Pending.Should().Be(42);
        danbooru.Errors.Should().Be(7);
        danbooru.HistoryEnabled.Should().BeTrue();
        danbooru.LastTagHistoryId.Should().Be(120);
        danbooru.LastTagUpdateAt.Should().Be(now);
        danbooru.LastNoteUpdateAt.Should().Be(lastNote);

        yandere.Pending.Should().Be(0);
        yandere.Errors.Should().Be(0);
        yandere.HistoryEnabled.Should().BeFalse();
        yandere.LastTagHistoryId.Should().BeNull();

        koakuma.HistoryEnabled.Should().BeFalse();
    }
}
