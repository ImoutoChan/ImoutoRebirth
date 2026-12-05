using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Arachne.Service.Extensions;
using MassTransit;

namespace ImoutoRebirth.Arachne.Service.SearchEngineHistory;

public class LoadTagHistoryCommandConsumer : IConsumer<LoadTagHistoryCommand>
{
    private readonly LoadTagHistoryCommandHandler _handler;

    public LoadTagHistoryCommandConsumer(LoadTagHistoryCommandHandler handler) => _handler = handler;

    public Task Consume(ConsumeContext<LoadTagHistoryCommand> context)
        => _handler.Handle(context, context.Message.SearchEngineType.ToModel(), context.Message.LastProcessedTagHistoryId);
}
