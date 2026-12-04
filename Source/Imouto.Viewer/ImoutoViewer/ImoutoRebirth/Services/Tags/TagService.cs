using ImoutoRebirth.Lilin.WebApi.Client;
using Tag = ImoutoViewer.ImoutoRebirth.Services.Tags.Model.Tag;
using TagType = ImoutoViewer.ImoutoRebirth.Services.Tags.Model.TagType;

namespace ImoutoViewer.ImoutoRebirth.Services.Tags;

internal class TagService : ITagService
{
    private readonly TagsClient _tagsClient;

    public TagService(TagsClient tagsClient)
    {
        _tagsClient = tagsClient;
    }

    public async Task<IReadOnlyCollection<TagType>> GetTypes()
    {
        var types = await _tagsClient.GetTagTypesAsync();
        return types.MapToModel();
    }

    public Task CreateTag(Guid typeId, string name, bool hasValue, IReadOnlyCollection<string> synonyms)
    {
        return _tagsClient.CreateTagAsync(new CreateTagCommand(
            hasValue,
            name,
            TagOptions.None,
            synonyms.ToList(),
            typeId));
    }

    public async Task<IReadOnlyCollection<Tag>> SearchTags(string name, int count)
    {
        var results = await _tagsClient.SearchTagsAsync(new TagsSearchQuery(count, name));
        return results.MapToModel();
    }

    public async Task<IReadOnlyCollection<Tag>> GetPopularUserTags(int count)
    {
        var results = await _tagsClient.GetPopularTagsAsync(count);
        return results.MapToModel();
    }
}
