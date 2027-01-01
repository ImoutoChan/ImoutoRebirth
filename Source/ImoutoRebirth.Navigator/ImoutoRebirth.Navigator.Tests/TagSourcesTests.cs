using System.Net.Http;
using System.Text.Json;
using AwesomeAssertions;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Services.Tags;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.ViewModel;
using ImoutoRebirth.Navigator.ViewModel.SettingsSlice;
using Moq;
using Xunit;
using Tag = ImoutoRebirth.Navigator.Services.Tags.Model.Tag;

namespace ImoutoRebirth.Navigator.Tests;

public class TagSourcesTests
{
    [Fact]
    public async Task FailedRefreshAfterCreateKeepsTheNewIdAndDoesNotRepeatThePost()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var created = new TagSource(9, false, false, "Agent");
        var pending = new TaskCompletionSource<TagSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Setup(x => x.CreateTagSourceAsync(It.IsAny<CreateTagSourceCommand>())).Returns(pending.Task);
        client.Setup(x => x.GetTagSourcesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException());
        client.Setup(x => x.UpdateTagSourceAsync(created.Id, It.IsAny<UpdateTagSourceRequest>())).Returns(Task.CompletedTask);
        var vm = new TagSourcesVM(client.Object) { Name = "Agent" };

        // act
        var saving = vm.SaveCommand.ExecuteAsync(null);
        vm.CanEdit.Should().BeFalse();
        vm.IsIdle.Should().BeFalse();
        pending.SetResult(created);
        await saving;

        // assert
        vm.SelectedSource.Should().BeSameAs(created);
        vm.Sources.Should().ContainSingle();
        vm.CanEdit.Should().BeTrue();
        vm.Error.Should().Contain("load");
        await vm.SaveCommand.ExecuteAsync(null);
        client.Verify(x => x.CreateTagSourceAsync(It.IsAny<CreateTagSourceCommand>()), Times.Once);
        client.Verify(x => x.UpdateTagSourceAsync(created.Id, It.IsAny<UpdateTagSourceRequest>()), Times.Once);
    }

    [Fact]
    public async Task ConflictingNameKeepsTheDraftAndExplainsTheError()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var source = new TagSource(9, false, false, "Agent");
        var archived = new TagSource(10, true, false, "Proposed name");
        var vm = new TagSourcesVM(client.Object)
        {
            Sources = [source, archived],
            SelectedSource = source,
            Name = " PROPOSED NAME "
        };

        // act
        await vm.SaveCommand.ExecuteAsync(null);

        // assert
        vm.Error.Should().Be("A tag source with this name already exists.");
        vm.Name.Should().Be(" PROPOSED NAME ");
        vm.SelectedSource.Should().BeSameAs(source);
        vm.IsIdle.Should().BeTrue();
        client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RenamingKeepsTheArchiveStateWhenRefreshFails()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var source = new TagSource(9, true, false, "Agent");
        var other = new TagSource(10, false, false, "Other");
        client.Setup(x => x.GetTagSourcesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException());
        client.Setup(x => x.UpdateTagSourceAsync(source.Id, It.IsAny<UpdateTagSourceRequest>())).Returns(Task.CompletedTask);
        var vm = new TagSourcesVM(client.Object)
        {
            Sources = [source, other],
            SelectedSource = source,
            Name = " Reviewed "
        };

        // act
        await vm.SaveCommand.ExecuteAsync(null);

        // assert
        vm.Error.Should().Contain("load");
        vm.SelectedSource = other;
        vm.SelectedSource = vm.Sources.Single(x => x.Id == source.Id);
        vm.Name.Should().Be("Reviewed");
        vm.SelectedSource!.IsArchived.Should().BeTrue();
        await vm.SaveCommand.ExecuteAsync(null);
        client.Verify(
            x => x.UpdateTagSourceAsync(source.Id, It.Is<UpdateTagSourceRequest>(r => r.Name == "Reviewed" && r.IsArchived)),
            Times.Exactly(2));
    }

    [Theory]
    [InlineData(false, "Archive", "Restore")]
    [InlineData(true, "Restore", "Archive")]
    public async Task ArchiveActionPreservesTheSavedNameAndUnsavedDraft(bool isArchived, string action, string nextAction)
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var source = new TagSource(9, isArchived, false, "Agent");
        var updated = new TagSource(source.Id, !isArchived, false, source.Name);
        client.Setup(x => x.UpdateTagSourceAsync(source.Id, It.IsAny<UpdateTagSourceRequest>())).Returns(Task.CompletedTask);
        client.Setup(x => x.GetTagSourcesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([updated]);
        var vm = new TagSourcesVM(client.Object) { Sources = [source], SelectedSource = source, Name = "Draft" };

        // act
        vm.ArchiveActionLabel.Should().Be(action);
        await vm.ChangeArchiveCommand.ExecuteAsync(null);

        // assert
        vm.ArchiveActionLabel.Should().Be(nextAction);
        vm.SelectedSource.Should().BeSameAs(updated);
        vm.Name.Should().Be("Draft");
        client.Verify(
            x => x.UpdateTagSourceAsync(source.Id, It.Is<UpdateTagSourceRequest>(r => r.Name == source.Name && r.IsArchived != isArchived)),
            Times.Once);
    }

    [Fact]
    public async Task BuiltInSourceHasNoEditOrArchiveAction()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var vm = new TagSourcesVM(client.Object) { SelectedSource = new TagSource(3, false, true, "Manual") };

        // assert
        vm.ShowEditor.Should().BeFalse();
        vm.IsCustomSource.Should().BeFalse();
        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        vm.ChangeArchiveCommand.CanExecute(null).Should().BeFalse();
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.ChangeArchiveCommand.ExecuteAsync(null);

        client.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(3, true, true, true)]
    [InlineData(1, true, false, false)]
    [InlineData(8, true, false, false)]
    [InlineData(9, false, true, false)]
    public void TagsFromCustomSourcesCanBeUnboundButNotIncremented(
        int sourceId,
        bool isBuiltIn,
        bool expectedCanUnbind,
        bool expectedIsEditable)
    {
        // arrange
        var source = new FileTagSourceInfo(sourceId, "Agent", isBuiltIn);
        var fileTag = CreateFileTag("Counter", "Counter:1", source, isCounter: true);
        var vm = new BindedTagVM(fileTag, fileTag.FileId, null);

        // assert
        fileTag.CanUnbind.Should().Be(expectedCanUnbind);
        vm.CanUnbind.Should().Be(expectedCanUnbind);
        fileTag.IsEditable.Should().Be(expectedIsEditable);
        vm.CanIncrementCounter.Should().Be(expectedIsEditable);
    }

    [Fact]
    public void TextWithACounterPrefixIsNotACounter()
    {
        // arrange
        var fileTag = CreateFileTag("Text", "Counter:1", FileTagSourceInfo.Manual);
        var vm = new BindedTagVM(fileTag, fileTag.FileId, null);

        // assert
        vm.IsCounterTag.Should().BeFalse();
        vm.Title.Should().Contain("Counter:1");
        vm.IncrementCounterCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("Counter:1", true, 1, true)]
    [InlineData("Counter:1", false, 1, false)]
    [InlineData("Counter:invalid", true, null, false)]
    [InlineData("Counter:2147483647", true, int.MaxValue, false)]
    public void OnlyManualCountersWithValidValuesCanBeIncremented(
        string value,
        bool manual,
        int? expectedCount,
        bool canIncrement)
    {
        // arrange
        var source = manual ? FileTagSourceInfo.Manual : new FileTagSourceInfo(9, "Manual", false);
        var tag = new BindedTagVM(CreateFileTag("Counter", value, source, isCounter: true), Guid.NewGuid(), null);

        // assert
        tag.CounterCount.Should().Be(expectedCount);
        tag.IncrementCounterCommand.CanExecute(null).Should().Be(canIncrement);
    }

    [Fact]
    public void UgoiraDelaysOnlyUseBuiltInTags()
    {
        // arrange
        var custom = CreateFileTag("UgoiraFrameData", "invalid", new FileTagSourceInfo(9, "Manual", false));
        var manual = CreateFileTag("UgoiraFrameData", """{"data":[{"delay":50,"file":"1.jpg"}]}""", FileTagSourceInfo.Manual);

        // assert
        UgoiraFrameData.GetDelays([custom]).Should().BeNull();
        UgoiraFrameData.GetDelays([custom, manual])!.Single().Delay.Should().Be(50);
    }

    [Fact]
    public void LegacyResponseWithoutSourceDetailsStillResolvesManual()
    {
        // arrange
        const string json = """
            {
              "tags": [
                {
                  "source": "Manual",
                  "tag": { "name": "Test", "synonyms": [], "type": { "name": "General" } }
                }
              ],
              "notes": [{ "source": "Danbooru", "sourceId": "42", "label": "Note" }]
            }
            """;

        // act
        var response = JsonSerializer.Deserialize<DetailedFileInfo>(json)!;

        // assert
        response.Tags.MapToModel().Single().Source.Should().Be(FileTagSourceInfo.Manual);
        response.Notes.MapToModel().Single().Source.Should().Be(FileTagSource.Danbooru);
    }

    private static FileTag CreateFileTag(
        string name,
        string value,
        FileTagSourceInfo source,
        bool isCounter = false)
    {
        var tag = new Tag(Guid.NewGuid(), name, new(Guid.NewGuid(), "General", 0), [], true, isCounter, 0);
        return new FileTag(Guid.NewGuid(), tag, value, source);
    }
}
