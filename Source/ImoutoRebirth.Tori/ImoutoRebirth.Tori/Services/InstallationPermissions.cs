using System.Runtime.Versioning;
using System.Security.AccessControl;

namespace ImoutoRebirth.Tori.Services;

[SupportedOSPlatform("windows")]
internal static class InstallationPermissions
{
    private const AccessControlSections Sections = AccessControlSections.Owner | AccessControlSections.Access;

    internal static DirectorySecurity RootPermissions() => CreateDirectoryPermissions("(A;;FRFX;;;BU)");

    internal static DirectorySecurity DirectoryPermissions(bool service)
        => CreateDirectoryPermissions(service ? "" : "(A;OICI;FRFX;;;BU)");

    private static DirectorySecurity CreateDirectoryPermissions(string usersAccess)
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(
            "O:BAD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;RC;;;OW)" +
            usersAccess,
            Sections);
        return security;
    }

    internal static void PrepareRoot(DirectoryInfo root, IReadOnlyCollection<string> directories)
    {
        for (DirectoryInfo? current = root; current != null; current = current.Parent)
        {
            if (current.Exists && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Installation path contains a link: {current.FullName}");
        }

        if (root.Parent == null)
            throw new IOException("A dedicated installation directory is required.");

        root.Create();
        foreach (var item in root.EnumerateFileSystemInfos())
        {
            var expected = item is DirectoryInfo
                ? directories.Contains(item.Name, StringComparer.OrdinalIgnoreCase)
                : item.Name is "configuration.json" or "version.txt";
            if (!expected || item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Unexpected installation entry: {item.FullName}");
        }

        root.SetAccessControl(RootPermissions());
        foreach (var file in root.EnumerateFiles())
        {
            var security = new FileSecurity();
            security.SetSecurityDescriptorSddlForm("O:BAD:P(A;;FA;;;BA)(A;;FA;;;SY)", Sections);
            file.SetAccessControl(security);
        }
    }
}
