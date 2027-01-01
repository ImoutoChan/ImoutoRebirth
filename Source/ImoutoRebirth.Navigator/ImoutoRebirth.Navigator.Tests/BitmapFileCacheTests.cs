using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Common.WPF;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class BitmapFileCacheTests
{
    [Fact]
    public void GetOrLoad_ReusesFrameAndOriginalSizeForSameViewport()
    {
        // arrange
        var path = Path.GetTempFileName();
        try
        {
            var cache = new BitmapFileCache();
            var viewPort = new Size(8, 8);
            var originalSize = new Size(16, 12);

            // act
            var first = cache.GetOrLoad(path, viewPort, () => (CreateBitmap(), originalSize));
            var repeated = cache.GetOrLoad(path, viewPort, () => throw new InvalidOperationException());
            var resized = cache.GetOrLoad(path, new Size(12, 12), () => (CreateBitmap(), originalSize));

            // assert
            Assert.Same(first.Bitmap, repeated.Bitmap);
            Assert.Equal(originalSize, repeated.OriginalSize);
            Assert.True(repeated.Bitmap.IsFrozen);
            Assert.NotSame(first.Bitmap, resized.Bitmap);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void GetOrLoad_RefreshesFrameWhenFileChanges()
    {
        // arrange
        var path = Path.GetTempFileName();
        try
        {
            var cache = new BitmapFileCache();
            var first = cache.GetOrLoad(path, CreateBitmap);
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));

            // act
            var updated = cache.GetOrLoad(path, CreateBitmap);

            // assert
            Assert.NotSame(first, updated);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static BitmapSource CreateBitmap()
        => BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
}
