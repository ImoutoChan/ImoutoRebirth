using AwesomeAssertions;
using ImoutoRebirth.Arachne.Core.Models;
using ImoutoRebirth.Arachne.Infrastructure.Koakuma;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure.Koakuma;

public class KoakumaSearchEngineTests
{
    private const string ImageMd5 = "d41d8cd98f00b204e9800998ecf8427e";

    [Theory]
    [InlineData("My Wife Started Experimenting Vol. IV", "My Wife Started Experimenting Vol. II", "[Yabitsu Touge] My Wife Started Experimenting Vol. II.cbz")]
    [InlineData("My Wife Started Experimenting Vol. 3", "My Wife Started Experimenting Vol. 2", "[Yabitsu Touge] My Wife Started Experimenting Vol.-2.cbz")]
    [InlineData("My Wife Started Experimenting Vol. XIV", "My Wife Started Experimenting Vol. 13", "[Yabitsu Touge] My Wife Started Experimenting Vol. XIII.cbz")]
    [InlineData("My Wife Started Experimenting Part 3", "My Wife Started Experimenting Part 2", "[Yabitsu Touge] My Wife Started Experimenting Part 2.cbz")]
    [InlineData("My Wife Started Experimenting Ch. 11", "My Wife Started Experimenting Ch. 10", "[Yabitsu Touge] My Wife Started Experimenting chn 10.cbz")]
    [InlineData("Something Chapter 2", "Something Vol. 2", "Something Vol. 2.cbz")]
    [InlineData("My Wife Started Experimenting", "My Wife Started Experimenting Vol. 5", "[Yabitsu Touge] My Wife Started Experimenting 5.cbz")]
    public async Task Search_PicksTheGalleryWithTheMatchingIssueNumber(string wrongTitle, string expectedTitle, string fileName)
    {
        // arrange
        var engine = CreateEngine(
            Gallery(11, wrongTitle, (KoakumaType.Circle, "yabitsu touge")),
            Gallery(12, expectedTitle, (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, fileName));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("12");
    }

    [Theory]
    [InlineData("My Wife Started Experimenting Vol. IV", "[Yabitsu Touge] My Wife Started Experimenting Vol. II.cbz")]
    [InlineData("My Wife Started Experimenting Vol. II", "[Yabitsu Touge] My Wife Started Experimenting Vol. I.cbz")]
    [InlineData("My Wife Started Experimenting Vol. 3", "[Yabitsu Touge] My Wife Started Experimenting Vol.-2.cbz")]
    [InlineData("My Wife Started Experimenting Vol. 4", "[Yabitsu Touge] My Wife Started Experimenting [Vol. 5].cbz")]
    [InlineData("My Wife Started Experimenting [Vol. 3]", "[Yabitsu Touge] My Wife Started Experimenting [Vol. 2].cbz")]
    [InlineData("My Wife Started Experimenting 6", "[Yabitsu Touge] My Wife Started Experimenting 5.cbz")]
    [InlineData("Something Vol. 6", "Something 5.cbz")]
    [InlineData("Something 6", "Something Vol. 5.cbz")]
    [InlineData("Something 3", "Something Vol. II.cbz")]
    [InlineData("Something 3", "Something [Vol. 2].cbz")]
    [InlineData("Something 6 [2025]", "Something 5 [2025].cbz")]
    [InlineData("Project 2025 Vol. 3", "Project 2025 Vol. 2.cbz")]
    [InlineData("Series 2 Chapter 6", "Series 2 Chapter 5.cbz")]
    public async Task Search_ReportsNotFoundWhenIssueNumbersConflict(string galleryTitle, string fileName)
    {
        // arrange
        var engine = CreateEngine(GalleryWithRawTitle(20, galleryTitle, (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, fileName));

        // assert
        result.Should().BeOfType<Metadata>().Which.IsFound.Should().BeFalse();
    }

    [Theory]
    [InlineData("My Wife Started Experimenting Vol. II", "[Yabitsu Touge] My Wife Started Experimenting Vol. 2.cbz")]
    [InlineData("My Wife Started Experimenting Vol. 5", "[Yabitsu Touge] My Wife Started Experimenting [Vol. 5].cbz")]
    [InlineData("Something [Vol. 3]", "Something [Vol. 3].cbz")]
    [InlineData("Something Vol. 5", "Something 5.cbz")]
    [InlineData("Something Vol. II", "Something 2.cbz")]
    [InlineData("My Wife Started Experimenting Vol. V", "[Yabitsu Touge] My Wife Started Experimenting Vol. IIII.cbz")]
    [InlineData("My Wife Started Experimenting \uFF12", "[Yabitsu Touge] My Wife Started Experimenting.cbz")]
    [InlineData("(C90) [Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting Vol. 8", "(C81) [Yabitsu Touge (Mahiro Ootori)] My Wife Started Experimenting Vol. 8.cbz")]
    [InlineData("Something Vol. 5 [2024]", "Something Vol. 5 [2025].cbz")]
    [InlineData("Something 5 [1280x720]", "Something 5 [1920x1080].cbz")]
    [InlineData("Something Vol. 5 [120 pages]", "Something Vol. 5 [100 pages].cbz")]
    [InlineData("Project 2024", "Project 2024.cbz")]
    [InlineData("1984", "1984.cbz")]
    [InlineData("My Wife Started Experimenting 5 (C109)", "[Yabitsu Touge] My Wife Started Experimenting 5.cbz")]
    [InlineData("Summer Vacation Memories Lost", "Summer Vacation.cbz")]
    [InlineData("Love Love", "Love Love.cbz")]
    [InlineData("Love Hina", "Love Hina.cbz")]
    [InlineData("Yabitsu Touge Something Ivy Vol. V", "[Yabitsu Touge] Something Vol. Ivy.cbz")]
    [InlineData("Vi Story", "Vi Story.cbz")]
    [InlineData("Li Adventures", "Li Adventures.cbz")]
    public async Task Search_MatchesCompatibleGalleryTitle(string galleryTitle, string fileName)
    {
        // arrange
        var engine = CreateEngine(GalleryWithRawTitle(30, galleryTitle, (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, fileName));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("30");
    }

    [Theory]
    [InlineData("Gohoubi wa Sensei to", "My Wife Started Experimenting 5 [English].cbz")]
    [InlineData("Gohoubi wa Sensei to", "[Yabitsu Touge] My Wife Started Experimenting 5.cbz")]
    [InlineData("Summer Memories", "Summer Vacation.cbz")]
    [InlineData("My Sister", "My Teacher.cbz")]
    [InlineData("Love Story Another Chapter", "Love.cbz")]
    [InlineData("Love Story", "Love Love.cbz")]
    [InlineData("Love", "Love Love Love.cbz")]
    [InlineData("Something", "[Yabitsu Touge] Something Vol. IIII.cbz")]
    [InlineData("Yabitsu Touge (Mahiro Ootori)", "Touge.cbz")]
    [InlineData("Yabitsu Touge (Mahiro Ootori)", "Touge 5.cbz")]
    [InlineData("Project 2025", "Project 2024.cbz")]
    [InlineData("My Wife Started Experimenting 5", "[Yabitsu Touge] [Chinese].cbz")]
    public async Task Search_ReportsNotFoundWhenTitleDoesNotMatch(string galleryTitle, string fileName)
    {
        // arrange
        var engine = CreateEngine(GalleryWithRawTitle(40, galleryTitle, (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, fileName));

        // assert
        result.Should().BeOfType<Metadata>().Which.IsFound.Should().BeFalse();
    }

    [Fact]
    public async Task Search_DoesNotTreatShortLatinWordAsARomanIssueNumber()
    {
        // arrange
        var engine = CreateEngine(
            Gallery(41, "Li Adventures 2", (KoakumaType.Circle, "yabitsu touge")),
            Gallery(42, "Vi Adventures 2", (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, "Vi Adventures 2.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("42");
    }

    [Fact]
    public async Task Search_PrefersExactTitleWordOrderAndCoverage()
    {
        // arrange
        var engine = CreateEngine(
            Gallery(50, "Experimenting Wife Started My 5", (KoakumaType.Circle, "yabitsu touge")),
            Gallery(51, "My Wife Started Experimenting 5 Extra Chapters", (KoakumaType.Circle, "yabitsu touge")),
            Gallery(52, "My Wife Started Experimenting 5", (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("52");
    }

    [Fact]
    public async Task Search_PrefersTheGalleryWithMoreMatchingTitleWords()
    {
        // arrange
        var engine = CreateEngine(
            Gallery(53, "My First", (KoakumaType.Circle, "yabitsu touge")),
            Gallery(54, "My First Summer Vacation Special", (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, "My First Summer Vacation.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("54");
    }

    [Fact]
    public async Task Search_PrefersTheGalleryWhoseTitleMatchesOverOneWithMatchingTags()
    {
        // arrange
        var galleryWithMatchingTags = Gallery(
            60,
            "My Started 5",
            (KoakumaType.Tag, "wife"),
            (KoakumaType.Tag, "experimenting"),
            (KoakumaType.Language, "english"));

        var galleryWithMatchingTitle = Gallery(61, "My Wife Started Experimenting 5", (KoakumaType.Circle, "yabitsu touge"));

        var engine = CreateEngine(galleryWithMatchingTags, galleryWithMatchingTitle);

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("61");
    }

    [Fact]
    public async Task Search_PicksTheGalleryOfTheMatchingAuthorOverTagOrOtherAuthor()
    {
        // arrange
        var otherAuthor = Gallery(70, "My Wife Started Experimenting 5", (KoakumaType.Circle, "atelier hinata"));
        var themeTag = Gallery(71, "My Wife Started Experimenting 5", (KoakumaType.Tag, "wife"), (KoakumaType.Tag, "experimenting"));
        var matchingAuthor = Gallery(72, "My Wife Started Experimenting 5", (KoakumaType.Circle, "yabitsu touge"));

        var engine = CreateEngine(otherAuthor, themeTag, matchingAuthor);

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("72");
    }

    [Fact]
    public async Task Search_PicksRequestedLanguageOverDefaultOrMoreMatchingTags()
    {
        // arrange
        var englishWithTag = Gallery(
            80,
            "My Wife Started Experimenting 5",
            (KoakumaType.Language, "english"),
            (KoakumaType.Circle, "yabitsu touge"),
            (KoakumaType.Tag, "wife"));
        var chinese = Gallery(
            81,
            "My Wife Started Experimenting 5",
            (KoakumaType.Language, "chinese"),
            (KoakumaType.Circle, "yabitsu touge"));

        var engine = CreateEngine(englishWithTag, chinese);

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5 [Chinese].cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("81");
    }

    [Fact]
    public async Task Search_PrefersEnglishThenJapaneseWhenFileNameNamesNoLanguage()
    {
        // arrange
        var chineseWithTag = Gallery(90, "My Wife Started Experimenting", (KoakumaType.Language, "chinese"), (KoakumaType.Tag, "wife"));
        var japanese = Gallery(91, "My Wife Started Experimenting", (KoakumaType.Language, "japanese"));
        var english = Gallery(92, "My Wife Started Experimenting", (KoakumaType.Language, "english"));

        var engineWithEnglish = CreateEngine(chineseWithTag, japanese, english);
        var engineWithoutEnglish = CreateEngine(chineseWithTag, japanese);

        // act
        var englishResult = await engineWithEnglish.Search(new Image(ImageMd5, "My Wife Started Experimenting.cbz"));
        var japaneseResult = await engineWithoutEnglish.Search(new Image(ImageMd5, "My Wife Started Experimenting.cbz"));

        // assert
        englishResult.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("92");
        japaneseResult.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("91");
    }

    [Fact]
    public async Task Search_IgnoresAFileNameGroupThatIsNotALanguage()
    {
        // arrange
        var engine = CreateEngine(
            Gallery(95, "My Wife Started Experimenting", (KoakumaType.Language, "chinese"), (KoakumaType.Circle, "yabitsu touge")),
            Gallery(96, "My Wife Started Experimenting", (KoakumaType.Language, "english"), (KoakumaType.Circle, "yabitsu touge")));

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Ch] My Wife Started Experimenting.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("96");
    }

    [Fact]
    public async Task Search_PicksTheGalleryWithMoreTagsFromTheFileNameWhenTitlesAndLanguageTie()
    {
        // arrange
        var withTag = Gallery(100, "My Wife Started Experimenting", (KoakumaType.Tag, "wife"), (KoakumaType.Tag, "ahegao"));
        var withoutTag = Gallery(101, "My Wife Started Experimenting", (KoakumaType.Tag, "ahegao"));

        var engine = CreateEngine(withoutTag, withTag);

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("100");
    }

    [Fact]
    public async Task Search_KeepsTheLanguageFromFileNameForTheRepeatedSearch()
    {
        // arrange
        var provider = new StubMetadataProvider(
            [
                [],
                [
                    Gallery(110, "My Wife Started Experimenting 5", (KoakumaType.Language, "english"), (KoakumaType.Circle, "yabitsu touge")),
                    Gallery(111, "My Wife Started Experimenting 5", (KoakumaType.Language, "chinese"), (KoakumaType.Circle, "yabitsu touge")),
                ],
            ]);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(new Image(ImageMd5, "[Yabitsu Touge] My Wife Started Experimenting 5 [Chinese].cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.FileIdFromSource.Should().Be("111");
        provider.RequestedNames.Should().HaveCount(2);
    }

    [Fact]
    public async Task Search_DoesNotRepeatTheSearchWhenCleaningChangesNothing()
    {
        // arrange
        var provider = new StubMetadataProvider([]);
        var engine = new KoakumaSearchEngine(provider, NullLogger<KoakumaSearchEngine>.Instance);

        // act
        var result = await engine.Search(new Image(ImageMd5, "My Wife Started Experimenting 5.cbz"));

        // assert
        result.Should().BeOfType<Metadata>().Which.IsFound.Should().BeFalse();
        provider.RequestedNames.Should().ContainSingle();
    }

    private static KoakumaSearchEngine CreateEngine(params KoakumaMetadata[] metadata)
        => new(new StubMetadataProvider([metadata]), NullLogger<KoakumaSearchEngine>.Instance);

    private static KoakumaMetadata Gallery(int galleryId, string title, params (KoakumaType Type, string Name)[] tags)
        => CreateGallery(galleryId, title, title, tags);

    private static KoakumaMetadata GalleryWithRawTitle(int galleryId, string rawTitle, params (KoakumaType Type, string Name)[] tags)
        => CreateGallery(galleryId, rawTitle.Split(['[', '('])[0].Trim(), rawTitle, tags);

    private static KoakumaMetadata CreateGallery(
        int galleryId,
        string title,
        string rawTitle,
        (KoakumaType Type, string Name)[] tags)
    {
        var galleryTags = tags.Select(x => new GalleryTag(x.Type, x.Name)).ToArray();

        return new KoakumaMetadata(
            title,
            galleryTags.Where(x => x.Type is KoakumaType.Artist or KoakumaType.Circle).ToArray(),
            "",
            galleryTags,
            galleryTags.Where(x => x.Type == KoakumaType.Language).ToArray(),
            galleryId,
            new DateTimeOffset(2025, 2, 2, 1, 11, 28, TimeSpan.Zero),
            rawTitle);
    }

    private class StubMetadataProvider : IKoakumaMetadataProvider
    {
        private readonly IReadOnlyCollection<IReadOnlyCollection<KoakumaMetadata>> _searchResults;
        private int _searchIndex;

        public StubMetadataProvider(IReadOnlyCollection<IReadOnlyCollection<KoakumaMetadata>> searchResults)
            => _searchResults = searchResults;

        public List<string> RequestedNames { get; } = [];

        public Task<IReadOnlyCollection<KoakumaMetadata>> SearchAsync(string galleryName)
        {
            RequestedNames.Add(galleryName);

            var results = _searchResults.ElementAtOrDefault(_searchIndex) ?? [];
            _searchIndex++;

            return Task.FromResult(results);
        }
    }
}
