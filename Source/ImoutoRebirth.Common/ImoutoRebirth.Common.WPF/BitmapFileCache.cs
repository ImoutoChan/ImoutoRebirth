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

    public (BitmapSource Bitmap, Size? OriginalSize) GetOrLoad(
        string path,
        Size viewPort,
        Func<(BitmapSource Bitmap, Size? OriginalSize)> load)
    {
        var file = new FileInfo(path);
        var key = new FileVersion(file.FullName, file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, viewPort);

        lock (_entries)
        {
            if (_entries.TryGetValue(key, out var cached) && cached.Bitmap.TryGetTarget(out var bitmap))
                return (bitmap, cached.OriginalSize);
        }

        var loaded = load();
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
