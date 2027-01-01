using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Npgsql;
using Xunit;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Operations;

namespace ImoutoRebirth.Backup.Tests;

public class PostgresTests
{
    [Fact]
    public async Task IsolatedClusterRoundTrip()
    {
        if (Environment.GetEnvironmentVariable("IMOUTO_TEST_PG_BIN") is not { } bin)
            return;

        // arrange
        var temp = Directory.CreateTempSubdirectory("ImoutoPgTest-");
        var data = Path.Combine(temp.FullName, "cluster");

        var user = "backup_test_" + Guid.NewGuid().ToString("N");
        var pass = Guid.NewGuid().ToString("N");
        var secret = Path.Combine(temp.FullName, "pw");
        await File.WriteAllTextAsync(secret, pass);

        using var portProbe = new TcpListener(IPAddress.Loopback, 0);
        portProbe.Start();
        var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
        portProbe.Stop();

        async Task Tool(string name, params string[] args)
        {
            var start = new ProcessStartInfo(Path.Combine(bin, name + ".exe")) { CreateNoWindow = true };

            foreach (var argument in args)
                start.ArgumentList.Add(argument);

            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();

            Assert.Equal(0, process.ExitCode);
        }

        await Tool("initdb", "-D", data, "-U", user, "--pwfile", secret, "-A", "scram-sha-256", "-E", "UTF8", "--locale=C", "--no-sync");
        var log = Path.Combine(temp.FullName, "server.log");
        await Tool("pg_ctl", "-D", data, "-l", log, "-o", $"-h 127.0.0.1 -p {port} -F", "-w", "start");

        try
        {
            string Db(string name) =>
                $"Host=127.0.0.1;Port={port};Username={user};Password={pass};Database={name};Pooling=false";

            async Task<object?> Sql(string db, string sql)
            {
                await using var connection = new NpgsqlConnection(Db(db));
                await connection.OpenAsync();

                await using var command = new NpgsqlCommand(sql, connection);
                return await command.ExecuteScalarAsync();
            }

            var actual = (string)(await Sql("postgres", "show data_directory"))!;
            Assert.Equal(Path.GetFullPath(data), Path.GetFullPath(actual), StringComparer.OrdinalIgnoreCase);

            if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("IMOUTO_TEST_PACKAGE") is { } package)
                await PackageRoundTrip.Run(temp.CreateSubdirectory("PackageTest"), package, Db, Sql);

            var databases = temp.CreateSubdirectory("databases").FullName;

            foreach (var name in BackupArchive.Databases)
            {
                await Sql("postgres", $"create database {name.ToLowerInvariant()}");
                await Sql(
                    name.ToLowerInvariant(),
                    """
                    create extension pg_trgm;
                    create type status as enum ('ok','missing');

                    create table files (id uuid primary key, val status);
                    insert into files values ('20dc98cd-ac23-48ca-8170-a4476950ecfa','ok');

                    create table "__EFMigrationsHistory" (name text);
                    insert into "__EFMigrationsHistory" values ('migration');

                    create table "IntegrityReports" (id int);
                    create table "IntegrityReportCollections" (id int);
                    create table "IntegrityReportFileStatuses" (id int);

                    insert into "IntegrityReports" values (1);
                    insert into "IntegrityReportCollections" values (1);
                    insert into "IntegrityReportFileStatuses" values (1);
                    """);

                await Postgres.Dump(bin, Db(name.ToLowerInvariant()), name, Path.Combine(databases, name + ".dump"), default);
            }

            temp.CreateSubdirectory("settings");
            foreach (var part in BackupArchive.Parts.Where(x => x.StartsWith("settings/")))
                await File.WriteAllTextAsync(Path.Combine(temp.FullName, part), "{}");

            var sizes = BackupArchive.Parts.ToDictionary(x => x, x => new FileInfo(Path.Combine(temp.FullName, x)).Length);
            var header = new Manifest(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.Now, "4", "Manual", true, false, 1, sizes);
            var archive = Path.Combine(temp.FullName, "sample" + BackupArchive.Extension);

            // act
            BackupArchive.Write(archive, temp.FullName, header, pass, default);
            var destination = temp.CreateSubdirectory("restore").FullName;
            BackupArchive.Verify(archive, pass, destination);

            // assert
            foreach (var name in BackupArchive.Databases)
            {
                var db = "restored_" + name.ToLowerInvariant();
                await Sql("postgres", $"create database {db}");
                await Postgres.Restore(bin, Db(db), Path.Combine(destination, "databases", name + ".dump"), default);

                Assert.Equal("ok", await Sql(db, "select val::text from files where id='20dc98cd-ac23-48ca-8170-a4476950ecfa'"));
                Assert.Equal("migration", await Sql(db, "select name from \"__EFMigrationsHistory\""));

                foreach (var table in new[] { "IntegrityReports", "IntegrityReportCollections", "IntegrityReportFileStatuses" })
                    Assert.Equal(name == "Room" ? 0L : 1L, await Sql(db, $"select count(*) from \"{table}\""));
            }
        }
        finally
        {
            await Tool("pg_ctl", "-D", data, "-m", "fast", "-w", "stop");
            temp.Delete(true);
        }
    }
}
