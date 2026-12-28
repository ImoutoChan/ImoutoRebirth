using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImoutoRebirth.Common;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Slices.TagSources;
using ImoutoRebirth.Navigator.Slices.TagSources.ViewModels;
using ImoutoRebirth.Navigator.Utils;
using Serilog;

namespace ImoutoRebirth.Navigator.ViewModel.SettingsSlice;

internal partial class TagSourcesVM : ObservableObject
{
    private readonly TagSourcesClient _client;
    private readonly ISourceConfigurationStore _store;
    private CancellationTokenSource? _session;
    private Task? _monitoring;

    public TagSourcesVM(TagSourcesClient client, ISourceConfigurationStore? store = null)
    {
        _client = client;
        _store = store ?? new SourceConfigurationStore();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowList))]
    public partial SourceAccountVM? Account { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowList))]
    public partial bool EditingCustom { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasRows))]
    public partial IReadOnlyCollection<SourceRowVM> Rows { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(RefreshCommand), nameof(OpenCommand))]
    public partial bool IsLoading { get; private set; }

    public bool HasRows => Rows.Any();

    public bool IsEmpty => !IsLoading && !HasRows && Error == null;

    public bool ShowList => !EditingCustom && Account == null;

    [ObservableProperty]
    public partial IReadOnlyCollection<TagSource> Sources { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(CanEdit), nameof(IsCustomSource), nameof(ArchiveActionLabel), nameof(EditorTitle))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(ChangeArchiveCommand))]
    public partial TagSource? SelectedSource { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(BackCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand), nameof(RefreshCommand), nameof(SaveCommand), nameof(ChangeArchiveCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial string? Confirmation { get; private set; }

    public bool IsIdle => !IsBusy && !IsLoading;

    public bool ShowEditor => SelectedSource is not { IsBuiltIn: true };

    public bool CanEdit => IsIdle && ShowEditor;

    public bool IsCustomSource => SelectedSource is { IsBuiltIn: false };

    public string ArchiveActionLabel => SelectedSource is { IsArchived: true } ? "Restore" : "Archive";

    public string EditorTitle => SelectedSource switch
    {
        { IsArchived: true } source => $"Archived source · ID {source.Id}",
        { } source => $"Custom source · ID {source.Id}",
        _ => "New source"
    };

    public event EventHandler? SourcesChanged;

    partial void OnSelectedSourceChanged(TagSource? value) => EditSource(value);

    partial void OnNameChanged(string value) => Confirmation = null;

    partial void OnSourcesChanged(IReadOnlyCollection<TagSource> value)
    {
        var existing = Rows.ToDictionary(row => row.Source.Id);
        Rows = value
            .Select(source => existing.TryGetValue(source.Id, out var row)
                              && row.Source.IsBuiltIn
                              && source.IsBuiltIn
                              && row.Source.Name == source.Name
                ? row
                : new SourceRowVM(source, _client))
            .OrderByDescending(row => row.HasParser)
            .ThenByDescending(row => row.Source.IsBuiltIn)
            .ThenBy(row => row.Source.Id)
            .ToArray();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task FlyoutOpenChangedAsync(bool isOpen)
    {
        StopMonitoring();
        Back();
        return isOpen ? RefreshAsync() : Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenAsync(SourceRowVM row)
    {
        if (!ShowList || !IsIdle)
            return;

        SelectedSource = row.Source;
        if (!row.Source.IsBuiltIn)
        {
            EditingCustom = true;
            return;
        }

        Account = new SourceAccountVM(row, _client, _store);
        Account.Saved += AccountSaved;
        await Account.LoadAsync();
    }

    private void AccountSaved(object? sender, EventArgs args)
    {
        if (sender is not SourceAccountVM editor || _session == null)
            return;

        var row = Rows.FirstOrDefault(x => x.IsNetwork && x.Source.Id == editor.Row.Source.Id);
        row?.CheckConnectionAsync(_session.Token).LogAndSuppressExceptions();
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Back()
    {
        Account?.Dispose();
        Account = null;
        EditingCustom = false;
        SelectedSource = null;
        EditSource(null);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Create()
    {
        Back();
        EditingCustom = true;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RefreshAsync()
    {
        StopMonitoring();
        _session = new CancellationTokenSource();
        var ct = _session.Token;
        IsLoading = true;
        Error = null;

        var sources = await LoadSourcesAsync(ct);
        if (ct.IsCancellationRequested)
            return;

        Sources = sources ?? [];
        IsLoading = false;
        await StartMonitoringAsync(ct);
    }

    private async Task<IReadOnlyCollection<TagSource>?> LoadSourcesAsync(CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            return await _client.GetTagSourcesAsync(timeout.Token);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                Error = "Could not load tag sources. Check the Lilin service and refresh.";
                Log.Error(ex, "Couldn't load tag sources");
            }

            return null;
        }
    }

    private async Task StartMonitoringAsync(CancellationToken ct)
    {
        if (_monitoring is { IsCompleted: false } || _session == null || Rows.None(row => row.HasParser))
            return;

        foreach (var row in Rows.Where(row => row.HasParser))
        {
            row.Parsing = null;
            row.IsReadingState = true;
        }

        _monitoring = MonitorParsingAsync(ct);
        _monitoring.LogAndSuppressExceptions();

        var network = Rows.Where(row => row.IsNetwork).ToArray();
        if (network.None())
            return;

        using var checks = CancellationTokenSource.CreateLinkedTokenSource(ct);
        checks.CancelAfter(TimeSpan.FromSeconds(25));
        var batch = _client.TestSourceConnectionsAsync(checks.Token);
        await Task.WhenAll(network.Select(row => row.CheckConnectionAsync(ct, batch)));
    }

    private void StopMonitoring()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
        _monitoring = null;
        IsLoading = false;
    }

    private async Task MonitorParsingAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            do
            {
                await ReadParsingAsync(ct);
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    private async Task ReadParsingAsync(CancellationToken ct)
    {
        IReadOnlyCollection<SourceParsingState> states;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            states = await _client.GetSourceParsingAsync(timeout.Token);
        }
        catch (Exception)
        {
            states = [];
        }

        if (ct.IsCancellationRequested)
            return;

        foreach (var row in Rows.Where(row => row.HasParser))
        {
            row.Parsing = states.FirstOrDefault(state => state.SourceId == row.Source.Id);
            row.IsReadingState = false;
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
        Confirmation = null;

        try
        {
            var ct = _session?.Token ?? CancellationToken.None;
            var wasArchived = SelectedSource?.IsArchived;
            var saved = await save();
            Sources = Sources.Any(x => x.Id == saved.Id)
                ? Sources.Select(x => x.Id == saved.Id ? saved : x).ToArray()
                : [.. Sources, saved];
            SelectedSource = saved;
            SourcesChanged?.Invoke(this, EventArgs.Empty);

            var sources = await LoadSourcesAsync(ct);
            if (ct.IsCancellationRequested)
                return;

            if (sources != null)
            {
                Sources = sources;
                SelectedSource = sources.FirstOrDefault(source => source.Id == saved.Id) ?? saved;
                StartMonitoringAsync(ct).LogAndSuppressExceptions();
            }

            if (draftName is not null && SelectedSource?.Id == saved.Id)
                Name = draftName;

            if (Error == null)
            {
                Confirmation = wasArchived != null && wasArchived != saved.IsArchived
                    ? saved.IsArchived ? "Source archived." : "Source restored."
                    : $"Source saved with ID {saved.Id}.";
            }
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
        Confirmation = null;
    }
}
