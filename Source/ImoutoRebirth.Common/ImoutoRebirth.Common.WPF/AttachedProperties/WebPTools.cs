using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Common.WebP;

namespace ImoutoRebirth.Common.WPF.AttachedProperties;

public static class WebPTools
{
    private static readonly BitmapFileCache ImageCache = new();

    public static readonly DependencyProperty ImagePathProperty = DependencyProperty.RegisterAttached(
        "ImagePath",
        typeof(string),
        typeof(WebPTools),
        new PropertyMetadata(null, OnWebPImagePathChanged));

    public static void SetImagePath(UIElement element, string value) => element.SetValue(ImagePathProperty, value);

    public static string GetImagePath(UIElement element) => (string)element.GetValue(ImagePathProperty);

    private static void OnWebPImagePathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Image image && e.NewValue is string path)
        {
            try
            {
                image.Source = ImageCache.GetOrLoad(
                    path,
                    () => TolerantImageLoader.Load(
                        path,
                        () => DecodeWebPImage(File.ReadAllBytes(path), CancellationToken.None)));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception.Message);
            }
        }
    }

    public static BitmapSource DecodeWebPImage(byte[] bytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var decoder = new SimpleDecoder();
        using var bitmap = decoder.DecodeFromBytes(bytes, bytes.Length);
        ct.ThrowIfCancellationRequested();

        using var memoryStream = new MemoryStream();
        bitmap.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Png);
        memoryStream.Seek(0, SeekOrigin.Begin);
        ct.ThrowIfCancellationRequested();

        var bitmapImage = new BitmapImage();
        bitmapImage.BeginInit();
        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
        bitmapImage.StreamSource = memoryStream;
        bitmapImage.EndInit();
        bitmapImage.Freeze();

        return bitmapImage;
    }
}
