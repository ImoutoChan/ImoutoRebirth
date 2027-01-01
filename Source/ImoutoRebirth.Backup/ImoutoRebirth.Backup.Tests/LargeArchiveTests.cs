using System.Diagnostics;
using Xunit;
using ImoutoRebirth.Backup.Core.Archives;

namespace ImoutoRebirth.Backup.Tests;

public class LargeArchiveTests
{
    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    public void Zip64CanReadADumpLargerThanFourGiB()
    {
        var root = Directory.CreateTempSubdirectory("ImoutoZip64-");
        try
        {
            // arrange
            var sizes = new Dictionary<string, long>();
            foreach (var name in BackupArchive.Parts)
            {
                var path = Path.Combine(root.FullName, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                using var stream = File.Create(path);
                stream.SetLength(name == "databases/Lilin.dump" ? (long)uint.MaxValue + 32 : 32);
                sizes[name] = stream.Length;
            }

            var archive = Path.Combine(root.FullName, "large" + BackupArchive.Extension);
            var header = new Manifest(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.Now, "4", "Manual", false, false, 1, sizes);

            // act
            BackupArchive.Write(archive, root.FullName, header, null, default);

            // assert
            Assert.True(new FileInfo(archive).Length > uint.MaxValue);
            Assert.Equal(header.BackupId, BackupArchive.Verify(archive, null).BackupId);
            const string sevenZip = @"C:\Program Files\7-Zip\7z.exe";
            if (File.Exists(sevenZip))
            {
                using var process = Process.Start(new ProcessStartInfo(sevenZip)
                {
                    ArgumentList = { "t", archive },
                    CreateNoWindow = true
                })!;
                process.WaitForExit();
                Assert.Equal(0, process.ExitCode);
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
