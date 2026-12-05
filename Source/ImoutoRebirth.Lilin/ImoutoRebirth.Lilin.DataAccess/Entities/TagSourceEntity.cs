namespace ImoutoRebirth.Lilin.DataAccess.Entities;

public class TagSourceEntity
{
    public int Id { get; set; }

    public required string Name { get; set; }

    public bool IsBuiltIn { get; set; }

    public bool IsArchived { get; set; }
}
