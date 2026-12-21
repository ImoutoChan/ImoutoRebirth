using System.Security.AccessControl;
using DirectoryInfo = System.IO.DirectoryInfo;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Common;
using ImoutoRebirth.Tori.Configuration;
using ImoutoRebirth.Tori.Services;
using Microsoft.Extensions.Logging;

namespace ImoutoRebirth.Tori;

public interface IInstaller
{
    Task RestoreNewInstallation(DirectoryInfo updaterLocation, AppConfiguration configuration, RestoreSession restore);

    Task EasyInstallOrUpdate(DirectoryInfo updaterLocation, bool forceUpdate = false);

    Task WizardInstallOrUpdate(
        DirectoryInfo updaterLocation,
        bool forceUpdate,
        AppConfiguration newConfiguration,
        string? expectedInstallLocation);
}

public class Installer : IInstaller
{
    private readonly IRegistryService _registryService;

    private readonly IVersionService _versionService;
    private readonly IConfigurationService _configurationService;

    private readonly IWindowsServiceUpdater _windowsServiceUpdater;
    private readonly ILogger<Installer> _logger;

    public Installer(
        IRegistryService registryService,
        IVersionService versionService,
        ILogger<Installer> logger,
        IConfigurationService configurationService,
        IWindowsServiceUpdater windowsServiceUpdater)
    {
        _registryService = registryService;
        _versionService = versionService;
        _logger = logger;
        _configurationService = configurationService;
        _windowsServiceUpdater = windowsServiceUpdater;
    }

    public async Task EasyInstallOrUpdate(DirectoryInfo updaterLocation, bool forceUpdate)
    {
        _logger.LogInformation("Installing ImoutoRebirth app family");
        var installLocation = _registryService.GetInstallationForUpdate(out _);

        if (installLocation != null)
        {
            _logger.LogInformation("Local version was found, updating");
            await EasyUpdate(installLocation, updaterLocation, forceUpdate);
        }
        else
        {
            _logger.LogInformation("No local version was found, installing from scratch");
            await EasyInstall(updaterLocation);
        }
    }

    public async Task WizardInstallOrUpdate(
        DirectoryInfo updaterLocation,
        bool forceUpdate,
        AppConfiguration newConfiguration,
        string? expectedInstallLocation)
    {
        _logger.LogInformation("Installing ImoutoRebirth app family");

        var installLocation = _registryService.GetInstallationForUpdate(out _);
        if (!string.Equals(installLocation?.FullName, expectedInstallLocation, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The existing installation has changed. Restart the installer.");

        if (installLocation != null)
        {
            _logger.LogInformation("Local version was found, updating");
            await WizardUpdate(installLocation, updaterLocation, forceUpdate, newConfiguration);
        }
        else
        {
            _logger.LogInformation("No local version was found, installing from scratch");
            await WizardInstall(updaterLocation, newConfiguration);
        }
    }

    private async Task EasyUpdate(DirectoryInfo installLocation, DirectoryInfo updaterLocation, bool forceUpdate)
    {
        var newVersion = _versionService.GetNewVersion();
        var localVersion = await _versionService.GetLocalVersion(installLocation);
        _logger.LogInformation("New version {NewVersion}", newVersion);

        if (localVersion == newVersion && !forceUpdate && HasBackup(installLocation))
        {
            _logger.LogInformation("Everything is up to date");
        }
        else
        {
            _logger.LogInformation("Detected installed version {LocalVersion}, updating", localVersion);
            await EasyUpdateProgram(newVersion, installLocation, updaterLocation);
        }
    }

    private async Task WizardUpdate(
        DirectoryInfo installLocation,
        DirectoryInfo updaterLocation,
        bool forceUpdate,
        AppConfiguration newConfiguration)
    {
        var newVersion = _versionService.GetNewVersion();
        var localVersion = await _versionService.GetLocalVersion(installLocation);
        _logger.LogInformation("New version {NewVersion}", newVersion);

        if (localVersion == newVersion && !forceUpdate && HasBackup(installLocation) && !newConfiguration.WasMigrated
            && File.Exists(Path.Combine(installLocation.FullName, ConfigurationService.ConfigurationFilename)))
        {
            var current = await _configurationService.PrepareFinalConfigurationFileForUpdate(installLocation, updaterLocation);
            if (current == newConfiguration)
            {
                _logger.LogInformation("Everything is up to date");
                return;
            }
        }

        await WizardUpdateProgram(newVersion, installLocation, updaterLocation, newConfiguration);
    }

    private async Task EasyUpdateProgram(string newVersion, DirectoryInfo installLocation, DirectoryInfo updaterLocation)
    {
        var configuration = await _configurationService.PrepareFinalConfigurationFileForUpdate(installLocation, updaterLocation);
        await _configurationService.ActualizeFinalConfigurationFile(newVersion, updaterLocation, configuration);

        await Deploy(installLocation, updaterLocation, newVersion);

        _logger.LogInformation("ImoutoRebirth updated");
    }

    private async Task WizardUpdateProgram(
        string newVersion,
        DirectoryInfo installLocation,
        DirectoryInfo updaterLocation,
        AppConfiguration newConfiguration)
    {
        await _configurationService.ActualizeFinalConfigurationFile(newVersion, updaterLocation, newConfiguration);

        await Deploy(installLocation, updaterLocation, newVersion);

        _logger.LogInformation("ImoutoRebirth updated");
    }

    private static bool HasBackup(DirectoryInfo location)
    {
        var config = Path.Combine(location.FullName, "Backup", "Config");
        return OperatingSystem.IsWindows()
               && File.Exists(Path.Combine(config, "backup.connections.json"))
               && File.Exists(Path.Combine(config, "backup.settings.json"))
               && !File.Exists(Path.Combine(config, "initial.pending"))
               && ScheduledBackup.Exists();
    }

    private async Task Deploy(DirectoryInfo installLocation, DirectoryInfo updaterLocation, string newVersion)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        using var updateLock = Storage.AcquireInstallationLock();
        var backup = new BackupInstallation(installLocation, null);

        await _windowsServiceUpdater.UpdateService(installLocation, updaterLocation);
        _configurationService.SaveActualConfigurationInNewServices(installLocation, updaterLocation);

        await backup.Configure(installLocation, newVersion);
        await _versionService.SetLocalVersionAsNew(installLocation);

        updateLock.Dispose();
        StartInitialBackup(backup);
    }

    public async Task RestoreNewInstallation(
        DirectoryInfo updaterLocation,
        AppConfiguration configuration,
        RestoreSession restore)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        using var updateLock = Storage.AcquireInstallationLock();
        var root = new DirectoryInfo(configuration.InstallLocation);

        if (_registryService.IsInstalled(out _) || root.Exists && root.EnumerateFileSystemInfos().Any())
            throw new InvalidOperationException("Restore requires a clean installation and an empty directory.");

        if (ScheduledBackup.Exists())
            throw new InvalidOperationException("An existing ImoutoRebirth backup task prevents a clean restoration.");

        var permissions = root.Exists ? root.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner) : null;
        var version = _versionService.GetNewVersion();
        var barrier = Path.Combine(root.FullName, "restore.lock");

        var registered = false;
        var deployed = false;
        var backup = new BackupInstallation(root, restore.Settings);

        try
        {
            await _windowsServiceUpdater.PrepareRestore(root, updaterLocation);
            deployed = true;

            await RestoreData(root, version, configuration, restore);

            await File.WriteAllTextAsync(barrier, "");
            await backup.Configure(root, version, restore);
            registered = true;

            await _versionService.SetLocalVersionAsNew(root);
            await _windowsServiceUpdater.StartRestore();

            File.Delete(barrier);
            await _windowsServiceUpdater.WaitForRestoreStartup();

            _registryService.SetInstalled(root);
        }
        catch (Exception failure)
        {
            await RollbackRestore(
                root,
                restore,
                permissions,
                deployed,
                registered,
                failure);

            throw;
        }

        updateLock.Dispose();
        StartInitialBackup(backup);
        CreateNavigatorShortcut(root);
    }

    private void CreateNavigatorShortcut(DirectoryInfo root)
    {
        try
        {
            new ShortcutService().CreateShortcutToDesktop(
                Path.Combine(root.FullName, "Navigator", "ImoutoRebirth.Navigator.exe"),
                "ImoutoRebirth Navigator");
        }
        catch (Exception error)
        {
            _logger.LogWarning(error, "Unable to create the Navigator shortcut");
        }
    }

    private static async Task RestoreData(
        DirectoryInfo root,
        string version,
        AppConfiguration configuration,
        RestoreSession restore)
    {
        var restored = await restore.CreateDatabases(configuration);
        var config = new FileInfo(Path.Combine(root.FullName, ConfigurationService.ConfigurationFilename));

        await new ConfigurationBuilder(restored).WriteProductionConfigurations(version, root);
        await restored.WriteToFile(config);

        await RestoreSession.Migrate(root);
        await restore.ReadCollections(restored);

        await File.WriteAllTextAsync(Path.Combine(root.FullName, "Meido", "restore.pending"), "");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private async Task RollbackRestore(
        DirectoryInfo root,
        RestoreSession restore,
        DirectorySecurity? permissions,
        bool deployed,
        bool registered,
        Exception failure)
    {
        var errors = new List<Exception> { failure };

        var config = Path.Combine(root.FullName, ConfigurationService.ConfigurationFilename);
        var barrier = Path.Combine(root.FullName, "restore.lock");

        async Task Undo(Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        await Undo(_windowsServiceUpdater.RollbackRestore);
        await Undo(restore.Rollback);

        if (registered)
        {
            try
            {
                ScheduledBackup.Remove(Path.Combine(root.FullName, "Backup", "Config"));
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (deployed)
        {
            await Undo(() => Task.Run(() => _registryService.RemoveInstallation(root)));
            await Undo(() => Task.Run(() =>
            {
                File.Delete(config);
                File.Delete(Path.Combine(root.FullName, "version.txt"));

                if (errors.Count == 1)
                    File.Delete(barrier);
            }));
        }

        root.Refresh();
        if (root.Exists && root.EnumerateFileSystemInfos().None())
        {
            if (permissions == null)
            {
                root.Delete();
            }
            else
            {
                root.SetAccessControl(permissions);
            }
        }

        if (errors.Count > 1)
            throw new AggregateException("Restore failed and rollback was incomplete.", errors);
    }

    private void StartInitialBackup(BackupInstallation backup)
    {
        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            backup.StartInitialBackup();
        }
        catch (Exception error)
        {
            _logger.LogWarning(error, "Initial backup could not start. The scheduled task will retry.");
        }
    }

    private async Task EasyInstall(DirectoryInfo updaterLocation)
    {
        var newVersion = _versionService.GetNewVersion();

        var configuration = await _configurationService.PrepareFinalConfigurationFileForInstall(updaterLocation);
        var installLocation = await _configurationService.ActualizeFinalConfigurationFile(newVersion, updaterLocation, configuration);

        await Deploy(installLocation, updaterLocation, newVersion);

        _registryService.SetInstalled(installLocation);

        _logger.LogInformation("ImoutoRebirth was installed");
    }

    private async Task WizardInstall(DirectoryInfo updaterLocation, AppConfiguration newConfiguration)
    {
        var newVersion = _versionService.GetNewVersion();

        var installLocation = await _configurationService.ActualizeFinalConfigurationFile(
            newVersion,
            updaterLocation,
            newConfiguration);

        await Deploy(installLocation, updaterLocation, newVersion);

        _registryService.SetInstalled(installLocation);

        _logger.LogInformation("ImoutoRebirth was installed");
    }
}
