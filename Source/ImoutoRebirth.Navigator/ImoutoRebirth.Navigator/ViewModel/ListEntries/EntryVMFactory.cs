using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using ImoutoRebirth.Navigator.Model;

namespace ImoutoRebirth.Navigator.ViewModel.ListEntries;

internal class EntryVMFactory
{
    private static readonly string[] ImageExtensions = [".jpg", ".png", ".jpeg", ".bmp", ".gif", ".tiff", ".webp", ".jfif"];
    private static readonly string[] VideoExtensions = Enum.GetNames<VideoFormat>().Select(x => "." + x).ToArray();

    private readonly IReadOnlyCollection<(string From, string To)> _pathOverrides;

    public EntryVMFactory(string? pathOverrides)
    {
        _pathOverrides = (pathOverrides ?? string.Empty)
            .Split(";;;", StringSplitOptions.RemoveEmptyEntries)
            .Select(replace => replace.Split("->", StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2)
            .Select(parts => (parts[0], parts[1]))
            .ToArray();
    }

    public INavigatorListEntry? CreateListEntry(
        string path,
        Size initPreviewSize,
        Guid? dbId = null)
    {
        path = OverridePath(path);

        if (IsImage(path))
            return new ImageEntryVM(path, initPreviewSize, dbId);

        if (!FileExists(path))
            return null;

        if (IsVideo(path))
            return new VideoEntryVM(path, initPreviewSize, dbId);

        if (path.EndsWith(".zip"))
        {
            return new UgoiraEntryVM(path, initPreviewSize, dbId);
        }

        if (path.EndsWith(".cbz")
            || path.EndsWith(".rar")
            || path.EndsWith(".cbr")
            || path.EndsWith(".7z")
            || path.EndsWith(".cb7"))
        {
            return new DodjiEntryVM(path, initPreviewSize, dbId);
        }

        return null;
    }

    private static bool IsImage(string path) => HasExtension(path, ImageExtensions);

    private static bool IsVideo(string path)
        => HasExtension(path, VideoExtensions) || path.EndsWith(".m4v") || path.EndsWith(".swf");

    private static bool HasExtension(string path, string[] extensions)
    {
        foreach (var extension in extensions)
        {
            if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private string OverridePath(string path)
    {
        foreach (var (from, to) in _pathOverrides)
            path = path.Replace(from, to);

        return path;
    }

    [DllImport("Shlwapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool PathFileExists(StringBuilder path);

    private static bool FileExists(string path)
    {
        // A StringBuilder is required for interops calls that use strings
        var builder = new StringBuilder();
        builder.Append(path);
        return PathFileExists(builder);
    }
}
