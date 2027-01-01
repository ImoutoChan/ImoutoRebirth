using AwesomeAssertions;
using ImoutoRebirth.Common.Tests;
using ImoutoRebirth.Tori.Services;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace ImoutoRebirth.Tori.Tests;

public class DependencyManagerTests
{
    private readonly ITestOutputHelper _output;

    public DependencyManagerTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task PostgresInstaller_WhenDownloadIsCorrupt_ShouldRejectBeforeExecution()
    {
        // arrange
        using var file = new MemoryStream("Invalid installer"u8.ToArray());

        // assert
        await Assert.ThrowsAsync<InvalidDataException>(() => PostgresInstaller.Verify(file));
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Postgres")]
    public async Task DependencyManager_WhenCalledOnLocal_ShouldReturnVersions()
    {
        // arrange
        var manager = new DependencyManager(
            TestOutputLogger.GetLogger<DependencyManager>(_output),
            Options.Create(
                new DependencyManagerOptions
                {
                    ProcessConsoleOutput = s => _output.WriteLine(s)
                }));

        // act
        var postgresServices = manager.GetPostgresWindowsServices();
        var isPostgresPortInUse = manager.IsPostgresPortInUse();
        var isPostgresInstalled = manager.IsPostgresInstalled();

        var isDotnetAspNetRuntimeInstalled = await manager.IsDotnetAspNetRuntimeInstalled("11.0.0");
        var isDotnetDesktopRuntimeInstalled = await manager.IsDotnetDesktopRuntimeInstalled("11.0.0");
        var dotnetRuntimes = await manager.GetDotnetRuntimes();

        // assert
        postgresServices.Should().NotBeEmpty();
        isPostgresPortInUse.Should().BeTrue();
        isPostgresInstalled.Should().BeTrue();
        isDotnetAspNetRuntimeInstalled.Should().BeTrue();
        isDotnetDesktopRuntimeInstalled.Should().BeTrue();
        dotnetRuntimes.Should().NotBeEmpty();
    }

    [Fact]
    [Trait("ExternalResourceRequired", "True")]
    [Trait("ExternalResource", "Postgres")]
    public async Task DependencyManager_WhenCalledOnLocal_ShouldInstallPostgres()
    {
        // arrange
        var manager = new DependencyManager(
            TestOutputLogger.GetLogger<DependencyManager>(_output),
            Options.Create(
                new DependencyManagerOptions
                {
                    ProcessConsoleOutput = s => _output.WriteLine(s),
                    IsDryRun = true
                }));

        // act
        await manager.InstallPostgres();
        await manager.InstallDotnetAspNetRuntime("9.0.6");
        await manager.InstallDotnetDesktopRuntime("9.0.6");
    }
}
