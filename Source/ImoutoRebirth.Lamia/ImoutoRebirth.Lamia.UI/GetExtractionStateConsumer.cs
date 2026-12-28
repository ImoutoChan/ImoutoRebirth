using ImoutoRebirth.Lamia.Application.Services;
using ImoutoRebirth.Lamia.MessageContracts;
using MassTransit;

namespace ImoutoRebirth.Lamia.UI;

public class GetExtractionStateConsumer : IConsumer<GetExtractionState>
{
    private readonly ExtractionActivity _activity;

    public GetExtractionStateConsumer(ExtractionActivity activity) => _activity = activity;

    public Task Consume(ConsumeContext<GetExtractionState> context)
        => context.RespondAsync(new ExtractionState(_activity.IsParsing));
}

public class GetExtractionStateConsumerDefinition : ConsumerDefinition<GetExtractionStateConsumer>
{
    public GetExtractionStateConsumerDefinition() => Endpoint(x => x.Temporary = true);
}
