using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Lilin.MessageContracts;
using MassTransit;
using MediatR;

namespace ImoutoRebirth.Lilin.UI.Consumers;

public class UpdateMetadataCommandConsumer : IConsumer<UpdateMetadataCommand>
{
    private readonly IMediator _mediator;

    public UpdateMetadataCommandConsumer(IMediator mediator) => _mediator = mediator;

    public async Task Consume(ConsumeContext<UpdateMetadataCommand> context)
    {
        var message = context.Message;

        var command = new ActualizeFileInfoForSourceCommand(
            message.FileId,
            Convert(message.MetadataSource),

            message.FileTags
                ?.Select(x => new ActualizeTag(x.Type, x.Name, x.Value, x.Synonyms, TagOptions.None))
                .ToArray() ?? [],

            message.FileNotes
                ?.Select(x =>
                    new ActualizeNote(x.SourceId, x.Label, x.PositionFromLeft, x.PositionFromTop, x.Width, x.Height))
                .ToArray() ?? []);

        await _mediator.Send(command);
    }

    private static int Convert(MetadataSource metadata)
    {
        return metadata switch
        {
            MetadataSource.Yandere => WellKnownTagSources.Yandere.Id,
            MetadataSource.Danbooru => WellKnownTagSources.Danbooru.Id,
            MetadataSource.Sankaku => WellKnownTagSources.Sankaku.Id,
            MetadataSource.Manual => WellKnownTagSources.Manual.Id,
            MetadataSource.Gelbooru => WellKnownTagSources.Gelbooru.Id,
            MetadataSource.Rule34 => WellKnownTagSources.Rule34.Id,
            MetadataSource.ExHentai => WellKnownTagSources.ExHentai.Id,
            MetadataSource.Koakuma => WellKnownTagSources.Koakuma.Id,
            MetadataSource.Lamia => WellKnownTagSources.Lamia.Id,
            _ => throw new ArgumentOutOfRangeException(nameof(metadata), metadata, null)
        };
    }
}
