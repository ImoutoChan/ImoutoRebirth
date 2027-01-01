using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.Slices.TagSources;
using ImoutoRebirth.Navigator.Slices.TagSources.ViewModels;
using ImoutoRebirth.Navigator.ViewModel.SettingsSlice;
using Moq;
using Xunit;
using File = System.IO.File;

namespace ImoutoRebirth.Navigator.Tests;

public class SourceAccountTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"imouto-src-test-{Guid.NewGuid():N}"));

    public void Dispose()
    {
        if (_root.Exists)
            _root.Delete(recursive: true);
    }

    [Fact]
    public void CatalogValidatesFieldsAndAllowsBlankRemoval()
    {
        // arrange
        var danbooru = SourceAccountCatalog.All[FileTagSource.Danbooru];

        // assert
        danbooru.Validate(new Dictionary<string, string>
        {
            ["DanbooruLogin"] = "",
            ["DanbooruUserId"] = "",
            ["DanbooruApiKey"] = ""
        }).Should().BeNull();

        danbooru.Validate(new Dictionary<string, string>
        {
            ["DanbooruLogin"] = "bad:login",
            ["DanbooruUserId"] = "42",
            ["DanbooruApiKey"] = "key"
        }).Should().Contain("colon");

        danbooru.Validate(new Dictionary<string, string>
        {
            ["DanbooruLogin"] = "alice",
            ["DanbooruUserId"] = "0",
            ["DanbooruApiKey"] = "key"
        }).Should().Contain("positive");

        danbooru.Validate(
            new Dictionary<string, string> { ["DanbooruLogin"] = "alice", ["DanbooruUserId"] = "42" },
            allowStoredSecrets: true).Should().BeNull();
    }

    [Fact]
    public void StoreDoesNotResolveInstallationDuringConstruction()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);

        // act
        var act = () => new TagSourcesVM(client.Object);

        // assert
        act.Should().NotThrow();
    }

    [Fact]
    public async Task StoreRejectsRemoteLilinHostAndMismatchedPort()
    {
        // arrange
        WriteJson("configuration.json", """
            {
              "LilinPort": "11302",
              "DanbooruLogin": "alice",
              "DanbooruUserId": "42",
              "DanbooruApiKey": "old-secret"
            }
            """);

        var remoteStore = new SourceConfigurationStore(
            _root,
            () => new NoopDisposable(),
            lilinHost: "http://192.168.1.5:11302/");
        var wrongPortStore = new SourceConfigurationStore(
            _root,
            () => new NoopDisposable(),
            lilinHost: "http://localhost:11402/");

        // act
        var remoteLoad = () => remoteStore.LoadAsync(FileTagSource.Danbooru, CancellationToken.None);
        var wrongPortLoad = () => wrongPortStore.LoadAsync(FileTagSource.Danbooru, CancellationToken.None);

        // assert
        await remoteLoad.Should().ThrowAsync<InvalidOperationException>().WithMessage("*local Lilin*");
        await wrongPortLoad.Should().ThrowAsync<InvalidOperationException>().WithMessage("*different Lilin port*");

        WriteJson("configuration.json", """
            {
              "DanbooruLogin": "alice",
              "DanbooruUserId": "42",
              "DanbooruApiKey": "old-secret"
            }
            """);
        var missingPortStore = new SourceConfigurationStore(
            _root,
            () => new NoopDisposable(),
            lilinHost: "http://localhost:11302/");
        var missingPortLoad = () => missingPortStore.LoadAsync(FileTagSource.Danbooru, CancellationToken.None);
        await missingPortLoad.Should().ThrowAsync<InvalidOperationException>().WithMessage("*different Lilin port*");

        WriteJson("configuration.json", """
            {
              "LilinPort": "invalid",
              "DanbooruLogin": "alice",
              "DanbooruUserId": "42",
              "DanbooruApiKey": "old-secret"
            }
            """);
        var invalidPortLoad = () => missingPortStore.LoadAsync(FileTagSource.Danbooru, CancellationToken.None);
        await invalidPortLoad.Should().ThrowAsync<InvalidOperationException>().WithMessage("*different Lilin port*");
    }

    [Fact]
    public async Task StoreLoadsMaskedSecretsUpdatesServicesAndRestarts()
    {
        // arrange
        WriteJson("configuration.json", """
            {
              "LilinPort": "11302",
              "DanbooruLogin": "alice",
              "DanbooruUserId": "42",
              "DanbooruApiKey": "old-secret"
            }
            """);
        WriteJson(@"Arachne\appsettings.Production.json", """{"DanbooruSettings":{"Delay":1000}}""");
        WriteJson(@"Harpy\appsettings.Production.json", """{"Danbooru":{"BotUserAgent":"Harpy/1.0"}}""");

        var restarted = new List<string>();
        var store = new SourceConfigurationStore(
            _root,
            () => new NoopDisposable(),
            name =>
            {
                restarted.Add(name);
                return true;
            },
            lilinHost: "http://localhost:11302/");

        // act
        var loaded = await store.LoadAsync(FileTagSource.Danbooru, CancellationToken.None);
        loaded["DanbooruLogin"].Should().Be("alice");
        loaded["DanbooruUserId"].Should().Be("42");
        loaded["DanbooruApiKey"].Should().BeNull();

        var result = await store.SaveAsync(
            FileTagSource.Danbooru,
            new Dictionary<string, string> { ["DanbooruLogin"] = "bob", ["DanbooruUserId"] = "99" },
            remove: false,
            CancellationToken.None);

        // assert
        result.Saved.Should().BeTrue();
        result.FailedRestarts.Should().BeEmpty();

        var config = ReadJson("configuration.json");
        config["DanbooruLogin"]!.GetValue<string>().Should().Be("bob");
        config["DanbooruApiKey"]!.GetValue<string>().Should().Be("old-secret");

        var arachne = ReadJson(@"Arachne\appsettings.Production.json");
        arachne["DanbooruSettings"]!["Login"]!.GetValue<string>().Should().Be("bob");
        arachne["DanbooruSettings"]!["ApiKey"]!.GetValue<string>().Should().Be("old-secret");
        arachne["DanbooruSettings"]!["Delay"]!.GetValue<int>().Should().Be(1000);

        var harpy = ReadJson(@"Harpy\appsettings.Production.json");
        harpy["Danbooru"]!["UserId"]!.GetValue<string>().Should().Be("99");

        restarted.Should().BeEquivalentTo(["ImoutoRebirth.Arachne", "ImoutoRebirth.Harpy"]);
    }

    [Fact]
    public async Task StoreDoesNotWriteAnyFileWhenServiceSettingsAreMissingOrInvalid()
    {
        // arrange
        const string originalConfig = """{"DanbooruLogin":"alice","DanbooruUserId":"42","DanbooruApiKey":"secret"}""";
        const string originalArachne = """{"DanbooruSettings":{"Login":"alice"}}""";
        WriteJson("configuration.json", originalConfig);
        WriteJson(@"Arachne\appsettings.Production.json", originalArachne);

        var store = new SourceConfigurationStore(_root, () => new NoopDisposable());

        // act
        var missingAct = () => store.SaveAsync(
            FileTagSource.Danbooru,
            new Dictionary<string, string> { ["DanbooruLogin"] = "bob", ["DanbooruUserId"] = "99" },
            remove: false,
            CancellationToken.None);

        // assert
        await missingAct.Should().ThrowAsync<FileNotFoundException>();
        File.ReadAllText(Path.Combine(_root.FullName, "configuration.json")).Should().Be(originalConfig);
        File.ReadAllText(Path.Combine(_root.FullName, @"Arachne\appsettings.Production.json")).Should().Be(originalArachne);

        WriteJson(@"Harpy\appsettings.Production.json", "{ broken");
        var corruptAct = () => store.SaveAsync(
            FileTagSource.Danbooru,
            new Dictionary<string, string> { ["DanbooruLogin"] = "bob", ["DanbooruUserId"] = "99" },
            remove: false,
            CancellationToken.None);

        await corruptAct.Should().ThrowAsync<Exception>();
        File.ReadAllText(Path.Combine(_root.FullName, "configuration.json")).Should().Be(originalConfig);
        File.ReadAllText(Path.Combine(_root.FullName, @"Arachne\appsettings.Production.json")).Should().Be(originalArachne);
    }

    [Fact]
    public async Task StoreContinuesRestartingOtherServicesAndReportsFailures()
    {
        // arrange
        WriteJson("configuration.json", """{"DanbooruLogin":"alice","DanbooruUserId":"42","DanbooruApiKey":"secret"}""");
        WriteJson(@"Arachne\appsettings.Production.json", """{"DanbooruSettings":{}}""");
        WriteJson(@"Harpy\appsettings.Production.json", """{"Danbooru":{}}""");

        var attempted = new List<string>();
        var store = new SourceConfigurationStore(
            _root,
            () => new NoopDisposable(),
            name =>
            {
                attempted.Add(name);
                return name != "ImoutoRebirth.Arachne";
            });

        // act
        var result = await store.SaveAsync(
            FileTagSource.Danbooru,
            new Dictionary<string, string> { ["DanbooruLogin"] = "bob", ["DanbooruUserId"] = "99" },
            remove: false,
            CancellationToken.None);

        // assert
        attempted.Should().BeEquivalentTo(["ImoutoRebirth.Arachne", "ImoutoRebirth.Harpy"]);
        result.Saved.Should().BeTrue();
        result.FailedRestarts.Should().ContainSingle().Which.Should().Be("ImoutoRebirth.Arachne");
    }

    [Fact]
    public async Task StoreRemovesAccountFromAllFiles()
    {
        // arrange
        WriteJson("configuration.json", """{"SankakuLogin":"alice","SankakuPassword":"secret"}""");
        WriteJson(@"Arachne\appsettings.Production.json", """{"SankakuSettings":{"Login":"alice","Password":"secret"}}""");

        var store = new SourceConfigurationStore(_root, () => new NoopDisposable());

        // act
        await store.SaveAsync(
            FileTagSource.Sankaku,
            new Dictionary<string, string>(),
            remove: true,
            CancellationToken.None);

        // assert
        var config = ReadJson("configuration.json");
        config["SankakuLogin"]!.GetValue<string>().Should().Be("");
        config["SankakuPassword"]!.GetValue<string>().Should().Be("");

        var arachne = ReadJson(@"Arachne\appsettings.Production.json");
        arachne["SankakuSettings"]!["Login"]!.GetValue<string>().Should().Be("");
        arachne["SankakuSettings"]!["Password"]!.GetValue<string>().Should().Be("");
    }

    [Fact]
    public async Task AccountVmSupportsUnlockDraftTestAndRestartWarning()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        client.Setup(x => x.TestSourceConnectionAsync(
                1,
                It.Is<TestSourceConnectionRequest>(r => r.Credentials != null && r.Credentials["Login"] == "bob" && !r.Credentials.ContainsKey("ApiKey")),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceConnectionResult("OK", 1, SourceConnectionStatus.Authenticated));

        var store = new FakeStore
        {
            LoadResult = _ => throw new UnauthorizedAccessException(),
            LoadElevatedResult = _ => new Dictionary<string, string?>
            {
                ["DanbooruLogin"] = "alice",
                ["DanbooruUserId"] = "42",
                ["DanbooruApiKey"] = null
            },
            SaveResult = new SourceSaveResult(true, ["ImoutoRebirth.Arachne"])
        };

        var row = new SourceRowVM(new TagSource(1, false, true, "Danbooru"), client.Object);
        using var vm = new SourceAccountVM(row, client.Object, store);

        // act
        await vm.LoadAsync();
        vm.IsProtected.Should().BeTrue();

        await vm.UnlockCommand.ExecuteAsync(null);
        vm.IsProtected.Should().BeFalse();
        vm.Fields.Should().HaveCount(3);

        vm.Fields.Single(x => x.Property == "Login").Value = "bob";
        await vm.TestCommand.ExecuteAsync(null);
        vm.Message.Should().Be("Draft · Authenticated");

        await vm.SaveCommand.ExecuteAsync(null);

        // assert
        vm.MessageKind.Should().Be(SourceIndicator.Warning);
        vm.Message.Should().Contain("ImoutoRebirth.Arachne");
    }

    [Fact]
    public async Task AccountVmTestsYanderePartialDraftThroughLilin()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        client.Setup(x => x.TestSourceConnectionAsync(
                0,
                It.Is<TestSourceConnectionRequest>(r => r.Credentials != null && r.Credentials["Login"] == "bob"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceConnectionResult("OK", 0, SourceConnectionStatus.Authenticated));

        var store = new FakeStore
        {
            LoadResult = _ => new Dictionary<string, string?>
            {
                ["YandereLogin"] = "alice",
                ["YandereApiKey"] = null
            }
        };

        var row = new SourceRowVM(new TagSource(0, false, true, "Yandere"), client.Object);
        using var vm = new SourceAccountVM(row, client.Object, store);

        // act
        await vm.LoadAsync();
        vm.Fields.Single(x => x.Property == "Login").Value = "bob";
        await vm.TestCommand.ExecuteAsync(null);

        // assert
        vm.MessageKind.Should().Be(SourceIndicator.Success);
        vm.Message.Should().Be("Draft · Authenticated");
        client.Verify(
            x => x.TestSourceConnectionAsync(
                0,
                It.Is<TestSourceConnectionRequest>(r => r.Credentials != null && r.Credentials["Login"] == "bob"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task TagSourcesVmLoadsStatusAndConnectionResults()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        client.Setup(x => x.GetTagSourcesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new TagSource(1, false, true, "Danbooru"), new TagSource(8, false, true, "Lamia")]);
        client.Setup(x => x.GetSourceParsingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SourceParsingState(3, true, true, null, null, null, SourceParserStatus.Active, 12, 1)]);
        client.Setup(x => x.TestSourceConnectionsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SourceConnectionResult("OK", 1, SourceConnectionStatus.Authenticated)]);

        var vm = new TagSourcesVM(client.Object, new FakeStore());

        // act
        await vm.RefreshCommand.ExecuteAsync(null);

        // assert
        var danbooru = vm.Rows.Single(x => x.Source.Id == 1);
        var lamia = vm.Rows.Single(x => x.Source.Id == 8);

        danbooru.ConnectionLabel.Should().Be("Authenticated");
        danbooru.ParserLabel.Should().Be("Active");
        danbooru.Pending.Should().Be("12");
        danbooru.Errors.Should().Be("3");
        danbooru.HasErrors.Should().BeTrue();
        danbooru.HistorySummary.Should().Be("Updating…");
        lamia.ConnectionLabel.Should().Be("Local");
    }

    [Fact]
    public void TagSourcesVmOrdersManualBelowBuiltInParsersAndAboveCustomSources()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var vm = new TagSourcesVM(client.Object, new FakeStore())
        {
            Sources =
            [
                new TagSource(9, false, false, "Custom"),
                new TagSource(3, false, true, "Manual"),
                new TagSource(8, false, true, "Lamia"),
                new TagSource(1, false, true, "Danbooru"),
                new TagSource(0, false, true, "Yandere")
            ]
        };

        // assert
        vm.Rows.Select(x => x.Source.Id).Should().Equal([0, 1, 8, 3, 9]);
    }

    [Fact]
    public void SourceRowVmShowsCheckingWhileParserAvailabilityIsPending()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        var row = new SourceRowVM(new TagSource(1, false, true, "Danbooru"), client.Object)
        {
            Parsing = new SourceParsingState(0, false, false, null, null, null, SourceParserStatus.Checking, 0, 1)
        };

        // assert
        row.ParserLabel.Should().Be("Checking…");
        row.ParserHint.Should().Contain("checking");
    }

    [Fact]
    public async Task SourceRowVmShowsUnavailableWhenConnectionCheckFailsOrIsMissing()
    {
        // arrange
        using var http = new HttpClient();
        var client = new Mock<TagSourcesClient>(http);
        client.Setup(x => x.TestSourceConnectionAsync(
                6,
                It.IsAny<TestSourceConnectionRequest>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException());

        var row = new SourceRowVM(new TagSource(6, false, true, "ExHentai"), client.Object);

        // act
        await row.CheckConnectionAsync(CancellationToken.None);

        // assert
        row.ConnectionLabel.Should().Be("Unavailable");

        await row.CheckConnectionAsync(
            CancellationToken.None,
            Task.FromResult<IReadOnlyCollection<SourceConnectionResult>>([]));
        row.ConnectionLabel.Should().Be("Unavailable");
    }

    private void WriteJson(string relativePath, string json)
    {
        var path = Path.Combine(_root.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    private JsonObject ReadJson(string relativePath)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(_root.FullName, relativePath)))!.AsObject();

    private class FakeStore : ISourceConfigurationStore
    {
        public Func<FileTagSource, IReadOnlyDictionary<string, string?>>? LoadResult { get; init; }

        public Func<FileTagSource, IReadOnlyDictionary<string, string?>?>? LoadElevatedResult { get; init; }

        public SourceSaveResult SaveResult { get; init; } = new(true, []);

        public Task<IReadOnlyDictionary<string, string?>> LoadAsync(FileTagSource source, CancellationToken ct)
            => Task.FromResult(LoadResult != null
                ? LoadResult(source)
                : (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>());

        public Task<IReadOnlyDictionary<string, string?>?> LoadElevatedAsync(FileTagSource source, CancellationToken ct)
            => Task.FromResult(LoadElevatedResult?.Invoke(source));

        public Task<SourceSaveResult> SaveAsync(
            FileTagSource source,
            IReadOnlyDictionary<string, string> updates,
            bool remove,
            CancellationToken ct)
            => Task.FromResult(SaveResult);
    }

    private class NoopDisposable : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
