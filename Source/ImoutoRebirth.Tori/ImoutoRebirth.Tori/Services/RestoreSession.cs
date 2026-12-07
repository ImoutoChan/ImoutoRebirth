using System.Diagnostics;
using System.Text.Json;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Tori.Configuration;
using Npgsql;

namespace ImoutoRebirth.Tori.Services;

public class RestoreSession : IDisposable
{
    private readonly DirectoryInfo _work;

    private readonly List<(string Server, string Database)> _created = [];
    private readonly string? _password;

    public static RestoreSession? Current { get; private set; }

    public BackupSettings Settings { get; set; }

    public string Summary { get; private set; } = "";

    public Manifest Header { get; }

    private RestoreSession(DirectoryInfo work, Manifest header, string? password)
    {
        _work = work;
        Header = header;
        _password = password;

        Settings = Storage.Read<BackupSettings>(Part("backup.settings.json"));

        if (Settings.Privacy.Encrypt != header.Encrypted || Settings.Privacy.IncludeCredentials != header.IncludesCredentials)
            throw new InvalidDataException("Privacy settings do not match the archive.");
    }

    private string Part(string file) => Path.Combine(_work.FullName, "settings", file);

    public static RestoreSession Open(string archive, string? password, string version)
    {
        var work = Directory.CreateTempSubdirectory("ImoutoRestore-");
        try
        {
            var header = BackupArchive.Inspect(archive);
            if (Version.Parse(header.ApplicationVersion.Split('-', '+')[0]) > Version.Parse(version.Split('-', '+')[0]))
                throw new InvalidDataException("Use an installer at least as new as the backup.");

            if (new DriveInfo(work.Root.Name).AvailableFreeSpace < header.Sizes.Values.Sum())
                throw new IOException("Insufficient temporary storage for restoration.");

            var verified = BackupArchive.Verify(archive, password, work.FullName);

            if (verified.BackupId != header.BackupId || verified.ApplicationVersion != header.ApplicationVersion)
                throw new InvalidDataException("The backup changed during verification.");
            foreach (var app in new[] { "Navigator", "Viewer" })
                Storage.Read<Dictionary<string, SettingValue>>(Path.Combine(work.FullName, "settings", app + ".json"));

            var session = new RestoreSession(work, header, password);

            Current?.Dispose();
            Current = session;

            return session;
        }
        catch
        {
            work.Delete(true);
            throw;
        }
    }

    public AppConfiguration? OriginalConfiguration { get; private set; }

    public AppConfiguration Merge(AppConfiguration defaults)
    {
        OriginalConfiguration ??= defaults;
        var values = defaults.WriteToDictionary();
        var original = Storage.Read<Dictionary<string, string>>(Part("configuration.json"));

        foreach (var (key, value) in original)
        {
            if (!values.ContainsKey(key) || key.EndsWith("ConnectionString") || key is "InstallLocation" or "FFmpegPath")
                continue;

            if (!string.IsNullOrEmpty(value))
                values[key] = value;
        }

        return AppConfiguration.ReadFromDictionary(values, false);
    }

    public async Task<AppConfiguration> CreateDatabases(AppConfiguration config)
    {
        var values = config.WriteToDictionary();
        var bin = Postgres.FindBin();
        foreach (var name in BackupArchive.Databases.Append("MassTransit"))
        {
            var key = name + "ConnectionString";
            var builder = new NpgsqlConnectionStringBuilder(values[key]) { Database = "postgres", Pooling = false };
            var server = builder.ConnectionString;
            var database = $"imouto_{name.ToLowerInvariant()}_{Guid.NewGuid():N}";

            await using var connection = new NpgsqlConnection(server);
            await connection.OpenAsync();

            await using var create = new NpgsqlCommand($"CREATE DATABASE {database} TEMPLATE template0", connection);
            await create.ExecuteNonQueryAsync();
            _created.Add((server, database));

            builder.Database = database;
            values[key] = builder.ConnectionString;

            if (name != "MassTransit")
            {
                await Postgres.Restore(
                    bin,
                    builder.ConnectionString,
                    Path.Combine(_work.FullName, "databases", name + ".dump"),
                    default);
            }
        }

        return AppConfiguration.ReadFromDictionary(values, false);
    }

    public IReadOnlyCollection<RestoredLocation> Locations { get; private set; } = [];

    public async Task ReadCollections(AppConfiguration config)
    {
        await using var db = new NpgsqlConnection(config.Connection.RoomConnectionString);
        await db.OpenAsync();
        var result = new List<RestoredLocation>();
        await using var query = new NpgsqlCommand(
            """
            SELECT c."Name", f.kind, f.path
            FROM "Collections" c
            LEFT JOIN (
                SELECT "CollectionId", 'Source' AS kind, "Path" AS path FROM "SourceFolders"
                UNION ALL
                SELECT "CollectionId", 'Destination', "Path" FROM "DestinationFolders"
            ) f ON c."Id" = f."CollectionId" AND coalesce(f.path, '') <> ''
            ORDER BY c."Name", f.kind, f.path
            """,
            db);
        await using (var rows = await query.ExecuteReaderAsync())
        {
            while (await rows.ReadAsync())
            {
                var path = rows.IsDBNull(2) ? "" : rows.GetString(2);
                var available = path.Length > 0 && await Task.Run(() => Directory.Exists(path));
                result.Add(new(rows.GetString(0), rows.IsDBNull(1) ? "" : rows.GetString(1), path, available));
            }
        }

        Locations = result;
        await using var counts = new NpgsqlCommand(
            """SELECT (SELECT count(*) FROM "Collections"), (SELECT count(*) FROM "CollectionFiles")""",
            db);
        await using var reader = await counts.ExecuteReaderAsync();
        await reader.ReadAsync();

        var missing = result.Count(x => x.Path.Length > 0 && !x.Available);
        var availability = missing switch
        {
            0 => "All folders available",
            1 => "1 unavailable folder",
            _ => $"{missing:N0} unavailable folders"
        };

        var collections = reader.GetInt64(0);
        var files = reader.GetInt64(1);

        Summary = $"{collections:N0} {(collections == 1 ? "collection" : "collections")} · " +
                  $"{files:N0} {(files == 1 ? "file" : "files")} · {availability}";
    }

    public void Stage(string config)
    {
        foreach (var app in new[] { "Navigator", "Viewer" })
            File.Copy(Part(app + ".json"), Path.Combine(config, app + ".json"), true);

        if (Settings.Privacy.Encrypt)
            Storage.Save(Path.Combine(config, "initial.key"), Storage.Protect(_password!, true));
    }

    public static async Task Migrate(DirectoryInfo root)
    {
        foreach (var name in BackupArchive.Databases)
        {
            var folder = Path.Combine(root.FullName, name);
            var info = new ProcessStartInfo(Path.Combine(folder, $"ImoutoRebirth.{name}.Host.exe"))
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            info.Environment["IMOUTO_MIGRATE_ONLY"] = "1";
            info.Environment["DOTNET_ENVIRONMENT"] = "Production";
            info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";

            foreach (var variable in info.Environment.Keys.ToArray())
            {
                if (variable.Contains("ConnectionStrings__", StringComparison.OrdinalIgnoreCase)
                    || variable.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase))
                    info.Environment.Remove(variable);
            }

            info.Environment["OpenSearchUri"] = "";

            using var process = Process.Start(info)!;
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Could not migrate {name}.");
        }
    }

    public async Task Rollback()
    {
        var errors = new List<Exception>();
        foreach (var (server, database) in _created.AsEnumerable().Reverse().ToArray())
        {
            try
            {
                await using var connection = new NpgsqlConnection(server);
                await connection.OpenAsync();
                await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {database} WITH (FORCE)", connection);
                await drop.ExecuteNonQueryAsync();
                _created.Remove((server, database));
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (errors.Any())
            throw new AggregateException("Could not remove all databases created during restoration.", errors);
    }

    public void Dispose()
    {
        Current = null;
        if (_work.Exists)
            _work.Delete(true);
    }
}

public record RestoredLocation(string Name, string Kind, string Path, bool Available)
{
    public string Status => Path.Length == 0 ? "No folders" : Available ? "Available" : "Unavailable";
}
