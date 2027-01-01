using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup.Tests;

public class ArchiveTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RoundTrip(bool encrypted, bool credentials)
    {
        // arrange
        var path = Path.Combine(_root.FullName, "test" + BackupArchive.Extension);
        var password = encrypted ? "Test-12345" : null;

        var sizes = new Dictionary<string, long>();

        foreach (var name in BackupArchive.Parts)
        {
            var part = Path.Combine(_root.FullName, name);
            Directory.CreateDirectory(Path.GetDirectoryName(part)!);
            File.WriteAllText(part, name);

            sizes[name] = new FileInfo(part).Length;
        }

        var header = new Manifest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "4.1.0",
            "Automatic",
            encrypted,
            credentials,
            1,
            sizes);

        // act
        var partial = path + ".partial";
        BackupArchive.Write(partial, _root.FullName, header, password, default);

        // assert
        if (OperatingSystem.IsWindows())
            AssertPrivateArchive(partial);

        File.Move(partial, path);

        if (OperatingSystem.IsWindows())
            AssertPrivateArchive(path);

        Assert.Equal(header.BackupId, BackupArchive.Inspect(path).BackupId);
        Assert.Equal(credentials, BackupArchive.Verify(path, password, Path.Combine(_root.FullName, "restore")).IncludesCredentials);

        foreach (var name in BackupArchive.Parts)
            Assert.Equal(name, File.ReadAllText(Path.Combine(_root.FullName, "restore", name)));

        if (encrypted)
            Assert.ThrowsAny<Exception>(() => BackupArchive.Verify(path, "bad"));

        const string sevenZip = @"C:\Program Files\7-Zip\7z.exe";
        if (File.Exists(sevenZip))
        {
            using var process = Process.Start(new ProcessStartInfo(sevenZip)
            {
                ArgumentList = { "t", "-pTest-12345", path },
                CreateNoWindow = true
            })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        using (var file = File.OpenWrite(path))
            file.SetLength(file.Length / 2);

        Assert.ThrowsAny<Exception>(() => BackupArchive.Verify(path, password));
    }

    [SupportedOSPlatform("windows")]
    private static void AssertPrivateArchive(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var allowed = new[]
        {
            identity.User!,
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)
        };

        var security = new FileInfo(path).GetAccessControl();
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();

        Assert.True(security.AreAccessRulesProtected);
        Assert.Equal(allowed.Length, rules.Length);
        Assert.All(rules, rule =>
        {
            Assert.False(rule.IsInherited);
            Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            Assert.Equal(FileSystemRights.FullControl, rule.FileSystemRights);
        });
        Assert.Equal(allowed.Select(x => x.Value).Order(), rules.Select(x => x.IdentityReference.Value).Order());
    }

    [Fact]
    public void RetainsLastAvailableYearAndProtectedCopies()
    {
        // arrange
        var id = Guid.NewGuid();
        var catalog = new Catalog();
        var items = Enumerable.Range(0, 1100).Select(i =>
        {
            var stamp = new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero).AddDays(-i);
            var header = new Manifest(Guid.NewGuid(), id, stamp, "4", "Automatic", false, false, 1, []);
            catalog.Verified[header.BackupId] = "verified";

            return new BackupItem(i.ToString(), 1, header);
        }).ToArray();

        catalog.Pinned.Add(items[500].Id);

        // act
        var expired = History.Classify(items, id, catalog, new());

        // assert
        Assert.Equal(7, items.Count(x => x.Reasons.Contains("Daily")));
        Assert.Equal(4, items.Count(x => x.Reasons.Contains("Weekly")));
        Assert.Equal(12, items.Count(x => x.Reasons.Contains("Monthly")));
        Assert.Equal(items.Select(x => x.Date.Year).Distinct().Count(), items.Count(x => x.Reasons.Contains("Yearly")));

        Assert.DoesNotContain(items[500], expired);
        Assert.Contains(items[501], expired);
    }

    public void Dispose() => _root.Delete(true);
}
