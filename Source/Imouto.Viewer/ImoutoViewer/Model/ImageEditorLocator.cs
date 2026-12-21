using System.IO;
using System.Security;
using Microsoft.Win32;

namespace ImoutoViewer.Model;

internal static class ImageEditorLocator
{
    public static string? Find(params string[] executableNames)
        => executableNames.SelectMany(GetCandidates).FirstOrDefault(File.Exists);

    private static IEnumerable<string?> GetCandidates(string executable)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Path.Combine(local, "Microsoft", "WindowsApps", executable);

        var appPath = $@"Software\Microsoft\Windows\CurrentVersion\App Paths\{executable}";
        var shell = $@"HKEY_CLASSES_ROOT\Applications\{executable}\shell";

        yield return ReadExecutable($@"HKEY_CURRENT_USER\{appPath}", executable);
        yield return ReadExecutable($@"HKEY_LOCAL_MACHINE\{appPath}", executable);
        yield return ReadExecutable($@"{shell}\edit\command", executable);
        yield return ReadExecutable($@"{shell}\open\command", executable);

        if (executable == "mspaint.exe")
            yield return Path.Combine(Environment.SystemDirectory, executable);

        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var directory = Environment.GetFolderPath(root);
            if (string.IsNullOrEmpty(directory))
                continue;

            if (executable == "Photoshop.exe")
            {
                foreach (var folder in GetPhotoshopFolders(directory))
                    yield return Path.Combine(folder, executable);
            }
            else if (executable is "i_view64.exe" or "i_view32.exe")
            {
                yield return Path.Combine(directory, "IrfanView", executable);
            }
            else if (executable == "photocraft.exe")
            {
                yield return Path.Combine(directory, "PhotoCraft", executable);
            }
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
            if (Path.IsPathFullyQualified(directory))
                yield return Path.Combine(directory, executable);
        }
    }

    private static string? ReadExecutable(string key, string executable)
    {
        try
        {
            if (Registry.GetValue(key, "", null) is not string command)
                return null;

            var path = Environment.ExpandEnvironmentVariables(command).TrimStart().TrimStart('"');
            var end = path.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (end < 0 || !Path.IsPathFullyQualified(path))
                return null;

            end += ".exe".Length;
            if (end < path.Length && path[end] != '"' && !char.IsWhiteSpace(path[end]))
                return null;

            path = path[..end];
            return Path.GetFileName(path).Equals(executable, StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IEnumerable<string> GetPhotoshopFolders(string directory)
    {
        try
        {
            var adobe = Path.Combine(directory, "Adobe");
            if (!Directory.Exists(adobe))
                return [];

            return Directory.GetDirectories(adobe, "Adobe Photoshop*")
                .OrderDescending(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
