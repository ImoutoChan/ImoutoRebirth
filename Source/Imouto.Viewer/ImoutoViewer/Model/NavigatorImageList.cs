using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using ImoutoViewer.Extensions;

namespace ImoutoViewer.Model;

internal class NavigatorImageList : ILocalImageList
{
    private readonly string _selectedPath;
    private bool _sortRequested;
    private List<string> _paths;
    private int _index;

    public NavigatorImageList(LocalImage image)
    {
        _selectedPath = image.Path;
        _paths = [_selectedPath];
        CurrentImage = image;
        CurrentDirectory = new FileInfo(_selectedPath).Directory;
    }

    public LocalImage CurrentImage { get; private set; }

    public int ImagesCount => _paths.Count;

    public int? CurrentImageIndex => _index;

    public DirectoryInfo? CurrentDirectory { get; }

    public int DirectoriesCount => 1;

    public int? CurrentDirectoryIndex => 0;

    public bool IsEmpty => false;

    public bool IsDirectoryActive => false;

    public event EventHandler? CurrentImageChanged;

    public static async Task<List<string>?> ReadPlaylistAsync(Guid playlistId, CancellationToken ct)
    {
        try
        {
            using var playlistTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            playlistTimeout.CancelAfter(TimeSpan.FromSeconds(30));

            using var pipe = new NamedPipeClientStream(
                ".",
                $"ImoutoViewer-{playlistId:N}",
                PipeDirection.In,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            await pipe.ConnectAsync(playlistTimeout.Token);
            var paths = await JsonSerializer.DeserializeAsync<List<string>>(pipe, cancellationToken: playlistTimeout.Token);

            return paths != null && !paths.Any(string.IsNullOrWhiteSpace) ? paths : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or OperationCanceledException)
        {
            Debug.WriteLine(e);
            return null;
        }
    }

    public async Task LoadPlaylist(
        List<string>? received,
        Func<CancellationToken, Task<IReadOnlyCollection<string>>> search,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (received != null && TrySetPlaylist(received))
            return;

        var matches = await Task.Run(
            async () =>
            {
                var paths = await search(ct);
                return paths.Where(path => path.IsImage()).ToList();
            },
            ct);

        ct.ThrowIfCancellationRequested();

        if (!TrySetPlaylist(matches) && matches.Any())
        {
            matches.Insert(0, _selectedPath);
            TrySetPlaylist(matches);
        }
    }

    private bool TrySetPlaylist(List<string> paths)
    {
        var index = paths.FindIndex(p => string.Equals(p, _selectedPath, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return false;

        _paths = paths;
        _index = index;

        if (_sortRequested)
            ResortFiles();

        return true;
    }

    public void Next() => MoveTo((_index + 1) % ImagesCount);

    public void Previous() => MoveTo((_index + ImagesCount - 1) % ImagesCount);

    public void NextFolder() => MoveTo(0);

    public void PrevFolder() => MoveTo(ImagesCount - 1);

    private void MoveTo(int index)
    {
        if (_index == index)
            return;

        CurrentImage.FreeMemory();
        _index = index;
        CurrentImage = new LocalImage(_paths[index]);

        CurrentImageChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ResortFiles()
    {
        _sortRequested = true;
        _paths = LocalImageList.SortFiles(_paths, path => path).ToList();
        _index = _paths.FindIndex(p => string.Equals(p, CurrentImage.Path, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose() => CurrentImage.FreeMemory();
}
