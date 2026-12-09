using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImoutoRebirth.Lilin.WebApi.Client;
using Serilog;

namespace ImoutoRebirth.Navigator.ViewModel.SettingsSlice;

internal partial class TagSourcesVM : ObservableObject
{
    private readonly TagSourcesClient _client;

    public TagSourcesVM(TagSourcesClient client) => _client = client;

    [ObservableProperty]
    public partial IReadOnlyCollection<TagSource> Sources { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(CanEdit), nameof(IsCustomSource), nameof(ArchiveActionLabel))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ChangeArchiveCommand))]
    public partial TagSource? SelectedSource { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(RefreshCommand), nameof(SaveCommand), nameof(ChangeArchiveCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool IsIdle => !IsBusy;

    public bool ShowEditor => SelectedSource is not { IsBuiltIn: true };

    public bool CanEdit => IsIdle && ShowEditor;

    public bool IsCustomSource => SelectedSource is { IsBuiltIn: false };

    public string ArchiveActionLabel => SelectedSource is { IsArchived: true } ? "Restore" : "Archive";

    public event EventHandler? SourcesChanged;

    partial void OnSelectedSourceChanged(TagSource? value) => EditSource(value);

    [RelayCommand]
    private Task FlyoutOpenChangedAsync(bool isOpen)
        => isOpen && !IsBusy ? RefreshAsync() : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Create()
    {
        if (SelectedSource is null)
        {
            EditSource(null);
            return;
        }

        SelectedSource = null;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RefreshAsync()
    {
        IsBusy = true;
        Error = null;

        try
        {
            await LoadSources();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync()
    {
        if (!CanSave())
            return Task.CompletedTask;

        var name = Name.Trim();
        if (Sources.Any(x => x.Id != SelectedSource?.Id && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Error = "A tag source with this name already exists.";
            return Task.CompletedTask;
        }

        return SelectedSource is { } source
            ? SaveChanges(() => UpdateSource(source, name, source.IsArchived))
            : SaveChanges(() => _client.CreateTagSourceAsync(new CreateTagSourceCommand(name)));
    }

    [RelayCommand(CanExecute = nameof(CanChangeArchive))]
    private Task ChangeArchiveAsync()
    {
        if (!IsIdle || SelectedSource is not { IsBuiltIn: false } source)
            return Task.CompletedTask;

        var draftName = Name != source.Name ? Name : null;
        return SaveChanges(() => UpdateSource(source, source.Name, !source.IsArchived), draftName);
    }

    private async Task<TagSource> UpdateSource(TagSource source, string name, bool isArchived)
    {
        await _client.UpdateTagSourceAsync(source.Id, new UpdateTagSourceRequest(isArchived, name));
        return new TagSource(source.Id, isArchived, source.IsBuiltIn, name);
    }

    private async Task SaveChanges(Func<Task<TagSource>> save, string? draftName = null)
    {
        IsBusy = true;
        Error = null;

        try
        {
            var saved = await save();
            Sources = Sources.Any(x => x.Id == saved.Id)
                ? Sources.Select(x => x.Id == saved.Id ? saved : x).ToArray()
                : [.. Sources, saved];
            SelectedSource = saved;
            SourcesChanged?.Invoke(this, EventArgs.Empty);
            await LoadSources();

            if (draftName is not null && SelectedSource?.Id == saved.Id)
                Name = draftName;
        }
        catch (Exception ex)
        {
            Error = "Couldn't save the tag source.";
            Log.Error(ex, "Couldn't save tag source {TagSourceName}", Name);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSave()
        => CanEdit && !string.IsNullOrWhiteSpace(Name);

    private bool CanChangeArchive() => IsIdle && IsCustomSource;

    private void EditSource(TagSource? source)
    {
        Name = source?.Name ?? string.Empty;
        Error = null;
    }

    private async Task LoadSources()
    {
        try
        {
            var sourceId = SelectedSource?.Id;
            Sources = await _client.GetTagSourcesAsync();
            SelectedSource = Sources.FirstOrDefault(x => x.Id == sourceId);
        }
        catch (Exception ex)
        {
            Error = "Couldn't load tag sources.";
            Log.Error(ex, "Couldn't load tag sources");
        }
    }
}
