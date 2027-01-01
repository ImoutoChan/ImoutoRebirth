using System.Text.Json;
using System.Text.Json.Nodes;
using ImoutoRebirth.Tori.Services;
using Xunit;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup.Tests;

public class PolicyTests
{
    [Fact]
    public void CredentialUpdatesRequireExplicitPermissionAndTheSameInstallation()
    {
        if (!OperatingSystem.IsWindows())
            return;

        // arrange
        var settings = Storage.Protect("""{"InstallLocation":"original","Login":"user"}""", true);
        var connections = new JsonObject { ["configuration"] = settings, ["extra"] = "untouched" };
        var changes = new Dictionary<string, string> { ["Login"] = "new" };

        // act
        Assert.Throws<InvalidDataException>(() => Storage.UpdateCredentials(connections, changes, _ => true));
        connections["credentialsAvailable"] = false;
        Assert.False(Storage.UpdateCredentials(connections, changes, _ => throw new InvalidOperationException()));
        connections["credentialsAvailable"] = true;
        Assert.Throws<InvalidDataException>(() => Storage.UpdateCredentials(connections, changes, path => path == "another"));
        Assert.Equal(settings, connections["configuration"]!.GetValue<string>());

        // assert
        Assert.True(Storage.UpdateCredentials(connections, changes, path => path == "original"));
        var updated = connections["configuration"]!.GetValue<string>();
        Assert.False(Storage.UpdateCredentials(connections, changes, path => path == "original"));
        Assert.Equal(updated, connections["configuration"]!.GetValue<string>());
        Assert.Equal("untouched", connections["extra"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedRegistrationRestoresOriginalPasswordAndSettings(bool hasPassword)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            // arrange
            var config = Path.Combine(root.FullName, "settings.json");
            var key = Path.Combine(root.FullName, "password.bin");
            var settings = new BackupSettings();
            Storage.Save(config, settings);
            if (hasPassword)
                Storage.Save(key, "original");

            // act
            Assert.Throws<IOException>(() => BackupSettingsWriter.Save(
                config,
                key,
                settings with { Enabled = false },
                "replacement",
                () =>
                {
                    Assert.Equal("replacement", Storage.Read<string>(key));
                    throw new IOException("Registration failed");
                }));

            // assert
            Assert.Equal(settings, Storage.Read<BackupSettings>(config));
            Assert.Equal(hasPassword, File.Exists(key));
            if (hasPassword)
                Assert.Equal("original", Storage.Read<string>(key));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void ChangedYearlyArchiveCannotDisplaceGoodCopy()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            // arrange
            var owner = Guid.NewGuid();
            var catalog = new Catalog();
            BackupItem Archive(int year, int day)
            {
                var date = new DateTimeOffset(year, 12, day, 12, 0, 0, TimeSpan.Zero);
                var header = new Manifest(Guid.NewGuid(), owner, date, "4", "Automatic", false, false, 1, []);

                var path = Path.Combine(root.FullName, header.BackupId.ToString());
                File.WriteAllText(path, "good");

                var item = new BackupItem(path, 4, header);
                catalog.Verified[item.Id] = item.Fingerprint();

                return item;
            }

            var old = Archive(2024, 30);
            var last = Archive(2024, 31);
            var current = Archive(2025, 30);
            BackupItem[] all = [old, last, current];
            var policy = new Retention(1, 1, 1, null);

            // act
            Assert.Same(old, Assert.Single(History.Classify(all, owner, catalog, policy)));
            Assert.True(History.CanRotate(all, catalog));

            File.WriteAllText(last.Path, "oops");

            Assert.False(History.CanRotate(all, catalog));

            catalog.Verified.Remove(last.Id);

            // assert
            Assert.Empty(History.Classify(all, owner, catalog, policy));
            Assert.Equal("Yearly", old.Category);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void FirstUpgradeEnablesBackupsAndLaterUpgradesRespectExplicitOptOut()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var root = Directory.CreateTempSubdirectory();
        try
        {
            // arrange
            var path = Path.Combine(root.FullName, "backup.settings.json");

            // act
            var first = BackupInstallation.ReadSettings(path, null);

            // assert
            Assert.True(first.Enabled);
            Assert.Equal("03:00", first.Schedule.Time);

            var disabled = first with { Enabled = false, Retention = new Retention(3, 2, 1, null) };
            Storage.Save(path, disabled);

            Assert.Equal(disabled, BackupInstallation.ReadSettings(path, null));
            Assert.Equal(first, BackupInstallation.ReadSettings(path, first));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void DefaultsAndScheduleRoundTrip()
    {
        // arrange
        var settings = new BackupSettings();

        // act
        var json = JsonSerializer.Serialize(settings, Storage.Json);
        var copy = JsonSerializer.Deserialize<BackupSettings>(json, Storage.Json)!;

        // assert
        Assert.Equal(settings, copy);
        Assert.True(copy.Enabled);
        Assert.Equal(new Retention(7, 4, 12, null), copy.Retention);
        Assert.Equal(new DateTime(2024, 2, 29, 3, 0, 0), copy.Schedule.Next(new DateTime(2024, 2, 28, 23, 0, 0)));

        var weekly = new Schedule("Weekly", "05:00", Days: [DayOfWeek.Monday]);
        Assert.Equal(new DateTime(2025, 1, 6, 5, 0, 0), weekly.Next(new DateTime(2024, 12, 31)));

        Assert.Throws<InvalidDataException>(() => new Schedule("Weekly").Next(DateTime.Now));
        Assert.Throws<InvalidDataException>(() => new Schedule("Hourly", Hours: 0).Next(DateTime.Now));
    }

    [Fact]
    public void SanitizesSecretsAndUnknownFields()
    {
        // arrange
        var json = """
            {"RoomPort":"123","HarpySavePath":"D:\\Pictures","NewCredential":"secret",
            "RoomConnectionString":"Host=db;Password=secret","DanbooruApiKey":"secret","KekkaiAuthToken":"secret",
            "ExHentaiIpbPassHash":"secret","SankakuLogin":"secret","OpenSearchUri":"https://user:secret@example.com"}
            """;

        // act
        var result = Profiles.Sanitize(json);

        // assert
        Assert.DoesNotContain("secret", result);
        Assert.Contains("Pictures", result);
        Assert.Contains("123", result);
        Assert.Contains("secret", json);
    }

    [Fact]
    public void ProtectsForeignManualUnreadableChangedAndUnknownArchives()
    {
        // arrange
        var owner = Guid.NewGuid();
        var now = DateTimeOffset.Now;
        var catalog = new Catalog();
        BackupItem Item(string name, Guid installation, string kind = "Automatic")
        {
            var id = Guid.NewGuid();
            catalog.Verified[id] = "checksum";
            var header = new Manifest(id, installation, now, "4", kind, false, false, 1, []);
            return new BackupItem(name, 50, header);
        }

        var latest = Item("latest", owner);
        var old = Item("old", owner);

        var unknown = Item("unknown", owner);
        catalog.Verified.Remove(unknown.Id);

        var broken = Item("bad", owner);
        catalog.Corrupt.Add(broken.Id);

        var manual = Item("manual", owner, "Manual");
        var other = Item("other", Guid.NewGuid());

        // act
        var expired = History.Classify([latest, old, unknown, broken, manual, other], owner, catalog, new());

        // assert
        Assert.Same(old, Assert.Single(expired));
        Assert.Equal("Manual", manual.Category);
        Assert.Equal("Other installation", other.Category);
        Assert.Equal("Unreadable", broken.Category);
    }

    [Fact]
    public void KeepsOnePerAvailablePeriodAcrossLeapDayAndIsoBoundary()
    {
        // arrange
        var owner = Guid.NewGuid();
        var catalog = new Catalog();
        var dates = new[] { "2024-02-29", "2024-02-28", "2023-12-20", "2021-01-01", "2020-12-31" };
        var items = dates.Select(x =>
        {
            var stamp = DateTimeOffset.Parse(x + "T12:00:00");
            var header = new Manifest(Guid.NewGuid(), owner, stamp, "4", "Automatic", false, false, 1, []);
            catalog.Verified[header.BackupId] = "checksum";
            return new BackupItem(x, 0, header);
        }).ToArray();

        // act
        History.Classify(items, owner, catalog, new Retention(1, null, 1, null));

        // assert
        Assert.Contains("Weekly", items[3].Reasons);
        Assert.DoesNotContain("Weekly", items[4].Reasons);

        Assert.Contains("Yearly", items[4].Reasons);
        Assert.Contains("Yearly", items[2].Reasons);
        Assert.Equal(4, items[0].Reasons.Count);
    }
}
