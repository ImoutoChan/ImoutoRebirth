using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImoutoRebirth.Navigator.Behaviors;
using ImoutoRebirth.Room.WebApi.Client;
using Serilog;

namespace ImoutoRebirth.Navigator.ViewModel;

internal partial class AlternativeMd5sVM : ObservableObject
{
    private readonly CollectionFilesClient _client;
    private readonly Guid _fileId;
    private readonly Action<AlternativeMd5sVM> _close;
    private readonly List<string> _hashes = [];
    private IReadOnlyCollection<string> _saved = [];

    public AlternativeMd5sVM(
        CollectionFilesClient client,
        Guid fileId,
        string fileName,
        Action<AlternativeMd5sVM> close)
    {
        _client = client;
        _fileId = fileId;
        FileName = fileName;
        _close = close;
    }

    public string FileName { get; }

    [ObservableProperty]
    public partial string? Md5 { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial IReadOnlyCollection<AlternativeRow> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string Input { get; set; } = "";

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool ShowRemovalWarning { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool CanSave { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial bool CanAdd { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial bool IsReady { get; private set; }

    public async Task Load()
    {
        IsReady = false;
        Error = null;
        Message = "Loading…";

        try
        {
            var data = await _client.GetFileAlternativesAsync(_fileId);

            Md5 = data.Md5;
            _saved = data.Alternatives;
            _hashes.Clear();
            _hashes.AddRange(_saved);

            IsReady = true;
            RefreshRows();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unable to load alternative MD5s for {FileId}", _fileId);

            Message = null;
            Error = "Could not load this file. Check the Room service and reopen the panel.";
        }
    }

    partial void OnInputChanged(string value) => Validate();

    private string[] Validate()
    {
        Error = null;
        var tokens = Input.Split([' ', '\t', '\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
        var invalid = tokens.FirstOrDefault(x => x.Length != 32 || !x.All(char.IsAsciiHexDigit));
        var additions = tokens.Select(x => x.ToLowerInvariant())
            .Where(x => !string.Equals(x, Md5, StringComparison.OrdinalIgnoreCase))
            .Except(_hashes, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Message = additions.Length < tokens.Length ? "Duplicates and the file MD5 are skipped." : null;
        if (invalid != null)
        {
            var sample = invalid.Length > 36 ? invalid[..36] + "…" : invalid;
            Error = $"“{sample}” is invalid. Each MD5 needs 32 hexadecimal characters.";
            Message = null;
        }

        var draft = _hashes.Concat(additions);
        ShowRemovalWarning = _saved.Except(draft).Any();
        CanAdd = invalid == null && additions.Any();
        CanSave = invalid == null && !draft.SequenceEqual(_saved);
        return additions;
    }

    private void RefreshRows()
    {
        Rows = _hashes.Select((hash, i) => new AlternativeRow(i + 1, hash)).ToArray();
        Validate();
    }

    private bool CanAddInput() => IsReady && CanAdd;

    [RelayCommand(CanExecute = nameof(CanAddInput))]
    private void Add()
    {
        var additions = Validate();
        if (!CanAdd)
            return;

        _hashes.AddRange(additions);
        Input = "";
        RefreshRows();
    }

    private bool IsCurrent(AlternativeRow? row)
        => IsReady && row is { Number: > 0 } && row.Number <= _hashes.Count && _hashes[row.Number - 1] == row.Hash;

    public bool MoveTo(AlternativeRow row, int number)
    {
        if (!IsCurrent(row) || number < 1 || number > _hashes.Count || row.Number == number)
            return false;

        _hashes.RemoveAt(row.Number - 1);
        _hashes.Insert(number - 1, row.Hash);
        RefreshRows();
        return true;
    }

    [RelayCommand(CanExecute = nameof(IsCurrent))]
    private void Remove(AlternativeRow? row)
    {
        if (row == null || !IsCurrent(row))
            return;

        _hashes.RemoveAt(row.Number - 1);
        RefreshRows();
    }

    private bool CanSubmit() => IsReady && CanSave;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task Save()
    {
        var additions = Validate();
        if (!CanSubmit())
            return;

        IsReady = false;
        Message = "Saving…";
        try
        {
            await _client.SetFileAlternativesAsync(_fileId, [.. _hashes, .. additions]);
            _close(this);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unable to save alternative MD5s for {FileId}", _fileId);
            Message = null;
            Error = "Could not save your changes. Check the Room service and try again.";
            IsReady = true;
        }
    }

    [RelayCommand]
    private void Cancel() => _close(this);
}

internal record AlternativeRow(int Number, string Hash) : IDragable
{
    public object CreateDragData() => this;

    public DragDropEffects AllowDragDropEffects => DragDropEffects.Move;
}
