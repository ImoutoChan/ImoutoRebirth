using System.Collections.ObjectModel;
using System.Windows.Input;
using ImoutoRebirth.Common.WPF;
using ImoutoRebirth.Common.WPF.Commands;
using ImoutoViewer.ImoutoRebirth.Services;
using ImoutoViewer.ImoutoRebirth.Services.Tags;
using ImoutoViewer.ImoutoRebirth.Services.Tags.Model;

namespace ImoutoViewer.ViewModel;

internal class CreateTagVM : VMBase
{
    private readonly MainWindowVM _parent;
    private bool _isLoadingTagTypes;
    private bool _isSaving;
    private TagType? _selectedType;
    private string? _title;
    private string? _synonyms;
    private bool _hasValue;
    private ICommand? _saveCommand;
    private ICommand? _resetCommand;

    public CreateTagVM(MainWindowVM parent)
    {
        _parent = parent;
    }

    public TagType? SelectedType
    {
        get => _selectedType;
        set
        {
            OnPropertyChanged(ref _selectedType, value, () => SelectedType);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public ObservableCollection<TagType> TagTypes { get; } = new();

    public string? Title
    {
        get => _title;
        set
        {
            OnPropertyChanged(ref _title, value, () => Title);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Separator :.:
    /// </summary>
    public string? Synonyms
    {
        get => _synonyms;
        set => OnPropertyChanged(ref _synonyms, value, () => Synonyms);
    }

    public List<string> SynonymsCollection 
        => _synonyms?.Split([":.:"], StringSplitOptions.RemoveEmptyEntries).ToList() ?? [];

    /// <summary>
    /// Separator :.:
    /// </summary>
    public bool HasValue
    {
        get => _hasValue;
        set => OnPropertyChanged(ref _hasValue, value, () => HasValue);
    }

    public ICommand SaveCommand => _saveCommand ??= new RelayCommand(Save, CanSave);

    private bool CanSave(object? obj) => !_isSaving && SelectedType != null && !string.IsNullOrWhiteSpace(Title);

    private async void Save(object? obj)
    {
        if (!CanSave(obj))
            return;

        _isSaving = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            await _parent.Tags.CreateTagAsync(this);
        }
        finally
        {
            _isSaving = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public ICommand ResetCommand => _resetCommand ??= new RelayCommand(Reset);

    private async void Reset(object? obj)
    {
        if (obj is false || _isSaving)
            return;

        SelectedType = null;
        Synonyms = "";
        HasValue = false;
        Title = "";

        await ReloadTagTypesAsync();
    }

    private async Task ReloadTagTypesAsync()
    {
        if (_isLoadingTagTypes)
            return;

        _isLoadingTagTypes = true;
        TagTypes.Clear();
        try
        {
            var tagService = ServiceLocator.GetRequiredService<ITagService>();
            var tagTypes = await tagService.GetTypes();
            foreach (var tagType in tagTypes)
            {
                TagTypes.Add(tagType);
            }
        }
        catch (Exception e)
        {
            _parent.View.ShowMessageDialog("Create tag", "Unable to load tag types: " + e.Message);
        }
        finally
        {
            _isLoadingTagTypes = false;
        }
    }
}
