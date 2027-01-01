using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ImoutoRebirth.Common;
using ImoutoRebirth.Common.MassTransit;
using ImoutoRebirth.Common.Tests;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Meido.MessageContracts;
using MassTransit.Testing;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using MetadataSource = ImoutoRebirth.Lilin.MessageContracts.MetadataSource;
using CreateTagSourceCommand = ImoutoRebirth.Lilin.WebApi.Client.CreateTagSourceCommand;
using DomainStrategy = ImoutoRebirth.Lilin.Domain.FileInfoAggregate.SameTagHandleStrategy;
using UpdateTagSourceCommand = ImoutoRebirth.Lilin.Application.TagSourceSlice.UpdateTagSourceCommand;

namespace ImoutoRebirth.Lilin.IntegrationTests;

[Collection("WebApplication")]
public class TagSourcesTests
{
    private readonly TestWebApplicationFactory<Program> _webApp;

    public TagSourcesTests(TestWebApplicationFactory<Program> webApp) => _webApp = webApp;

    [Fact]
    public async Task CustomSourceCanBeManagedWithoutChangingManualTags()
    {
        // arrange
        using var httpClient = _webApp.Client;
        using var scope = _webApp.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var harness = scope.ServiceProvider.GetRequiredService<ITestHarness>();
        var sourcesClient = new TagSourcesClient(httpClient);
        var filesClient = new FilesClient(httpClient);
        var fileId = Guid.NewGuid();
        var tag = await CreateTag(httpClient);
        var created = await sourcesClient.CreateTagSourceAsync(new CreateTagSourceCommand("Managed agent"));
        created.Name.Should().Be("Managed agent");

        var manualTag = new FileTagRequest(fileId, WellKnownTagSources.Manual.Id, tag.Id, "manual value");
        var agentTag = new FileTagRequest(fileId, created.Id, tag.Id, "agent value");

        // act
        await filesClient.BindTagsAsync(new BindTagsRequest([manualTag], SameTagHandleStrategy.ReplaceExistingValue));
        await filesClient.BindTagsAsync(new BindTagsRequest([agentTag], SameTagHandleStrategy.ReplaceExistingValue));
        await filesClient.BindTagsAsync(new BindTagsRequest([agentTag], SameTagHandleStrategy.ReplaceExistingValue));

        var legacyInfo = await filesClient.GetFileInfoAsync(fileId, null);
        legacyInfo.Tags.Single().Source.Should().Be(WellKnownTagSources.Manual.Name);

        await sourcesClient.UpdateTagSourceAsync(created.Id, new UpdateTagSourceRequest(true, "Agent review"));
        var source = (await sourcesClient.GetTagSourcesAsync()).Single(x => x.Id == created.Id);
        source.Name.Should().Be("Agent review");
        source.IsArchived.Should().BeTrue();
        source.IsBuiltIn.Should().BeFalse();

        var info = await filesClient.GetFileInfoAsync(fileId, true);
        info.Tags.Should().HaveCount(2);
        var customTag = info.Tags.Single(x => x.TagSource?.Id == created.Id);
        customTag.TagSource.Should().BeEquivalentTo(source);
        customTag.Value.Should().Be(agentTag.Value);

        var bindArchivedTag = () => mediator.Send(
            new BindTagsCommand(
                [new BindTag(fileId, tag.Id, agentTag.Value, created.Id)],
                DomainStrategy.ReplaceExistingValue));

        await bindArchivedTag.Should().ThrowExactlyAsync<DomainException>();

        await filesClient.UnbindTagsAsync(new UnbindTagsRequest([agentTag]));
        info = await filesClient.GetFileInfoAsync(fileId, true);
        info.Tags.Select(x => x.Value).Should().Equal(manualTag.Value);

        await sourcesClient.UpdateTagSourceAsync(created.Id, new UpdateTagSourceRequest(false, "Agent review"));
        await filesClient.BindTagsAsync(new BindTagsRequest([agentTag], SameTagHandleStrategy.ReplaceExistingValue));
        info = await filesClient.GetFileInfoAsync(fileId, true);
        info.Tags.Select(x => x.TagSource!.Id).Should().BeEquivalentTo([WellKnownTagSources.Manual.Id, created.Id]);

        // assert
        harness.Sent.SelectMessages<SavedCommand>().Should().NotContain(x => x.FileId == fileId);
    }

    [Fact]
    public async Task ConcurrentCreationAcceptsOnlyOneSourceWithTheSameName()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var sourcesClient = new TagSourcesClient(httpClient);
        var name = $"Agent-{Guid.NewGuid():N}";

        // act
        var firstRequest = httpClient.PostAsJsonAsync("/tag-sources", new CreateTagSourceCommand(name));
        var secondRequest = httpClient.PostAsJsonAsync(
            "/tag-sources",
            new CreateTagSourceCommand($" {name.ToUpperInvariant()} "));
        using var first = await firstRequest;
        using var second = await secondRequest;

        // assert
        new[] { first.IsSuccessStatusCode, second.IsSuccessStatusCode }
            .Should().BeEquivalentTo([true, false]);
        var sources = await sourcesClient.GetTagSourcesAsync();
        sources.Should().ContainSingle(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RenameToAnArchivedSourcesNameIsRejected()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var client = new TagSourcesClient(httpClient);
        var source = await client.CreateTagSourceAsync(new CreateTagSourceCommand("Rename conflict"));
        var archived = await client.CreateTagSourceAsync(new CreateTagSourceCommand("Reserved archive name"));
        await client.UpdateTagSourceAsync(archived.Id, new UpdateTagSourceRequest(true, archived.Name));

        // act
        var rename = () => client.UpdateTagSourceAsync(
            source.Id,
            new UpdateTagSourceRequest(true, "reserved archive name"));

        // assert
        await rename.Should().ThrowExactlyAsync<WebApiException>();
        (await client.GetTagSourcesAsync()).Single(x => x.Id == source.Id).Should().BeEquivalentTo(source);
    }

    [Fact]
    public async Task BindingDifferentSourcesToOneFileRollsBackTheRequest()
    {
        // arrange
        using var httpClient = _webApp.Client;
        using var scope = _webApp.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var filesClient = new FilesClient(httpClient);
        var tagsClient = new TagsClient(httpClient);
        var tagType = (await tagsClient.GetTagTypesAsync()).First(x => x.Name == "General");
        var tag = await tagsClient.CreateTagAsync(
            new CreateTagCommand(false, $"mixed-sources-{Guid.NewGuid():N}", TagOptions.None, [], tagType.Id));
        var firstFile = Guid.NewGuid();
        var secondFile = Guid.NewGuid();
        if (firstFile.CompareTo(secondFile) > 0)
            (firstFile, secondFile) = (secondFile, firstFile);

        var command = new BindTagsCommand(
            [
                new(firstFile, tag.Id, null, WellKnownTagSources.Manual.Id),
                new(secondFile, tag.Id, null, WellKnownTagSources.Manual.Id),
                new(secondFile, tag.Id, null, WellKnownTagSources.Danbooru.Id)
            ],
            DomainStrategy.AddNewFileTag);

        // act
        var bindMixedSources = () => mediator.Send(command);

        // assert
        var error = await bindMixedSources.Should().ThrowExactlyAsync<DomainException>();
        error.Which.Message.Should().Be("Unable to update tags with different sources.");

        (await filesClient.GetFileInfoAsync(firstFile, true)).Tags.Should().BeEmpty();
        (await filesClient.GetFileInfoAsync(secondFile, true)).Tags.Should().BeEmpty();
    }

    [Theory]
    [InlineData("source", "Manual")]
    [InlineData("sourceId", "3")]
    public async Task BindAndUnbindRequireNumericSourceId(string property, string value)
    {
        // arrange
        using var httpClient = _webApp.Client;
        var tag = new JsonObject
        {
            ["fileId"] = Guid.NewGuid(),
            ["tagId"] = Guid.NewGuid(),
            [property] = value
        };

        var body = new { FileTags = new[] { tag }, SameTagHandleStrategy = "AddNewFileTag" };

        // act
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Delete })
        {
            using var request = new HttpRequestMessage(method, "/files/tags") { Content = JsonContent.Create(body) };
            using var response = await httpClient.SendAsync(request);

            // assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task UnknownSourcesAreRejectedAndBuiltInSourcesCannotBeChanged()
    {
        // arrange
        using var scope = _webApp.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var unknownTag = new BindTag(Guid.NewGuid(), Guid.NewGuid(), null, int.MaxValue);

        // act
        var bindUnknown = () => mediator.Send(new BindTagsCommand([unknownTag], DomainStrategy.AddNewFileTag));
        var unbindUnknown = () => mediator.Send(new UnbindTagsCommand([unknownTag]));
        var updateUnknown = () => mediator.Send(new UpdateTagSourceCommand(unknownTag.SourceId, "Unknown", true));
        var updateBuiltIn = () => mediator.Send(new UpdateTagSourceCommand(WellKnownTagSources.Manual.Id, "Manual", true));

        // assert
        await bindUnknown.Should().ThrowExactlyAsync<TagSourceNotFoundException>();
        await unbindUnknown.Should().ThrowExactlyAsync<TagSourceNotFoundException>();
        await updateUnknown.Should().ThrowExactlyAsync<TagSourceNotFoundException>();
        var error = await updateBuiltIn.Should().ThrowExactlyAsync<BuiltInTagSourceException>();
        error.Which.SourceId.Should().Be(WellKnownTagSources.Manual.Id);
    }

    [Fact]
    public async Task LegacyNoteSourceCanBeReadButCannotBeUsedForActualization()
    {
        // arrange
        using var httpClient = _webApp.Client;
        using var scope = _webApp.GetScope();
        var db = _webApp.GetDbContext(scope);
        var fileId = Guid.NewGuid();
        const int unknownSource = 12345;
        db.Notes.Add(new NoteEntity { Id = Guid.NewGuid(), FileId = fileId, Source = unknownSource, Label = "Legacy" });
        await db.SaveChangesAsync();

        // act
        var legacy = await httpClient.GetFromJsonAsync<LegacyFile>($"/files/{fileId}");
        ((int)legacy!.Notes.Single().Source).Should().Be(unknownSource);
        var current = await new FilesClient(httpClient).GetFileInfoAsync(fileId, true);
        current.Notes.Single().Source.Should().Be("12345");

        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var actualize = () => mediator.Send(new ActualizeFileInfoForSourceCommand(fileId, unknownSource, [], []));

        // assert
        var error = await actualize.Should().ThrowExactlyAsync<TagSourceNotFoundException>();
        error.Which.SourceId.Should().Be(unknownSource);
    }

    [Fact]
    public async Task ArchivedBindingsCanBeRemovedUsingTheOriginalBlankValue()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var sources = new TagSourcesClient(httpClient);
        var files = new FilesClient(httpClient);
        var source = await sources.CreateTagSourceAsync(new CreateTagSourceCommand("Archived blank tags"));
        var tag = await CreateTag(httpClient);
        var request = new FileTagRequest(Guid.NewGuid(), source.Id, tag.Id, "   ");

        // act
        await files.BindTagsAsync(new BindTagsRequest([request], SameTagHandleStrategy.AddNewFileTag));
        (await files.GetFileInfoAsync(request.FileId, true)).Tags.Single().Value.Should().BeNull();
        await sources.UpdateTagSourceAsync(source.Id, new UpdateTagSourceRequest(true, source.Name));
        await files.UnbindTagsAsync(new UnbindTagsRequest([request]));

        // assert
        (await files.GetFileInfoAsync(request.FileId, true)).Tags.Should().BeEmpty();
    }

    [Fact]
    public async Task RenameRequiresExplicitArchiveState()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var client = new TagSourcesClient(httpClient);
        var source = await client.CreateTagSourceAsync(new CreateTagSourceCommand("Archived"));
        await client.UpdateTagSourceAsync(source.Id, new UpdateTagSourceRequest(true, source.Name));

        // act
        using var response = await httpClient.PutAsJsonAsync($"/tag-sources/{source.Id}", new { Name = "Renamed" });

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetTagSourcesAsync()).Single(x => x.Id == source.Id).IsArchived.Should().BeTrue();
    }

    [Fact]
    public async Task DefaultFileResponseCanBeReadWithLegacyEnums()
    {
        // arrange
        using var httpClient = _webApp.Client;
        using var scope = _webApp.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var client = new TagSourcesClient(httpClient);
        var sources = await client.GetTagSourcesAsync();
        sources.Where(x => x.IsBuiltIn).Select(x => (x.Id, x.Name)).Should().BeEquivalentTo(
            Enum.GetValues<MetadataSource>().Select(x => ((int)x, x.ToString())));
        var fileId = Guid.NewGuid();
        await mediator.Send(
            new ActualizeFileInfoForSourceCommand(
                fileId,
                WellKnownTagSources.Danbooru.Id,
                [new("General", $"wire-{fileId:N}", null, [], Domain.TagAggregate.TagOptions.None)],
                [new("42", "Note", 1, 2, 3, 4)]));
        var files = new FilesClient(httpClient);
        var tagId = (await files.GetFileInfoAsync(fileId, true)).Tags.Single().Tag.Id;
        var custom = await client.CreateTagSourceAsync(new CreateTagSourceCommand("NotAnEnumMember"));
        await files.BindTagsAsync(
            new BindTagsRequest([new(fileId, custom.Id, tagId, null)], SameTagHandleStrategy.AddNewFileTag));

        // act
        var legacy = await httpClient.GetFromJsonAsync<LegacyFile>($"/files/{fileId}");

        // assert
        legacy!.Tags.Single().Source.Should().Be(MetadataSource.Danbooru);
        legacy.Notes.Single().Source.Should().Be(MetadataSource.Danbooru);
        legacy.Notes.Single().SourceId.Should().Be("42");
    }

    [Fact]
    public async Task ConcurrentBindingsToTheSameFilesPreserveBothSources()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var files = new FilesClient(httpClient);
        var source = await new TagSourcesClient(httpClient).CreateTagSourceAsync(new CreateTagSourceCommand("Concurrent bindings"));
        var tag = await CreateTag(httpClient);
        var fileIds = new[] { Guid.NewGuid(), Guid.NewGuid() };

        Task Bind(IEnumerable<Guid> ids, int sourceId)
            => files.BindTagsAsync(
                new BindTagsRequest(
                    ids.Select(id => new FileTagRequest(id, sourceId, tag.Id, null)).ToArray(),
                    SameTagHandleStrategy.AddNewFileTag));

        // act
        await Task.WhenAll(Bind(fileIds, source.Id), Bind(fileIds.Reverse(), WellKnownTagSources.Manual.Id));

        // assert
        foreach (var fileId in fileIds)
        {
            var info = await files.GetFileInfoAsync(fileId, true);
            info.Tags.Select(x => x.TagSource.Id).Should().BeEquivalentTo([source.Id, WellKnownTagSources.Manual.Id]);
        }
    }

    [Fact]
    public async Task ArchiveCannotCommitBeforeAnInFlightBinding()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var source = await new TagSourcesClient(httpClient).CreateTagSourceAsync(new CreateTagSourceCommand("In-flight binding"));
        var tag = await CreateTag(httpClient);
        using var binding = _webApp.GetScope();
        using var archive = _webApp.GetScope();
        var bindingDb = _webApp.GetDbContext(binding);
        var archiveDb = _webApp.GetDbContext(archive);
        await using var transaction = await bindingDb.Database.BeginTransactionAsync();

        // act
        var mediator = binding.ServiceProvider.GetRequiredService<IMediator>();
        await mediator.Send(
            new BindTagsCommand([new(Guid.NewGuid(), tag.Id, null, source.Id)], DomainStrategy.AddNewFileTag));

        var acquireArchiveLock = () => archiveDb.Database.ExecuteSqlAsync(
            $"""SELECT "Id" FROM "TagSources" WHERE "Id" = {source.Id} FOR NO KEY UPDATE NOWAIT""");

        // assert
        var error = await acquireArchiveLock.Should().ThrowExactlyAsync<PostgresException>();
        error.Which.SqlState.Should().Be(PostgresErrorCodes.LockNotAvailable);
        await transaction.CommitAsync();

        await new TagSourcesClient(httpClient).UpdateTagSourceAsync(source.Id, new UpdateTagSourceRequest(true, source.Name));
    }

    [Fact]
    public async Task BuiltInSearchScopeOnlyRestrictsTheSpecifiedCriterion()
    {
        // arrange
        using var httpClient = _webApp.Client;
        var files = new FilesClient(httpClient);
        var source = await new TagSourcesClient(httpClient).CreateTagSourceAsync(new CreateTagSourceCommand("Mixed search scope"));
        var tag = await CreateTag(httpClient);
        var second = await CreateTag(httpClient);
        var fileId = Guid.NewGuid();
        var bind = new FileTagRequest(fileId, source.Id, tag.Id, "5");
        await files.BindTagsAsync(new BindTagsRequest([bind], SameTagHandleStrategy.AddNewFileTag));
        await files.BindTagsAsync(
            new BindTagsRequest(
                [new(fileId, WellKnownTagSources.Manual.Id, second.Id, null)],
                SameTagHandleStrategy.AddNewFileTag));

        var normal = new TagSearchEntry(false, tag.Id, TagSearchScope.Included, "=5");
        var preset = new TagSearchEntry(true, tag.Id, TagSearchScope.Included, "=5");
        var inverse = new TagSearchEntry(true, tag.Id, TagSearchScope.Excluded, null);
        var builtIn = new TagSearchEntry(true, second.Id, TagSearchScope.Included, null);

        // assert
        (await files.SearchFilesFastAsync(new([normal, builtIn]))).Should().Equal(fileId);
        (await files.SearchFilesFastAsync(new([preset]))).Should().BeEmpty();
        (await files.FilterFilesAsync(new([fileId], [inverse]))).Should().Equal(fileId);
        (await files.CountFilterFilesAsync(new([fileId], [inverse]))).Should().Be(1);
    }

    private static async Task<Tag> CreateTag(HttpClient httpClient)
    {
        var tags = new TagsClient(httpClient);
        var type = (await tags.GetTagTypesAsync()).First(x => x.Name == "General");
        return await tags.CreateTagAsync(new CreateTagCommand(true, $"test-{Guid.NewGuid():N}", TagOptions.None, [], type.Id));
    }

    private record LegacyFile(IReadOnlyCollection<LegacyTag> Tags, IReadOnlyCollection<LegacyNote> Notes);

    private record LegacyTag(
        [property: JsonConverter(typeof(JsonStringEnumConverter<MetadataSource>))] MetadataSource Source);

    private record LegacyNote(
        [property: JsonConverter(typeof(JsonStringEnumConverter<MetadataSource>))] MetadataSource Source,
        string? SourceId);
}
