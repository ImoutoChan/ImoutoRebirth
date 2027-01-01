using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Service.Consumers;
using ImoutoRebirth.Arachne.Service.SearchEngineHistory;
using ImoutoRebirth.Common.MassTransit;
using MassTransit;
using MassTransit.Transports;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Arachne.Host;

internal class AvailabilityCheckerBackgroundService : BackgroundService
{
    private readonly IEnumerable<IAvailabilityProvider> _availabilityProviders;
    private readonly IBusControl _busControl;
    private readonly SearchEngineAvailability _availability;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<AvailabilityCheckerBackgroundService> _logger;

    private readonly Dictionary<SearchEngineType, HostReceiveEndpointHandle> _endpointHandles = new();
    private readonly SemaphoreSlim _endpointGate = new(1, 1);

    private HostReceiveEndpointHandle? _tagHistoryEndpointHandler;
    private HostReceiveEndpointHandle? _danbooruTagHistoryEndpointHandler;
    private HostReceiveEndpointHandle? _notesHistoryEndpointHandler;
    private HostReceiveEndpointHandle? _renamedSourceEndpointHandler;

    public AvailabilityCheckerBackgroundService(
        IEnumerable<IAvailabilityProvider> availabilityProviders,
        IBusControl busControl,
        SearchEngineAvailability availability,
        ILogger<AvailabilityCheckerBackgroundService> logger,
        IServiceProvider serviceProvider)
    {
        _availabilityProviders = availabilityProviders;
        _busControl = busControl;
        _availability = availability;
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var ct = stoppingToken;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await CheckAvailability(ct);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "An exception occured in checking availability statuses");
            }

            await Task.Delay(15 * 1000, ct);
        }
    }

    private async Task CheckAvailability(CancellationToken ct)
    {
        await Task.WhenAll(_availabilityProviders.Select(provider => CheckProviderAsync(provider, ct)));

        var danbooruAvailable = _availability.IsAvailable(SearchEngineType.Danbooru);
        var historyAvailable = danbooruAvailable || _availability.IsAvailable(SearchEngineType.Yandere);
        _tagHistoryEndpointHandler = await SetEndpoint<LoadTagHistoryCommandConsumer>(
            _tagHistoryEndpointHandler,
            historyAvailable,
            ct);
        _danbooruTagHistoryEndpointHandler = await SetEndpoint<LoadDanbooruTagHistoryCommandConsumer>(
            _danbooruTagHistoryEndpointHandler,
            danbooruAvailable,
            ct);
        _notesHistoryEndpointHandler = await SetEndpoint<LoadNoteHistoryCommandConsumer>(
            _notesHistoryEndpointHandler,
            historyAvailable,
            ct);

        _renamedSourceEndpointHandler = await SetEndpoint<SchaleSearchMetadataCommandConsumer>(
            _renamedSourceEndpointHandler,
            _availability.IsAvailable(SearchEngineType.Koakuma),
            ct);
    }

    private async Task CheckProviderAsync(IAvailabilityProvider availabilityProvider, CancellationToken ct)
    {
        var booruType = availabilityProvider.ForType;
        var availabilityChecker = availabilityProvider.CreateAvailabilityChecker();
        var isAvailable = await availabilityChecker.IsAvailable(ct);
        _availability.Set(booruType, isAvailable);

        await _endpointGate.WaitAsync(ct);
        try
        {
            if (isAvailable)
            {
                StartEndpoint(booruType);
            }
            else
            {
                await StopEndpoint(booruType, ct);
            }
        }
        finally
        {
            _endpointGate.Release();
        }
    }

    private void StartEndpoint(SearchEngineType booruType)
    {
        if (_endpointHandles.TryGetValue(booruType, out var endpointHandle))
        {
            var isStarted = endpointHandle.ReceiveEndpoint is ReceiveEndpoint
            {
                CurrentState: ReceiveEndpoint.State.Ready
            };
                    
            if (!isStarted)
            {
                _logger.LogInformation(
                    "Receive endpoint for {BooruLoaderFabric} is starting",
                    booruType);
                endpointHandle.ReceiveEndpoint.Start();
            }
        }
        else
        {
            _logger.LogInformation("Receive endpoint for {BooruLoaderFabric} is creating", booruType);
            var handle = booruType switch
            {
                SearchEngineType.Yandere => _busControl.ConnectNewConsumer<YandereSearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.Danbooru => _busControl.ConnectNewConsumer<DanbooruSearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.Sankaku => _busControl.ConnectNewConsumer<SankakuSearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.Gelbooru => _busControl.ConnectNewConsumer<GelbooruSearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.Rule34 => _busControl.ConnectNewConsumer<Rule34SearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.ExHentai => _busControl.ConnectNewConsumer<ExHentaiSearchMetadataCommandConsumer>(_serviceProvider),
                SearchEngineType.Koakuma => _busControl.ConnectNewConsumer<KoakumaSearchMetadataCommandConsumer>(_serviceProvider),
                _ => throw new ArgumentOutOfRangeException()
            };
            _endpointHandles[booruType] = handle;
        }
    }

    private async Task StopEndpoint(SearchEngineType booruType, CancellationToken ct)
    {
        if (!_endpointHandles.TryGetValue(booruType, out var endpointHandle))
            return;

        var isStarted = endpointHandle.ReceiveEndpoint is ReceiveEndpoint
        {
            CurrentState: ReceiveEndpoint.State.Ready
        };

        if (isStarted)
        {
            _logger.LogInformation(
                "Receive endpoint for {BooruLoaderFabric} is stopping",
                booruType);
            await endpointHandle.ReceiveEndpoint.Stop(ct);
        }
    }

    private async Task<HostReceiveEndpointHandle?> SetEndpoint<TConsumer>(
        HostReceiveEndpointHandle? handle,
        bool isAvailable,
        CancellationToken ct)
        where TConsumer : class, IConsumer
    {
        if (handle == null)
            return isAvailable ? _busControl.ConnectNewConsumer<TConsumer>(_serviceProvider) : null;

        var isStarted = handle.ReceiveEndpoint is ReceiveEndpoint { CurrentState: ReceiveEndpoint.State.Ready };

        if (isAvailable && !isStarted)
            handle.ReceiveEndpoint.Start();

        if (!isAvailable && isStarted)
            await handle.ReceiveEndpoint.Stop(ct);

        return handle;
    }
}
