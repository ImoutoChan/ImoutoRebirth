using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Common.WebP;
using ImoutoRebirth.Common.WPF;
using ImoutoRebirth.Navigator.Utils;

namespace ImoutoRebirth.Navigator.Model;

internal class ImageEntry
{
    public static readonly AsyncThreadQueue PreviewLoadingThreadQueue = new AsyncThreadQueue();
    private const ResizeType DefaultResizeType = ResizeType.FitToViewPort;
    private static readonly BitmapFileCache PreviewCache = new();
    private Size? _frameSize;
    private readonly string _path;
    private readonly FileInfo _imageFileInfo;
    private BitmapSource? _image;
    private Size _viewPort;
    private bool _isLoading = true; //TODO MAKE COMMON ENUM STATUS NOT FLAGS
    private bool _isLoaded;

    public ImageEntry(string path, Size viewPort = new Size())
    {
        var imageFileInfo = new FileInfo(path);

        _path = path;
        _imageFileInfo = imageFileInfo;
        _viewPort = viewPort;

        IsError = false;
    }
    
    public BitmapSource? Image
    {
        get
        {
            if (_image == null && !_isLoading)
            {
                //LoadAsync();
            }
            return _image;
        }
    }

    public bool IsError { get; private set; }

    public string? ErrorMessage { get; private set; }

    public Size? ImageSize => _frameSize;

    public Size ViewPort => _viewPort;

    public ImageFormat ImageFormat =>
        _imageFileInfo.Extension.ToLower() switch
        {
            ".jpeg" => ImageFormat.JPEG,
            ".jpg" => ImageFormat.JPG,
            ".gif" => ImageFormat.GIF,
            ".bmp" => ImageFormat.BMP,
            ".tiff" => ImageFormat.TIFF,
            ".png" => ImageFormat.PNG,
            ".webp" => ImageFormat.WEBP,
            _ => ImageFormat.JPG
        };

    public string Name => _imageFileInfo.Name;

    public string FullName => _imageFileInfo.FullName;

    public bool IsLoading => _isLoading;

    public void FreeMemory()
    {
        _image = null;

        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    public void UpdatePreview(Size viewPort = new Size())
    {
        if (viewPort == _viewPort)
        {
            return;
        }

        _viewPort = viewPort;
        IsError = false;
        _isLoaded = false;
        _image = null;

        OnImageChanged();
    }

    public void DoLoadAsync()
    {
        if (!_isLoaded) 
            LoadAsync();
    }

    private void LoadAsync()
    {
        _isLoading = true;
        OnImageChanged();

        PreviewLoadingThreadQueue.Add(Load);
    }

    private async Task Load()
    {
        try
        {
            if (_isLoaded)
            {
                return;
            }

            var viewPort = _viewPort;
            var preview = await Task.Run(() => PreviewCache.GetOrLoad(_path, viewPort, () => DecodePreview(viewPort)));
            if (viewPort != _viewPort)
                return;

            _image = preview.Bitmap;
            _frameSize = preview.OriginalSize ?? _frameSize;
            _isLoaded = true;
        }
        catch (Exception e)
        {
            IsError = true;
            ErrorMessage = e.Message;
        }
        finally
        {
            _isLoading = false;
            OnImageChanged();
        }
    }

    private (BitmapSource Bitmap, Size? OriginalSize) DecodePreview(Size viewPort)
    {
        Size? originalSize = null;

        Size GetPreviewSize(Size frameSize)
        {
            originalSize = frameSize;
            return ResizeImage(frameSize, viewPort, DefaultResizeType);
        }

        Func<Size, Size>? getPreviewSize = !viewPort.IsEmpty && viewPort.Width != 0 && viewPort.Height != 0
            ? GetPreviewSize
            : null;
        var bitmap = TolerantImageLoader.Load(_path, () => LoadBitmapImage(getPreviewSize), getPreviewSize);
        return (bitmap, originalSize);
    }

    private BitmapImage LoadBitmapImage(Func<Size, Size>? getPreviewSize)
    {
        if (ImageFormat is ImageFormat.WEBP)
        {
            var bytes = File.ReadAllBytes(_path);
            using var bitmap = new SimpleDecoder().DecodeFromBytes(bytes, bytes.Length);
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            stream.Position = 0;

            var previewSize = getPreviewSize?.Invoke(new Size(bitmap.Width, bitmap.Height)) ?? Size.Empty;
            return CreateBitmapImage(previewSize, stream);
        }

        using var input = File.OpenRead(_path);
        var resizedSize = Size.Empty;
        if (getPreviewSize is not null)
        {
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            resizedSize = getPreviewSize(new Size(frame.PixelWidth, frame.PixelHeight));
            input.Position = 0;
        }

        return CreateBitmapImage(resizedSize, input);
    }

    private static BitmapImage CreateBitmapImage(Size resizedSize, Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();

        if (!resizedSize.IsEmpty && resizedSize.Width != 0 && resizedSize.Height != 0)
        {
            image.DecodePixelWidth = Convert.ToInt32(resizedSize.Width);
            image.DecodePixelHeight = Convert.ToInt32(resizedSize.Height);
        }

        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;

        image.EndInit();
        image.Freeze();
        return image;
    }

    public event EventHandler? ImageChanged;

    private void OnImageChanged()
    {
        ImageChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Size ResizeImage(Size original, Size viewPort, ResizeType type)
    {
        return type switch
        {
            ResizeType.DownscaleToViewPort => DownscaleToViewPort(original, viewPort),
            ResizeType.DownscaleToViewPortWidth => DownscaleToViewPortWidth(original, viewPort),
            ResizeType.FitToViewPort => FitToViewPort(original, viewPort),
            ResizeType.FitToViewPortWidth => FitToViewPortWidth(original, viewPort),
            _ => original
        };
    }

    /// <summary>
    /// Calculate new image size. Only downscale to viewport with aspect saving.
    /// </summary>
    /// <param name="original">Image size.</param>
    /// <param name="viewPort">View port size.</param>
    /// <returns>Calculated size.</returns>
    private static Size DownscaleToViewPort(Size original, Size viewPort)
    {
        var result = new Size();

        if (original.Height <= viewPort.Height && original.Width <= viewPort.Width)
        {
            return original;
        }

        double hRatio = original.Height / viewPort.Height; // original.Height = hratio * viewPort.Height
        double wRatio = original.Width / viewPort.Width; // original.Width = wratio * viewPort.Width

        if (wRatio > hRatio)
        {
            result.Width = viewPort.Width;
            result.Height = original.Height / wRatio;
        }
        else
        {
            result.Height = viewPort.Height;
            result.Width = original.Width / hRatio;
        }

        return result;
    }

    /// <summary>
    /// Calculate new image size. Downscale or upscale to viewport with aspect saving.
    /// </summary>
    /// <param name="original">Image size.</param>
    /// <param name="viewPort">View port size.</param>
    /// <returns>Calculated size.</returns>
    private static Size FitToViewPort(Size original, Size viewPort)
    {
        var result = new Size();

        double hRatio = original.Height / viewPort.Height; // original.Height = hratio * viewPort.Height
        double wRatio = original.Width / viewPort.Width; // original.Width = wratio * viewPort.Width

        if (wRatio > hRatio)
        {
            result.Width = viewPort.Width;
            result.Height = original.Height / wRatio;
        }
        else
        {
            result.Height = viewPort.Height;
            result.Width = original.Width / hRatio;
        }

        return result;
    }

    private static Size FitToViewPortWidth(Size original, Size viewPort)
    {

        var result = new Size();

        double wRatio = original.Width / viewPort.Width; // original.Width = wratio * viewPort.Width

        //Recalculate if vertical scroll visible
        if (original.Height / wRatio > viewPort.Height)
        {
            viewPort.Width -= SystemParameters.VerticalScrollBarWidth;
            wRatio = original.Width / viewPort.Width;
        }

        result.Width = viewPort.Width;
        result.Height = original.Height / wRatio;

        return result;
    }

    private static Size DownscaleToViewPortWidth(Size original, Size viewPort)
    {
        var result = new Size();

        if (original.Width <= viewPort.Width)
        {
            return original;
        }

        double wRatio = original.Width / viewPort.Width; // original.Width = wratio * viewPort.Width

        //Recalculate if vertical scroll visible
        if (original.Height / wRatio > viewPort.Height)
        {
            viewPort.Width -= SystemParameters.VerticalScrollBarWidth;
            wRatio = original.Width / viewPort.Width;
        }

        result.Width = viewPort.Width;
        result.Height = original.Height / wRatio;
        return result;
    }
}

public enum ImageFormat
{
    JPEG,
    JPG,
    PNG,
    BMP,
    TIFF,
    GIF,
    WEBP
}

public enum VideoFormat
{
    WEBM,
    MP4,
    WMV,
    MOV,
    M2TS,
    MPG,
    MPEG,
    MKV,
    F4V,
    FLV,
    AVI
}

public enum PreviewableVideoFormat
{
    WEBM,
    MP4,
    WMV,
    MOV,
    M2TS,
    MPG,
    MPEG,
    MKV,
    F4V,
    FLV,
    AVI
}

public enum ResizeType
{
    FitToViewPort,
    DownscaleToViewPort,
    FitToViewPortWidth,
    DownscaleToViewPortWidth,
    NoResize,
    Default
}
