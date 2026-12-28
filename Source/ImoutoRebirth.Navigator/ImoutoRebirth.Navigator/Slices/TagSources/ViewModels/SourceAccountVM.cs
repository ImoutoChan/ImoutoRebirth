using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Services.Tags.Model;

namespace ImoutoRebirth.Navigator.Slices.TagSources.ViewModels;

internal partial class SourceAccountVM : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TagSourcesClient _client;
    private readonly ISourceConfigurationStore _store;
    private readonly SourceAccountDefinition? _definition;
    private bool _disposed;

    public SourceAccountVM(
        SourceRowVM row,
        TagSourcesClient client,
        ISourceConfigurationStore store)
    {
        Row = row;
        _client = client;
        _store = store;
        _definition = row.BuiltInSource is { } source ? SourceAccountCatalog.All.GetValueOrDefault(source) : null;

        Row.PropertyChanged += RowChanged;
    }

    public SourceRowVM Row { get; }

    public event EventHandler? Saved;

    public string Purpose => Row.BuiltInSource switch
    {
        FileTagSource.Danbooru => "Metadata · History · Favorites",
        FileTagSource.Yandere => "Public metadata and history · Account for favorites",
        FileTagSource.Gelbooru or FileTagSource.Rule34 => "Post metadata",
        FileTagSource.Sankaku => "Tags and post metadata",
        FileTagSource.ExHentai => "Gallery metadata · Browser cookies",
        FileTagSource.Schale => "Gallery metadata · Public API",
        FileTagSource.Lamia => "Local file metadata",
        _ => "Tags added manually in Navigator"
    };

    public string Destinations => _definition == null
        ? string.Empty
        : $"{string.Join(" · ", _definition.Services)} · configuration.json";

    [ObservableProperty]
    public partial bool IsHistoryExpanded { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFields), nameof(ShowSecretHint))]
    public partial IReadOnlyCollection<SourceFieldVM> Fields { get; private set; } = [];

    public bool HasFields => Fields.Any();

    public bool ShowSecretHint => !IsRemoving && Fields.Any(x => x.IsSecret && x.WasSet);

    public string SecretHint => Row.BuiltInSource switch
    {
        FileTagSource.ExHentai => "Leave cookies blank to keep their saved values.",
        FileTagSource.Sankaku => "Leave blank to keep the current password.",
        _ => "Leave blank to keep the current API key."
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    public partial bool IsProtected { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsLoading), nameof(IsSaving), nameof(CanLeave))]
    [NotifyPropertyChangedFor(nameof(TestLabel), nameof(SaveLabel))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(TestCommand), nameof(UnlockCommand))]
    private partial AccountOperation Operation { get; set; }

    public bool IsIdle => Operation == AccountOperation.Idle;

    public bool IsLoading => Operation == AccountOperation.Loading;

    public bool IsSaving => Operation == AccountOperation.Saving;

    public bool CanLeave => !IsSaving;

    public string TestLabel => Operation == AccountOperation.Testing ? "Testing…" : "Test connection";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    [ObservableProperty]
    public partial SourceIndicator MessageKind { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel), nameof(ShowSecretHint))]
    public partial bool IsRemoving { get; private set; }

    public string SaveLabel => IsSaving ? "Saving…" : IsRemoving ? "Remove account" : "Save changes";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool ConfirmRemoval { get; set; }

    public async Task LoadAsync()
    {
        if (_definition == null)
            return;

        Operation = AccountOperation.Loading;
        var ct = _lifetime.Token;

        try
        {
            var values = await _store.LoadAsync(_definition.Source, ct);
            if (!ct.IsCancellationRequested)
                SetFields(values);
        }
        catch (UnauthorizedAccessException)
        {
            IsProtected = true;
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Show(SourceIndicator.Error, ex.Message);
        }
        finally
        {
            Operation = AccountOperation.Idle;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        if (!CanUnlock() || _definition == null)
            return;

        Operation = AccountOperation.Loading;
        Message = null;
        var ct = _lifetime.Token;

        try
        {
            var values = await _store.LoadElevatedAsync(_definition.Source, ct);
            if (values == null || ct.IsCancellationRequested)
                return;

            IsProtected = false;
            SetFields(values);
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Show(SourceIndicator.Error, ex.Message);
        }
        finally
        {
            Operation = AccountOperation.Idle;
        }
    }

    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        if (!CanTest())
            return;

        var ct = _lifetime.Token;
        Operation = AccountOperation.Testing;
        Message = null;

        try
        {
            if (!HasDraft)
            {
                await Row.CheckConnectionAsync(ct);
                if (!ct.IsCancellationRequested)
                {
                    if (Row.Connection == null)
                    {
                        Show(SourceIndicator.Warning, Row.ConnectionHint);
                    }
                    else
                    {
                        Show(Row.Indicator, $"Test · {Row.ConnectionLabel}");
                    }
                }

                return;
            }

            if (Row.BuiltInSource == FileTagSource.Yandere
                && HasDraft
                && !IsRemoving
                && Fields.Any(x => x.KeepSecret))
            {
                Show(SourceIndicator.Warning, "Enter the API key to test Yandere sign-in, or save directly.");
                return;
            }

            var result = await _client.TestSourceConnectionAsync(
                Row.Source.Id,
                new TestSourceConnectionRequest(DraftProperties()),
                ct);
            if (ct.IsCancellationRequested)
                return;

            var presentation = ConnectionPresentation.ForDraft(result);
            Show(presentation.Indicator, $"Draft · {presentation.Label}");
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            Show(SourceIndicator.Error, "Connection test failed. Check Lilin and retry.");
        }
        finally
        {
            Operation = AccountOperation.Idle;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave() || _definition == null)
            return;

        Operation = AccountOperation.Saving;
        Message = null;

        try
        {
            var result = await _store.SaveAsync(_definition.Source, DraftKeys(), IsRemoving, CancellationToken.None);
            if (!result.Saved || _disposed)
                return;

            await ReloadAfterSaveAsync();
            if (result.FailedRestarts.Any())
            {
                Show(
                    SourceIndicator.Warning,
                    $"Saved, but could not restart: {string.Join(", ", result.FailedRestarts)}.");
            }
            else
            {
                Show(SourceIndicator.Success, "Saved");
            }

            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Show(SourceIndicator.Error, ex.Message);
        }
        finally
        {
            Operation = AccountOperation.Idle;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
        Row.PropertyChanged -= RowChanged;
        ClearFields();
    }

    private async Task ReloadAfterSaveAsync()
    {
        if (_definition == null)
            return;

        try
        {
            var values = await _store.LoadAsync(_definition.Source, CancellationToken.None);
            SetFields(values);
        }
        catch (UnauthorizedAccessException)
        {
            var updated = Fields.ToDictionary(
                field => field.Key,
                field => IsRemoving ? "" : field.IsSecret && (field.Value.Length > 0 || field.WasSet) ? null : field.Value);
            SetFields(updated);
        }
    }

    private void SetFields(IReadOnlyDictionary<string, string?> values)
    {
        ClearFields();
        Fields = _definition!.Fields
            .OrderBy(field => field.Property == "ApiKey")
            .Select(field => new SourceFieldVM(field, values.GetValueOrDefault(field.Key)))
            .ToArray();

        foreach (var field in Fields)
            field.PropertyChanged += FieldChanged;

        ValidateDraft();
    }

    private void ClearFields()
    {
        foreach (var field in Fields)
        {
            field.PropertyChanged -= FieldChanged;
            field.Value = "";
        }

        Fields = [];
        ConfirmRemoval = false;
        IsRemoving = false;
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SourceRowVM.IsChecking))
            TestCommand.NotifyCanExecuteChanged();
    }

    private void FieldChanged(object? sender, PropertyChangedEventArgs args)
    {
        ConfirmRemoval = false;
        ValidateDraft();
        TestCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void ValidateDraft()
    {
        IsRemoving = Fields.Any() && Fields.All(field => field.Value.Length == 0) && Fields.Any(field => field.WasSet);
        Show(SourceIndicator.Warning, _definition!.Validate(DraftKeys(), allowStoredSecrets: true));
    }

    private bool CanUnlock() => !_disposed && IsProtected && IsIdle;

    private bool HasDraft => HasFields && (IsRemoving || Fields.Any(x => x.HasChanged));

    private bool CanTest() => !_disposed && Row.IsNetwork && IsIdle
        && (!HasFields || _definition!.Validate(DraftKeys(), allowStoredSecrets: true) == null)
        && (HasDraft || !Row.IsChecking);

    private bool CanSave()
        => !_disposed && IsIdle && HasDraft
           && (!IsRemoving || ConfirmRemoval)
           && _definition!.Validate(DraftKeys(), allowStoredSecrets: true) == null;

    private IReadOnlyDictionary<string, string> DraftKeys()
        => Fields.Where(field => IsRemoving || !field.KeepSecret).ToDictionary(field => field.Key, field => field.Value);

    private IReadOnlyDictionary<string, string> DraftProperties()
        => Fields.Where(field => IsRemoving || !field.KeepSecret).ToDictionary(field => field.Property, field => field.Value);

    private void Show(SourceIndicator kind, string? message)
    {
        MessageKind = kind;
        Message = message;
    }

    private enum AccountOperation
    {
        Idle,
        Loading,
        Testing,
        Saving
    }
}

internal partial class SourceFieldVM : ObservableObject
{
    private readonly string? _original;

    public SourceFieldVM(SourceAccountField field, string? value)
    {
        Key = field.Key;
        Property = field.Property;
        Label = field.Label;
        IsSecret = field.IsSecret;
        _original = value;
        Value = value ?? "";
    }

    public string Key { get; }

    public string Property { get; }

    public string Label { get; }

    public bool IsSecret { get; }

    public bool WasSet => _original != "";

    public bool HasChanged => Value != (_original ?? "");

    public bool KeepSecret => IsSecret && _original == null && Value.Length == 0;

    public string Watermark => _original == null ? "••••••••" : "";

    [ObservableProperty]
    public partial string Value { get; set; }
}
