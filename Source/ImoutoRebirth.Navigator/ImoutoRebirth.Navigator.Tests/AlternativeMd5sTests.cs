using System.Net.Http;
using AwesomeAssertions;
using ImoutoRebirth.Navigator.ViewModel;
using ImoutoRebirth.Room.WebApi.Client;
using Moq;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class AlternativeMd5sTests : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly Mock<CollectionFilesClient> _client;
    private readonly Guid _fileId = Guid.NewGuid();
    private readonly string _original = new('a', 32);
    private readonly string _first = new('b', 32);
    private readonly string _second = new('c', 32);
    private readonly AlternativeMd5sVM _vm;
    private bool _closed;

    public AlternativeMd5sTests()
    {
        _client = new Mock<CollectionFilesClient>(_http);
        _vm = new AlternativeMd5sVM(_client.Object, _fileId, "clip.webm", _ => _closed = true);
    }

    [Fact]
    public async Task LoadFailureShowsErrorAndKeepsEditingDisabled()
    {
        // arrange
        _client.Setup(x => x.GetFileAlternativesAsync(_fileId)).ThrowsAsync(new HttpRequestException());

        // act
        await _vm.Load();

        // assert
        _vm.IsReady.Should().BeFalse();
        _vm.Message.Should().BeNull();
        _vm.Error.Should().NotBeNullOrEmpty();
        _vm.AddCommand.CanExecute(null).Should().BeFalse();
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
        _closed.Should().BeFalse();
    }

    [Fact]
    public async Task LoadingTwiceDoesNotDuplicateRows()
    {
        // arrange
        await Load(_first, _second);

        // act
        await _vm.Load();

        // assert
        _vm.Rows.Select(x => x.Hash).Should().Equal(_first, _second);
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task CancelClosesEditorWithoutSavingChanges()
    {
        // arrange
        await Load(_first);
        _vm.Input = _second;

        // act
        _vm.CancelCommand.Execute(null);

        // assert
        _closed.Should().BeTrue();
        _client.Verify(x => x.SetFileAlternativesAsync(_fileId, It.IsAny<IReadOnlyCollection<string>>()), Times.Never);
    }

    [Fact]
    public async Task OriginalAndExistingMd5AloneDoNotEnableSave()
    {
        // arrange
        await Load(_first);

        // act
        _vm.Input = $"{_original.ToUpperInvariant()} {_first}";

        // assert
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task SaveIncludesPastedValuesInOrderAndSkipsExistingHashes()
    {
        // arrange
        await Load(_first);
        var third = new string('d', 32);
        _vm.Input = $" {_second.ToUpperInvariant()},\r\n{_second};\t{third} {_original} {_first}";

        // act
        await _vm.SaveCommand.ExecuteAsync(null);

        // assert
        _client.Verify(
            x => x.SetFileAlternativesAsync(
                _fileId,
                It.Is<IReadOnlyCollection<string>>(a => a.SequenceEqual(new[] { _first, _second, third }))),
            Times.Once);
        _closed.Should().BeTrue();
    }

    [Fact]
    public async Task InvalidTokenBlocksEntireEdit()
    {
        // arrange
        await Load(_first);

        // act
        _vm.Input = $"{_second} {new string('g', 32)}";

        // assert
        _vm.AddCommand.CanExecute(null).Should().BeFalse();
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
        _vm.Error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CorrectedInputCanBeAddedToTheList()
    {
        // arrange
        await Load(_first);
        _vm.Input = "invalid";

        // act
        _vm.Input = _second;
        _vm.AddCommand.Execute(null);

        // assert
        _vm.Rows.Select(x => x.Hash).Should().Equal(_first, _second);
        _vm.Error.Should().BeNull();
        _vm.Input.Should().BeEmpty();
    }

    [Fact]
    public async Task RestoringRemovedHashClearsWarningAndDisablesSave()
    {
        // arrange
        await Load(_first, _second);

        // act
        _vm.RemoveCommand.Execute(_vm.Rows.Last());
        var warningAfterRemoval = _vm.ShowRemovalWarning;
        _vm.Input = _second;

        // assert
        warningAfterRemoval.Should().BeTrue();
        _vm.ShowRemovalWarning.Should().BeFalse();
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task InvalidOrUnchangedPositionKeepsTheOriginalOrder(int number)
    {
        // arrange
        await Load(_first, _second);

        // act
        var moved = _vm.MoveTo(_vm.Rows.First(), number);

        // assert
        moved.Should().BeFalse();
        _vm.Rows.Select(x => x.Hash).Should().Equal(_first, _second);
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task MovingAcrossMultipleRowsSavesTheirRelativeOrder()
    {
        // arrange
        var third = new string('d', 32);
        var fourth = new string('e', 32);
        await Load(_first, _second, third, fourth);

        // act
        _vm.MoveTo(_vm.Rows.First(), 4);
        _vm.MoveTo(_vm.Rows.Single(x => x.Hash == fourth), 1);
        await _vm.SaveCommand.ExecuteAsync(null);

        // assert
        _vm.Rows.Select(x => x.Number).Should().Equal(1, 2, 3, 4);
        _client.Verify(
            x => x.SetFileAlternativesAsync(
                _fileId,
                It.Is<IReadOnlyCollection<string>>(a => a.SequenceEqual(new[] { fourth, _second, third, _first }))),
            Times.Once);
    }

    [Fact]
    public async Task RowActionsIgnoreStaleAndMissingRows()
    {
        // arrange
        await Load(_first, _second);
        var last = _vm.Rows.Last();
        _vm.MoveTo(last, 1);

        // act
        var moved = _vm.MoveTo(last, 1);
        _vm.RemoveCommand.Execute(last);
        _vm.RemoveCommand.Execute(null);

        // assert
        moved.Should().BeFalse();
        _vm.RemoveCommand.CanExecute(last).Should().BeFalse();
        _vm.Rows.Select(x => x.Hash).Should().Equal(_second, _first);
    }

    [Fact]
    public async Task RestoringOriginalOrderDisablesSave()
    {
        // arrange
        await Load(_first, _second);

        // act
        _vm.MoveTo(_vm.Rows.Last(), 1);
        var reordered = _vm.Rows.Select(x => x.Hash).ToArray();
        var canSaveReordered = _vm.SaveCommand.CanExecute(null);
        _vm.MoveTo(_vm.Rows.First(), 2);

        // assert
        reordered.Should().Equal(_second, _first);
        canSaveReordered.Should().BeTrue();
        _vm.Rows.Select(x => x.Hash).Should().Equal(_first, _second);
        _vm.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task SaveFailureKeepsTheDraftOpen()
    {
        // arrange
        await Load(_first);
        _client.Setup(x => x.SetFileAlternativesAsync(_fileId, It.IsAny<IReadOnlyCollection<string>>()))
            .ThrowsAsync(new HttpRequestException());
        _vm.Input = _second;

        // act
        await _vm.SaveCommand.ExecuteAsync(null);

        // assert
        _vm.Input.Should().Be(_second);
        _vm.Error.Should().NotBeNullOrEmpty();
        _vm.SaveCommand.CanExecute(null).Should().BeTrue();
        _closed.Should().BeFalse();
    }

    private Task Load(params string[] saved)
    {
        _client.Setup(x => x.GetFileAlternativesAsync(_fileId)).ReturnsAsync(new FileAlternatives(saved, _original));
        return _vm.Load();
    }

    public void Dispose() => _http.Dispose();
}
