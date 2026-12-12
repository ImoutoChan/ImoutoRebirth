using AwesomeAssertions;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TagTypeAggregate;
using Xunit;

namespace ImoutoRebirth.Lilin.Domain.Tests;

public class TagMetadataTests
{
    [Fact]
    public void ApplyingMetadataPreservesExistingSynonymsAndRequiresNoFurtherUpdate()
    {
        // arrange
        var type = new TagType(Guid.NewGuid(), "General", 0);
        var tag = Tag.Create(type, "example", false, ["old"], TagOptions.None);
        var metadata = new TagMetadata(true, ["new"], TagOptions.Counter);

        // act
        var changed = tag.NeedsUpdate(metadata);
        tag.UpdateMetadata(metadata);

        // assert
        changed.Should().BeTrue();
        tag.HasValue.Should().BeTrue();
        tag.Options.Should().Be(TagOptions.Counter);
        tag.Synonyms.Should().BeEquivalentTo(["old", "new"]);
        tag.NeedsUpdate(metadata).Should().BeFalse();
    }

    [Fact]
    public void MissingSynonymsDoNotChangeAnExistingValuelessTag()
    {
        // arrange
        var type = new TagType(Guid.NewGuid(), "General", 0);
        var tag = Tag.Create(type, "example", false, ["existing"], TagOptions.None);
        var metadata = new TagMetadata(false, null, TagOptions.None);

        // act
        var changed = tag.NeedsUpdate(metadata);

        // assert
        changed.Should().BeFalse();
    }
}
