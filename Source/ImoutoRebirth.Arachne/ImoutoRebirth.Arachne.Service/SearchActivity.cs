using System.Collections.Concurrent;
using ImoutoRebirth.Arachne.Core.Models;

namespace ImoutoRebirth.Arachne.Service;

public class SearchActivity
{
    private readonly ConcurrentDictionary<SearchEngineType, int> _active = new();

    public bool IsParsing(SearchEngineType source) => _active.GetValueOrDefault(source) > 0;

    public async Task<SearchResult> Track(SearchEngineType source, Func<Task<SearchResult>> search)
    {
        _active.AddOrUpdate(source, 1, (_, count) => count + 1);

        try
        {
            return await search();
        }
        finally
        {
            _active.AddOrUpdate(source, 0, (_, count) => count - 1);
        }
    }
}
