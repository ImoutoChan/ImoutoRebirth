#nullable enable
namespace ImoutoViewer.ImoutoRebirth.Services.Tags.Model;

internal class FileTag
{
    public FileTag(Guid fileId, Tag tag, string? value, FileTagSourceInfo source)
    {
        FileId = fileId;
        Tag = tag;
        Value = value;
        Source = source;
    }

    public Guid FileId { get; }

    public Tag Tag { get; }

    public string? Value { get; set; }

    public FileTagSourceInfo Source { get; }

    public bool IsEditable => Source.Id == FileTagSourceInfo.Manual.Id;

    public bool CanUnbind => IsEditable || !Source.IsBuiltIn;
}
