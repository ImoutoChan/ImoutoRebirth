using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using ImoutoRebirth.Tori.Configuration;
using ImoutoRebirth.Tori.Services;
using Npgsql;
using Xunit;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup.Tests;

[SupportedOSPlatform("windows")]
internal static class PackageRoundTrip
{
    public static async Task Run(
        DirectoryInfo work,
        string package,
        Func<string, string> db,
        Func<string, string, Task<object?>> sql)
    {
        var values = Storage.Read<Dictionary<string, string>>(Path.Combine(package, "configuration.json"));
        values["OpenSearchUri"] = "";

        var root = work.CreateSubdirectory("apps");
        var packageRoot = work.CreateSubdirectory("staging");

        foreach (var name in BackupArchive.Databases.Append("MassTransit"))
        {
            var database = "test_" + name.ToLowerInvariant();
            await sql("postgres", "CREATE DATABASE " + database);
            values[name + "ConnectionString"] = db(database);

            if (name == "MassTransit")
                continue;

            var folder = packageRoot.CreateSubdirectory("ImoutoRebirth." + name);

            foreach (var source in Directory.GetFiles(Path.Combine(package, folder.Name)))
                File.Copy(source, Path.Combine(folder.FullName, Path.GetFileName(source)));
        }

        var config = AppConfiguration.ReadFromDictionary(values, false);
        await new ConfigurationBuilder(config).WriteProductionConfigurations("4.31.1", packageRoot);

        foreach (var name in BackupArchive.Databases)
            Directory.Move(Path.Combine(packageRoot.FullName, "ImoutoRebirth." + name), Path.Combine(root.FullName, name));

        await RestoreSession.Migrate(root);

        await sql(
            "test_room",
            """
            INSERT INTO "Collections" ("Id","Name","AddedOn","ModifiedOn") VALUES
              ('11111111-1111-1111-1111-111111111111','Sample',now(),now());
            INSERT INTO "DestinationFolders" ("Id","CollectionId","Path","AddedOn","ModifiedOn","ShouldCreateSubfoldersByHash","ShouldRenameByHash")
              SELECT gen_random_uuid(),"Id",'D:\Media',now(),now(),false,false FROM "Collections" WHERE "Name"='Sample';
            INSERT INTO "CollectionFiles" ("Id","CollectionId","Path","OriginalPath","AddedOn","ModifiedOn","IsRemoved","Size","Md5")
              SELECT '22222222-2222-2222-2222-222222222222',"Id",'D:\Media\image.jpg','D:\Old\img.jpg',now(),now(),false,512,repeat('a',32)
              FROM "Collections" WHERE "Name"='Sample';
            """);
        await sql(
            "test_lilin",
            """
            INSERT INTO "TagSources" ("Id","Name","IsArchived") VALUES (9999,'My Source',false);
            INSERT INTO "TagTypes" ("Id","Name","AddedOn","ModifiedOn","Color")
              VALUES ('33333333-3333-3333-3333-333333333333','Test type',now(),now(),0);
            INSERT INTO "Tags" ("Id","Name","TypeId","AddedOn","ModifiedOn","Count","HasValue","Options","Synonyms")
              VALUES ('44444444-4444-4444-4444-444444444444','my_tag','33333333-3333-3333-3333-333333333333',now(),now(),1,false,0,'');
            INSERT INTO "FileTags" ("Id","FileId","TagId","AddedOn","ModifiedOn","Source")
              VALUES (gen_random_uuid(),'22222222-2222-2222-2222-222222222222','44444444-4444-4444-4444-444444444444',now(),now(),9999);
            INSERT INTO "Notes" ("Id","FileId","Source","SourceId","Label","AddedOn","ModifiedOn","Width","Height","PositionFromLeft","PositionFromTop")
              VALUES (gen_random_uuid(),'22222222-2222-2222-2222-222222222222',9999,'1','sample note',now(),now(),10,15,1,2);
            """);
        await sql(
            "test_meido",
            """
            INSERT INTO "ParsingStatuses" ("FileId","Source","AddedOn","ModifiedOn","UpdatedAt","Status","FileName","Md5")
              VALUES ('22222222-2222-2222-2222-222222222222',1,now(),now(),now(),1,'image.jpg',repeat('a',32));
            """);
        var id = Guid.NewGuid();
        var readers = new Dictionary<string, string>();

        foreach (var name in BackupArchive.Databases)
        {
            readers[name] = Storage.Protect(values[name + "ConnectionString"], true);
        }

        var settings = new BackupSettings
        {
            Destination = work.CreateSubdirectory("history").FullName,
            Notifications = new(false, false),
            Privacy = new(false, true)
        };

        var state = work.CreateSubdirectory("state");
        var pending = state.CreateSubdirectory("Restore");
        Storage.Save(Path.Combine(state.FullName, "password.bin"), Storage.Protect("sample"));

        foreach (var app in new[] { "Navigator", "Viewer" })
        {
            var sample = new Dictionary<string, SettingValue> { ["ThemeIndex"] = new("System.Int32", "1") };
            Storage.Save(Path.Combine(pending.FullName, app + ".json"), sample);
        }

        var access = new Connections(
            id,
            "4.31.1",
            Postgres.FindBin(),
            "test",
            readers,
            Storage.Protect(Profiles.Sanitize(JsonSerializer.Serialize(values)), true),
            false);
        var settingsPath = Path.Combine(work.FullName, "settings.json");
        var connectionsPath = Path.Combine(work.FullName, "access.json");
        Storage.Save(settingsPath, settings);
        Storage.Save(connectionsPath, access);

        var pendingFirst = Path.Combine(work.FullName, "initial.pending");
        Storage.Save(pendingFirst, id);

        var executable = Environment.GetEnvironmentVariable("IMOUTO_TEST_BACKUP_EXE") ?? throw new InvalidOperationException("Provide a test build of Backup.exe.");
        var start = new ProcessStartInfo(executable)
        {
            ArgumentList = { "create", "--settings", settingsPath, "--connections", connectionsPath, "--kind", "automatic" },
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        start.Environment["IMOUTO_BACKUP_STATE"] = state.FullName;

        using var backup = Process.Start(start)!;
        var output = await backup.StandardOutput.ReadToEndAsync();
        await backup.WaitForExitAsync();

        Assert.True(backup.ExitCode == 0, output);
        Assert.False(File.Exists(pendingFirst));

        var file = Assert.Single(History.Scan(settings.Folder));
        var before = file.Fingerprint();

        Assert.Equal(0, await Verify(executable, file.Path, state, "sample"));
        Assert.NotEqual(0, await Verify(executable, file.Path, state, "wrong"));

        var broken = new Dictionary<string, string>(readers)
        {
            ["Lilin"] = Storage.Protect(db("missing_database"), true)
        };

        Storage.Save(connectionsPath, access with { Databases = broken });

        using var failed = Process.Start(start)!;
        await failed.WaitForExitAsync();

        Assert.NotEqual(0, failed.ExitCode);
        Assert.Equal(before, Assert.Single(History.Scan(settings.Folder)).Fingerprint());
        Assert.Empty(Directory.GetFiles(settings.Folder, "*.partial"));

        Assert.ThrowsAny<Exception>(() => RestoreSession.Open(file.Path, "incorrect", "4.31.2"));
        Assert.Throws<InvalidDataException>(() => RestoreSession.Open(file.Path, "sample", "4.30.0"));

        using var restore = RestoreSession.Open(file.Path, "sample", "4.31.2");

        try
        {
            var restored = await restore.CreateDatabases(restore.Merge(config));
            await new ConfigurationBuilder(restored).WriteProductionConfigurations("4.31.2", root);
            await RestoreSession.Migrate(root);
            await restore.ReadCollections(restored);

            var location = Assert.Single(restore.Locations, x => x.Name == "Sample");
            Assert.Equal(@"D:\Media", location.Path);
            Assert.Equal("Destination", location.Kind);

            string Name(string key) => new NpgsqlConnectionStringBuilder(restored.WriteToDictionary()[key + "ConnectionString"]).Database!;

            Assert.Equal(@"D:\Media\image.jpg", await sql(Name("Room"), """SELECT "Path" FROM "CollectionFiles" """));
            Assert.Equal(@"D:\Old\img.jpg", await sql(Name("Room"), """SELECT "OriginalPath" FROM "CollectionFiles" """));

            Assert.Equal("sample note", await sql(Name("Lilin"), """SELECT "Label" FROM "Notes" WHERE "Source"=9999"""));
            Assert.Equal("my_tag", await sql(Name("Lilin"), """SELECT "Name" FROM "Tags" JOIN "FileTags" ON "Tags"."Id"="TagId" WHERE "Source"=9999"""));
            Assert.Equal("image.jpg", await sql(Name("Meido"), """SELECT "FileName" FROM "ParsingStatuses" """));
        }
        finally
        {
            await restore.Rollback();
        }
    }

    private static async Task<int> Verify(string executable, string archive, DirectoryInfo state, string password)
    {
        var start = new ProcessStartInfo(executable)
        {
            ArgumentList = { "verify", "--archive", archive },
            UseShellExecute = false,
            RedirectStandardInput = true,
            StandardInputEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true
        };

        start.Environment["IMOUTO_BACKUP_STATE"] = state.FullName;

        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync(password);
        process.StandardInput.Close();

        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
