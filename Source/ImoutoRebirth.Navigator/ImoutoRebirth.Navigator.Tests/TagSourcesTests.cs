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
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var created = new TagSource(9, false, false, "Agent");
        var pending = new TaskCompletionSource<TagSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Setup(x => x.CreateTagSourceAsync(It.IsAny<CreateTagSourceCommand>())).Returns(pending.Task);
        client.Setup(x => x.GetTagSourcesAsync()).ThrowsAsync(new HttpRequestException());
        client.Setup(x => x.UpdateTagSourceAsync(created.Id, It.IsAny<UpdateTagSourceRequest>())).Returns(Task.CompletedTask);
        var vm = new TagSourcesVM(client.Object) { Name = "Agent" };

        var saving = vm.SaveCommand.ExecuteAsync(null);
        vm.CanEdit.Should().BeFalse();
        vm.IsIdle.Should().BeFalse();
        pending.SetResult(created);
        await saving;

        vm.SelectedSource.Should().BeSameAs(created);
        vm.Sources.Should().ContainSingle();
        vm.CanEdit.Should().BeTrue();
        vm.Error.Should().Contain("load");
        await vm.SaveCommand.ExecuteAsync(null);
        client.Verify(x => x.CreateTagSourceAsync(It.IsAny<CreateTagSourceCommand>()), Times.Once);
        client.Verify(x => x.UpdateTagSourceAsync(created.Id, It.IsAny<UpdateTagSourceRequest>()), Times.Once);
    }

    [Fact]
    public async Task FailedRefreshAfterUpdateKeepsTheSavedNameAndArchiveState()
    {
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var source = new TagSource(9, false, false, "Agent");
        var other = new TagSource(10, false, false, "Other");
        client.Setup(x => x.GetTagSourcesAsync()).ThrowsAsync(new HttpRequestException());
        client.Setup(x => x.UpdateTagSourceAsync(source.Id, It.IsAny<UpdateTagSourceRequest>())).Returns(Task.CompletedTask);
        var vm = new TagSourcesVM(client.Object)
        {
            Sources = [source, other],
            SelectedSource = source,
            Name = " Reviewed ",
            IsArchived = true
        };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.Should().Contain("load");
        vm.SelectedSource = other;
        vm.SelectedSource = vm.Sources.Single(x => x.Id == source.Id);
        vm.Name.Should().Be("Reviewed");
        vm.IsArchived.Should().BeTrue();
        await vm.SaveCommand.ExecuteAsync(null);
        client.Verify(
            x => x.UpdateTagSourceAsync(source.Id, It.Is<UpdateTagSourceRequest>(r => r.Name == "Reviewed" && r.IsArchived)),
            Times.Exactly(2));
    }

    [Fact]
    public void TextWithACounterPrefixIsNotACounter()
    {
        var fileTag = CreateFileTag("Text", "Counter:1", FileTagSourceInfo.Manual);
        var vm = new BindedTagVM(fileTag, fileTag.FileId, null);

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
        var source = manual ? FileTagSourceInfo.Manual : new FileTagSourceInfo(9, "Manual", false);
        var tag = new BindedTagVM(CreateFileTag("Counter", value, source, isCounter: true), Guid.NewGuid(), null);

        tag.CounterCount.Should().Be(expectedCount);
        tag.IncrementCounterCommand.CanExecute(null).Should().Be(canIncrement);
    }

    [Fact]
    public void UgoiraDelaysOnlyUseBuiltInTags()
    {
        var custom = CreateFileTag("UgoiraFrameData", "invalid", new FileTagSourceInfo(9, "Manual", false));
        var manual = CreateFileTag("UgoiraFrameData", """{"data":[{"delay":50,"file":"1.jpg"}]}""", FileTagSourceInfo.Manual);

        UgoiraFrameData.GetDelays([custom]).Should().BeNull();
        UgoiraFrameData.GetDelays([custom, manual])!.Single().Delay.Should().Be(50);
    }

    [Fact]
    public void LegacyResponseWithoutSourceDetailsStillResolvesManual()
    {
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

        var response = JsonSerializer.Deserialize<DetailedFileInfo>(json)!;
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
