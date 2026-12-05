using System.Net.Sockets;
using ImoutoRebirth.Room.WebApi.Client;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Harpy.Services.SaveFavorites.Services.Room;

internal class RoomSavedChecker
{
    private const int MaxReadinessRetries = 3;
    private static readonly TimeSpan ReadinessRetryDelay = TimeSpan.FromSeconds(2);

    private readonly CollectionFilesClient _collectionFilesClient;
    private readonly ILogger<RoomSavedChecker> _logger;

    public RoomSavedChecker(CollectionFilesClient collectionFilesClient, ILogger<RoomSavedChecker> logger)
    {
        _collectionFilesClient = collectionFilesClient;
        _logger = logger;
    }

    public async Task<IReadOnlyCollection<Post>?> GetOnlyNewPosts(IReadOnlyCollection<Post> allPosts, CancellationToken ct)
    {
        var query = new CollectionFilesQuery(null, null, null, allPosts.Select(x => x.Md5).ToArray(), null, null);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var results = await _collectionFilesClient.SearchCollectionFilesAsync(query, ct);
                var existing = results.Select(x => x.Md5).ToHashSet();
                return allPosts.Where(x => !existing.Contains(x.Md5)).ToArray();
            }
            catch (HttpRequestException e) when (e.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
            {
                if (attempt == MaxReadinessRetries)
                {
                    _logger.LogWarning(e, "Room is unavailable. Checking favorite posts will resume on the next run");
                    return null;
                }

                await Task.Delay(ReadinessRetryDelay, ct);
            }
        }
    }
}
