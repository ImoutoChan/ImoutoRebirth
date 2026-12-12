namespace ImoutoRebirth.Lilin.DataAccess.Entities;

public class AppliedFileAlternativeEntity
{
    public Guid FileId { get; set; }

    public int Source { get; set; }

    public Guid AlternativeFileId { get; set; }
}
