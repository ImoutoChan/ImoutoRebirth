using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using ImoutoRebirth.Common.Tests;
using ImoutoRebirth.Lilin.Application.TagSlice;
using ImoutoRebirth.Lilin.WebApi.Client;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using CreateTagCommand = ImoutoRebirth.Lilin.Application.TagSlice.CreateTagCommand;

namespace ImoutoRebirth.Lilin.IntegrationTests;

[Collection("WebApplication")]
public class UpdateTagsCountersCommandTests
{
    private readonly TestWebApplicationFactory<Program> _webApp;

    public UpdateTagsCountersCommandTests(TestWebApplicationFactory<Program> webApp) => _webApp = webApp;

    [Fact]
    public async Task UpdateTagsCountersCommand()
    {
        // arrange
        using var scope = _webApp.GetScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var context = _webApp.GetDbContext(scope);
        var httpClient = _webApp.Client;
        
        var file1Id = Guid.NewGuid();
        var file2Id = Guid.NewGuid();
        var file3Id = Guid.NewGuid();
        var file4Id = Guid.NewGuid();
        var file5Id = Guid.NewGuid();

        var types = await httpClient.GetFromJsonAsync<IReadOnlyCollection<TagType>>("/tags/types");
        var newTag1 = await CreateNewTag(httpClient, types, "1girl");
        var newTag2 = await CreateNewTag(httpClient, types, "2girl");
        var newTag3 = await CreateNewTag(httpClient, types, "solo");
        var newTag4 = await CreateNewTag(httpClient, types, "blue hair");

        await httpClient.PostAsJsonAsync(
            "/files/tags",
            new BindTagsRequest(
                [
                    new(file1Id, WellKnownTagSources.Manual.Id, newTag1.Id, null),
                    new(file1Id, WellKnownTagSources.Manual.Id, newTag3.Id, null),
                    new(file1Id, WellKnownTagSources.Manual.Id, newTag4.Id, null),

                    new(file2Id, WellKnownTagSources.Manual.Id, newTag2.Id, null),
                    new(file2Id, WellKnownTagSources.Manual.Id, newTag4.Id, null),

                    new(file3Id, WellKnownTagSources.Manual.Id, newTag1.Id, null),
                    new(file3Id, WellKnownTagSources.Manual.Id, newTag3.Id, null),

                    new(file4Id, WellKnownTagSources.Manual.Id, newTag3.Id, null),
                    new(file4Id, WellKnownTagSources.Manual.Id, newTag4.Id, null),

                    new(file5Id, WellKnownTagSources.Manual.Id, newTag2.Id, null),
                ],
                SameTagHandleStrategy.ReplaceExistingValue));
        
        var unusedTag = await CreateNewTag(httpClient, types, "unused");
        await context.Tags.Where(x => x.Id == unusedTag.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Count, 1));
        await httpClient.PostAsJsonAsync(
            "/files/tags",
            new BindTagsRequest(
                [new(file1Id, WellKnownTagSources.Danbooru.Id, newTag1.Id, null)],
                SameTagHandleStrategy.ReplaceExistingValue));

        // act
        await mediator.Send(new UpdateTagsCountersCommand());

        // assert
        var tag1 = context.Tags.First(x => x.Id == newTag1.Id);
        tag1.Count.Should().Be(2);
        var tag2 = context.Tags.First(x => x.Id == newTag2.Id);
        tag2.Count.Should().Be(2);
        var tag3 = context.Tags.First(x => x.Id == newTag3.Id);
        tag3.Count.Should().Be(3);
        var tag4 = context.Tags.First(x => x.Id == newTag4.Id);
        tag4.Count.Should().Be(3);
        context.Tags.Single(x => x.Id == unusedTag.Id).Count.Should().Be(0);

        var rowVersion = await ReadTagVersion();
        await mediator.Send(new UpdateTagsCountersCommand());
        (await ReadTagVersion()).Should().Be(rowVersion);

        Task<string> ReadTagVersion() => context.Database
            .SqlQuery<string>($"""SELECT xmin::text AS "Value" FROM "Tags" WHERE "Id" = {newTag1.Id}""")
            .SingleAsync();
    }
    
    private static async Task<Tag> CreateNewTag(
        HttpClient client,
        IReadOnlyCollection<TagType>? types,
        string namePrefix,
        bool hasValue = false)
    {
        var typeId = types!.First(x => x.Name == "General").Id;
        return await client
            .PostAsJsonAsync(
                "/tags",
                new CreateTagCommand(
                    typeId,
                    namePrefix + Guid.NewGuid(),
                    hasValue,
                    [],
                    Domain.TagAggregate.TagOptions.None))
            .ReadResult<Tag>();
    }
}