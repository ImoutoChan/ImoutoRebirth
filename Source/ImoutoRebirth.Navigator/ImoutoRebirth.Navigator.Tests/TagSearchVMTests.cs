using System.Net.Http;
using AwesomeAssertions;
using CommunityToolkit.Mvvm.Messaging;
using ImoutoRebirth.Navigator.Services.Tags;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.ViewModel;
using Moq;
using Xunit;
using Api = ImoutoRebirth.Lilin.WebApi.Client;
using TagSearchScope = ImoutoRebirth.Lilin.WebApi.Client.TagSearchScope;

namespace ImoutoRebirth.Navigator.Tests;

public class TagSearchVMTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SelectingAndEditingOneScopeDoesNotModifyTheOther(bool presetFirst)
    {
        // arrange
        var tag = CreateTag("Favorite");
        using var http = new HttpClient();
        var vm = CreateSearch(tag, http);

        // act
        if (presetFirst)
            await vm.SelectStaticTagCommand.ExecuteAsync("Favorite");

        vm.Receive(new(tag, null));
        await vm.SelectTagCommand.ExecuteAsync(tag);
        await vm.SelectStaticTagCommand.ExecuteAsync("Favorite");
        await vm.SelectStaticTagCommand.ExecuteAsync("Favorite");

        // assert
        vm.SelectedBindedTags.Should().HaveCount(2);
        var selected = vm.SelectedBindedTags.Last();
        var other = vm.SelectedBindedTags.First();
        selected.Model.BuiltInSourcesOnly.Should().Be(!presetFirst);
        vm.InvertSearchTypeCommand.Execute(selected);
        selected.SearchType.Should().Be(SearchType.Exclude);
        other.SearchType.Should().Be(SearchType.Include);

        vm.UnselectTagCommand.Execute(selected);
        vm.SelectedBindedTags.Single().Should().BeSameAs(other);
    }

    [Fact]
    public async Task HistoryRestoresIndependentCriteriaWithTheirOriginalScopeAndDirection()
    {
        // arrange
        var tag = CreateTag("Rate", true);
        using var http = new HttpClient();
        var vm = CreateSearch(tag, http);
        await vm.SelectStaticTagCommand.ExecuteAsync("Rated5");
        vm.Receive(new(tag, "5"));
        vm.Receive(new(tag, "=5"));
        var preset = vm.SelectedBindedTags.First();
        vm.InvertSearchTypeCommand.Execute(preset);

        // act
        vm.BackToPrevSearchCommand.Execute(null);

        // assert
        var restored = vm.SelectedBindedTags.First();
        restored.Should().NotBeSameAs(preset);
        restored.SearchType.Should().Be(SearchType.Include);
        restored.Value.Should().Be("=5");
        restored.Value = "=4";

        vm.ForwardToNextSearchCommand.Execute(null);
        var entries = vm.SelectedBindedTags.Select(x => x.Model).ToArray().MapToTagSearchEntries();
        entries.Select(x => (x.BuiltInSourcesOnly, x.Value, x.TagSearchScope)).Should().Equal(
            (true, "=5", TagSearchScope.Excluded),
            (false, "=5", TagSearchScope.Included));

        vm.BackToPrevSearchCommand.Execute(null);
        vm.SelectedBindedTags.First().Value.Should().Be("=5");
    }

    private static Tag CreateTag(string name, bool hasValue = false)
        => new(Guid.NewGuid(), name, new(Guid.NewGuid(), "General", 0), [], hasValue, false, 0);

    private static TagSearchVM CreateSearch(Tag tag, HttpClient http)
    {
        var client = new Mock<Api.TagsClient>(http);
        var result = new Api.Tag(0, tag.HasValue, tag.Id, tag.Title, Api.TagOptions.None, [], new(0, tag.Type.Id, "General"));
        client.Setup(x => x.SearchTagsAsync(It.IsAny<Api.TagsSearchQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([result]);
        return new TagSearchVM(new TagService(client.Object), new StrongReferenceMessenger());
    }
}
