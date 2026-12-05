using System.Text.Json.Serialization;
using ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;
using ImoutoRebirth.Lilin.Domain.FileInfoAggregate;

namespace ImoutoRebirth.Lilin.UI.WebApi;

public record BindTagsRequest(IReadOnlyCollection<FileTagRequest> FileTags, SameTagHandleStrategy SameTagHandleStrategy)
{
    internal BindTagsCommand ToCommand()
        => new(FileTags.Select(x => x.ToBindTag()).ToArray(), SameTagHandleStrategy);
}

public record UnbindTagsRequest(IReadOnlyCollection<FileTagRequest> FileTags)
{
    internal UnbindTagsCommand ToCommand()
        => new(FileTags.Select(x => x.ToBindTag()).ToArray());
}

public record FileTagRequest(
    Guid FileId,
    Guid TagId,
    string? Value,
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict)] int SourceId)
{
    internal BindTag ToBindTag() => new(FileId, TagId, Value, SourceId);
}
