using System.Diagnostics;
using Npgsql;

namespace ImoutoRebirth.Backup.Core.Operations;

public static class Postgres
{
    public static string FindBin()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
        return Directory.EnumerateDirectories(root)
            .OrderByDescending(x => int.TryParse(Path.GetFileName(x), out var version) ? version : 0)
            .Select(x => Path.Combine(x, "bin"))
            .FirstOrDefault(x => File.Exists(Path.Combine(x, "pg_dump.exe")) && File.Exists(Path.Combine(x, "pg_restore.exe")))
            ?? throw new FileNotFoundException("Install the PostgreSQL command line tools.");
    }

    public static async Task WaitForInitialization(string connection, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(connection);
        for (var attempt = 0; attempt < 60; attempt++)
        {
            try
            {
                await db.OpenAsync(ct);
                await using var command = new NpgsqlCommand(
                    """SELECT EXISTS (SELECT 1 FROM public."__EFMigrationsHistory")""",
                    db);
                if (await command.ExecuteScalarAsync(ct) is true)
                    return;
            }
            catch (PostgresException error) when (error.SqlState is "3D000" or "42P01")
            {
                if (attempt == 59)
                    throw;
            }
            finally
            {
                await db.CloseAsync();
            }

            await Task.Delay(1000, ct);
        }

        throw new TimeoutException("The database has not finished initialization.");
    }

    public static async Task Dump(string bin, string connection, string name, string path, CancellationToken ct)
    {
        var args = new List<string> { "-Fc", "--no-owner", "--no-acl", "--file", path };
        if (name == "Room")
        {
            foreach (var table in new[] { "IntegrityReports", "IntegrityReportCollections", "IntegrityReportFileStatuses" })
                args.Add($"--exclude-table-data=public.\"{table}\"");
        }

        await Run(bin, "pg_dump", connection, args, ct);
        await Run(bin, "pg_restore", null, ["--list", path], ct);
    }

    public static Task Restore(string bin, string connection, string path, CancellationToken ct)
        => Run(
            bin,
            "pg_restore",
            connection,
            ["--exit-on-error", "--no-owner", "--no-acl", "--single-transaction", path],
            ct);

    private static async Task Run(
        string bin,
        string tool,
        string? connection,
        IReadOnlyCollection<string> arguments,
        CancellationToken ct)
    {
        var start = new ProcessStartInfo(Path.Combine(bin, tool + ".exe"))
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        if (connection != null)
        {
            var db = new NpgsqlConnectionStringBuilder(connection);
            if (string.IsNullOrEmpty(db.Database) || db.Database.Contains('=') || db.Database.Contains("://"))
                throw new InvalidDataException("Unsupported database name.");

            start.Environment["PGPASSWORD"] = db.Password;
            start.Environment["PGCONNECT_TIMEOUT"] = "10";

            foreach (var arg in new[] { "-w", "-h", db.Host!, "-p", db.Port.ToString(), "-U", db.Username!, "-d", db.Database! })
                start.ArgumentList.Add(arg);
        }

        foreach (var arg in arguments)
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException(tool);
        using var cancellation = ct.Register(() =>
        {
            if (!process.HasExited)
                process.Kill(true);
        });
        var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, ct);
        var error = process.StandardError.ReadToEndAsync(ct);

        await process.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        await output;

        var message = await error;

        if (process.ExitCode != 0)
            throw new IOException($"{tool} failed ({process.ExitCode}): {message.Split('\n')[0]}");
    }
}
