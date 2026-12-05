using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.Utils;

namespace ImoutoRebirth.Navigator.ViewModel;

internal class SearchTagVM : ObservableObject
{
    private Brush? _typeBrush;

    public SearchTagVM(SearchTag model) => Model = model;

    public SearchTag Model { get; private set; }

    public Tag Tag => Model.Tag;
        
    public Brush TypeBrush => _typeBrush ??= new SolidColorBrush(Tag.Type.Color.ToColor());

    public string? Value
    {
        get => Model.Value;
        set
        {
            Model = Model with { Value = value };
            OnPropertyChanged();
            OnPropertyChanged(nameof(ValueView));
        }
    }

    public string? ValueView 
        => string.IsNullOrWhiteSpace(Value) 
            ? null 
            : "= " + (Value?.StartsWith('=') == true ? Value?[1..] : Value);

    public string Hint => $"{Tag.Title} : {Value}";

    public SearchType SearchType
    {
        get => Model.SearchType;
        set
        {
            Model = Model with { SearchType = value };
            OnPropertyChanged();
        }
    }

    public string Synonyms
        => Tag.SynonymsCollection != null && Tag.SynonymsCollection.Any()
            ? string.Join(", ", Tag.SynonymsCollection)
            : "none";
}
