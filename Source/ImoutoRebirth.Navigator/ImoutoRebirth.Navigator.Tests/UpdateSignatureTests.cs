using System.IO;
using System.Net.Http;
using System.Text;
using ImoutoRebirth.Navigator.Slices.Updates.Models;
using ImoutoRebirth.Navigator.Slices.Updates.Services;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class UpdateSignatureTests
{
    private const string PublicKey = "RWTaS4MOXK0RkpgECx7UCUe9ZBmXA2DqP/A8Akeng8ArsPsZ/bVrD5xm";
    private const string FileName = "ImoutoRebirth-1.2.3.exe";
    private const string FileContents = "ImoutoRebirth signature fixture\n";
    private const string Signature = """
        untrusted comment: signature from minisign secret key
        RUTaS4MOXK0Rkh2+P5XP7ZDBYemxme5zs51y2YLu6M4kDXHRHZycxRNfSGEGSDISomCKNWa+JlhbS5oLGeLqyP1oOpiEeolPyQA=
        trusted comment: ImoutoRebirth-1.2.3.exe
        OwCWE+cKO5yLWMPwISCZbpnlQie9esUgcyzVVQ0U9Rtq6HmI5bcgNvpV8SlFS4pwp37y+W1NIS4Wp3HBMfTOBw==
        """;

    [Theory]
    [InlineData(FileContents, FileName, true)]
    [InlineData("Altered contents", FileName, false)]
    [InlineData(FileContents, "ImoutoRebirth-1.2.4.exe", false)]
    public async Task VerifiesThePackageAndItsReleaseVersion(string contents, string name, bool expected)
    {
        // arrange
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(contents));

        // act
        var result = await MinisignSignature.VerifyAsync(
            file,
            Signature,
            PublicKey,
            name,
            CancellationToken.None);

        // assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task RejectsASignedInstallerRelabeledAsAnotherVersion()
    {
        // arrange
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(FileContents));
        const string otherFileName = "ImoutoRebirth-1.2.4.exe";
        var alteredSignature = Signature.Replace(FileName, otherFileName, StringComparison.Ordinal);

        // act
        var result = await MinisignSignature.VerifyAsync(
            file,
            alteredSignature,
            PublicKey,
            otherFileName,
            CancellationToken.None);

        // assert
        Assert.False(result);
    }

    [Fact]
    public async Task RejectsAnInstallerWithoutItsMatchingSignatureBeforeDownloading()
    {
        // arrange
        using var http = new HttpClient();
        var service = new UpdateService(http);
        var release = new GitHubRelease
        {
            TagName = "v1.2.3",
            Assets =
            [
                new GitHubAsset { Name = FileName, BrowserDownloadUrl = "/installer" },
                new GitHubAsset { Name = "ImoutoRebirth-1.2.4.exe.minisig", BrowserDownloadUrl = "/signature" }
            ]
        };
        var update = ReleaseInfo.FromGitHubRelease(release);

        // assert
        Assert.NotNull(update);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadInstallerAsync(update));
    }
}
