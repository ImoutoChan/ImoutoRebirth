namespace ImoutoRebirth.Navigator.Services.Tags.Model;

internal record SearchTag(Tag Tag, string? Value, SearchType SearchType = SearchType.Include)
{
    public bool BuiltInSourcesOnly { get; init; }
}
