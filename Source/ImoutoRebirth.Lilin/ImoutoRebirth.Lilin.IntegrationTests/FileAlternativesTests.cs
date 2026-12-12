using System.Text.Json;
using ImoutoRebirth.Common.MassTransit;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Queries;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Application.TagSlice;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Lilin.MessageContracts;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit;
using MassTransit.Testing;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ImoutoRebirth.Lilin.IntegrationTests;

[Collection("WebApplication")]
public class FileAlternativesTests : IDisposable
{
    private readonly IServiceScope _scope;
    private readonly IMediator _mediator;
    private readonly ITestHarness _harness;
    private readonly LilinDbContext _db;
    private readonly Guid _fileId = Guid.NewGuid();
    private readonly AlternativeFile _first = new(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
    private readonly AlternativeFile _second = new(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
    private readonly TestWebApplicationFactory<Program> _app;

    public FileAlternativesTests(TestWebApplicationFactory<Program> app)
    {
        _app = app;
        _scope = app.GetScope();
        _mediator = _scope.ServiceProvider.GetRequiredService<IMediator>();
        _harness = _scope.ServiceProvider.GetRequiredService<ITestHarness>();
        _db = app.GetDbContext(_scope);
    }

    [Fact]
    public async Task SnapshotStartsOrdinarySearchesOnlyForNewVirtualIds()
    {
        // arrange
        var first = new FileAlternative(_first.Id, _first.Md5);
        var second = new FileAlternative(_second.Id, _second.Md5);

        // act
        await Deliver([first]);
        await Deliver([first]);
        await Deliver([second, first]);
        await Deliver([first, second]);

        // assert
        var searches = _harness.Sent.SelectMessages<NewFileCommand>()
            .Where(x => x.FileId == first.Id || x.FileId == second.Id || x.FileId == _fileId);
        searches.Should().Equal(
            new NewFileCommand(first.Md5, first.Id, first.Md5),
            new NewFileCommand(second.Md5, second.Id, second.Md5));

        var links = await _db.FileAlternatives.Where(x => x.FileId == _fileId).OrderBy(x => x.Position).ToArrayAsync();
        links.Select(x => x.AlternativeFileId).Should().Equal(first.Id, second.Id);
        links.Should().OnlyContain(x => !x.SearchPending);
    }

    [Fact]
    public async Task OnlyUnsentSearchesAreRequestedAfterRedelivery()
    {
        // arrange
        var pending = await Sync(_first, _second);
        var repository = _scope.ServiceProvider.GetRequiredService<IFileAlternativesRepository>();
        await repository.MarkSearchSent(_first.Id, default);

        // act
        await Deliver([new(_first.Id, _first.Md5), new(_second.Id, _second.Md5)]);
        var retry = _harness.Sent.SelectMessages<NewFileCommand>()
            .Where(x => x.FileId == _first.Id || x.FileId == _second.Id);

        var reordered = await Sync(_second, _first);

        // assert
        pending.Should().Equal(_first, _second);
        retry.Should().Equal(new NewFileCommand(_second.Md5, _second.Id, _second.Md5));
        reordered.Should().BeEmpty();
    }

    [Fact]
    public async Task LaterResultForHigherPriorityMd5ReplacesTheFirstMatch()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_second.Id, "second");
        var initial = await _mediator.Send(new FileInfoQuery(_fileId));

        // act
        await Update(_first.Id, "first");
        await Update(_second.Id, "second-updated");

        // assert
        initial.Tags.Should().ContainSingle().Which.Tag.Name.Should().Be("second" + _fileId);
        initial.Notes.Should().ContainSingle().Which.Label.Should().Be("second");
        await ExpectApplied("first");
    }

    [Fact]
    public async Task ReorderingAppliesLatestStoredResultWithoutAcknowledgingTheOriginal()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_first.Id, "first");
        await Update(_second.Id, "second");
        await Update(_second.Id, "second-updated");

        // act
        await Sync(_second, _first);

        // assert
        await ExpectApplied("second-updated");

        var sent = _harness.Sent.SelectMessages<SavedCommand>().ToArray();
        sent.Count(x => x.FileId == _first.Id).Should().Be(1);
        sent.Count(x => x.FileId == _second.Id).Should().Be(2);
        sent.Should().NotContain(x => x.FileId == _fileId);
    }

    [Fact]
    public async Task LegacyMetadataUsesTheSourceFromTheDatabaseKey()
    {
        // arrange
        await Sync(_first);
        _db.AlternativeFileMetadata.Add(new()
        {
            AlternativeFileId = _first.Id,
            Source = WellKnownTagSources.Rule34.Id,
            Metadata = $$"""
                {
                  "Source": 1,
                  "Tags": [{"Type":"General","Name":"legacy{{_fileId}}","Value":"42","Synonyms":["old"],"Options":1}],
                  "Notes": [{"SourceId":"7","Label":"legacy","PositionFromLeft":5,"PositionFromTop":10,"Width":30,"Height":40}]
                }
                """
        });
        await _db.SaveChangesAsync();

        // act
        await Sync(_first);

        // assert
        var file = await _mediator.Send(new FileInfoQuery(_fileId));
        var tag = file.Tags.Should().ContainSingle().Which;
        tag.Source.Should().Be("Rule34");
        tag.Value.Should().Be("42");
        tag.Tag.Name.Should().Be("legacy" + _fileId);
        tag.Tag.Options.Should().Be(TagOptions.Counter);
        tag.Tag.Synonyms.Should().Equal("old");

        file.Notes.Should().ContainSingle().Which.Should().Be(
            new DetailedFileNote(_fileId, "legacy", 5, 10, 30, 40, "Rule34", "7"));
    }

    [Fact]
    public async Task SwitchingTwoSitesTogetherPreservesSharedTagValuesSynonymsAndNotes()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_first.Id, "first");
        await Update(_first.Id, "first", WellKnownTagSources.Danbooru.Id);
        var name = "shared" + _fileId;
        foreach (var site in new[] { WellKnownTagSources.Rule34, WellKnownTagSources.Danbooru })
        {
            await _mediator.Send(new ActualizeFileInfoForSourceCommand(
                _second.Id,
                site.Id,
                [new ActualizeTag("General", name, site.Name, [site.Name], TagOptions.Counter)],
                [new ActualizeNote("2", site.Name, 1, 2, 3, 4)]));
        }

        // act
        await Sync(_second, _first);

        // assert
        var stored = await _db.AlternativeFileMetadata
            .Where(x => x.AlternativeFileId == _second.Id)
            .Select(x => x.Metadata)
            .ToArrayAsync();
        stored.Should().HaveCount(2);
        foreach (var json in stored)
        {
            using var document = JsonDocument.Parse(json);
            document.RootElement.TryGetProperty("Source", out _).Should().BeFalse();
        }

        var file = await _mediator.Send(new FileInfoQuery(_fileId));
        file.Tags.Select(x => x.Source).Should().BeEquivalentTo(["Rule34", "Danbooru"]);
        file.Tags.Should().OnlyContain(x => x.Tag.Name == name && x.Value == x.Source && x.Tag.Options == TagOptions.Counter);
        file.Tags.Select(x => x.Tag.Id).Distinct().Should().ContainSingle();
        file.Tags.First().Tag.Synonyms.Should().BeEquivalentTo(["Rule34", "Danbooru"]);

        file.Notes.Should().BeEquivalentTo(
            [
                new DetailedFileNote(_fileId, "Rule34", 1, 2, 3, 4, "Rule34", "2"),
                new DetailedFileNote(_fileId, "Danbooru", 1, 2, 3, 4, "Danbooru", "2")
            ]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwitchingTwoSitesCombinesSharedTagFlagsInEitherOrder(bool rule34First)
    {
        // arrange
        var initial = new AlternativeFile(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
        await Sync(initial, _first, _second);
        await Update(initial.Id, "initial", WellKnownTagSources.Rule34.Id);
        await Update(initial.Id, "initial", WellKnownTagSources.Danbooru.Id);

        await _mediator.Send(new ActualizeFileInfoForSourceCommand(
            _first.Id,
            WellKnownTagSources.Rule34.Id,
            [new ActualizeTag("General", "shared" + _fileId, "Counter:2", null, TagOptions.Counter)],
            []));
        await Update(_second.Id, "shared", WellKnownTagSources.Danbooru.Id);

        // act
        await Sync(rule34First ? [_first, _second] : [_second, _first]);

        // assert
        var file = await _mediator.Send(new FileInfoQuery(_fileId));
        file.Tags.Single(x => x.Source == "Rule34").Value.Should().Be("Counter:2");
        file.Tags.Single(x => x.Source == "Danbooru").Value.Should().BeNull();
        file.Tags.Should().OnlyContain(x => x.Tag.HasValue && x.Tag.Options == TagOptions.Counter);
    }

    [Fact]
    public async Task RemovingPreferredMd5RestoresLatestResultForNextMd5()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_first.Id, "first");
        await Update(_first.Id, "first-updated");
        var updated = await _mediator.Send(new FileInfoQuery(_fileId));
        await Update(_second.Id, "second");
        await Sync(_second, _first);

        // act
        await Sync(_first);

        // assert
        updated.Tags.Should().ContainSingle().Which.Tag.Name.Should().Be("first-updated" + _fileId);
        updated.Notes.Should().ContainSingle().Which.Label.Should().Be("first-updated");
        await ExpectApplied("first-updated");
    }

    [Fact]
    public async Task ClearingAlternativesPreservesManualTagsAndIgnoresLateResults()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_fileId, "manual", WellKnownTagSources.Manual.Id);
        await Update(_first.Id, "first");
        await Update(_second.Id, "second");
        var stored = _db.AlternativeFileMetadata.Where(x => x.AlternativeFileId == _first.Id).Select(x => x.Metadata);
        var before = await stored.SingleAsync();

        // act
        await Sync();
        await Update(_first.Id, "late");

        // assert
        var file = await _mediator.Send(new FileInfoQuery(_fileId));
        file.Tags.Should().ContainSingle().Which.Source.Should().Be("Manual");
        file.Notes.Should().ContainSingle().Which.Label.Should().Be("manual");

        (await stored.SingleAsync()).Should().Be(before);
        _db.AppliedFileAlternatives.Any(x => x.FileId == _fileId).Should().BeFalse();
        _db.AlternativeFileMetadata.Count(x => x.AlternativeFileId == _first.Id || x.AlternativeFileId == _second.Id)
            .Should().Be(2);

        var sent = _harness.Sent.SelectMessages<SavedCommand>().ToArray();
        sent.Count(x => x.FileId == _first.Id).Should().Be(2);
        sent.Should().NotContain(x => x.FileId == _fileId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OriginalAlwaysWinsForItsOwnSource(bool originalFirst)
    {
        // arrange
        if (originalFirst)
            await Update(_fileId, "original");

        await Sync(_first);

        // act
        await Update(_first.Id, "alternative");

        if (!originalFirst)
            await Update(_fileId, "original");

        await Update(_first.Id, "updated");
        await Update(_first.Id, "other site", WellKnownTagSources.Danbooru.Id);

        // assert
        await ExpectApplied("original");
        var info = await _mediator.Send(new FileInfoQuery(_fileId));
        info.Notes.Should().Contain(x => x.Label == "other site");
        _db.AppliedFileAlternatives.Where(x => x.FileId == _fileId).ToArray()
            .Should().ContainSingle().Which.Source.Should().Be(WellKnownTagSources.Danbooru.Id);
    }

    [Fact]
    public async Task ReattachingTheSameMd5IgnoresLateResultsFromTheOldId()
    {
        // arrange
        await Sync(_first);
        await Update(_first.Id, "before");
        await Sync();
        var replacement = _first with { Id = Guid.NewGuid() };

        // act
        await Sync(replacement);
        await Update(_first.Id, "late");
        var beforeNewResult = await _mediator.Send(new FileInfoQuery(_fileId));
        await Update(replacement.Id, "after");

        // assert
        beforeNewResult.Tags.Should().BeEmpty();
        await ExpectApplied("after");
    }

    [Fact]
    public async Task SearchIntersectsAndExcludesOnRealIdOnly()
    {
        // arrange
        await Sync(_first, _second);
        await Update(_fileId, "manual", WellKnownTagSources.Manual.Id);
        await Update(_second.Id, "hidden");
        var hiddenId = await TagId("hidden");
        await Update(_first.Id, "winner");

        var manual = new TagSearchEntry(await TagId("manual"), null, TagSearchScope.Included);
        var winnerId = await TagId("winner");
        var winner = new TagSearchEntry(winnerId, null, TagSearchScope.Included);
        var excluded = winner with { TagSearchScope = TagSearchScope.Excluded };
        var hidden = new TagSearchEntry(hiddenId, null, TagSearchScope.Included);

        // act
        await _mediator.Send(new UpdateTagsCountersCommand());
        var includedFiles = await _mediator.Send(new SearchFilesFastQuery([manual, winner]));
        var excludedFiles = await _mediator.Send(new SearchFilesFastQuery([manual, excluded]));
        var filteredFiles = await _mediator.Send(new FilterFilesQuery([_fileId], [excluded]));
        var hiddenFiles = await _mediator.Send(new SearchFilesFastQuery([hidden]));

        // assert
        _db.Tags.Single(x => x.Id == winnerId).Count.Should().Be(1);
        _db.Tags.Single(x => x.Id == hiddenId).Count.Should().Be(0);

        includedFiles.Should().Equal(_fileId);
        excludedFiles.Should().BeEmpty();
        filteredFiles.Should().BeEmpty();
        hiddenFiles.Should().BeEmpty();

        _db.FileTags.Any(x => x.FileId == _first.Id || x.FileId == _second.Id).Should().BeFalse();
    }

    private async Task Deliver(FileAlternative[] alternatives)
    {
        var message = new UpdateFileAlternativesCommand(_fileId, alternatives);
        var messageId = Guid.NewGuid();
        var pipe = Pipe.Execute<SendContext>(context => context.MessageId = messageId);
        await _harness.Bus.Send(message, pipe);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            var consumed = _harness.Consumed.Select<UpdateFileAlternativesCommand>()
                .FirstOrDefault(x => x.Context?.MessageId == messageId);

            if (consumed != null)
            {
                consumed.Exception.Should().BeNull();
                return;
            }

            await Task.Delay(20, timeout.Token);
        }
    }

    private async Task<IReadOnlyCollection<AlternativeFile>> Sync(params AlternativeFile[] alternatives)
    {
        using var scope = _app.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        return await mediator.Send(new SynchronizeFileAlternativesCommand(_fileId, alternatives));
    }

    private async Task Update(Guid id, string name, int? source = null)
    {
        using var scope = _app.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        await mediator.Send(new ActualizeFileInfoForSourceCommand(
            id,
            source ?? WellKnownTagSources.Rule34.Id,
            [new ActualizeTag("General", name + _fileId, null, null, TagOptions.None)],
            [new ActualizeNote("1", name, 5, 10, 30, 40)]));
    }

    private Task<Guid> TagId(string name)
        => _db.Tags.Where(x => x.Name == name + _fileId).Select(x => x.Id).SingleAsync();

    private async Task ExpectApplied(string name)
    {
        var info = await _mediator.Send(new FileInfoQuery(_fileId));

        info.Tags.Where(x => x.Source == "Rule34").Should().ContainSingle().Which.Tag.Name.Should().Be(name + _fileId);
        info.Notes.Where(x => x.Source == "Rule34").Should().ContainSingle().Which.Label.Should().Be(name);
    }

    public void Dispose() => _scope.Dispose();
}
