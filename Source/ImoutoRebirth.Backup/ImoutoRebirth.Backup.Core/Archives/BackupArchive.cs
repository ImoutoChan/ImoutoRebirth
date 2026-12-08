using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using ImoutoRebirth.Backup.Core.Configuration;

namespace ImoutoRebirth.Backup.Core.Archives;

public static class BackupArchive
{
    public const string Extension = ".imoutorebirth.backup";

    public static readonly IReadOnlyCollection<string> Databases = ["Room", "Lilin", "Meido"];

    public static readonly IReadOnlyCollection<string> Parts =
    [
        "databases/Room.dump", "databases/Lilin.dump", "databases/Meido.dump",
        "settings/Navigator.json", "settings/Viewer.json", "settings/configuration.json", "settings/backup.settings.json"
    ];

    public static void Write(string path, string source, Manifest manifest, string? password, CancellationToken ct)
    {
        if (manifest.Encrypted != !string.IsNullOrEmpty(password))
            throw new InvalidDataException("Encryption settings and password do not match.");

        using var file = CreateArchive(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);

        var hashes = new Dictionary<string, string>();
        using var header = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(manifest, Storage.Json));
        hashes["manifest.json"] = Add(zip, "manifest.json", header, null, ct);

        foreach (var name in Parts)
        {
            using var input = File.OpenRead(Path.Combine(source, name));
            hashes[name] = Add(zip, name, input, password, ct);
        }

        using var checks = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(hashes, Storage.Json));
        Add(zip, "checksums.json", checks, password, ct);
    }

    private static FileStream CreateArchive(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            });
        }

        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("Cannot identify the backup owner.");

        var security = new FileSecurity();
        security.SetSecurityDescriptorSddlForm($"D:P(A;;FA;;;{owner.Value})(A;;FA;;;BA)(A;;FA;;;SY)");

        var file = new FileInfo(path).Create(
            FileMode.CreateNew,
            FileSystemRights.FullControl,
            FileShare.None,
            4096,
            FileOptions.None,
            security);

        try
        {
            if (!file.GetAccessControl().AreAccessRulesProtected)
                throw new IOException("Choose a backup location that supports Windows file permissions.");

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static string Add(ZipArchive zip, string name, Stream input, string? password, CancellationToken ct)
    {
        var entry = password == null
            ? zip.CreateEntry(name, CompressionLevel.NoCompression)
            : zip.CreateEntry(name, CompressionLevel.NoCompression, password, ZipEncryptionMethod.Aes256);

        using var output = entry.Open();

        return Copy(input, output, input.Length, ct);
    }

    private static string Copy(Stream input, Stream output, long length, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072];

        long total = 0;
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            total = checked(total + read);

            if (total > length)
                throw new InvalidDataException("Entry exceeds expected size.");

            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }

        if (total != length)
            throw new InvalidDataException("Truncated backup entry.");

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static byte[] Metadata(ZipArchive zip, string name, string? password = null)
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidDataException(name);
        if (entry.Length is < 1 or > 65536)
            throw new InvalidDataException(name);

        using var stream = entry.IsEncrypted ? entry.Open(password) : entry.Open();
        using var result = new MemoryStream();

        Copy(stream, result, entry.Length, default);
        return result.ToArray();
    }

    public static Manifest Inspect(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return Parse(Metadata(zip, "manifest.json"), zip);
    }

    private static Manifest Parse(byte[] bytes, ZipArchive zip)
    {
        var manifest = JsonSerializer.Deserialize<Manifest>(bytes, Storage.Json);
        if (manifest is not { FormatVersion: 1, Kind: "Manual" or "Automatic", Sizes: not null }
            || manifest.InstallationId == Guid.Empty || manifest.BackupId == Guid.Empty
            || zip.Entries.Count != Parts.Count + 2 || manifest.Sizes.Count != Parts.Count)
            throw new InvalidDataException("Invalid or unsupported backup.");

        foreach (var name in Parts.Append("checksums.json"))
        {
            var entry = zip.GetEntry(name);
            if (entry == null || entry.FullName != name
                || entry.EncryptionMethod != (manifest.Encrypted ? ZipEncryptionMethod.Aes256 : ZipEncryptionMethod.None) || entry.Length <= 0
                || name != "checksums.json" && manifest.Sizes.GetValueOrDefault(name) != entry.Length)
                throw new InvalidDataException("Invalid backup component: " + name);
        }

        return manifest;
    }

    public static Manifest Verify(string path, string? password, string? destination = null, CancellationToken ct = default)
    {
        using var zip = ZipFile.OpenRead(path);
        var bytes = Metadata(zip, "manifest.json");
        var manifest = Parse(bytes, zip);

        if (manifest.Encrypted && string.IsNullOrEmpty(password))
            throw new InvalidDataException("Password required.");

        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Metadata(zip, "checksums.json", password))
                     ?? throw new InvalidDataException("Missing checksums.");
        if (hashes.GetValueOrDefault("manifest.json") != Convert.ToHexString(SHA256.HashData(bytes)))
            throw new InvalidDataException("Manifest checksum mismatch.");

        foreach (var name in Parts)
        {
            var entry = zip.GetEntry(name)!;
            using var input = manifest.Encrypted ? entry.Open(password) : entry.Open();
            using var output = destination == null ? Stream.Null : Create(destination, name);

            if (Copy(input, output, manifest.Sizes[name], ct) != hashes.GetValueOrDefault(name))
                throw new InvalidDataException("Checksum mismatch: " + name);
        }

        return manifest;
    }

    private static FileStream Create(string root, string name)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return File.Open(path, FileMode.CreateNew);
    }
}

public record Manifest(
    Guid BackupId,
    Guid InstallationId,
    DateTimeOffset CreatedAtUtc,
    string ApplicationVersion,
    string Kind,
    bool Encrypted,
    bool IncludesCredentials,
    double DurationSeconds,
    Dictionary<string, long> Sizes,
    int FormatVersion = 1);
