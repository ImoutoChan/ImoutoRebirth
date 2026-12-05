using ImoutoRebirth.Arachne.MessageContracts;
using MassTransit;
using SearchEngineType = ImoutoRebirth.Arachne.Core.Models.SearchEngineType;

namespace ImoutoRebirth.Arachne.Service.SearchEngineHistory;

public class LoadDanbooruTagHistoryCommandConsumer : IConsumer<LoadDanbooruTagHistoryCommand>
{
    private readonly LoadTagHistoryCommandHandler _handler;

    public LoadDanbooruTagHistoryCommandConsumer(LoadTagHistoryCommandHandler handler) => _handler = handler;

    public Task Consume(ConsumeContext<LoadDanbooruTagHistoryCommand> context)
        => _handler.Handle(context, SearchEngineType.Danbooru, context.Message.LastProcessedTagHistoryId);
}
