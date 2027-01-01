using AwesomeAssertions;
using ImoutoRebirth.Common;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using Xunit;

namespace ImoutoRebirth.Lilin.Domain.Tests;

public class TextSourcesTests
{
    [Fact]
    public void BuiltInIdsAndMeidoSourcesStayStable()
    {
        // act
        var names = WellKnownTagSources.All.OrderBy(x => x.Id).Select(x => (x.Id, x.Name));

        // assert
        names.Should().Equal(
            (0, "Yandere"),
            (1, "Danbooru"),
            (2, "Sankaku"),
            (3, "Manual"),
            (4, "Gelbooru"),
            (5, "Rule34"),
            (6, "ExHentai"),
            (7, "Koakuma"),
            (8, "Lamia"));

        WellKnownTagSources.All.Should().OnlyContain(x => x.IsBuiltIn && !x.IsArchived);
        Enumerable.Range(0, 10).Where(WellKnownTagSources.IsTrackedByMeido).Should().Equal(0, 1, 2, 4, 5, 6, 7);
    }

    [Fact]
    public void AddRejectsDuplicateNamesAndSkipsOccupiedIds()
    {
        // arrange
        var sources = new TextSources([.. WellKnownTagSources.All, new(9, "Legacy", IsArchived: true)]);

        // act
        var created = sources.Add("Agent");

        // assert
        sources.Invoking(x => x.Add("  manual  ")).Should().ThrowExactly<TagSourceNameAlreadyExistsException>();
        sources.Invoking(x => x.Add("LEGACY")).Should().ThrowExactly<TagSourceNameAlreadyExistsException>();
        sources.Invoking(x => x.Add("agent")).Should().ThrowExactly<TagSourceNameAlreadyExistsException>();

        created.Id.Should().Be(10);
        sources.Sources.Should().HaveCount(WellKnownTagSources.All.Count + 2);
    }

    [Fact]
    public void RenameRejectsAnotherSourcesNameAndAllowsUpdatingItsOwnName()
    {
        // arrange
        var sources = new TextSources(WellKnownTagSources.All);
        var source = sources.Add("Agent");
        var other = sources.Add("Other");

        // act
        sources.Invoking(x => x.Update(source.Id, " other ", true))
            .Should().ThrowExactly<TagSourceNameAlreadyExistsException>();
        sources.Invoking(x => x.Update(source.Id, "lamia", true))
            .Should().ThrowExactly<TagSourceNameAlreadyExistsException>();
        sources.Sources.Single(x => x.Id == source.Id).Should().Be(source);

        sources.Update(other.Id, "OTHER", true);

        // assert
        sources.Sources.Single(x => x.Id == other.Id).Should().Be(other with { Name = "OTHER", IsArchived = true });
    }

    [Fact]
    public void NamesAreTrimmedBeforeCheckingTheirLength()
    {
        // arrange
        var sources = new TextSources(WellKnownTagSources.All);
        var name = new string('a', 128);

        // act
        var created = sources.Add($" {name} ");

        // assert
        created.Name.Should().Be(name);

        sources.Update(created.Id, " Updated ", true);
        var updated = sources.Sources.Single(x => x.Id == created.Id);
        updated.Name.Should().Be("Updated");
        sources.Invoking(x => x.ValidateIds([updated.Id])).Should().ThrowExactly<DomainException>();
        sources.ValidateIds([updated.Id], allowArchived: true);

        foreach (var invalidName in new[] { "", "  ", name + "x" })
        {
            sources.Invoking(x => x.Add(invalidName)).Should().ThrowExactly<DomainException>();
            sources.Invoking(x => x.Update(updated.Id, invalidName, false)).Should().ThrowExactly<DomainException>();
        }

        sources.Sources.Single(x => x.Id == updated.Id).Should().Be(updated);
    }
}
