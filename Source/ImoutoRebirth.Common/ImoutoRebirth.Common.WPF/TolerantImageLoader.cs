using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Size = System.Windows.Size;

namespace ImoutoRebirth.Common.WPF;

public static class TolerantImageLoader
{
    private static readonly DecoderOptions RecoveryOptions = new()
    {
        SkipMetadata = true,
        SegmentIntegrityHandling = SegmentIntegrityHandling.IgnoreImageData,
        MaxFrames = 1
    };

    public static BitmapSource Load(
        string path,
        Func<BitmapSource> load,
        Func<Size, Size>? getPreviewSize = null)
        => Load(load, () => Image.Load<Bgra32>(RecoveryOptions, path), getPreviewSize, CancellationToken.None);

    public static BitmapSource Load(ReadOnlyMemory<byte> bytes, Func<BitmapSource> load, CancellationToken ct)
        => Load(load, () => Image.Load<Bgra32>(RecoveryOptions, bytes.Span), null, ct);

    private static BitmapSource Load(
        Func<BitmapSource> load,
        Func<Image<Bgra32>> recover,
        Func<Size, Size>? getPreviewSize,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            return load();
        }
        catch (Exception e) when (IsDecodeError(e))
        {
            ct.ThrowIfCancellationRequested();
            var recovered = TryRecover(recover, getPreviewSize, ct);
            if (recovered is null)
                throw;

            return recovered;
        }
    }

    private static BitmapSource? TryRecover(
        Func<Image<Bgra32>> recover,
        Func<Size, Size>? getPreviewSize,
        CancellationToken ct)
    {
        try
        {
            using var image = recover();
            ct.ThrowIfCancellationRequested();
            var size = getPreviewSize?.Invoke(new Size(image.Width, image.Height));
            if (size is { IsEmpty: false } previewSize)
            {
                var width = Math.Max(1, (int)Math.Round(previewSize.Width));
                var height = Math.Max(1, (int)Math.Round(previewSize.Height));
                image.Mutate(context => context.Resize(width, height));
            }

            var stride = checked(image.Width * 4);
            var pixels = new byte[checked(stride * image.Height)];
            image.CopyPixelDataTo(pixels);

            var bitmap = BitmapSource.Create(
                image.Width,
                image.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                pixels,
                stride);
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception e) when (e is ImageFormatException or IOException or UnauthorizedAccessException || IsDecodeError(e))
        {
            return null;
        }
    }

    private static bool IsDecodeError(Exception error) => error is
        FormatException or InvalidDataException or ArgumentException or NotSupportedException or ExternalException
        or IOException and not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException);
}
