using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using ImoutoRebirth.Tori.Services;

namespace ImoutoRebirth.Tori.Tests;

public class DotnetRuntimeTests
{
    [Theory]
    [InlineData("aspnetcore-runtime", "aspnetcore-runtime")]
    [InlineData("windowsdesktop", "windowsdesktop-runtime")]
    public async Task SelectInstaller_ShouldUseStableWindowsX64PatchAndVerifyItsHash(string component, string package)
    {
        // arrange
        var runtime = component == "windowsdesktop" ? DotnetRuntime.Desktop : DotnetRuntime.AspNet;
        var bytes = "test installer"u8.ToArray();
        var checksum = Convert.ToHexStringLower(SHA512.HashData(bytes));
        var metadata = Metadata(component, package, checksum);

        // act
        var installer = runtime.SelectInstaller(metadata, new Version(11, 0, 0));

        // assert
        installer.Url.Segments.Last().Should().Be($"{package}-11.0.2-win-x64.exe");
        installer.Algorithm.Should().Be(HashAlgorithmName.SHA512);

        using var file = new MemoryStream(bytes);
        await installer.Verify(file);

        using var corrupt = new MemoryStream("modified"u8.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => installer.Verify(corrupt));
    }

    [Theory]
    [InlineData("11.0.3")]
    [InlineData("10.0.0")]
    [InlineData("11.1.0")]
    public void SelectInstaller_ShouldRejectIncompatibleReleases(string minimum)
    {
        // arrange
        var metadata = Metadata("windowsdesktop", "windowsdesktop-runtime", "unused");

        // assert
        Assert.Throws<InvalidDataException>(() => DotnetRuntime.Desktop.SelectInstaller(metadata, Version.Parse(minimum)));
    }

    [Theory]
    [InlineData("http://builds.dotnet.microsoft.com")]
    [InlineData("https://builds.dotnet.microsoft.com.example.org")]
    public void SelectInstaller_ShouldRejectUntrustedUrls(string origin)
    {
        // arrange
        var metadata = Metadata("windowsdesktop", "windowsdesktop-runtime", "unused", origin);

        // assert
        Assert.Throws<InvalidDataException>(() => DotnetRuntime.Desktop.SelectInstaller(metadata, new Version(11, 0, 0)));
    }

    private static JsonElement Metadata(
        string component,
        string package,
        string checksum,
        string origin = "https://builds.dotnet.microsoft.com")
        => JsonSerializer.SerializeToElement(new Dictionary<string, object>
        {
            ["latest-runtime"] = "11.0.2",
            ["releases"] = new[]
            {
                new Dictionary<string, object>
                {
                    [component] = new
                    {
                        version = "11.0.2",
                        files = new[]
                        {
                            new { name = $"{package}-win-arm64.exe", url = "", hash = "" },
                            new
                            {
                                name = $"{package}-win-x64.exe",
                                url = $"{origin}/dotnet/{package}-11.0.2-win-x64.exe",
                                hash = checksum
                            }
                        }
                    }
                }
            }
        });
}
