namespace ImoutoRebirth.Lilin.DataAccess.Entities;

public class AlternativeFileMetadataEntity
{
    public Guid AlternativeFileId { get; set; }

    public int Source { get; set; }

    public required string Metadata { get; set; }
}
