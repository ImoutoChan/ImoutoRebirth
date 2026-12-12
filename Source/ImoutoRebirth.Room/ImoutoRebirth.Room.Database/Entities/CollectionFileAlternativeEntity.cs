namespace ImoutoRebirth.Room.Database.Entities;

public class CollectionFileAlternativeEntity
{
    public Guid Id { get; set; }

    public Guid CollectionFileId { get; set; }

    public required string Md5 { get; set; }

    public int Position { get; set; }
}
