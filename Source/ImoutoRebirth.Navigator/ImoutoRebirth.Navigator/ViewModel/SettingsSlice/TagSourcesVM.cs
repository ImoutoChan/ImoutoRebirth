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
    [NotifyPropertyChangedFor(nameof(IsExisting), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial TagSource? SelectedSource { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsArchived { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(RefreshCommand), nameof(SaveCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool IsExisting => SelectedSource is not null;

    public bool IsIdle => !IsBusy;

    public bool CanEdit => IsIdle && SelectedSource is not { IsBuiltIn: true };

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
    private async Task SaveAsync()
    {
        IsBusy = true;
        Error = null;

        try
        {
            var name = Name.Trim();
            if (SelectedSource is { } source)
            {
                var updated = new TagSource(source.Id, IsArchived, source.IsBuiltIn, name);
                await _client.UpdateTagSourceAsync(source.Id, new UpdateTagSourceRequest(updated.IsArchived, name));
                Sources = Sources.Select(x => x.Id == updated.Id ? updated : x).ToArray();
                SelectedSource = updated;
            }
            else
            {
                var created = await _client.CreateTagSourceAsync(new CreateTagSourceCommand(name));
                Sources = [.. Sources, created];
                SelectedSource = created;
            }

            SourcesChanged?.Invoke(this, EventArgs.Empty);
            await LoadSources();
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

    private void EditSource(TagSource? source)
    {
        Name = source?.Name ?? string.Empty;
        IsArchived = source?.IsArchived ?? false;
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
