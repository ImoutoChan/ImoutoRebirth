namespace ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;

public static class WellKnownTagSources
{
    public static TagSource Yandere { get; } = new(0, nameof(Yandere), IsArchived: false);

    public static TagSource Danbooru { get; } = new(1, nameof(Danbooru), IsArchived: false);

    public static TagSource Sankaku { get; } = new(2, nameof(Sankaku), IsArchived: false);

    public static TagSource Manual { get; } = new(3, nameof(Manual), IsArchived: false);

    public static TagSource Gelbooru { get; } = new(4, nameof(Gelbooru), IsArchived: false);

    public static TagSource Rule34 { get; } = new(5, nameof(Rule34), IsArchived: false);

    public static TagSource ExHentai { get; } = new(6, nameof(ExHentai), IsArchived: false);

    public static TagSource Koakuma { get; } = new(7, nameof(Koakuma), IsArchived: false);

    public static TagSource Lamia { get; } = new(8, nameof(Lamia), IsArchived: false);

    public static IReadOnlyCollection<TagSource> All { get; } =
        [Yandere, Danbooru, Sankaku, Manual, Gelbooru, Rule34, ExHentai, Koakuma, Lamia];

    public static IReadOnlyCollection<int> Ids { get; } = All.Select(x => x.Id).ToArray();

    public static int FirstCustomId { get; } = Ids.Max() + 1;

    private static readonly HashSet<int> MeidoSourceIds =
        [Yandere.Id, Danbooru.Id, Sankaku.Id, Gelbooru.Id, Rule34.Id, ExHentai.Id, Koakuma.Id];

    public static bool IsTrackedByMeido(int sourceId) => MeidoSourceIds.Contains(sourceId);

    public static TagSource? Find(int sourceId) => All.FirstOrDefault(x => x.Id == sourceId);

    public static void ValidateId(int sourceId)
    {
        if (Find(sourceId) is null)
            throw new TagSourceNotFoundException(sourceId);
    }
}
