namespace ImoutoViewer.Extensions;

public static class ImageExtensions
{
    private static readonly string[] Formats = [".jpg", ".png", ".jpeg", ".bmp", ".gif", ".tiff", ".webp", ".jfif"];

    public static bool IsImage(this string filePath)
    {
        foreach (var format in Formats)
        {
            if (filePath.EndsWith(format, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
