using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using ImoutoRebirth.Navigator.Services;
using ImoutoRebirth.Navigator.Services.Tags;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.Utils;
using ImoutoRebirth.Navigator.ViewModel.SettingsSlice;
using Serilog;
using System.Collections.ObjectModel;
using System.Diagnostics;
using ImoutoRebirth.Common;
using SearchType = ImoutoRebirth.Navigator.Services.Tags.Model.SearchType;
using Tag = ImoutoRebirth.Navigator.Services.Tags.Model.Tag;

namespace ImoutoRebirth.Navigator.ViewModel;

internal partial class TagSearchVM : ObservableObject, IRecipient<SelectTagToSearchRequest>
{
    private const string SilentValueEnterFlag = "!#!#!forced!#!#!";

    private readonly ITagService _tagService;
    private Tag? _favoriteTag;
    private Tag? _rateTag;

    private readonly TagSearchHistory _history = new();
    private KeyValuePair<string, Guid?> _selectedCollection;

    [ObservableProperty]
    public partial bool ValueEnterMode { get; set; }

    [ObservableProperty]
    public partial string? SelectedComparator { get; set; }

    [ObservableProperty]
    public partial Tag? SelectedHintBoxTag { get; set; }

    [ObservableProperty]
    public partial string? SelectedHintBoxValue { get; set; }

    public TagSearchVM() : this(ServiceLocator.GetService<ITagService>(), ServiceLocator.GetMessenger())
    {
    }

    internal TagSearchVM(ITagService tagService, IMessenger messenger)
    {
        _tagService = tagService;
        messenger.RegisterAll(this);

        Collections.Add(new("All", null));
        SelectedCollection = Collections.First();

        ResetValueEnter();
    }

    public ObservableCollection<KeyValuePair<string, Guid?>> Collections { get; } = [];

    public KeyValuePair<string, Guid?> SelectedCollection
    {
        get => _selectedCollection;
        set
        {
            _selectedCollection = value;
            OnPropertyChanged();
            OnSelectedCollectionChanged();
        }
    }

    public ObservableCollection<Tag> HintBoxTags { get; } = [];

    public ObservableCollection<string> HintBoxValues { get; } = [];

    public ObservableCollection<SearchTagVM> SelectedBindedTags { get; } = [];

    public string? SearchString
    {
        get;
        set
        {
            if (ValueEnterMode && value != field)
            {
                ResetValueEnter();
            }

            if (string.IsNullOrWhiteSpace(value) || ValueEnterMode)
            {
                HintBoxTags.Clear();
            }
            else
            {
                SearchTagsAsync(value)
                    .OnException(ex =>
                    {
                        App.MainWindowVM?.SetStatusError("Error while searching tags", ex.Message);
                        Log.Error(ex, "Error while searching tags");
                    });
            }

            field = value;
            OnPropertyChanged();
        }
    }

    public string? EnteredValue
    {
        get;
        set
        {

            if (string.IsNullOrWhiteSpace(value))
            {
                HintBoxValues.Clear();
            }
            else
            {
                if (value.StartsWith(SilentValueEnterFlag))
                {
                    value = value[SilentValueEnterFlag.Length..];
                }
                else
                {
                    SearchTagValuesAsync(value)
                        .OnException(ex =>
                        {
                            App.MainWindowVM?.SetStatusError("Error while searching tag values", ex.Message);
                            Log.Error(ex, "Error while searching tag values");
                        });
                }
            }

            field = value;
            OnPropertyChanged();
        }
    }

    public List<string> Comparators 
        => field ??= ComparatorExtensions.GetValues<Comparator>()
            .Select(x => x.ToFriendlyString())
            .ToList();

    private Tag? EditedTag { get; set; }

    public void AddCollections(ObservableCollection<CollectionVM> collections)
    {
        Collections.Clear();
        Collections.Add(new("All", null));
        SelectedCollection = Collections.First();
        
        foreach (var collectionVm in collections) 
            Collections.Add(new(collectionVm.Name, collectionVm.Id));
    }

    private async Task SearchTagsAsync(string searchString)
    {
        HintBoxTags.Clear();

        if (int.TryParse(searchString, out var number))
        {
            if (!ValueEnterMode)
            {
                HintBoxTags.SortList(await SearchTagsAsyncTask("BooruPostId"));
            }
            
            return;
        }
        
        var tags = await SearchTagsAsyncTask(searchString);

        if (!ValueEnterMode)
        {
            HintBoxTags.SortList(tags);
        }
    }

    private Task<IReadOnlyCollection<Tag>> SearchTagsAsyncTask(string searchString) 
        => _tagService.SearchTags(searchString, 50);

    private async Task SearchTagValuesAsync(string? searchString)
    {
        if (EditedTag?.Id == null)
            return;

        HintBoxValues.Clear();

        var values = await _tagService.SearchTagValues(EditedTag.Id, searchString, 10);
        HintBoxValues.SortList(values);
    }

    [RelayCommand]
    private async Task SelectTag(Tag tag)
    {
        if (tag.Title == "BooruPostId" && int.TryParse(SearchString, out var number))
        {
            SearchString = string.Empty;
            AddCriterion(new(tag, $"={number}"));
            return;
        }

        if (tag.HasValue && !ValueEnterMode)
        {
            SearchString = tag.Title;
            ValueEnterMode = true;
            EditedTag = tag;
            await SearchTagValuesAsync(null);
            return;
        }

        var value = tag.HasValue && !string.IsNullOrWhiteSpace(EnteredValue)
            ? SelectedComparator + EnteredValue
            : null;

        SearchString = string.Empty;
        AddCriterion(new(tag, value));
    }

    private void AddCriterion(SearchTag criterion)
    {
        if (SelectedBindedTags.Any(x => x.Tag.Id == criterion.Tag.Id
                                        && x.Value == criterion.Value
                                        && x.Model.BuiltInSourcesOnly == criterion.BuiltInSourcesOnly))
        {
            return;
        }

        SelectedBindedTags.Add(new SearchTagVM(criterion));
        OnSelectedTagsUpdated();
    }

    [RelayCommand]
    private void SelectTagValue(string tagValue)
    {
        if (ValueEnterMode)
        {
            EnteredValue = SilentValueEnterFlag + tagValue;
            HintBoxValues.Clear();
        }
    }

    [RelayCommand]
    private async Task SelectStaticTag(string staticMode)
    {
        var searchTag = staticMode switch
        {
            "Favorite" => new SearchTag(await LoadFavoriteTag(), null) { BuiltInSourcesOnly = true },
            "Rated5" => new SearchTag(await LoadRateTag(), "=5") { BuiltInSourcesOnly = true },
            "Rated4" => new SearchTag(await LoadRateTag(), "=4") { BuiltInSourcesOnly = true },
            "Unrated" => new SearchTag(await LoadRateTag(), null, SearchType.Exclude) { BuiltInSourcesOnly = true },
            _ => throw new ArgumentOutOfRangeException(nameof(staticMode), staticMode, null)
        };

        SearchString = string.Empty;
        AddCriterion(searchTag);
    }

    private async Task<Tag> LoadFavoriteTag()
    {
        if (_favoriteTag != null)
            return _favoriteTag;

        _favoriteTag = (await _tagService.SearchTags("Favorite", 1)).First();

        return _favoriteTag;
    }

    private async Task<Tag> LoadRateTag()
    {
        if (_rateTag != null)
            return _rateTag;

        _rateTag = (await _tagService.SearchTags("Rate", 1)).First();

        return _rateTag;
    }

    [RelayCommand]
    private void UnselectTag(SearchTagVM tag)
    {
        if (SelectedBindedTags.Remove(tag))
            OnSelectedTagsUpdated();
    }

    private void ResetValueEnter()
    {
        EditedTag = null;
        ValueEnterMode = false;
        SelectedComparator = Comparators.First();
        EnteredValue = string.Empty;
    }

    [RelayCommand]
    private async Task EnterValueOk()
    {
        if (EditedTag != null)
            await SelectTag(EditedTag);
    }

    [RelayCommand]
    private void InvertSearchType(SearchTagVM tag)
    {
        tag.SearchType = tag.SearchType == SearchType.Include ? SearchType.Exclude : SearchType.Include;
        OnSelectedTagsUpdated();
    }

    [RelayCommand(CanExecute = nameof(IsPrevSearchAvailable))]
    private void BackToPrevSearch() => RestoreSearch(_history.Back());

    private bool IsPrevSearchAvailable() => _history.CanBack();

    [RelayCommand(CanExecute = nameof(IsNextSearchAvailable))]
    private void ForwardToNextSearch() => RestoreSearch(_history.Forward());

    private bool IsNextSearchAvailable() => _history.CanForward();

    private void RestoreSearch(TagSearchHistoryItem? search)
    {
        if (search == null)
            return;

        _selectedCollection = search.SelectedCollection;
        OnPropertyChanged(nameof(SelectedCollection));

        SelectedBindedTags.SortList(search.SelectedTags.Select(x => new SearchTagVM(x)).ToArray());
        SearchString = string.Empty;
        OnSelectedTagsUpdated(saveToHistory: false);

        ForwardToNextSearchCommand.NotifyCanExecuteChanged();
        BackToPrevSearchCommand.NotifyCanExecuteChanged();
    }

    public void Receive(SelectTagToSearchRequest request)
    {
        var (tag, value) = request;
        value = value?.StartsWith('=') == false ? '=' + value : value;
        AddCriterion(new(tag, value));
    }

    public event EventHandler? SelectedTagsUpdated;

    private void OnSelectedTagsUpdated(bool saveToHistory = true)
    {
        if (saveToHistory)
        {
            _history.Save(SelectedCollection, SelectedBindedTags);
            ForwardToNextSearchCommand.NotifyCanExecuteChanged();
            BackToPrevSearchCommand.NotifyCanExecuteChanged();
        }

        var handler = SelectedTagsUpdated;
        handler?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? SelectedCollectionChanged;

    private void OnSelectedCollectionChanged()
    {
        _history.Save(SelectedCollection, SelectedBindedTags);
        ForwardToNextSearchCommand.NotifyCanExecuteChanged();
        BackToPrevSearchCommand.NotifyCanExecuteChanged();

        var handler = SelectedCollectionChanged;
        handler?.Invoke(this, EventArgs.Empty);
    }
}

internal enum Comparator
{
    Equal,
    NotEqual
    //MoreOrEqual,
    //More,
    //LessOrEqual,
    //Less
}

internal static class ComparatorExtensions
{
    public static string ToFriendlyString(this Comparator me)
    {
        switch (me)
        {
            default:
            case Comparator.Equal:
                return "=";
            case Comparator.NotEqual:
                return "!=";
            //case Comparator.MoreOrEqual:
            //    return ">=";
            //case Comparator.More:
            //    return ">";
            //case Comparator.LessOrEqual:
            //    return "<=";
            //case Comparator.Less:
            //    return "<";
        }
    }

    public static Comparator GetEnumFromFriendlyName(this string me)
    {
        switch (me)
        {
            default:
            case "=":
                return Comparator.Equal;
            case "!=":
                return Comparator.NotEqual;
            //case ">=":
            //    return Comparator.MoreOrEqual;
            //case ">":
            //    return Comparator.More;
            //case "<=":
            //    return Comparator.LessOrEqual;
            //case "<":
            //    return Comparator.Less;
        }
    }

    public static IEnumerable<T> GetValues<T>()
    {
        return Enum.GetValues(typeof (T))
            .Cast<T>();
    }
}

internal record SelectTagToSearchRequest(Tag Tag, string? Value);

internal class TagSearchHistory
{
    private readonly Stack<TagSearchHistoryItem> _history = new();
    private int _currentDepth = 0;

    public void Save(
        KeyValuePair<string, Guid?> selectedCollection,
        IReadOnlyCollection<SearchTagVM> selectedTags)
    {
        for (var i = 0; i < _currentDepth; i++) 
            _history.Pop();
        _currentDepth = 0;

        var snapshot = selectedTags.Select(x => x.Model).ToArray();
        if (_history.TryPeek(out var previous)
            && previous.SelectedCollection.Value == selectedCollection.Value
            && previous.SelectedTags.SequenceEqual(snapshot))
        {
            return;
        }

        _history.Push(new(selectedCollection, snapshot));
    }

    public TagSearchHistoryItem? Back()
    {
        if (_currentDepth + 1 >= _history.Count)
            return null;

        _currentDepth++;
        return _history.ElementAt(_currentDepth);
    }

    public TagSearchHistoryItem? Forward()
    {
        if (_currentDepth - 1 < 0)
            return null;

        _currentDepth--;
        return _history.ElementAt(_currentDepth);
    }

    public bool CanForward() => _currentDepth > 0;

    public bool CanBack() => _currentDepth < _history.Count - 1;
}

[DebuggerDisplay("{Preview}")]
internal record TagSearchHistoryItem(
    KeyValuePair<string, Guid?> SelectedCollection,
    IReadOnlyCollection<SearchTag> SelectedTags)
{
    public string Preview => SelectedCollection.Key
                             + " ["
                             + SelectedTags.Select(x => x.Tag.Title + " " + x.Value).JoinStrings(", ")
                             + "]";
}