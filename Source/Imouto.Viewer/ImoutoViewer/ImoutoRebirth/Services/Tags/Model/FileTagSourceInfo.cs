namespace ImoutoViewer.ImoutoRebirth.Services.Tags.Model;

internal record FileTagSourceInfo(int Id, string Name, bool IsBuiltIn)
{
    public string DisplayName => IsBuiltIn ? Name : $"{Name} (#{Id})";

    public static FileTagSourceInfo Manual { get; } = new((int)FileTagSource.Manual, nameof(FileTagSource.Manual), true);
}
