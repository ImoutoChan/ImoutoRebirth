using System.Data;
using ImoutoRebirth.Common;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Lilin.Application.Persistence;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

[CommandQuery(IsolationLevel.ReadCommitted)]
public record UnbindTagsCommand(IReadOnlyCollection<BindTag> FileTags) : ICommand;

internal class UnbindTagsCommandHandler : ICommandHandler<UnbindTagsCommand>
{
    private readonly IFileInfoRepository _fileInfoRepository;
    private readonly ITextSourcesRepository _textSourcesRepository;
    private readonly IEventStorage _eventStorage;

    public UnbindTagsCommandHandler(
        IFileInfoRepository fileInfoRepository,
        ITextSourcesRepository textSourcesRepository,
        IEventStorage eventStorage)
    {
        _fileInfoRepository = fileInfoRepository;
        _textSourcesRepository = textSourcesRepository;
        _eventStorage = eventStorage;
    }

    public async Task Handle(UnbindTagsCommand request, CancellationToken ct)
    {
        if (request.FileTags.None())
            return;

        var sources = await _textSourcesRepository.Get(ct);
        sources.ValidateIds(request.FileTags.Select(x => x.SourceId).ToHashSet(), allowArchived: true);

        foreach (var group in request.FileTags.GroupBy(x => x.FileId).OrderBy(x => x.Key))
        {
            var fileInfo = await _fileInfoRepository.Get(group.Key, ct);

            foreach (var tag in group)
            {
                var result = fileInfo.RemoveFileTag(tag.TagId, tag.SourceId, tag.Value);
                _eventStorage.AddRange(result);
            }

            await _fileInfoRepository.Save(fileInfo);
        }
    }
}
