using System.IO;
using System.Windows;
using ImoutoRebirth.Navigator.ViewModel.ListEntries;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class EntryVMFactoryTests
{
    [Fact]
    public void BatchAppliesOverridesInOrderAndSkipsInvalidRules()
    {
        // arrange
        var factory = new EntryVMFactory(@"old->staging;;;invalid;;;staging->gallery;;;a->b->c");
        var size = new Size(256, 256);

        // act
        var first = factory.CreateListEntry(@"old\first.GIF", size);
        var second = factory.CreateListEntry(@"old\second.WebP", size);

        // assert
        Assert.Equal(Path.GetFullPath(@"gallery\first.GIF"), first?.Path);
        Assert.Equal(ListEntryType.Gif, first?.Type);
        Assert.Equal(Path.GetFullPath(@"gallery\second.WebP"), second?.Path);
        Assert.Equal(ListEntryType.WebP, second?.Type);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoOverridesPreservesNormalizedImagePathAndId(string? overrides)
    {
        // arrange
        var factory = new EntryVMFactory(overrides);
        var id = Guid.NewGuid();
        var path = Path.Combine("gallery", "..", "second.PNG");

        // act
        var entry = factory.CreateListEntry(path, new Size(128, 128), id);

        // assert
        Assert.Equal(Path.GetFullPath(path), entry?.Path);
        Assert.Equal(id, entry?.DbId);
        Assert.Equal(ListEntryType.Png, entry?.Type);
    }
}
