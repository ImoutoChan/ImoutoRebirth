using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Room.WebApi.Client;

namespace ImoutoRebirth.Navigator.Services.Tags;

internal class FileService : IFileService
{
    private readonly FilesClient _filesClient;
    private readonly CollectionFilesClient _collectionFilesClient;
    private readonly IRoomCache _roomCache;

    public FileService(
        FilesClient filesClient,
        CollectionFilesClient collectionFilesClient,
        IRoomCache roomCache)
    {
        _filesClient = filesClient;
        _collectionFilesClient = collectionFilesClient;
        _roomCache = roomCache;
    }

    public async Task<(IReadOnlyCollection<File> Files, bool Continue)> SearchFilesV1(
        Guid? collectionId,
        IReadOnlyCollection<SearchTag> tags,
        int take,
        int skip,
        CancellationToken ct)
    {
        if (!tags.Any())
        {
            var filesOnly = await _collectionFilesClient
                .SearchCollectionFilesAsync(new(default, collectionId, take, default, default, skip), ct);

            var filesMapped = filesOnly.MapToModel();
            return (filesMapped, filesOnly.Any());
        }

        var roomFiles = await _collectionFilesClient
            .SearchCollectionFilesAsync(new(default, collectionId, take, default, default, skip), ct);

        var roomFilesIds = roomFiles.Select(x => x.Id).ToList();
        
        var lilinFilesThatSatisfyConditions = await _filesClient
            .FilterFilesAsync(
                new FilterFilesQuery(
                    roomFilesIds,
                    tags.MapToTagSearchEntries()),
                ct);

        var lilinFilesThatSatisfyConditionsHashSet = lilinFilesThatSatisfyConditions.ToHashSet();

        var satisfiedRoomFiles =
            roomFiles.Where(x => lilinFilesThatSatisfyConditionsHashSet.Contains(x.Id)).ToList();

        var files = satisfiedRoomFiles.MapToModel();

        return (files, roomFilesIds.Any());
    }
    
    public async Task<(IReadOnlyCollection<File> Files, bool Continue)> SearchFilesV2(
        Guid? collectionId,
        IReadOnlyCollection<SearchTag> tags,
        int take,
        int skip,
        CancellationToken ct)
    {
        if (!tags.Any())
        {
            var filesMapped = await _roomCache.GetFilesFromCollection(collectionId, skip, take, ct);
            return (filesMapped, filesMapped.Any());
        }

        var roomFilesIds = await _roomCache.GetIds(collectionId, skip, take, ct);
        
        var lilinFilesThatSatisfyConditions = await _filesClient
            .FilterFilesAsync(
                new FilterFilesQuery(
                    roomFilesIds,
                    tags.MapToTagSearchEntries()),
                ct);

        var files = await _roomCache.GetFilesByIds(lilinFilesThatSatisfyConditions, ct);

        return (files, roomFilesIds.Any());
    }
    
    public async Task<(IReadOnlyCollection<File> Files, bool Continue)> SearchFiles(
        Guid? collectionId,
        IReadOnlyCollection<SearchTag> tags,
        int take,
        int skip,
        CancellationToken ct)
    {
        var fastDevMode = Environment.GetEnvironmentVariable("IMOUTO_FAST_DEV_MODE") == "true";

        if (!tags.Any())
        {
            if (fastDevMode)
                take = 100;

            var filesMapped = await _roomCache.GetFilesFromCollection(collectionId, skip, take, ct);
            return (filesMapped, !fastDevMode && take != int.MaxValue && filesMapped.Count == take);
        }

        if (tags.All(x => x.SearchType == SearchType.Exclude))
        {
            var allRoomIds = await _roomCache.GetIds(collectionId, default, default, ct);
            var filteredLilinIds = await _filesClient
                .FilterFilesAsync(new (allRoomIds, tags.MapToTagSearchEntries()), ct);
            var filteredFiles = await _roomCache.GetFilesByIds(filteredLilinIds, ct);
            return (filteredFiles, filteredFiles.Any() && take != int.MaxValue);
        }
        
        // skip and take isn't supported
        var lilinIds = await _filesClient
            .SearchFilesFastAsync(
                new SearchFilesFastQuery(tags.MapToTagSearchEntries()),
                ct);
        var lilinIdsHashSet = lilinIds.ToHashSet();

        var roomIds = await _roomCache.GetIds(collectionId, default, default, ct);
        var files = await _roomCache.GetFilesByIds(roomIds.Where(x =>  lilinIdsHashSet.Contains(x)).ToList(), ct);

        return (files, files.Any() && take != int.MaxValue && !fastDevMode);
    }

    public async Task<int> CountFiles(
        Guid? collectionId,
        IReadOnlyCollection<SearchTag> tags,
        CancellationToken ct)
    {
        if (!tags.Any())
        {
            return await _collectionFilesClient.CountCollectionFilesAsync(
                new(default, collectionId, default, default, default, default),
                ct);
        }

        if (tags.All(x => x.SearchType == SearchType.Exclude))
        {
            var allRoomIds = await _roomCache.GetIds(collectionId, default, default, ct);
            return await _filesClient
                .CountFilterFilesAsync(new (allRoomIds, tags.MapToTagSearchEntries()), ct);
        }
        
        // skip and take isn't supported
        var lilinIds = await _filesClient
            .SearchFilesFastAsync(
                new SearchFilesFastQuery(tags.MapToTagSearchEntries()),
                ct);
        var lilinIdsHashSet = lilinIds.ToHashSet();

        var roomIds = await _roomCache.GetIds(collectionId, default, default, ct);

        return roomIds.Count(x => lilinIdsHashSet.Contains(x));
    }

    public async Task<FileMetadata> GetFileMetadata(Guid fileId)
    {
        var meta = await _collectionFilesClient.GetCollectionFileMetadataAsync(fileId);
        return new FileMetadata(fileId, meta.StoredMd5, meta.AddedOn);
    }

    public async Task<int> CountFiles1(
        Guid? collectionId,
        IReadOnlyCollection<SearchTag> tags,
        CancellationToken ct)
    {
        if (!tags.Any())
        {
            var result = await _collectionFilesClient
                .CountCollectionFilesAsync(new (default, collectionId, default, default, default, default), ct);

            return result;
        }

        return await _filesClient.CountSearchFilesFastAsync(
            new SearchFilesFastCountQuery(tags.MapToTagSearchEntries()),
            ct);
    }

    public async Task RemoveFile(Guid fileId)
    {
        await _collectionFilesClient.DeleteCollectionFileAsync(fileId);
        _roomCache.Clear();
    }

    public async Task<string> RenameFile(Guid fileId, string newName)
    {
        var newFullPath = await _collectionFilesClient.RenameCollectionFileAsync(fileId, newName);
        _roomCache.Clear();

        return newFullPath;
    }

    public async Task<(bool CanRename, string? WhyNot)> CanRenameFile(Guid fileId, string newName)
    {
        var result = await _collectionFilesClient.CanRenameCollectionFileAsync(fileId, newName);

        return (result.CanRename, result.ReasonWhyNot);
    }
}
