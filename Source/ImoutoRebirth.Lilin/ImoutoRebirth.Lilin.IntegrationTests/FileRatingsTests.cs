using MediatR;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Queries;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ImoutoRebirth.Lilin.IntegrationTests;

[Collection("WebApplication")]
public class FileRatingsTests
{
    private readonly TestWebApplicationFactory<Program> _webApp;

    public FileRatingsTests(TestWebApplicationFactory<Program> webApp) => _webApp = webApp;

    [Fact]
    public async Task Handle_ShouldReturnOnlyRatingsAndFavoritesForRequestedFiles()
    {
        // arrange
        using var scope = _webApp.GetScope();
        var db = _webApp.GetDbContext(scope);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var typeId = await db.TagTypes.Select(x => x.Id).FirstAsync();
        async Task<TagEntity> Tag(string name) => await db.Tags.FirstOrDefaultAsync(x => x.Name == name)
            ?? new TagEntity { Id = Guid.NewGuid(), TypeId = typeId, Name = name };
        var favorite = await Tag("Favorite");
        var rate = await Tag("Rate");
        var rated = Guid.NewGuid();
        var invalid = Guid.NewGuid();
        var outside = Guid.NewGuid();
        var annotated = Guid.NewGuid();
        var customSource = new TagSourceEntity { Id = int.MaxValue, Name = "Agent" };
        db.FileTags.AddRange(
            new FileTagEntity { Id = Guid.NewGuid(), FileId = rated, Tag = favorite },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = rated, Tag = rate, Value = "4" },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = invalid, Tag = rate, Value = "invalid" },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = outside, Tag = favorite },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = annotated, Tag = favorite, TagSource = customSource },
            new FileTagEntity { Id = Guid.NewGuid(), FileId = annotated, Tag = rate, TagSource = customSource, Value = "5" });
        await db.SaveChangesAsync();

        // act
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var ratings = await mediator.Send(new FileRatingsQuery([rated, invalid, rated, annotated, Guid.NewGuid()]));

        // assert
        ratings.Should().BeEquivalentTo([new FileRating(rated, true, 4), new FileRating(invalid, false, 0)]);
    }
}
