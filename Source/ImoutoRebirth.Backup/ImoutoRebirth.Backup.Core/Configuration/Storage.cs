using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup.Core.Configuration;

public static class Storage
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string State => Environment.GetEnvironmentVariable("IMOUTO_BACKUP_STATE") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ImoutoRebirth",
        "BackupState");

    public static string Config => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Backup", "Config"));

    public static string SettingsPath => Path.Combine(Config, "backup.settings.json");

    public static string ConnectionsPath => Path.Combine(Config, "backup.connections.json");

    public static string CatalogPath => Path.Combine(State, "catalog.json");

    public static string PasswordPath => Path.Combine(State, "password.bin");

    public static string ProgressPath => Path.Combine(State, "progress.json");

    public static string ResultPath => Path.Combine(State, "last-result.json");

    public static T Read<T>(string path)
    {
        using var file = File.OpenRead(path);

        return JsonSerializer.Deserialize<T>(file, Json) ?? throw new InvalidDataException(path);
    }

    public static Catalog LoadCatalog() => File.Exists(CatalogPath) ? Read<Catalog>(CatalogPath) : new();

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value, Json));
            File.Move(temp, path, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    public static string Protect(string value, bool machine = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var scope = machine ? DataProtectionScope.LocalMachine : DataProtectionScope.CurrentUser;
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, scope));
    }

    public static string Reveal(string value, bool machine = false)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var scope = machine ? DataProtectionScope.LocalMachine : DataProtectionScope.CurrentUser;
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, scope));
    }

    public static string Password() => Reveal(Read<string>(PasswordPath));

    public static Semaphore AcquireInstallationLock()
    {
        var gate = new Semaphore(0, 1, @"Global\ImoutoRebirth.Backup.Operation", out var created);
        if (created)
            return gate;

        gate.Dispose();
        throw new IOException("An update or backup is already in progress. Please try again later.");
    }

    public static FileStream Lock()
    {
        Directory.CreateDirectory(State);
        return File.Open(Path.Combine(State, "operation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
}
