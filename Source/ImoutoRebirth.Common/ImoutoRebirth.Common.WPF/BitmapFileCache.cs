using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ImoutoRebirth.Common.WPF;

public class BitmapFileCache
{
    private const int Capacity = 300;
    private readonly OrderedDictionary<FileVersion, CachedBitmap> _entries = new(Capacity);

    public BitmapSource GetOrLoad(string path, Func<BitmapSource> load)
        => GetOrLoad(path, Size.Empty, () => (load(), null)).Bitmap;

    public async Task<BitmapSource> GetOrLoadAsync(string path, Func<Task<BitmapSource>> load, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var key = GetFileVersion(path, Size.Empty);
        if (Find(key) is { } cached)
            return cached.Bitmap;

        var bitmap = await load().ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return Store(key, (bitmap, null)).Bitmap;
    }

    public (BitmapSource Bitmap, Size? OriginalSize) GetOrLoad(
        string path,
        Size viewPort,
        Func<(BitmapSource Bitmap, Size? OriginalSize)> load)
    {
        var key = GetFileVersion(path, viewPort);
        return Find(key) ?? Store(key, load());
    }

    private static FileVersion GetFileVersion(string path, Size viewPort)
    {
        var file = new FileInfo(path);
        return new FileVersion(file.FullName, file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, viewPort);
    }

    private (BitmapSource Bitmap, Size? OriginalSize)? Find(FileVersion key)
    {
        lock (_entries)
        {
            if (_entries.TryGetValue(key, out var cached) && cached.Bitmap.TryGetTarget(out var bitmap))
                return (bitmap, cached.OriginalSize);
        }

        return null;
    }

    private (BitmapSource Bitmap, Size? OriginalSize) Store(
        FileVersion key,
        (BitmapSource Bitmap, Size? OriginalSize) loaded)
    {
        if (!loaded.Bitmap.IsFrozen)
            loaded.Bitmap.Freeze();

        lock (_entries)
        {
            if (_entries.Count == Capacity && !_entries.ContainsKey(key))
                _entries.RemoveAt(0);

            _entries[key] = new CachedBitmap(new WeakReference<BitmapSource>(loaded.Bitmap), loaded.OriginalSize);
        }

        return loaded;
    }

    private readonly record struct FileVersion(
        string Path,
        long Length,
        DateTime LastWriteTimeUtc,
        DateTime CreationTimeUtc,
        Size ViewPort);

    private readonly record struct CachedBitmap(WeakReference<BitmapSource> Bitmap, Size? OriginalSize);
}
