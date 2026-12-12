using ImoutoRebirth.Common;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Application.Persistence;
using ImoutoRebirth.Lilin.Application.TagSlice;
using ImoutoRebirth.Lilin.Application.TagSourceSlice;
using ImoutoRebirth.Lilin.DataAccess;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;
using ImoutoRebirth.Lilin.Domain.TagAggregate;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ImoutoRebirth.Lilin.IntegrationTests;

[Collection("WebApplication")]
public class FileWriteConcurrencyTests
{
    private static readonly int Manual = WellKnownTagSources.Manual.Id;
    private readonly TestWebApplicationFactory<Program> _webApp;

    public FileWriteConcurrencyTests(TestWebApplicationFactory<Program> webApp) => _webApp = webApp;

    [Fact]
    public async Task AlternativeResultWaitsForTheOriginalAndKeepsItsCommittedMetadata()
    {
        // arrange
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var alternative = new AlternativeFile(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
        var source = WellKnownTagSources.Rule34.Id;
        await Send(first, new SynchronizeFileAlternativesCommand(fileId, [alternative]));

        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, new ActualizeFileInfoForSourceCommand(fileId, source, [], [new("1", "original", 1, 2, 3, 4)]));

        // act
        var waiting = StartCommand(
            second,
            new ActualizeFileInfoForSourceCommand(alternative.Id, source, [], [new("1", "alternative", 1, 2, 3, 4)]));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        // assert
        blocked.Should().BeTrue();
        var notes = await db.Notes.Where(x => x.FileId == fileId).Select(x => x.Label).ToArrayAsync();
        notes.Should().Equal("original");
        (await db.AlternativeFileMetadata.AnyAsync(x => x.AlternativeFileId == alternative.Id)).Should().BeTrue();
        (await db.AppliedFileAlternatives.AnyAsync(x => x.FileId == fileId)).Should().BeFalse();
    }

    [Fact]
    public async Task ReapplyingSeveralSourcesLocksTagsInGlobalOrder()
    {
        // arrange
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var typeId = await db.TagTypes.Where(x => x.Name == "General").Select(x => x.Id).SingleAsync();
        var prefix = $"tag:{typeId}:";
        var names = new[] { $"a-{fileId}", $"b-{fileId}" };
        var ordered = await db.Database.SqlQuery<string>(
            $"""
             SELECT name AS "Value" FROM unnest({names}) AS tags(name)
             ORDER BY hashtextextended({prefix} || name, 1)
             """).ToArrayAsync();
        var low = ordered[0];
        var high = ordered[1];

        var a = new AlternativeFile(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
        var b = new AlternativeFile(Guid.NewGuid(), Guid.NewGuid().ToString("N"));
        var alternatives = first.ServiceProvider.GetRequiredService<IFileAlternativesRepository>();
        await alternatives.Synchronize(fileId, [a, b], default);
        await alternatives.Store(Result(a, WellKnownTagSources.Danbooru.Id, high), default);
        await alternatives.Store(Result(b, WellKnownTagSources.Rule34.Id, low), default);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var tags = first.ServiceProvider.GetRequiredService<ITagRepository>();
        await tags.LockForUpdate([new(low, typeId)], default);

        // act
        var waiting = StartCommand(second, new SynchronizeFileAlternativesCommand(fileId, [a, b]));
        var blocked = await WaitForBlock(db, second, waiting);
        var highAvailable = await db.Database.SqlQuery<bool>(
            $"SELECT pg_try_advisory_xact_lock(hashtextextended({prefix + high}, 1)) AS \"Value\"").SingleAsync();
        await transaction.CommitAsync();
        await waiting;

        // assert
        blocked.Should().BeTrue();
        highAvailable.Should().BeTrue();
        (await db.FileTags.CountAsync(x => x.FileId == fileId)).Should().Be(2);

        static AlternativeMetadata Result(AlternativeFile file, int source, string name)
            => new(file.Id, new SourceMetadata(source, [new("General", name, null, null, TagOptions.None)], []));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActualizationSeesTheBindingCommittedWhileWaitingForTheFile(bool location)
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var tag = await CreateTag(first);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, Bind(fileId, tag.Id, Manual));

        var waiting = StartCommand(
            second,
            location
                ? new ActualizeLocationTagsCommand(fileId, [tag.Name])
                : new ActualizeFileInfoForSourceCommand(
                    fileId,
                    Manual,
                    [new("Location", tag.Name, null, [], TagOptions.None)],
                    [new("42", "Note", 1, 2, 3, 4)]));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        var saved = await db.FileTags.AsNoTracking().Where(x => x.FileId == fileId).ToArrayAsync();
        saved.Single().TagId.Should().Be(tag.Id);
        blocked.Should().BeTrue();
        (await db.Notes.CountAsync(x => x.FileId == fileId)).Should().Be(location ? 0 : 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentImportsReuseTheSameTagAndRetainSynonyms(bool createType)
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var name = $"shared-{Guid.NewGuid():N}";
        var type = createType ? $"type-{Guid.NewGuid():N}" : "General";
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();

        ActualizeFileInfoForSourceCommand Import(Guid id, string synonym)
            => new(id, Manual, [new(type, name, null, [synonym], TagOptions.None)], []);

        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, Import(firstId, "first"));
        var waiting = StartCommand(second, Import(secondId, "second"));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        blocked.Should().BeTrue();
        var tag = await db.Tags.AsNoTracking().SingleAsync(x => x.Name == name && x.Type!.Name == type);
        tag.SynonymsArray.Should().BeEquivalentTo(["first", "second"]);
        var files = await db.FileTags.Where(x => x.TagId == tag.Id).Select(x => x.FileId).ToArrayAsync();
        files.Should().BeEquivalentTo([firstId, secondId]);
    }

    [Fact]
    public async Task ExplicitCreationReusesATagBeingImported()
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var name = $"shared-{Guid.NewGuid():N}";
        var typeId = await db.TagTypes.Where(x => x.Name == "General").Select(x => x.Id).SingleAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(
            first,
            new ActualizeFileInfoForSourceCommand(
                Guid.NewGuid(),
                Manual,
                [new("General", name, null, ["import"], TagOptions.None)],
                []));

        var waiting = StartCommand(second, new CreateTagCommand(typeId, name, false, ["explicit"], TagOptions.None));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        blocked.Should().BeTrue();
        var tag = await db.Tags.AsNoTracking().SingleAsync(x => x.Name == name && x.TypeId == typeId);
        tag.SynonymsArray.Should().BeEquivalentTo(["import", "explicit"]);
    }

    [Fact]
    public async Task BindingAnotherSourceWaitsForTheFirstWriter()
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var tag = await CreateTag(first);
        var source = await first.ServiceProvider.GetRequiredService<IMediator>().Send(new CreateTagSourceCommand("Binding waits for first writer"));
        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, Bind(fileId, tag.Id, source.Id));

        var waiting = StartCommand(second, Bind(fileId, tag.Id, Manual));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        blocked.Should().BeTrue();
        var saved = await db.FileTags.Where(x => x.FileId == fileId).Select(x => x.Source).ToArrayAsync();
        saved.Should().BeEquivalentTo([Manual, source.Id]);
    }

    [Fact]
    public async Task LocationRefreshKeepsOnePhysicalRowForDuplicateBindings()
    {
        using var scope = _webApp.GetScope();
        var db = _webApp.GetDbContext(scope);
        var fileId = Guid.NewGuid();
        var tag = await CreateTag(scope);
        db.FileTags.AddRange(
            new FileTagEntity { Id = Guid.NewGuid(), FileId = fileId, TagId = tag.Id, Source = Manual },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = fileId, TagId = tag.Id, Source = Manual });
        await db.SaveChangesAsync();

        await Send(scope, new ActualizeLocationTagsCommand(fileId, [tag.Name]));

        (await db.FileTags.CountAsync(x => x.FileId == fileId && x.TagId == tag.Id)).Should().Be(1);
    }

    [Fact]
    public async Task MergeLockCountDoesNotGrowWithTheNumberOfFiles()
    {
        using var scope = _webApp.GetScope();
        var db = _webApp.GetDbContext(scope);
        var small = await CreateTag(scope);
        var large = await CreateTag(scope);
        var target = await CreateTag(scope);
        var fileIds = Enumerable.Range(0, 256).Select(_ => Guid.NewGuid()).ToArray();
        db.FileTags.AddRange(fileIds.Select(id => new FileTagEntity
        {
            Id = Guid.NewGuid(),
            FileId = id,
            TagId = large.Id,
            Source = Manual
        }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var singleFileLocks = await MergeAndCountLocks(small.Id);
        var manyFileLocks = await MergeAndCountLocks(large.Id);

        manyFileLocks.Should().Be(singleFileLocks);
        var updated = await db.FileTags.CountAsync(x => fileIds.Contains(x.FileId) && x.TagId == target.Id);
        updated.Should().Be(fileIds.Length);

        async Task<int> MergeAndCountLocks(Guid sourceId)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await Send(scope, new MergeTagsCommand(sourceId, target.Id));
            var count = await db.Database.SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM pg_locks
                WHERE pid = pg_backend_pid()
                  AND (locktype = 'advisory' OR relation = '"FileTags"'::regclass)
                """).SingleAsync();
            await transaction.CommitAsync();
            return count;
        }
    }

    [Fact]
    public async Task MergeAllowsReadsAndMakesTheNextWriterSeeTheMergedTag()
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var from = await CreateTag(first);
        var to = await CreateTag(first);
        var fileId = await db.FileTags.Where(x => x.TagId == from.Id).Select(x => x.FileId).SingleAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, new MergeTagsCommand(from.Id, to.Id));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var visible = await _webApp.GetDbContext(second).FileTags.AsNoTracking()
            .SingleAsync(x => x.FileId == fileId, timeout.Token);
        visible.TagId.Should().Be(from.Id);

        var waiting = StartCommand(second, new UnbindTagsCommand([new(fileId, to.Id, null, Manual)]));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        blocked.Should().BeTrue();
        (await db.FileTags.AnyAsync(x => x.FileId == fileId)).Should().BeFalse();
    }

    [Fact]
    public async Task MergeWaitsForTheFileAndUsesItsUpdatedBindings()
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var from = await CreateTag(first);
        var to = await CreateTag(first);
        var source = await first.ServiceProvider.GetRequiredService<IMediator>().Send(new CreateTagSourceCommand("Merge with changed bindings"));
        await Send(first, Bind(fileId, from.Id, source.Id));
        await using var transaction = await db.Database.BeginTransactionAsync();
        var files = first.ServiceProvider.GetRequiredService<IFileInfoRepository>();
        var file = await files.Get(fileId, default);

        var waiting = StartCommand(second, new MergeTagsCommand(from.Id, to.Id));
        var blocked = await WaitForBlock(db, second, waiting);
        file.UpdateTags([new(fileId, from.Id, "new", Manual)], SameTagHandleStrategy.AddNewFileTag);
        await files.Save(file);
        await transaction.CommitAsync();
        await waiting;

        var saved = await db.FileTags.AsNoTracking().Where(x => x.FileId == fileId).ToArrayAsync();
        saved.Select(x => (x.TagId, x.Source, x.Value)).Should().BeEquivalentTo(
            [(to.Id, source.Id, (string?)null), (to.Id, Manual, "new")]);
        blocked.Should().BeTrue();
    }

    [Fact]
    public async Task MergeSkipsFilesThatLostTheSourceBindingWhileWaiting()
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var fileId = Guid.NewGuid();
        var from = await CreateTag(first);
        var to = await CreateTag(first);
        db.FileTags.AddRange(
            new FileTagEntity { Id = Guid.NewGuid(), FileId = fileId, TagId = from.Id, Source = Manual },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = fileId, TagId = to.Id, Source = Manual },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = fileId, TagId = to.Id, Source = Manual });
        await db.SaveChangesAsync();

        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, new UnbindTagsCommand([new(fileId, from.Id, null, Manual)]));
        var waiting = StartCommand(second, new MergeTagsCommand(from.Id, to.Id));
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();
        await waiting;

        blocked.Should().BeTrue();
        var saved = await db.FileTags.Where(x => x.FileId == fileId).Select(x => x.TagId).ToArrayAsync();
        saved.Should().BeEquivalentTo([to.Id, to.Id]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ArchiveAndBindRespectCommitOrder(bool archiveFirst)
    {
        using var first = _webApp.GetScope();
        using var second = _webApp.GetScope();
        var db = _webApp.GetDbContext(first);
        var tag = await CreateTag(first);
        var sourceName = archiveFirst ? "Archive before bind" : "Archive after bind";
        var source = await first.ServiceProvider.GetRequiredService<IMediator>().Send(new CreateTagSourceCommand(sourceName));
        var fileId = Guid.NewGuid();
        var archive = new UpdateTagSourceCommand(source.Id, source.Name, true);
        var bind = Bind(fileId, tag.Id, source.Id);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await Send(first, archiveFirst ? archive : bind);

        var waiting = StartCommand(second, archiveFirst ? bind : archive);
        var blocked = await WaitForBlock(db, second, waiting);
        await transaction.CommitAsync();

        if (archiveFirst)
        {
            var bindArchivedSource = () => waiting;
            await bindArchivedSource.Should().ThrowExactlyAsync<DomainException>();
        }
        else
        {
            await waiting;
        }

        (await db.FileTags.AnyAsync(x => x.FileId == fileId)).Should().Be(!archiveFirst);
        (await db.TagSources.AsNoTracking().SingleAsync(x => x.Id == source.Id)).IsArchived.Should().BeTrue();
        blocked.Should().BeTrue();
    }

    private static BindTagsCommand Bind(Guid fileId, Guid tagId, int sourceId)
        => new([new(fileId, tagId, null, sourceId)], SameTagHandleStrategy.AddNewFileTag);

    private static Task Send(IServiceScope scope, object command)
        => scope.ServiceProvider.GetRequiredService<IMediator>().Send(command);

    private async Task<TagEntity> CreateTag(IServiceScope scope)
    {
        var name = $"location-{Guid.NewGuid():N}";
        await Send(scope, new ActualizeLocationTagsCommand(Guid.NewGuid(), [name]));
        var db = _webApp.GetDbContext(scope);
        return await db.Tags.SingleAsync(x => x.Name == name);
    }

    private Task StartCommand(IServiceScope scope, object command)
    {
        _webApp.GetDbContext(scope).Database.OpenConnection();
        return Send(scope, command);
    }

    private async Task<bool> WaitForBlock(LilinDbContext owner, IServiceScope waiter, Task command)
    {
        var connection = (NpgsqlConnection)_webApp.GetDbContext(waiter).Database.GetDbConnection();
        var pid = connection.ProcessID;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;

        while (!command.IsCompleted)
        {
            if (await owner.Database.SqlQuery<bool>(
                    $"SELECT pg_backend_pid() = ANY(pg_blocking_pids({pid})) AS \"Value\"").SingleAsync(ct))
            {
                return true;
            }

            await Task.Delay(10, ct);
        }

        await command;
        return false;
    }
}
