using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImoutoRebirth.Common.WPF;
using ImoutoRebirth.Common.WPF.AttachedProperties;
using ImoutoRebirth.Navigator.Behaviors;
using ImoutoRebirth.Navigator.Model;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.UserControls;
using ImoutoRebirth.Navigator.ViewModel.ListEntries;
using Serilog;

namespace ImoutoRebirth.Navigator.ViewModel;

internal partial class FullScreenPreviewVM : ObservableObject, IDragable
{
    private static readonly BitmapFileCache PreviewCache = new();
    private static readonly SemaphoreSlim ImageDecoders = new(2);
    private readonly Func<INavigatorListEntry, Task<IReadOnlyCollection<DelayItem>?>> _ugoiraDelaysGetter;
    private readonly Func<INavigatorListEntry, Task<IReadOnlyCollection<FileNote>>> _notesGetter;
    private readonly Func<string, ListEntryType, CancellationToken, Task<BitmapSource>> _loadImage;
    private IList<INavigatorListEntry>? _list;
    private CancellationTokenSource? _entryLoad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Zoom))]
    private BitmapSource? _previewImage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PngPath))]
    [NotifyPropertyChangedFor(nameof(GifSourceUri))]
    [NotifyPropertyChangedFor(nameof(VideoPath))]
    [NotifyPropertyChangedFor(nameof(UgoiraPath))]
    public partial string? Path { get; set; }

    [ObservableProperty]
    public partial INavigatorListEntry? CurrentEntry { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PngPath))]
    [NotifyPropertyChangedFor(nameof(GifSourceUri))]
    [NotifyPropertyChangedFor(nameof(VideoPath))]
    [NotifyPropertyChangedFor(nameof(UgoiraPath))]
    public partial ListEntryType? Type { get; set; }

    [ObservableProperty]
    public partial IReadOnlyCollection<DelayItem>? UgoiraFrameDelays { get; set; }

    [ObservableProperty]
    private IReadOnlyCollection<FileNote> _fileNotes = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Zoom))]
    public partial Size ViewPortSize { get; set; }

    public FullScreenPreviewVM(
        Func<INavigatorListEntry, Task<IReadOnlyCollection<DelayItem>?>> ugoiraDelaysGetter,
        Func<INavigatorListEntry, Task<IReadOnlyCollection<FileNote>>> notesGetter,
        Func<string, ListEntryType, CancellationToken, Task<BitmapSource>>? loadImage = null)
    {
        _ugoiraDelaysGetter = ugoiraDelaysGetter;
        _notesGetter = notesGetter;
        _loadImage = loadImage ?? LoadImageAsync;
    }

    public string? PngPath => Type == ListEntryType.Png ? Path : null;

    public Uri? GifSourceUri => Type == ListEntryType.Gif && Uri.TryCreate(Path, UriKind.Absolute, out var uri)
        ? uri
        : null;

    public string? VideoPath => Type == ListEntryType.Video ? Path : null;
    public string? UgoiraPath => Type == ListEntryType.Ugoira ? Path : null;

    public double Zoom => ViewPortSize.Width / PreviewImage?.PixelWidth ?? 1;

    public object CreateDragData() => CurrentEntry?.CreateDragData() ?? new DataObject();

    public DragDropEffects AllowDragDropEffects => DragDropEffects.Copy;

    public async Task SetCurrentEntryAsync(INavigatorListEntry forEntry, IList<INavigatorListEntry> list)
    {
        _entryLoad?.Cancel();
        using var entryLoad = new CancellationTokenSource();
        _entryLoad = entryLoad;
        var ct = entryLoad.Token;

        try
        {
            var filePath = forEntry.Path;
            _list = list;
            CurrentEntry = forEntry;
            CurrentEntryNameChanged?.Invoke(this, System.IO.Path.GetFileName(filePath));
            PreviewImage = null;
            FileNotes = [];
            UgoiraFrameDelays = [];

            var type = forEntry.Type;
            string? path = filePath;
            if (type is ListEntryType.Image or ListEntryType.Png or ListEntryType.WebP)
            {
                SetPreviewSource(null, null);
                var preview = await Task.Run(() => LoadPreviewAsync(type, filePath, ct), ct);
                ct.ThrowIfCancellationRequested();
                (type, path, PreviewImage) = preview;
            }

            SetPreviewSource(type, path);
            if (forEntry is DodjiEntryVM archive)
                archive.Load();

            if (type == ListEntryType.Ugoira)
            {
                var delays = await _ugoiraDelaysGetter(forEntry).WaitAsync(ct);
                ct.ThrowIfCancellationRequested();
                UgoiraFrameDelays = delays;
            }

            var notes = await _notesGetter(forEntry).WaitAsync(ct);
            ct.ThrowIfCancellationRequested();
            FileNotes = notes.GroupBy(x => x.Source).MinBy(x => x.Key)?.ToList() ?? [];
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_entryLoad, entryLoad))
                _entryLoad = null;
        }
    }

    private void SetPreviewSource(ListEntryType? type, string? path)
    {
        if (Type != type)
        {
            Type = null;
            Path = path;
            Type = type;
        }
        else
        {
            Path = path;
        }
    }

    private async Task<(ListEntryType Type, string? Path, BitmapSource? Image)> LoadPreviewAsync(
        ListEntryType type,
        string path,
        CancellationToken ct)
    {
        try
        {
            if (type == ListEntryType.Png && !PngAnimation.IsAnimated(path, ct))
                type = ListEntryType.Image;

            var image = await _loadImage(path, type, ct).ConfigureAwait(false);
            return (type, path, image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException
            or ArgumentException or NotSupportedException or InvalidDataException or ExternalException or TypeLoadException)
        {
            ct.ThrowIfCancellationRequested();
            Log.Warning(e, "Unable to read fullscreen preview {Path}", path);
            return (type, null, null);
        }
    }

    private static Task<BitmapSource> LoadImageAsync(string path, ListEntryType type, CancellationToken ct)
        => PreviewCache.GetOrLoadAsync(
            path,
            async () =>
            {
                await ImageDecoders.WaitAsync(ct).ConfigureAwait(false);

                try
                {
                    var bytes = await System.IO.File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
                    return TolerantImageLoader.Load(
                        bytes,
                        () => type == ListEntryType.WebP ? WebPTools.DecodeWebPImage(bytes, ct) : DecodeImage(bytes),
                        ct);
                }
                finally
                {
                    ImageDecoders.Release();
                }
            },
            ct);

    private static BitmapImage DecodeImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task NextPreviewAsync(bool isNext)
    {
        var current = CurrentEntry;
        var list = _list;
        
        if (current == null || list == null)
            return;
        
        var currentIndex = list.IndexOf(current);
        var nextIndex = currentIndex + 1;
        var prevIndex = currentIndex - 1;
        var nextEntry = nextIndex < list.Count ? list[nextIndex] : list[0];
        var prevEntry = prevIndex >= 0 ? list[prevIndex] : list[^1];

        await SetCurrentEntryAsync(isNext ? nextEntry : prevEntry, list);
    }

    [RelayCommand]
    private void Close()
    {
        _entryLoad?.Cancel();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? CloseRequested;
    
    public event EventHandler<string>? CurrentEntryNameChanged;
}
