using System.Data;
using ImoutoRebirth.Common.Cqrs.Abstract;
using ImoutoRebirth.Common.Cqrs.Behaviors;
using ImoutoRebirth.Lilin.Application.Persistence;

namespace ImoutoRebirth.Lilin.Application.FileInfoSlice.Commands;

public record AlternativeFile(Guid Id, string Md5);

[CommandQuery(IsolationLevel.ReadCommitted)]
public record SynchronizeFileAlternativesCommand(Guid FileId, IReadOnlyList<AlternativeFile> Alternatives)
    : ICommand<IReadOnlyCollection<AlternativeFile>>;

internal class SynchronizeFileAlternativesCommandHandler
    : ICommandHandler<SynchronizeFileAlternativesCommand, IReadOnlyCollection<AlternativeFile>>
{
    private readonly IFileInfoRepository _fileInfoRepository;
    private readonly IFileAlternativesRepository _alternatives;
    private readonly IFileMetadataUpdater _metadataUpdater;

    public SynchronizeFileAlternativesCommandHandler(
        IFileInfoRepository fileInfoRepository,
        IFileAlternativesRepository alternatives,
        IFileMetadataUpdater metadataUpdater)
    {
        _fileInfoRepository = fileInfoRepository;
        _alternatives = alternatives;
        _metadataUpdater = metadataUpdater;
    }

    public async Task<IReadOnlyCollection<AlternativeFile>> Handle(
        SynchronizeFileAlternativesCommand command,
        CancellationToken ct)
    {
        var original = await _fileInfoRepository.Get(command.FileId, ct);
        var pending = await _alternatives.Synchronize(command.FileId, command.Alternatives, ct);

        if (await _metadataUpdater.ApplyAlternatives(original, null, ct))
            await _fileInfoRepository.Save(original);

        return pending;
    }
}
