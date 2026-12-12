namespace ImoutoRebirth.Lilin.DataAccess.Entities;

public class FileAlternativeEntity
{
    public Guid AlternativeFileId { get; set; }

    public Guid FileId { get; set; }

    public required string Md5 { get; set; }

    public int? Position { get; set; }

    public bool SearchPending { get; set; }
}
