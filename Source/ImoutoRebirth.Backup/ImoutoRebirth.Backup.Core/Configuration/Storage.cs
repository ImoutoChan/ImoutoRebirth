using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup.Core.Configuration;

public static class Storage
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string State => Environment.GetEnvironmentVariable("IMOUTO_BACKUP_STATE") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ImoutoRebirth",
        "BackupState");

    private static string Installation => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));

    public static string Config => Path.Combine(Installation, "Backup", "Config");

    public static string SettingsPath => Path.Combine(Config, "backup.settings.json");

    public static string ConnectionsPath => GetConnectionsPath(Installation);

    public static string CatalogPath => Path.Combine(State, "catalog.json");

    public static string PasswordPath => Path.Combine(State, "password.bin");

    public static string ProgressPath => Path.Combine(State, "progress.json");

    public static string ResultPath => Path.Combine(State, "last-result.json");

    public static string GetConnectionsPath(string installation)
        => Path.Combine(installation, "Backup", "Config", "backup.connections.json");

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

    public static bool UpdateCredentials(
        JsonObject connections,
        IReadOnlyDictionary<string, string> updates,
        Func<string?, bool> matchesInstallation)
    {
        if (connections["credentialsAvailable"] is not JsonValue flag || !flag.TryGetValue<bool>(out var enabled))
            throw new InvalidDataException("Cannot determine whether backups include credentials.");

        if (!enabled)
            return false;

        try
        {
            var protectedJson = connections["configuration"]?.GetValue<string>() ?? throw new JsonException();
            var configuration = JsonNode.Parse(
                Reveal(protectedJson, true),
                documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new JsonException();

            if (!matchesInstallation(configuration["InstallLocation"]?.GetValue<string>()))
                throw new JsonException();

            if (updates.All(pair => configuration[pair.Key]?.GetValue<string>() == pair.Value))
                return false;

            foreach (var (key, value) in updates)
                configuration[key] = value;

            connections["configuration"] = Protect(configuration.ToJsonString(Json), true);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("Cannot update the protected account settings for future backups.");
        }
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
