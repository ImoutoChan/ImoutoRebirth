using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;

namespace ImoutoRebirth.Tori.Services;

[SupportedOSPlatform("windows")]
internal class BackupInstallation
{
    private readonly string _config;

    private readonly string _bin;
    private readonly Connections? _previous;

    private readonly BackupSettings _settings;
    private readonly string _owner;

    public BackupInstallation(DirectoryInfo installLocation, BackupSettings? restored)
    {
        _bin = Postgres.FindBin();
        _config = Path.Combine(installLocation.FullName, "Backup", "Config");

        var path = Path.Combine(_config, "backup.settings.json");
        var access = Path.Combine(_config, "backup.connections.json");

        _previous = File.Exists(access) ? Storage.Read<Connections>(access) : null;
        _settings = ReadSettings(path, restored);
        _owner = _previous?.Owner ?? InteractiveOwner();
    }

    public static BackupSettings ReadSettings(string path, BackupSettings? restored)
        => restored ?? (File.Exists(path) ? Storage.Read<BackupSettings>(path) : new());

    private static string InteractiveOwner()
    {
        var session = Process.GetCurrentProcess().SessionId;
        using var shell = Process.GetProcessesByName("explorer").FirstOrDefault(x => x.SessionId == session);

        if (shell == null)
            return WindowsIdentity.GetCurrent().User!.Value;

        if (!OpenProcessToken(shell.Handle, 8, out var token))
            throw new IOException("Cannot identify the signed-in Windows user.");

        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
            return identity.User!.Value;
    }

    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(
        IntPtr handle,
        int access,
        out Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token);

    public async Task Configure(DirectoryInfo root, string version, RestoreSession? restore = null)
    {
        PrepareSettingsFile();

        var connections = await PrepareConnections(root, version, restore != null);
        if (_previous == null && _settings.Enabled)
            Storage.Save(Path.Combine(_config, "initial.pending"), connections.InstallationId);

        if (!_settings.Enabled)
            File.Delete(Path.Combine(_config, "initial.pending"));

        Storage.Save(Path.Combine(_config, "backup.connections.json"), connections);
        restore?.Stage(_config);
        GrantStagedFileAccess();

        ScheduledBackup.Register(_config, _settings, _owner);
    }

    private void PrepareSettingsFile()
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm($"O:BAD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;FRFX;;;{_owner})");

        var directory = new DirectoryInfo(_config);
        directory.Create(security);
        directory.SetAccessControl(security);

        var path = Path.Combine(_config, "backup.settings.json");
        Storage.Save(path, _settings);

        var file = new FileInfo(path);
        var permissions = file.GetAccessControl();
        permissions.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(_owner),
            FileSystemRights.Write,
            AccessControlType.Allow));
        file.SetAccessControl(permissions);
    }

    private async Task<Connections> PrepareConnections(DirectoryInfo root, string version, bool restoring)
    {
        var json = await File.ReadAllTextAsync(Path.Combine(root.FullName, "configuration.json"));
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(json)!;

        var id = _previous?.InstallationId ?? Guid.NewGuid();
        var databases = new Dictionary<string, string>();

        foreach (var name in BackupArchive.Databases)
        {
            var connection = values[name + "ConnectionString"];
            databases[name] = Storage.Protect(connection, true);
        }

        var include = _settings.Privacy.IncludeCredentials && (restoring || _previous?.CredentialsAvailable == true);

        return new Connections(
            id,
            version,
            _bin,
            _owner,
            databases,
            Storage.Protect(include ? json : Profiles.Sanitize(json), true),
            include);
    }

    private void GrantStagedFileAccess()
    {
        foreach (var staged in new[] { "Navigator.json", "Viewer.json", "initial.key", "initial.pending" })
        {
            var part = new FileInfo(Path.Combine(_config, staged));
            if (!part.Exists)
                continue;

            var acl = part.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(_owner),
                FileSystemRights.Delete,
                AccessControlType.Allow));
            part.SetAccessControl(acl);
        }
    }

    public void StartInitialBackup()
    {
        if (_settings.Enabled && File.Exists(Path.Combine(_config, "initial.pending")))
            ScheduledBackup.Run();
    }
}
