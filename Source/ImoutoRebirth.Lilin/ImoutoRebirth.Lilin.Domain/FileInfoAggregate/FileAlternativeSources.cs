namespace ImoutoRebirth.Lilin.Domain.FileInfoAggregate;

public record AlternativeMatch(int Source, Guid AlternativeFileId, int Position);

public record AlternativeChange(int Source, Guid? AlternativeFileId);

public class FileAlternativeSources
{
    private readonly IReadOnlyCollection<AlternativeMatch> _matches;
    private readonly IReadOnlyDictionary<int, Guid> _applied;

    public FileAlternativeSources(
        IReadOnlyCollection<AlternativeMatch> matches,
        IReadOnlyDictionary<int, Guid> applied)
    {
        _matches = matches;
        _applied = applied;
    }

    public IReadOnlyCollection<AlternativeChange> SelectChanges(FileInfo original, Guid? updatedAlternativeId)
    {
        var preferred = _matches
            .OrderBy(x => x.Position)
            .DistinctBy(x => x.Source)
            .ToDictionary(x => x.Source, x => x.AlternativeFileId);
        var changes = new List<AlternativeChange>();

        foreach (var source in preferred.Keys.Union(_applied.Keys))
        {
            var hasAlternative = _applied.TryGetValue(source, out var current);
            if (!hasAlternative && original.HasMetadata(source))
                continue;

            if (!preferred.TryGetValue(source, out var next))
            {
                changes.Add(new AlternativeChange(source, null));
            }
            else if (!hasAlternative || current != next || updatedAlternativeId == next)
            {
                changes.Add(new AlternativeChange(source, next));
            }
        }

        return changes;
    }
}
