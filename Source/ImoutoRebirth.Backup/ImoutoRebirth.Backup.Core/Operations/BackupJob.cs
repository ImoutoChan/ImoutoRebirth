using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.RetentionPolicy;
using ImoutoRebirth.Common;

namespace ImoutoRebirth.Backup.Core.Operations;

public static class BackupJob
{
    public static async Task<string> Create(
        BackupSettings settings,
        Connections connections,
        bool manual,
        Action<string, string> report,
        CancellationToken ct)
    {
        settings.Validate();
        if (settings.Privacy.IncludeCredentials && !connections.CredentialsAvailable)
            throw new InvalidOperationException("Enable credential export in Backup Settings.");

        var password = settings.Privacy.Encrypt ? Storage.Password() : null;
        var start = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();

        var folder = Directory.CreateDirectory(settings.Folder);
        var path = Path.Combine(folder.FullName, $"ImoutoRebirth_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}" + BackupArchive.Extension);

        if (File.Exists(path) || File.Exists(path + ".partial"))
            path = Path.Combine(folder.FullName, $"ImoutoRebirth_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{id:N}" + BackupArchive.Extension);
        var temp = path + ".partial";
        var stale = Path.Combine(Storage.State, "incomplete.json");

        var workRoot = PrepareWorkspace(folder, stale);
        Storage.Save(stale, temp);
        var work = workRoot.CreateSubdirectory(id.ToString("N"));

        try
        {
            await ExportDatabases(work, connections, report, ct);

            report("4/5 · Saving settings and building archive", temp);
            ExportSettings(work, connections, settings);

            var sizes = BackupArchive.Parts.ToDictionary(x => x, x => new FileInfo(Path.Combine(work.FullName, x)).Length);

            if (new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace < sizes.Values.Sum() + 1048576)
                throw new IOException("Insufficient free space in the backup location.");

            var header = new Manifest(
                id,
                connections.InstallationId,
                start,
                connections.ApplicationVersion,
                manual ? "Manual" : "Automatic",
                settings.Privacy.Encrypt,
                settings.Privacy.IncludeCredentials,
                (DateTimeOffset.UtcNow - start).TotalSeconds,
                sizes);
            BackupArchive.Write(temp, work.FullName, header, password, ct);

            report("5/5 · Checking archive", temp);

            if (settings.VerifyAfterCreation)
            {
                BackupArchive.Verify(temp, password, null, ct);
            }
            else
            {
                BackupArchive.Inspect(temp);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temp, path);

            var catalog = Storage.LoadCatalog();
            catalog.Verified[id] = new BackupItem(path, 0, header).Fingerprint();
            Storage.Save(Storage.CatalogPath, catalog);

            History.Cleanup(settings, connections.InstallationId, false);

            return path;
        }
        finally
        {
            File.Delete(temp);
            File.Delete(stale);
            work.Delete(true);
        }
    }

    private static DirectoryInfo PrepareWorkspace(DirectoryInfo folder, string stale)
    {
        if (File.Exists(stale))
        {
            var previous = Storage.Read<string>(stale);

            if (string.Equals(Path.GetDirectoryName(previous), folder.FullName, StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(previous).StartsWith("ImoutoRebirth_", StringComparison.Ordinal)
                && previous.EndsWith(BackupArchive.Extension + ".partial", StringComparison.Ordinal))
                File.Delete(previous);
        }

        var workRoot = Directory.CreateDirectory(Path.Combine(Storage.State, "Work"));

        foreach (var abandoned in workRoot.EnumerateDirectories())
        {
            if (!Guid.TryParseExact(abandoned.Name, "N", out _) || abandoned.Attributes.HasFlag(FileAttributes.ReparsePoint))
                continue;

            foreach (var part in BackupArchive.Parts)
            {
                var leftover = new FileInfo(Path.Combine(abandoned.FullName, part));
                if (leftover.Exists && !leftover.Directory!.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    leftover.Delete();
            }

            foreach (var directory in abandoned.EnumerateDirectories())
            {
                if (!directory.Attributes.HasFlag(FileAttributes.ReparsePoint) && directory.EnumerateFileSystemInfos().None())
                    directory.Delete();
            }

            if (abandoned.EnumerateFileSystemInfos().None())
                abandoned.Delete();
        }

        return workRoot;
    }

    private static async Task ExportDatabases(
        DirectoryInfo work,
        Connections connections,
        Action<string, string> report,
        CancellationToken ct)
    {
        var databases = work.CreateSubdirectory("databases");
        var index = 0;

        foreach (var name in BackupArchive.Databases)
        {
            var dump = Path.Combine(databases.FullName, name + ".dump");
            report($"{++index}/5 · Exporting {name} database", databases.FullName);

            var connection = Storage.Reveal(connections.Databases[name], true);
            await Postgres.Dump(connections.Bin, connection, name, dump, ct);
        }
    }

    private static void ExportSettings(DirectoryInfo work, Connections connections, BackupSettings settings)
    {
        var config = work.CreateSubdirectory("settings").FullName;
        var json = Storage.Reveal(connections.Configuration, true);

        File.WriteAllText(
            Path.Combine(config, "configuration.json"),
            settings.Privacy.IncludeCredentials ? json : Profiles.Sanitize(json));
        foreach (var app in new[] { "Navigator", "Viewer" })
            Storage.Save(Path.Combine(config, app + ".json"), Profiles.Export(app));

        Storage.Save(Path.Combine(config, "backup.settings.json"), settings);
    }
}

public record RunStatus(int ProcessId, DateTimeOffset Started, string Stage, long Bytes, string? Error = null);
