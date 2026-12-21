using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImoutoRebirth.Common;
using ImoutoRebirth.Navigator.Model;
using ImoutoRebirth.Navigator.Services;
using ImoutoRebirth.Navigator.Services.ImoutoViewer;
using ImoutoRebirth.Navigator.Services.Tags;
using ImoutoRebirth.Navigator.Slices.CreateCollectionWizard;
using ImoutoRebirth.Navigator.Slices.QuickTagging;
using ImoutoRebirth.Navigator.UserControls;
using ImoutoRebirth.Navigator.Utils;
using ImoutoRebirth.Navigator.ViewModel.ListEntries;
using ImoutoRebirth.Navigator.ViewModel.SettingsSlice;
using MahApps.Metro.Controls.Dialogs;
using Serilog;
using System.Collections;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using ImoutoRebirth.Common.WPF;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Room.WebApi.Client;
using ObservableCollections;
using File = System.IO.File;
using ImoutoRebirth.Navigator.Slices.IntegrityReport.ViewModels;

namespace ImoutoRebirth.Navigator.ViewModel;

internal partial class MainWindowVM : ObservableObject
{
    private const string DefaultTitle = "Imouto Navigator";

    private readonly IFileService _fileService;
    private readonly IFileTagService _fileTagService;
    private readonly IFileNoteService _fileNoteService;
    private readonly IFileLoadingService _fileLoadingService;
    private readonly CollectionFilesClient _collectionFilesClient;
    private readonly GalleryRatingLoader _ratingLoader = new(ServiceLocator.GetService<FilesClient>());
    private readonly IImoutoViewerService _imoutoViewerService;
    private readonly DispatcherTimer _appendNewContentTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _gifScrollIdleTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(200)
    };

    private IReadOnlyCollection<ImageEntryVM> _visibleGifPreviews = [];
    private int _previewSize = 256;
    private bool _reverseSearchResults;

    [ObservableProperty]
    public partial bool ShowTags { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowQuickTagging { get; set; } = false;

    [ObservableProperty]
    private int _volume = 100;

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial FullScreenPreviewVM? FullScreenPreviewVM { get; set; }

    [ObservableProperty]
    public partial QuickTaggingVM? QuickTagging { get; set; }

    [ObservableProperty]
    public partial int TotalCount { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial string? StatusToolTip { get; set; }

    public MainWindowVM()
    {
        _gifScrollIdleTimer.Tick += OnGifScrollIdle;

        _fileLoadingService = ServiceLocator.GetService<IFileLoadingService>();
        _fileService = ServiceLocator.GetService<IFileService>();
        _fileTagService = ServiceLocator.GetService<IFileTagService>();
        _fileNoteService = ServiceLocator.GetService<IFileNoteService>();
        _collectionFilesClient = ServiceLocator.GetService<CollectionFilesClient>();
        _imoutoViewerService = ServiceLocator.GetService<IImoutoViewerService>();

        NavigatorListInternal = new();
        NavigatorListInternal.CollectionChanged
            += (in _) => T.Debounce(100, () => OnPropertyChanged(nameof(LoadedCount)));

        _appendNewContentTimer.Tick += (_, _) => { /*LoadNew();*/ };
        Title = DefaultTitle;

        TagSearchVM = new TagSearchVM();
        CurrentFileTagsVM = new CurrentFileTagsVM();
        TagSources.SourcesChanged += (_, _) => CurrentFileTagsVM.ReloadCurrentTags()
            .OnException(ex => Log.Error(ex, "Couldn't reload tag sources for the selected file"));
        TagsEdit = new TagsEditVM(this);
        QuickTagging = new QuickTaggingVM(this);
        TagsMerge = new TagsMergeVM();
        
        TagSearchVM.SelectedTagsUpdated += TagSearchVM_SelectedTagsUpdated;
        TagSearchVM.SelectedCollectionChanged += TagSearchVMOnSelectedCollectionChanged;

        Settings.ShowPreviewOnSelectChanged += Settings_ShowPreviewOnSelectChanged;

        var messenger = ServiceLocator.GetService<IMessenger>();
        messenger.Register<QuickTaggingCloseRequest>(this, (_, _) => ShowQuickTagging = false);
        messenger.Register<OpenCreateCollectionWizardRequest>(this, (_, _) => OpenCreateCollectionWizard());
        messenger.Register<RefreshCollectionsRequest>(this, (_, _) => InitializeAsync().LogAndSuppressExceptions());
    }

    private MainWindow View => field ??= new MainWindow();

    public void ShowWindow()
    {
        View.SelectedItemsChanged += OnViewOnSelectedItemsChanged;
        View.Loaded += (_, _) => ZoomToRowElements(6);
        View.DataContext = this;
        View.Show();
    }

    private async Task InitializeAsync()
    {
        var topTagsUpdateTask = TagsEdit.UpdateUsersTopTags();
        await CollectionManager.ReloadCollectionsAsync();
        TagSearchVM.AddCollections(CollectionManager.Collections);
        await topTagsUpdateTask;
    }

    private void OnViewOnSelectedItemsChanged(object? sender, EventArgs args)
    {
        OnPropertyChanged(nameof(SelectedEntries));

        var selected = SelectedItem;
        CurrentFileTagsVM.UpdateCurrentTags(selected?.DbId)
            .OnException(ex =>
            {
                App.MainWindowVM?.SetStatusError("Error while updating current tags", ex.Message);
                Log.Error(ex, "Error while updating current tags for {SelectedItemDbId}", selected?.DbId);
            });
        FileInfoVM.UpdateCurrentInfo(selected, selected == null ? -1 : NavigatorListInternal.IndexOf(selected));
    }

    public Size SlotSize => new(_previewSize + 30, _previewSize + 30);

    private Size PreviewSize => new(_previewSize, _previewSize);

    public ObservableList<INavigatorListEntry> NavigatorListInternal { get; }

    [ObservableProperty]
    public partial NotifyCollectionChangedSynchronizedViewList<INavigatorListEntry>? NavigatorListView { get; private set; }

    public TagSearchVM TagSearchVM { get; set; }

    public CurrentFileTagsVM CurrentFileTagsVM { get; set; }

    public CollectionManagerVm CollectionManager { get; } = new();

    public SettingsVM Settings { get; } = new();

    public TagSourcesVM TagSources { get; } = new(ServiceLocator.GetService<TagSourcesClient>());

    public IntegrityReportsVM IntegrityReports { get; } = new();

    public TagsEditVM TagsEdit { get; set; }

    public TagsMergeVM TagsMerge { get; set; }

    public int LoadedCount => NavigatorListInternal.Count;

    public bool ShowPreview => Settings.ShowPreviewOnSelect;

    public IEnumerable<INavigatorListEntry> SelectedEntries => View.SelectedEntries;

    public IList SelectedItems => View.SelectedItems;

    public FileInfoVM FileInfoVM { get; } = new();

    public INavigatorListEntry? SelectedItem => View.MediaListBox.SelectedItem as INavigatorListEntry;

    [RelayCommand]
    private void RevertSelectedItems() => View.RevertSelectedItems();

    [RelayCommand]
    private void ToggleShowTags() => ShowTags = !ShowTags;

    [RelayCommand]
    private void ZoomToRowElements(object? x)
    {
        if (x is not string param) 
            return;

        var toElements = int.Parse(param);
        var boxSize = View.ViewPortWidth / toElements;
        _previewSize = (int)(boxSize - 30);

        UpdatePreviews();
    }

    [RelayCommand]
    private void ZoomOut()
    {
        if (_previewSize < 64)
        {
            return;
        }

        _previewSize = Convert.ToInt32(Math.Floor(_previewSize * 0.9));
        UpdatePreviews();
    }

    [RelayCommand]
    private void ZoomIn()
    {
        _previewSize = Convert.ToInt32(Math.Floor(_previewSize * 1.1));
        UpdatePreviews();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenFile(INavigatorListEntry? navigatorListEntry)
    {
        switch (navigatorListEntry)
        {
            case ImageEntryVM image:
                await _imoutoViewerService.OpenFile(
                    image.Path,
                    TagSearchVM.SelectedCollection.Value,
                    TagSearchVM.SelectedBindedTags.Select(x => x.Model),
                    NavigatorListInternal.OfType<ImageEntryVM>().Select(x => x.Path),
                    _reverseSearchResults);
                break;
            case VideoEntryVM video:
            {
                video.Pause();

                var mpcHcExe = new FileInfo(@"C:\Program Files\MPC-HC\mpc-hc64.exe");
                if (mpcHcExe.Exists)
                {
                    var videos = NavigatorListInternal
                        .Where(x => x.Type == ListEntryType.Video)
                        .Select(x => x.Path)
                        .ToList();

                    var pathToPlaylist = CreatePlayList(videos, video.Path);

                    new Process
                    {
                        StartInfo = new ProcessStartInfo(mpcHcExe.FullName, @$"""{pathToPlaylist}"" /play /new")
                    }.Start();
                }
                else
                {
                    var process = new Process
                    {
                        StartInfo = new ProcessStartInfo(video.Path) { UseShellExecute = true }
                    };

                    process.Start();
                }
                break;
            }
            default:
            {
                Log.Warning("Unknown format {Type}", navigatorListEntry?.GetType().FullName);

                if (navigatorListEntry?.Path == null)
                    return;

                var process = new Process
                {
                    StartInfo = new ProcessStartInfo(navigatorListEntry.Path) { UseShellExecute = true }
                };

                process.Start();
            }
                break;
        }
    }
    
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenFullScreenPreviewAsync(INavigatorListEntry? navigatorListEntry)
    {
        if (navigatorListEntry == null)
            return;

        if (navigatorListEntry is VideoEntryVM video)
            video.Pause();
        
        var vm = new FullScreenPreviewVM(
            async entry => UgoiraFrameData.GetDelays(await _fileTagService.GetFileTags(entry.DbId!.Value)),
            entry => _fileNoteService.GetFileNotes(entry.DbId!.Value));

        vm.CurrentEntryNameChanged += OnCurrentEntryNameChanged;
        vm.CloseRequested += OnFullScreenPreviewVMCloseRequested;

        FullScreenPreviewVM = vm;
        await vm.SetCurrentEntryAsync(navigatorListEntry, NavigatorListInternal);
    }

    private void OpenCreateCollectionWizard()
    {
        var window = new CreateCollectionWizardWindow();
        var vm = new WizardRootVM(window);

        window.DataContext = vm;
        window.Show();
    }

    private void OnCurrentEntryNameChanged(object? _, string value) => Title = value;

    private void OnFullScreenPreviewVMCloseRequested(object? o, EventArgs eventArgs)
    {
        var vm = FullScreenPreviewVM;
        
        if (vm == null)
            return;
        
        vm.CloseRequested -= OnFullScreenPreviewVMCloseRequested;
        vm.CurrentEntryNameChanged -= OnCurrentEntryNameChanged;
        FullScreenPreviewVM = null;
        Title = DefaultTitle;
    }

    private static string CreatePlayList(IList<string> videos, string videoPath)
    {
        var startIndex = videos.IndexOf(videoPath);

        var playlist = new StringBuilder();
        playlist.AppendLine("MPCPLAYLIST");
        for (int i = 0; i < videos.Count; i++)
        {
            var currentVideoIndex = (i + startIndex) % videos.Count;
            var currentVideoPath = videos[currentVideoIndex];
            playlist.AppendLine($"{i + 1},type,0");
            playlist.AppendLine($"{i + 1},filename,{currentVideoPath}");
        }

        playlist.AppendLine();

        var tempPath = Path.GetTempFileName() + ".mpcpl";
        File.WriteAllText(tempPath, playlist.ToString());
        return tempPath;
    }

    [RelayCommand]
    private async Task Shuffle()
    {
        var shuffled = await Task.Run(() =>
        {
            var copy = NavigatorListInternal.ToList();
            return copy.Shuffle().Index().ToDictionary(x => x.Item, x => x.Index);
        });

        lock (NavigatorListInternal)
        {
            NavigatorListInternal.Sort(
                Comparer<INavigatorListEntry>.Create((x, y) => shuffled[x].CompareTo(shuffled[y])));
        }
        LoadPreviews();
    }

    [RelayCommand]
    private void Reverse()
    {
        NavigatorListInternal.Reverse();
        _reverseSearchResults = !_reverseSearchResults;
        LoadPreviews();
    }

    public void SetStatusError(string error, string message)
    {
        Status = error;
        StatusToolTip = message;
    }

    [RelayCommand]
    private async Task Refresh()
    {
        try
        {
            var tagsToSearch = TagSearchVM.SelectedBindedTags.Select(x => x.Model).ToList();
            var bulkFactor = int.MaxValue;
            var orderMode = ImoutoRebirth.Navigator.Settings.Default.OrderMode.ParseEnumOrDefault<OrderMode>();
            
            var loadingTiming = new Stopwatch();
            loadingTiming.Start();
            await _fileLoadingService.LoadFiles(
                bulkFactor,
                _previewSize,
                TagSearchVM.SelectedCollection.Value,
                tagsToSearch,
                x => TotalCount = x,
                (x, ct) =>
                {
                    var entries = orderMode switch
                    {
                        OrderMode.OldFirst => x,
                        OrderMode.Shuffle => x.Shuffle(),
                        OrderMode.NewFirst => x.Reverse(),
                        _ => throw new ArgumentOutOfRangeException()
                    };

                    _reverseSearchResults = orderMode == OrderMode.NewFirst;
                    NavigatorListInternal.AddRange(entries);
                    NavigatorListView ??= NavigatorListInternal.ToNotifyCollectionChanged(
                        SynchronizationContextCollectionEventDispatcher.Current);

                    IsLoading = false;
                    LoadPreviews();
                },
                () =>
                {
                    TotalCount = 0;
                    NavigatorListInternal.Clear();
                    IsLoading = false;
                },
                () =>
                {
                    _appendNewContentTimer.Stop();
                    IsLoading = true;
                    NavigatorListInternal.Clear();

                },
                () =>
                {
                    IsLoading = false;
                    _appendNewContentTimer.Start();
                });
            loadingTiming.Stop();
            Log.Information("Loading time: {Time}", loadingTiming.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            IsLoading = false;
            Log.Error(ex, "Can't load images from collection");
            SetStatusError("Can't load images from collection", ex.Message);
        }
    }

    private void UpdatePreviews()
    {
        OnPropertyChanged(nameof(SlotSize));

        //Performance ?
        lock (NavigatorListInternal)
        {
            foreach (var imageEntry in NavigatorListInternal)
            {
                imageEntry.UpdatePreview(PreviewSize);
            }
        }

        LoadPreviews();
    }

    public void OnGalleryScrolled()
    {
        if (!_gifScrollIdleTimer.IsEnabled)
        {
            foreach (var item in _visibleGifPreviews)
                item.IsGifPlaybackSuspended = true;
        }

        _gifScrollIdleTimer.Stop();
        _gifScrollIdleTimer.Start();
    }

    private void OnGifScrollIdle(object? sender, EventArgs e)
    {
        _gifScrollIdleTimer.Stop();
        UpdateVisibleGifPreviews(View.VisibleItems);
    }

    private void UpdateVisibleGifPreviews(IReadOnlyCollection<INavigatorListEntry> visibleItems)
    {
        var visibleGifs = visibleItems.OfType<ImageEntryVM>()
            .Where(item => item.Type == ListEntryType.Gif)
            .ToHashSet();

        foreach (var item in _visibleGifPreviews)
        {
            if (!visibleGifs.Contains(item))
            {
                item.SetGifPreviewVisible(false);
                item.IsGifPlaybackSuspended = false;
            }
        }

        foreach (var item in visibleGifs)
        {
            item.IsGifPlaybackSuspended = false;
            item.SetGifPreviewVisible(true);
        }

        _visibleGifPreviews = visibleGifs;
    }

    [RelayCommand]
    private void LoadPreviews()
    {
        _ratingLoader.Cancel();
        ImageEntry.PreviewLoadingThreadQueue.ClearQueue();
        T.Debounce(
            100,
            () =>
            {
                if (FullScreenPreviewVM?.CurrentEntry is DodjiEntryVM currentArchive)
                    currentArchive.Load();

                var visible = View.VisibleItems;

                if (!_gifScrollIdleTimer.IsEnabled)
                    UpdateVisibleGifPreviews(visible);

                _ratingLoader.LoadAsync(visible).LogAndSuppressExceptions();
                foreach (var listEntry in visible)
                {
                    listEntry.Load();
                }
            });
    }

    [RelayCommand]
    private async Task RemoveImage(INavigatorListEntry? selectedItem)
    {
        var dbId = selectedItem?.DbId;

        if (dbId == null)
            return;

        var mySettings = new MetroDialogSettings
        {
            AffirmativeButtonText = "Yes",
            NegativeButtonText = "No",
            ColorScheme = MetroDialogColorScheme.Accented,
            AnimateShow = false,
            AnimateHide = false
        };
        var result = await View.ShowMessageDialog(
            "Remove Element",
            "Are you sure you want to remove this item from collection?",
            MessageDialogStyle.AffirmativeAndNegative,
            mySettings);

        if (result != MessageDialogResult.Affirmative)
            return;

        try
        {
            await _fileService.RemoveFile(dbId.Value);
        }
        catch (Exception e)
        {
            SetStatusError(e.Message, "Unable to delete");
            await View.ShowMessageDialog(
                "Remove Element",
                "Unable to remove",
                MessageDialogStyle.Affirmative,
                new MetroDialogSettings());
            return;
        }

        NavigatorListInternal.Remove(selectedItem!);
        Status = "File successfully removed";
        LoadPreviews();
    }

    private static bool CanEditAlternativeMd5s(INavigatorListEntry? entry) => entry?.DbId.HasValue == true;

    [RelayCommand(CanExecute = nameof(CanEditAlternativeMd5s))]
    private async Task EditAlternativeMd5s(INavigatorListEntry? entry)
    {
        if (entry?.DbId is not { } id)
            return;

        var editor = new AlternativeMd5sVM(
            _collectionFilesClient,
            id,
            Path.GetFileName(entry.Path),
            View.CloseAlternativeMd5s);

        View.OpenAlternativeMd5s(editor);
        await editor.Load();
    }

    [RelayCommand]
    private async Task RenameFile(INavigatorListEntry? selectedItem)
    {
        var dbId = selectedItem?.DbId;

        if (dbId == null)
            return;

        var mySettings = new MetroDialogSettings
        {
            AffirmativeButtonText = "OK",
            NegativeButtonText = "Cancel",
            DefaultText = Path.GetFileName(selectedItem?.Path),
            ColorScheme = MetroDialogColorScheme.Accented,
            AnimateShow = false,
            AnimateHide = false,
        };

        var result = await View.ShowInputAsync(
            title: "Renaming File",
            message: "Enter new file name:",
            settings: mySettings);

        if (string.IsNullOrWhiteSpace(result))
            return;

        var canRename = await _fileService.CanRenameFile(dbId.Value, result);
        if (!canRename.CanRename)
        {
            await View.ShowMessageDialog(
                "Renaming File",
                "Can't rename file: " + canRename.WhyNot,
                MessageDialogStyle.Affirmative,
                new());
            return;
        }

        try
        {
            var newFullName = await _fileService.RenameFile(dbId.Value, result);

            var factory = new EntryVMFactory(Settings.PathOverrides);
            var newEntry = factory.CreateListEntry(
                newFullName,
                new(_previewSize, _previewSize),
                dbId);

            if (newEntry == null)
            {
                Log.Warning("Unable to load new entry after renaming for {DbId}", dbId.Value);
                return;
            }

            var index = NavigatorListInternal.IndexOf(selectedItem!);
            NavigatorListInternal.RemoveAt(index);
            NavigatorListInternal.Insert(index, newEntry);

            Status = "File successfully renamed";
            LoadPreviews();
        }
        catch (Exception e)
        {
            Log.Error(e, "Unable to rename file {DbId}", dbId.Value);
            SetStatusError(e.Message, "Unable to rename file");
            await View.ShowMessageDialog(
                "Renaming File",
                "Unable to rename:" + e.Message,
                MessageDialogStyle.Affirmative,
                new());
            return;
        }
    }

    [RelayCommand]
    private async Task SetAsWallpaper(INavigatorListEntry? entry)
    {
        var path = entry?.Path;
        if (path == null)
            return;

        if (entry is not { Type: ListEntryType.Image or ListEntryType.Png }) 
            return;
        
        WindowsDesktopService.SetWallpaper(path);

        Status = "Wallpaper set";

        if (entry.DbId.HasValue)
            await _fileTagService.SetWasWallpaper(entry.DbId.Value);
    }

    [RelayCommand]
    private void ShowInExplorer(INavigatorListEntry? selectedItem)
    {
        var path = selectedItem?.Path;
        if (path == null)
            return;

        var file = new FileInfo(path);
        
        Process.Start(
             "explorer.exe" , 
            $"""
             /select,"{file.FullName}"
             """);
        Status = "Wallpaper set";
    }

    [RelayCommand]
    private void Copy()
    {
        var lastItems = SelectedEntries.Select(x => x.Path).ToArray();
        if (!lastItems.Any())
        {
            return;
        }

        var fileCollection = new StringCollection();
        fileCollection.AddRange(lastItems);
        Clipboard.SetFileDropList(fileCollection);
    }

    [RelayCommand]
    private void CopyAsPath(INavigatorListEntry? entry)
    {
        if (entry == null)
            return;

        var selected = SelectedEntries.ToList();
        var paths = selected.Contains(entry) && selected.Count > 1
            ? selected.Select(x => x.Path)
            : [entry.Path];

        var quotedPaths = paths.Select(x => $"\"{x}\"");
        Clipboard.SetText(string.Join(Environment.NewLine, quotedPaths));
        Status = "Path copied to clipboard";
    }

    [RelayCommand]
    private void ToggleQuickTagging() => ShowQuickTagging = !ShowQuickTagging;

    public async Task InitializeContextAsync()
    {
        TagSearchVM.SelectedCollectionChanged -= TagSearchVMOnSelectedCollectionChanged;
        try
        {
            await InitializeAsync();
        }
        finally
        {
            TagSearchVM.SelectedCollectionChanged += TagSearchVMOnSelectedCollectionChanged;
        }
    }

    private async void TagSearchVM_SelectedTagsUpdated(object? sender, EventArgs e) => await Refresh();

    private async void TagSearchVMOnSelectedCollectionChanged(object? sender, EventArgs eventArgs) => await Refresh();

    private void Settings_ShowPreviewOnSelectChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(ShowPreview));
}
