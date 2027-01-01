using System.Security.AccessControl;
using System.Security.Principal;
using ImoutoRebirth.Tori.Services;

namespace ImoutoRebirth.Tori.Tests;

public class InstallationPermissionsTests
{
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void OnlyDesktopApplicationsPropagateUsersAccessToFiles()
    {
        if (!OperatingSystem.IsWindows())
            return;

        // arrange
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        // act
        var root = InstallationPermissions.RootPermissions();
        var service = InstallationPermissions.DirectoryPermissions(true);
        var desktop = InstallationPermissions.DirectoryPermissions(false);

        // assert
        Assert.True(root.AreAccessRulesProtected);
        Assert.True(service.AreAccessRulesProtected);
        Assert.True(desktop.AreAccessRulesProtected);

        var rootRules = root.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
        var serviceRules = service.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
        var desktopRules = desktop.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();

        Assert.Equal(InheritanceFlags.None, Assert.Single(rootRules, x => x.IdentityReference == users).InheritanceFlags);
        Assert.DoesNotContain(serviceRules, x => x.IdentityReference == users);
        var desktopAccess = Assert.Single(desktopRules, x => x.IdentityReference == users);
        Assert.Equal(InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, desktopAccess.InheritanceFlags);
        Assert.Equal(FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, desktopAccess.FileSystemRights);
    }
}
