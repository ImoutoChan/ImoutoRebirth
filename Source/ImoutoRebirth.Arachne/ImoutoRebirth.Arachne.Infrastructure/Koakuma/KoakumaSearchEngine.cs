using ImoutoRebirth.Arachne.Core.InfrastructureContracts;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Common;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using System.Web;

namespace ImoutoRebirth.Arachne.Infrastructure.Koakuma;

public partial class KoakumaSearchEngine : ISearchEngine
{
    private const double SharedTitleTokenShare = 2.0 / 3.0;
    private const string GenericIssueNumberKind = "number";
    private const string EnglishLanguage = "english";
    private const string JapaneseLanguage = "japanese";

    private readonly IKoakumaMetadataProvider _metadataProvider;
    private readonly ILogger<KoakumaSearchEngine> _logger;

    public KoakumaSearchEngine(
        IKoakumaMetadataProvider metadataProvider,
        ILogger<KoakumaSearchEngine> logger)
    {
        _metadataProvider = metadataProvider;
        _logger = logger;
    }

    public SearchEngineType SearchEngineType => SearchEngineType.Koakuma;

    public async Task<SearchResult> Search(Image image)
    {
        try
        {
            var name = Path.GetFileNameWithoutExtension(image.FileName);
            var chosenMetadata = await FindGallery(name, name);

            if (chosenMetadata != null)
                return ToMetadata(image, chosenMetadata);

            var cleanedName = NameCleanRegex().Replace(name, "");

            if (cleanedName != name)
            {
                chosenMetadata = await FindGallery(cleanedName, name);

                if (chosenMetadata != null)
                    return ToMetadata(image, chosenMetadata);
            }

            return Metadata.NotFound(image, SearchEngineType);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error occurred while searching in Koakuma");
            return new SearchError(image, SearchEngineType, e.ToString());
        }
    }

    private async Task<KoakumaMetadata?> FindGallery(string query, string name)
    {
        var metadata = await _metadataProvider.SearchAsync(query);

        return ChooseGallery(name, metadata);
    }

    private static KoakumaMetadata? ChooseGallery(string name, IReadOnlyCollection<KoakumaMetadata> metadata)
    {
        var nameParts = new FileNameParts(name);

        return metadata
            .Select(x => CreateCandidate(x, nameParts))
            .Where(x => x.IsSameWork)
            .MaxBy(x => x.Rank)
            ?.Metadata;
    }

    private static GalleryCandidate CreateCandidate(KoakumaMetadata metadata, FileNameParts nameParts)
    {
        var galleryTitleTokens = KoakumaWorkName.TitleTokens(metadata.RawTitle);
        var sharedTitleTokens = CountSharedTokens(nameParts.TitleTokens, galleryTitleTokens);
        var galleryIssueNumbers = KoakumaWorkName.IssueNumbers(metadata.RawTitle);

        var galleryAuthorTokens = metadata.Authors.SelectMany(x => KoakumaWorkName.Tokens(x.Name)).ToHashSet(StringComparer.Ordinal);
        var galleryTagTokens = metadata.Tags.SelectMany(x => KoakumaWorkName.Tokens(x.Name)).ToHashSet(StringComparer.Ordinal);
        var galleryLanguageTokens = metadata.Languages.SelectMany(x => KoakumaWorkName.Tokens(x.Name)).ToHashSet(StringComparer.Ordinal);

        return new GalleryCandidate(
            metadata,
            IsSameWork(sharedTitleTokens, nameParts.TitleTokens, galleryTitleTokens, nameParts.IssueNumbers, galleryIssueNumbers),
            (
                TitleScore(nameParts.TitleTokens, galleryTitleTokens),
                TitleShareScore(sharedTitleTokens, nameParts.TitleTokens.Count, galleryTitleTokens.Count),
                IssueNumberScore(nameParts.IssueNumbers, galleryIssueNumbers),
                nameParts.BracketTokens.Count(galleryAuthorTokens.Contains),
                nameParts.BracketTokens.Any(galleryLanguageTokens.Contains) ? 1 : 0,
                HasLanguage(metadata, EnglishLanguage) ? 1 : 0,
                HasLanguage(metadata, JapaneseLanguage) ? 1 : 0,
                nameParts.TitleTokens.Count(galleryTagTokens.Contains)));
    }

    private static int CountSharedTokens(IReadOnlyList<string> nameTokens, IReadOnlyList<string> galleryTokens)
    {
        var remainingCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var token in galleryTokens)
        {
            remainingCounts.TryGetValue(token, out var count);
            remainingCounts[token] = count + 1;
        }

        var shared = 0;

        foreach (var token in nameTokens)
        {
            if (remainingCounts.TryGetValue(token, out var count) && count > 0)
            {
                remainingCounts[token] = count - 1;
                shared++;
            }
        }

        return shared;
    }

    private static bool IsSameWork(
        int sharedTitleTokens,
        IReadOnlyCollection<string> nameTokens,
        IReadOnlyCollection<string> titleTokens,
        IReadOnlyCollection<IssueNumber> nameIssueNumbers,
        IReadOnlyCollection<IssueNumber> galleryIssueNumbers)
        => nameTokens.Any()
           && titleTokens.Any()
           && SharedTokensCoverBothNames(sharedTitleTokens, nameTokens.Count, titleTokens.Count)
           && SharedTokensConfirmTheWork(sharedTitleTokens, nameTokens, titleTokens)
           && IssueNumbersDoNotConflict(nameIssueNumbers, galleryIssueNumbers);

    private static bool SharedTokensCoverBothNames(int sharedTitleTokens, int nameTokenCount, int titleTokenCount)
        => 2.0 * sharedTitleTokens / (nameTokenCount + titleTokenCount) >= SharedTitleTokenShare;

    private static bool SharedTokensConfirmTheWork(int sharedTitleTokens, IReadOnlyCollection<string> nameTokens, IReadOnlyCollection<string> titleTokens)
        => sharedTitleTokens >= 2 || (nameTokens.Count == 1 && titleTokens.Count == 1);

    private static bool IssueNumbersDoNotConflict(
        IReadOnlyCollection<IssueNumber> nameIssueNumbers,
        IReadOnlyCollection<IssueNumber> galleryIssueNumbers)
        => CommonIssueNumberKindsHaveSharedValue(nameIssueNumbers, galleryIssueNumbers)
           && UnmarkedIssueNumbersDoNotConflict(nameIssueNumbers, galleryIssueNumbers)
           && UnmarkedIssueNumbersDoNotConflict(galleryIssueNumbers, nameIssueNumbers);

    private static bool CommonIssueNumberKindsHaveSharedValue(
        IReadOnlyCollection<IssueNumber> nameIssueNumbers,
        IReadOnlyCollection<IssueNumber> galleryIssueNumbers)
        => nameIssueNumbers
            .Select(x => x.Kind)
            .Intersect(galleryIssueNumbers.Select(x => x.Kind), StringComparer.Ordinal)
            .All(kind => IssueNumbersOf(nameIssueNumbers, kind).Any(IssueNumbersOf(galleryIssueNumbers, kind).Contains));

    private static bool UnmarkedIssueNumbersDoNotConflict(
        IReadOnlyCollection<IssueNumber> unmarkedSide,
        IReadOnlyCollection<IssueNumber> otherSide)
    {
        if (unmarkedSide.Any(x => x.Kind != GenericIssueNumberKind)
            || otherSide.None(x => x.Kind != GenericIssueNumberKind))
            return true;

        var unmarkedValues = IssueNumbersOf(unmarkedSide, GenericIssueNumberKind).ToList();

        return unmarkedValues.None() || otherSide.Select(x => x.Value).Any(unmarkedValues.Contains);
    }

    private static IEnumerable<int> IssueNumbersOf(IReadOnlyCollection<IssueNumber> issueNumbers, string kind)
        => issueNumbers.Where(x => x.Kind == kind).Select(x => x.Value);

    private static int TitleScore(IReadOnlyCollection<string> nameTokens, IReadOnlyCollection<string> titleTokens)
    {
        if (nameTokens.SequenceEqual(titleTokens))
            return 3;

        return nameTokens.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(titleTokens.OrderBy(x => x, StringComparer.Ordinal))
            ? 2
            : 1;
    }

    private static int TitleShareScore(int sharedTitleTokens, int nameTokenCount, int titleTokenCount)
        => (int)(20.0 * sharedTitleTokens / (nameTokenCount + titleTokenCount));

    private static int IssueNumberScore(
        IReadOnlyCollection<IssueNumber> nameIssueNumbers,
        IReadOnlyCollection<IssueNumber> galleryIssueNumbers)
    {
        if (nameIssueNumbers.None() && galleryIssueNumbers.None())
            return 1;

        return nameIssueNumbers.Any(x => galleryIssueNumbers.Any(y => IssueNumbersMatch(x, y, nameIssueNumbers, galleryIssueNumbers)))
            ? 2
            : 0;
    }

    private static bool IssueNumbersMatch(
        IssueNumber number,
        IssueNumber other,
        IReadOnlyCollection<IssueNumber> numberSide,
        IReadOnlyCollection<IssueNumber> otherSide)
        => number.Value == other.Value
           && (number.Kind == other.Kind
               || number.Kind == GenericIssueNumberKind && numberSide.None(x => x.Kind != GenericIssueNumberKind)
               || other.Kind == GenericIssueNumberKind && otherSide.None(x => x.Kind != GenericIssueNumberKind));

    private static bool HasLanguage(KoakumaMetadata metadata, string language)
        => metadata.Languages.Any(x => x.Name.Equals(language, StringComparison.OrdinalIgnoreCase));

    private SearchResult ToMetadata(Image image, KoakumaMetadata chosenMetadata)
    {
        var tags = MapTags(chosenMetadata, image.Md5, image.FileName)
            .DistinctBy(x => $"{x.Type}{x.Name}{x.Value}")
            .ToList();

        return new Metadata(image, SearchEngineType, true, tags, [], chosenMetadata.FileIdFromSource);
    }

    private static IEnumerable<Tag> MapTags(KoakumaMetadata metadata, string imageMd5, string fileName)
    {
        yield return ToTag("LocalMeta", "BooruPostId", metadata.FileIdFromSource);
        yield return ToTag("LocalMeta", "Md5", imageMd5);
        yield return ToTag("Copyright", metadata.Title.ToLower());

        if (!string.IsNullOrWhiteSpace(metadata.Publisher))
            yield return ToTag("General", metadata.Publisher.ToLower());

        yield return ToTag("LocalMeta", "PostedDateTime", metadata.PostedAt.ToString(Constants.DateTimeFormat));

        foreach (var tag in metadata.Tags)
        {
            if (tag.Type == KoakumaType.Language)
                yield return ToTag("Meta", tag.Name);

            else if (tag.Type == KoakumaType.Parody)
                yield return ToTag("Copyright", tag.Name);

            else if (tag.Type == KoakumaType.Circle)
                yield return ToTag("Artist", tag.Name);

            else if (tag.Type == KoakumaType.Artist)
                yield return ToTag("Artist", tag.Name);

            else if (tag.Type == KoakumaType.Other)
                yield return ToTag("Meta", tag.Name);

            else if (tag.Type == KoakumaType.Mixed)
                yield return ToTag("General", tag.Name);

            else if (tag.Type == KoakumaType.Character)
                yield return ToTag("Character", FlipCharacterName(tag.Name));

            else
            {
                yield return ToTag("General", tag.Name);

                if (tag.Type == KoakumaType.Male)
                    yield return ToTag("General", $"male:{tag.Name}");

                if (tag.Type == KoakumaType.Female)
                    yield return ToTag("General", $"female:{tag.Name}");
            }
        }
    }

    private static Tag ToTag(string type, string name, string? value = null)
        => new(type, HttpUtility.HtmlDecode(name), HttpUtility.HtmlDecode(value));

    private static string FlipCharacterName(string name)
    {
        var split = name.Split(' ');
        return split.Length == 2 ? $"{split[1]} {split[0]}" : name;
    }

    public Task<LoadedTagsHistory> LoadChangesForTagsSinceHistoryId(int historyId, CancellationToken ct)
        => Task.FromResult(new LoadedTagsHistory([], historyId));

    public Task<LoadedNotesHistory> LoadChangesForNotesSince(DateTimeOffset lastProcessedNoteUpdateAt)
        => Task.FromResult(new LoadedNotesHistory([], lastProcessedNoteUpdateAt));

    private record FileNameParts(string Name)
    {
        public IReadOnlyList<string> TitleTokens { get; } = KoakumaWorkName.TitleTokens(Name);

        public IReadOnlyList<string> BracketTokens { get; } = KoakumaWorkName.BracketTokens(Name);

        public IReadOnlyCollection<IssueNumber> IssueNumbers { get; } = KoakumaWorkName.IssueNumbers(Name);
    }

    private record GalleryCandidate(
        KoakumaMetadata Metadata,
        bool IsSameWork,
        (int Title, int TitleShare, int IssueNumber, int Author, int RequestedLanguage, int DefaultEnglish, int DefaultJapanese, int Tags) Rank);

    [GeneratedRegex(@"(?:(\([^)]*?\)|\[[^]]*?\]|\{[^}]*?\})(?=\s*(?:(?:\([^)]*?\)|\[[^]]*?\]|\{[^}]*?\})\s*)*$))", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex NameCleanRegex();
}
