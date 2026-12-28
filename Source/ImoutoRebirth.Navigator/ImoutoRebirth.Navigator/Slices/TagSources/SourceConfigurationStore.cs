using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.Json.Nodes;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using Microsoft.Win32;
using File = System.IO.File;

namespace ImoutoRebirth.Navigator.Slices.TagSources;

internal record SourceSaveResult(bool Saved, IReadOnlyCollection<string> FailedRestarts);

internal interface ISourceConfigurationStore
{
    Task<IReadOnlyDictionary<string, string?>> LoadAsync(FileTagSource source, CancellationToken ct);

    Task<IReadOnlyDictionary<string, string?>?> LoadElevatedAsync(FileTagSource source, CancellationToken ct);

    Task<SourceSaveResult> SaveAsync(
        FileTagSource source,
        IReadOnlyDictionary<string, string> updates,
        bool remove,
        CancellationToken ct);
}

internal class SourceConfigurationStore : ISourceConfigurationStore
{
    public const string Command = "--source-account";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly TimeSpan RestartTimeout = TimeSpan.FromSeconds(15);

    private readonly Func<DirectoryInfo> _resolveInstallation;
    private readonly string? _lilinHost;
    private readonly Func<IDisposable> _acquireLock;
    private readonly Func<string, bool> _restartService;

    public SourceConfigurationStore()
        : this(
            ResolveInstallation,
            Settings.Default.LilinHost,
            Storage.AcquireInstallationLock,
            RestartWindowsService)
    {
    }

    public SourceConfigurationStore(
        DirectoryInfo installation,
        Func<IDisposable> acquireLock,
        Func<string, bool>? restartService = null,
        string? lilinHost = null)
        : this(
            () => installation,
            lilinHost,
            acquireLock,
            restartService ?? (_ => true))
    {
    }

    private SourceConfigurationStore(
        Func<DirectoryInfo> resolveInstallation,
        string? lilinHost,
        Func<IDisposable> acquireLock,
        Func<string, bool> restartService)
    {
        _resolveInstallation = resolveInstallation;
        _lilinHost = lilinHost;
        _acquireLock = acquireLock;
        _restartService = restartService;
    }

    public async Task<IReadOnlyDictionary<string, string?>> LoadAsync(FileTagSource source, CancellationToken ct)
    {
        var expectedPort = GetExpectedLilinPort();
        var installation = _resolveInstallation();
        var definition = SourceAccountCatalog.All[source];
        var config = await ReadJsonObjectAsync(GetConfigurationPath(installation), ct);
        ValidateLilinPort(config, expectedPort);

        return definition.Fields.ToDictionary(
            field => field.Key,
            field =>
            {
                var value = config[field.Key]?.GetValue<string>() ?? "";
                return field.IsSecret && value.Length > 0 ? null : value;
            });
    }

    public async Task<IReadOnlyDictionary<string, string?>?> LoadElevatedAsync(FileTagSource source, CancellationToken ct)
    {
        var expectedPort = GetExpectedLilinPort();
        var tempPath = Path.Combine(Path.GetTempPath(), $"imouto-source-{Guid.NewGuid():N}.json");
        var errorPath = tempPath + ".error";

        try
        {
            var args = BuildHelperArgs("read", source, tempPath, expectedPort);
            var exitCode = await RunElevatedAsync(args, ct);
            if (exitCode == null)
                return null;

            if (exitCode != 0)
                throw new InvalidOperationException(ReadError(errorPath, "Could not read the saved account."));

            var json = await File.ReadAllTextAsync(tempPath, ct);
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(json)
                   ?? throw new InvalidDataException("Invalid account data.");
        }
        finally
        {
            TryDelete(tempPath);
            TryDelete(errorPath);
        }
    }

    public async Task<SourceSaveResult> SaveAsync(
        FileTagSource source,
        IReadOnlyDictionary<string, string> updates,
        bool remove,
        CancellationToken ct)
    {
        var expectedPort = GetExpectedLilinPort();
        var definition = SourceAccountCatalog.All[source];
        if (!remove && definition.Validate(updates, allowStoredSecrets: true) is { } error)
            throw new InvalidDataException(error);

        try
        {
            var failedRestarts = await WriteFilesAsync(definition, updates, remove, expectedPort, ct);
            return new SourceSaveResult(true, failedRestarts);
        }
        catch (UnauthorizedAccessException)
        {
            return await SaveElevatedAsync(source, updates, remove, expectedPort, ct);
        }
    }

    public static async Task<int> RunCommandAsync(string[] args)
    {
        if (args.Length is not (4 or 5)
            || args[0] != Command
            || !Enum.TryParse<FileTagSource>(args[2], out var source)
            || !SourceAccountCatalog.All.ContainsKey(source))
        {
            return 1;
        }

        int? expectedPort = null;
        if (args.Length == 5)
        {
            if (!int.TryParse(args[4], out var port) || port is < 1 or > 65535)
                return 1;

            expectedPort = port;
        }

        var action = args[1];
        var filePath = args[3];
        var errorPath = filePath + ".error";
        var resultPath = filePath + ".result";

        try
        {
            var lilinHost = expectedPort.HasValue ? $"http://localhost:{expectedPort.Value}/" : null;
            var store = new SourceConfigurationStore(
                ResolveInstallation,
                lilinHost,
                Storage.AcquireInstallationLock,
                RestartWindowsService);

            if (action == "read")
            {
                var values = await store.LoadAsync(source, CancellationToken.None);
                await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(values));
                return 0;
            }

            if (action == "save")
            {
                var protectedPayload = await File.ReadAllTextAsync(filePath);
                var json = Storage.Reveal(protectedPayload, machine: true);
                var payload = JsonSerializer.Deserialize<SavePayload>(json) ?? throw new InvalidDataException();
                var failedRestarts = await store.WriteFilesAsync(
                    SourceAccountCatalog.All[source],
                    payload.Updates,
                    payload.Remove,
                    expectedPort,
                    CancellationToken.None);
                await File.WriteAllTextAsync(resultPath, JsonSerializer.Serialize(failedRestarts));
                return 0;
            }

            return 1;
        }
        catch (Exception ex)
        {
            try
            {
                await File.WriteAllTextAsync(errorPath, ex.Message);
            }
            catch
            {
            }

            return 1;
        }
    }

    private async Task<SourceSaveResult> SaveElevatedAsync(
        FileTagSource source,
        IReadOnlyDictionary<string, string> updates,
        bool remove,
        int? expectedPort,
        CancellationToken ct)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"imouto-source-{Guid.NewGuid():N}.bin");
        var errorPath = tempPath + ".error";
        var resultPath = tempPath + ".result";

        try
        {
            var payload = JsonSerializer.Serialize(new SavePayload(remove, updates));
            await File.WriteAllTextAsync(tempPath, Storage.Protect(payload, machine: true), ct);

            var args = BuildHelperArgs("save", source, tempPath, expectedPort);
            var exitCode = await RunElevatedAsync(args, ct);
            if (exitCode == null)
                return new SourceSaveResult(false, []);

            if (exitCode != 0)
                throw new InvalidOperationException(ReadError(errorPath, "Could not save the account settings."));

            var failedRestarts = File.Exists(resultPath)
                ? JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(resultPath, ct)) ?? []
                : [];

            return new SourceSaveResult(true, failedRestarts);
        }
        finally
        {
            TryDelete(tempPath);
            TryDelete(errorPath);
            TryDelete(resultPath);
        }
    }

    private async Task<IReadOnlyCollection<string>> WriteFilesAsync(
        SourceAccountDefinition definition,
        IReadOnlyDictionary<string, string> updates,
        bool remove,
        int? expectedPort,
        CancellationToken ct)
    {
        using var installationLock = _acquireLock();
        var installation = _resolveInstallation();
        var configPath = GetConfigurationPath(installation);
        var config = await ReadJsonObjectAsync(configPath, ct);
        ValidateLilinPort(config, expectedPort);

        var resolved = definition.Fields.ToDictionary(
            field => field.Key,
            field => remove
                ? ""
                : updates.TryGetValue(field.Key, out var value)
                    ? value
                    : config[field.Key]?.GetValue<string>() ?? "");

        if (!remove && definition.Validate(resolved) is { } error)
            throw new InvalidDataException(error);

        foreach (var (key, value) in resolved)
            config[key] = value;

        var pendingWrites = new List<(string Path, JsonObject Document)> { (configPath, config) };

        foreach (var service in definition.Services)
        {
            var settingsPath = Path.Combine(installation.FullName, service, "appsettings.Production.json");
            var settings = await ReadJsonObjectAsync(settingsPath, ct);
            var sectionName = definition.GetSectionName(service);
            var section = settings[sectionName] as JsonObject ?? new JsonObject();
            foreach (var field in definition.Fields)
                section[field.Property] = resolved[field.Key];

            settings[sectionName] = section;
            pendingWrites.Add((settingsPath, settings));
        }

        var backupWrite = await PrepareBackupWriteAsync(installation, resolved, ct);
        if (backupWrite is { } pendingBackup)
            pendingWrites.Add(pendingBackup);

        foreach (var (path, document) in pendingWrites)
            WriteAtomic(path, document);

        var failedRestarts = new List<string>();
        foreach (var service in definition.Services)
        {
            var serviceName = "ImoutoRebirth." + service;
            if (!_restartService(serviceName))
                failedRestarts.Add(serviceName);
        }

        return failedRestarts;
    }

    private static async Task<(string Path, JsonObject Document)?> PrepareBackupWriteAsync(
        DirectoryInfo installation,
        IReadOnlyDictionary<string, string> resolved,
        CancellationToken ct)
    {
        var connectionsPath = Storage.GetConnectionsPath(installation.FullName);
        if (!File.Exists(connectionsPath))
            return null;

        var connections = await ReadJsonObjectAsync(connectionsPath, ct);
        var updated = Storage.UpdateCredentials(
            connections,
            resolved,
            path => path != null
                    && Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))
                        .Equals(
                            Path.TrimEndingDirectorySeparator(installation.FullName),
                            StringComparison.OrdinalIgnoreCase));

        return updated ? (connectionsPath, connections) : null;
    }

    private int? GetExpectedLilinPort()
    {
        if (_lilinHost == null)
            return null;

        if (!Uri.TryCreate(_lilinHost, UriKind.Absolute, out var host)
            || !host.IsLoopback
            || host.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Account editing is only available when Navigator is connected to the local Lilin service.");
        }

        return host.Port;
    }

    private static void ValidateLilinPort(JsonObject config, int? expectedPort)
    {
        if (expectedPort == null)
            return;

        var rawPort = config["LilinPort"]?.GetValue<string>();
        if (int.TryParse(rawPort, out var configuredPort) && configuredPort != expectedPort.Value)
        {
            throw new InvalidOperationException(
                "Navigator is connected to a different Lilin port than the local installation.");
        }
    }

    private static string GetConfigurationPath(DirectoryInfo installation)
        => Path.Combine(installation.FullName, "configuration.json");

    private static IReadOnlyCollection<string> BuildHelperArgs(
        string action,
        FileTagSource source,
        string filePath,
        int? expectedPort)
        => expectedPort.HasValue
            ? [action, source.ToString(), filePath, expectedPort.Value.ToString()]
            : [action, source.ToString(), filePath];

    private static async Task<JsonObject> ReadJsonObjectAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Cannot find {Path.GetFileName(path)}.", path);

        var text = await File.ReadAllTextAsync(path, ct);
        return JsonNode.Parse(text) as JsonObject
               ?? throw new InvalidDataException($"The JSON in {Path.GetFileName(path)} is invalid.");
    }

    private static void WriteAtomic(string path, JsonObject content)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content.ToJsonString(JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static async Task<int?> RunElevatedAsync(IReadOnlyCollection<string> arguments, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ImoutoRebirth.Navigator.exe"))
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add(Command);
        foreach (var arg in arguments)
            start.ArgumentList.Add(arg);

        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start elevated helper.");
            await process.WaitForExitAsync(ct);
            return process.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return null;
        }
    }

    private static DirectoryInfo ResolveInstallation()
    {
        var baseDir = new DirectoryInfo(AppContext.BaseDirectory);
        if (baseDir.Name.Equals("Navigator", StringComparison.OrdinalIgnoreCase) && baseDir.Parent != null)
            return baseDir.Parent;

        var registered = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\ImoutoRebirth", "InstallLocation", null) as string;
        if (!string.IsNullOrWhiteSpace(registered))
            return new DirectoryInfo(registered);

        throw new InvalidOperationException("Cannot locate the ImoutoRebirth installation directory.");
    }

    private static bool RestartWindowsService(string serviceName)
    {
        var wasRunning = false;
        try
        {
            using var controller = new ServiceController(serviceName);
            if (controller.Status != ServiceControllerStatus.Running)
                return true;

            wasRunning = true;
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, RestartTimeout);
            controller.Start();
            controller.WaitForStatus(ServiceControllerStatus.Running, RestartTimeout);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException)
        {
            return !wasRunning;
        }
    }

    private static string ReadError(string errorPath, string fallback)
    {
        try
        {
            if (File.Exists(errorPath))
            {
                var message = File.ReadAllText(errorPath).Trim();
                if (!string.IsNullOrEmpty(message))
                    return message;
            }
        }
        catch
        {
        }

        return fallback;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }

    private record SavePayload(bool Remove, IReadOnlyDictionary<string, string> Updates);
}
