namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public static class WellKnownTagSources
{
    public static TagSource Yandere { get; } = new(0, nameof(Yandere), true, false);

    public static TagSource Danbooru { get; } = new(1, nameof(Danbooru), true, false);

    public static TagSource Sankaku { get; } = new(2, nameof(Sankaku), true, false);

    public static TagSource Manual { get; } = new(3, nameof(Manual), true, false);

    public static TagSource Gelbooru { get; } = new(4, nameof(Gelbooru), true, false);

    public static TagSource Rule34 { get; } = new(5, nameof(Rule34), true, false);

    public static TagSource ExHentai { get; } = new(6, nameof(ExHentai), true, false);

    public static TagSource Schale { get; } = new(7, nameof(Schale), true, false);

    public static TagSource Lamia { get; } = new(8, nameof(Lamia), true, false);

    public static IReadOnlyCollection<TagSource> All { get; } =
        [Yandere, Danbooru, Sankaku, Manual, Gelbooru, Rule34, ExHentai, Schale, Lamia];

    public static int FirstCustomId { get; } = All.Max(x => x.Id) + 1;

    private static readonly HashSet<int> MeidoSourceIds =
        [Yandere.Id, Danbooru.Id, Sankaku.Id, Gelbooru.Id, Rule34.Id, ExHentai.Id, Schale.Id];

    public static bool IsTrackedByMeido(int sourceId) => MeidoSourceIds.Contains(sourceId);

    public static TagSource? Find(int sourceId) => All.FirstOrDefault(x => x.Id == sourceId);

    public static void ValidateId(int sourceId)
    {
        if (Find(sourceId) is null)
            throw new TagSourceNotFoundException(sourceId);
    }
}
