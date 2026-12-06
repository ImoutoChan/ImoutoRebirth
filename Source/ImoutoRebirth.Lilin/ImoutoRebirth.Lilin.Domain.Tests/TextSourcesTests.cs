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
        var names = WellKnownTagSources.All.OrderBy(x => x.Id).Select(x => (x.Id, x.Name));
        names.Should().Equal(
            (0, "Yandere"),
            (1, "Danbooru"),
            (2, "Sankaku"),
            (3, "Manual"),
            (4, "Gelbooru"),
            (5, "Rule34"),
            (6, "ExHentai"),
            (7, "Schale"),
            (8, "Lamia"));

        WellKnownTagSources.All.Should().OnlyContain(x => x.IsBuiltIn && !x.IsArchived);
        Enumerable.Range(0, 10).Where(WellKnownTagSources.IsTrackedByMeido).Should().Equal(0, 1, 2, 4, 5, 6, 7);
    }

    [Fact]
    public void AddSkipsLegacyIdsAndPermitsDuplicateNames()
    {
        var sources = new TextSources([.. WellKnownTagSources.All, new(9, "Legacy", IsArchived: true)]);
        var first = sources.Add("  Manual  ");
        var second = sources.Add("Manual");

        first.Id.Should().Be(10);
        second.Id.Should().Be(11);
        first.Name.Should().Be(second.Name);
        first.IsBuiltIn.Should().BeFalse();
    }

    [Fact]
    public void NamesAreTrimmedBeforeCheckingTheirLength()
    {
        var sources = new TextSources(WellKnownTagSources.All);
        var name = new string('a', 128);
        var created = sources.Add($" {name} ");
        created.Name.Should().Be(name);

        sources.Update(created.Id, " Updated ", true);
        var updated = sources.Sources.Single(x => x.Id == created.Id);
        updated.Name.Should().Be("Updated");
        Assert.Throws<DomainException>(() => sources.ValidateIds([updated.Id]));
        sources.ValidateIds([updated.Id], allowArchived: true);

        foreach (var invalidName in new[] { "", "  ", name + "x" })
        {
            Assert.Throws<DomainException>(() => sources.Add(invalidName));
            Assert.Throws<DomainException>(() => sources.Update(updated.Id, invalidName, false));
        }

        sources.Sources.Single(x => x.Id == updated.Id).Should().Be(updated);
    }
}
