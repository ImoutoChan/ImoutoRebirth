using System.Diagnostics;
using System.Text.Json;
using ImoutoRebirth.Common;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Tori.Services;

public interface IWindowsServiceUpdater
{
    Task UpdateService(DirectoryInfo installLocation, DirectoryInfo updaterLocation);

    Task PrepareRestore(DirectoryInfo installLocation, DirectoryInfo updaterLocation);

    Task StartRestore();

    Task WaitForRestoreStartup();

    Task RollbackRestore();
}

public class WindowsServiceUpdater : IWindowsServiceUpdater
{
    private static readonly IReadOnlyCollection<string> WindowsServiceNames = new[]
    {
        "ImoutoRebirth.Arachne",
        "ImoutoRebirth.Harpy",
        "ImoutoRebirth.Kekkai",
        "ImoutoRebirth.Lilin",
        "ImoutoRebirth.Meido",
        "ImoutoRebirth.Room",
        "ImoutoRebirth.Lamia",
    };
    
    private static readonly IReadOnlyCollection<(string ServiceName, string ShortcutName)> CreateShortcuts = new[]
    {
        ("ImoutoRebirth.Navigator", "ImoutoRebirth Navigator")
    };
    
    private static readonly IReadOnlyCollection<string> StopApplicationNames = new[]
    {
        "ImoutoRebirth.Navigator",
        "ImoutoViewer"
    };

    private readonly IWindowsServicesManager _windowsServicesManager;
    private readonly IShortcutService _shortcutService;
    private readonly ILogger<WindowsServiceUpdater> _logger;

    public WindowsServiceUpdater(
        IWindowsServicesManager windowsServicesManager,
        ILogger<WindowsServiceUpdater> logger,
        IShortcutService shortcutService)
    {
        _windowsServicesManager = windowsServicesManager;
        _logger = logger;
        _shortcutService = shortcutService;
    }

    private readonly List<DirectoryInfo> _restoreDirectories = [];
    private readonly List<(string Name, string ExePath)> _restoreServices = [];

    public Task UpdateService(DirectoryInfo installLocation, DirectoryInfo updaterLocation)
        => Deploy(installLocation, updaterLocation, false);

    public Task PrepareRestore(DirectoryInfo installLocation, DirectoryInfo updaterLocation)
        => Deploy(installLocation, updaterLocation, true);

    private async Task Deploy(DirectoryInfo installLocation, DirectoryInfo updaterLocation, bool restoring)
    {
        ValidatePackage(updaterLocation, restoring);

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var directories = WindowsServiceNames.Select(x => x["ImoutoRebirth.".Length..])
            .Concat(["Navigator", "Viewer", "Backup"])
            .ToArray();
        if (restoring)
        {
            if (installLocation.Exists && installLocation.EnumerateFileSystemInfos().Any())
                throw new IOException("Restore requires an empty installation directory.");

            if (System.ServiceProcess.ServiceController.GetServices()
                .Any(x => OperatingSystem.IsWindows() && x.ServiceName.StartsWith("ImoutoRebirth", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Existing ImoutoRebirth services prevent a clean restoration.");
        }

        InstallationPermissions.PrepareRoot(installLocation, directories);
        if (!restoring)
        {
            await _windowsServicesManager.LogServices();
            await _windowsServicesManager.StopServices();
            StopApplications();
            await _windowsServicesManager.DeleteServices();
        }

        var serviceDirectories = updaterLocation.GetDirectories();
        var windowsServicesToCreate = new List<(string Name, string ExePath)>();

        foreach (var newServiceDirectory in serviceDirectories)
        {
            var serviceName = newServiceDirectory.Name;
            
            if (newServiceDirectory.Name == "ImoutoRebirth.Tori")
                continue;
            
            if (restoring && !WindowsServiceNames.Contains(serviceName)
                && serviceName is not ("ImoutoRebirth.Backup" or "ImoutoRebirth.Navigator" or "Imouto.Viewer"))
                continue;

            var oldServiceDirectory = installLocation.CombineToDirectory(serviceName
                .Replace("ImoutoRebirth.", "")
                .Replace("Imouto.", ""));
            
            _logger.LogInformation("{ServiceName} | Cleaning existing service directory", serviceName);            
            if (restoring && oldServiceDirectory.Exists)
                throw new IOException("A new installation component already exists.");

            if (oldServiceDirectory.Exists && serviceName == "ImoutoRebirth.Backup")
            {
                foreach (var item in oldServiceDirectory.EnumerateFileSystemInfos())
                {
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        throw new IOException("Unexpected link in the backup component.");

                    if (item is DirectoryInfo directory)
                    {
                        if (!directory.Name.Equals("Config", StringComparison.OrdinalIgnoreCase))
                            DeleteWithRetries(directory);
                    }
                    else
                    {
                        item.Delete();
                    }
                }
            }
            else
            {
                if (oldServiceDirectory.Exists)
                    DeleteWithRetries(oldServiceDirectory);

                oldServiceDirectory.Create(InstallationPermissions.DirectoryPermissions(WindowsServiceNames.Contains(serviceName)));
                if (restoring)
                    _restoreDirectories.Add(oldServiceDirectory);
            }
            
            _logger.LogInformation("{ServiceName} | Creating new directories", serviceName);             
            foreach (var dir in newServiceDirectory.GetDirectories("*", SearchOption.AllDirectories))
            {
                var subDirectoryToCreate = Path.Join(
                    oldServiceDirectory.FullName,
                    dir.FullName[(newServiceDirectory.FullName.Length + 1)..]);

                Directory.CreateDirectory(subDirectoryToCreate);
            }

            _logger.LogInformation("{ServiceName} | Copying new files", serviceName);
            foreach (var file in newServiceDirectory.GetFiles("*", SearchOption.AllDirectories))
            {
                var fileToCreate = Path.Join(
                    oldServiceDirectory.FullName,
                    file.FullName[(newServiceDirectory.FullName.Length + 1)..]);
                
                file.CopyTo(fileToCreate, overwrite: true);
            }

            if (WindowsServiceNames.Contains(serviceName))
            {
                var exeName = Path.Combine(oldServiceDirectory.FullName, ServiceAssembly(serviceName) + ".exe");

                _logger.LogInformation(
                    "{ServiceName} | Preparing to create service with exe {ServiceExe}", 
                    serviceName,
                    exeName);
                windowsServicesToCreate.Add((serviceName, exeName));
            }

            if (!restoring && CreateShortcuts.Any(x => x.ServiceName == serviceName))
            {
                var exeName = oldServiceDirectory.GetFiles("*", SearchOption.AllDirectories)
                    .First(x => x.Extension == ".exe" && x.Name.Contains(serviceName)).FullName;

                _shortcutService.CreateShortcutToDesktop(
                    exeName,
                    CreateShortcuts.First(x => x.ServiceName == serviceName).ShortcutName);
            }
        }
        
        if (restoring)
        {
            _restoreServices.AddRange(windowsServicesToCreate);
            return;
        }

        await _windowsServicesManager.CreateServices(windowsServicesToCreate);
        await _windowsServicesManager.StartServices();
    }

    private readonly List<string> _createdServices = [];

    public async Task StartRestore()
    {
        await _windowsServicesManager.CreateServices(_restoreServices, _createdServices.Add);

        foreach (var service in _restoreServices.OrderBy(x => x.Name != "ImoutoRebirth.Room"))
        {
            await _windowsServicesManager.StartServices([service.Name]);
            await WaitForService(service.Name, service.ExePath, true);
        }
    }

    public Task WaitForRestoreStartup()
        => Task.WhenAll(_restoreServices.Select(service => WaitForService(service.Name, service.ExePath, false)));

    private static async Task WaitForService(string name, string executable, bool waitingForBarrier)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var ready = Path.Combine(Path.GetDirectoryName(executable)!, "restore.ready");
        var timer = Stopwatch.StartNew();

        using var service = new System.ServiceProcess.ServiceController(name);
        while (true)
        {
            service.Refresh();
            if (service.Status != System.ServiceProcess.ServiceControllerStatus.Running)
                throw new InvalidOperationException($"{name} stopped during restoration.");

            if (File.Exists(ready) == waitingForBarrier)
                return;

            if (timer.Elapsed > TimeSpan.FromMinutes(2))
                throw new TimeoutException($"{name} did not finish starting during restoration.");

            await Task.Delay(200);
        }
    }

    public async Task RollbackRestore()
    {
        if (_createdServices.Any())
        {
            await _windowsServicesManager.StopServices(_createdServices);
            await _windowsServicesManager.DeleteServices(_createdServices);
            _createdServices.Clear();
        }

        foreach (var directory in _restoreDirectories)
        {
            directory.Refresh();
            if (directory.Exists && !directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                DeleteWithRetries(directory);
        }

        _restoreDirectories.Clear();
        _restoreServices.Clear();
    }

    private static string ServiceAssembly(string name) => name == "ImoutoRebirth.Kekkai" ? name : name + ".Host";

    public static void ValidatePackage(DirectoryInfo package, bool restoring = false)
    {
        foreach (var service in WindowsServiceNames)
        {
            RequireApplication(service, ServiceAssembly(service));
            if (!restoring)
                RequireFile(Path.Combine(service, "appsettings.Production.json"));
        }

        RequireApplication("ImoutoRebirth.Navigator", "ImoutoRebirth.Navigator");
        RequireApplication("ImoutoRebirth.Backup", "ImoutoRebirth.Backup");
        RequireFile(Path.Combine("Imouto.Viewer", "ImoutoViewer.exe"));

        var inventory = Path.Combine(package.FullName, "package-files.json");
        if (File.Exists(inventory))
        {
            var files = JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(inventory))
                ?? throw new InvalidDataException("Invalid package inventory.");
            foreach (var (relativePath, size) in files)
                RequireFile(relativePath, size);
        }

        void RequireApplication(string directory, string assembly)
        {
            foreach (var suffix in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
                RequireFile(Path.Combine(directory, assembly + suffix));
        }

        void RequireFile(string relativePath, long? expectedSize = null)
        {
            var file = new FileInfo(Path.Combine(package.FullName, relativePath));
            if (!file.Exists || (expectedSize.HasValue ? file.Length != expectedSize : file.Length == 0))
                throw new InvalidDataException($"Missing or incomplete package file: {relativePath}");
        }
    }

    private static void StopApplications()
    {
        foreach (var process in Process.GetProcesses())
        {
            if (!StopApplicationNames.Contains(process.ProcessName)) 
                continue;
            
            process.CloseMainWindow();
            if (!process.WaitForExit(3000))
                process.Kill();
        }
    }

    private static void DeleteWithRetries(DirectoryInfo oldServiceDirectory, int tryNumber = 0)
    {
        try
        {
            oldServiceDirectory.Delete(true);
        }
        catch
        {
            if (tryNumber > 3)
                throw;
            
            Thread.Sleep(TimeSpan.FromSeconds(tryNumber * 5 + 1));
            DeleteWithRetries(oldServiceDirectory, tryNumber + 1);
        }
    }
}
