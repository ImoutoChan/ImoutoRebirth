using AwesomeAssertions;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using Xunit;

namespace ImoutoRebirth.Lilin.Domain.Tests;

public class FileAlternativeSourcesTests
{
    private static readonly int Danbooru = WellKnownTagSources.Danbooru.Id;
    private static readonly int Rule34 = WellKnownTagSources.Rule34.Id;

    private readonly Guid _fileId = Guid.NewGuid();
    private readonly Guid _first = Guid.NewGuid();
    private readonly Guid _second = Guid.NewGuid();

    [Fact]
    public void OwnTagsAndNotesTakePrecedenceOverAlternativeMatches()
    {
        // arrange
        var tag = new FileTag(_fileId, Guid.NewGuid(), null, Danbooru);
        var note = new FileNote(_fileId, "note", 0, 0, 1, 1, Rule34, "1");
        var file = new FileInfo([tag], [note], _fileId);
        var sources = new FileAlternativeSources(
            [new(Danbooru, _first, 0), new(Rule34, _second, 1)],
            new Dictionary<int, Guid>());

        // act
        var changes = sources.SelectChanges(file, null);

        // assert
        changes.Should().BeEmpty();
    }

    [Fact]
    public void SelectsLowestPositionWithAMatchForEachSite()
    {
        // arrange
        var file = new FileInfo([], [], _fileId);
        var sources = new FileAlternativeSources(
            [new(Danbooru, _second, 1), new(Rule34, _second, 1), new(Danbooru, _first, 0)],
            new Dictionary<int, Guid>());

        // act
        var changes = sources.SelectChanges(file, null);

        // assert
        changes.Should().BeEquivalentTo(
            [new AlternativeChange(Danbooru, _first), new AlternativeChange(Rule34, _second)]);
    }

    [Fact]
    public void ReplacesAppliedAlternativeAndClearsOnlySourcesWithoutMatches()
    {
        // arrange
        var tag = new FileTag(_fileId, Guid.NewGuid(), null, Danbooru);
        var file = new FileInfo([tag], [], _fileId);
        var sources = new FileAlternativeSources(
            [new(Danbooru, _first, 0)],
            new Dictionary<int, Guid> { [Danbooru] = _second, [Rule34] = _second });

        // act
        var changes = sources.SelectChanges(file, null);

        // assert
        changes.Should().BeEquivalentTo(
            [new AlternativeChange(Danbooru, _first), new AlternativeChange(Rule34, null)]);
    }

    [Fact]
    public void OnlyAnUpdateToTheCurrentWinnerRequiresReapplyingUnchangedPriority()
    {
        // arrange
        var file = new FileInfo([], [], _fileId);
        var sources = new FileAlternativeSources(
            [new(Rule34, _first, 0), new(Rule34, _second, 1)],
            new Dictionary<int, Guid> { [Rule34] = _first });

        // act
        var sameOrder = sources.SelectChanges(file, null);
        var hiddenUpdate = sources.SelectChanges(file, _second);
        var winnerUpdate = sources.SelectChanges(file, _first);

        // assert
        sameOrder.Should().BeEmpty();
        hiddenUpdate.Should().BeEmpty();
        winnerUpdate.Should().ContainSingle().Which.Should().Be(new AlternativeChange(Rule34, _first));
    }
}
