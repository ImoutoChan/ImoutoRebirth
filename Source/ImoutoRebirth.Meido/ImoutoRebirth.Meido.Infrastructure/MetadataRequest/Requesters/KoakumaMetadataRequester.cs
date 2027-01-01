using ImoutoRebirth.Arachne.MessageContracts;
using ImoutoRebirth.Meido.Domain;
using MassTransit;

namespace ImoutoRebirth.Meido.Infrastructure.MetadataRequest.Requesters;

internal class KoakumaMetadataRequester : IMetadataRequester
{
    private readonly IBus _bus;

    public KoakumaMetadataRequester(IBus bus) => _bus = bus;

    public MetadataSource Source => MetadataSource.Koakuma;

    public Task SendRequestCommand(Guid fileId, string md5, string fileName)
        => _bus.Send(new KoakumaSearchMetadataCommand(md5, fileId, fileName));
}
