using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using ImoutoRebirth.Navigator.Slices.Updates.Models;
using Semver;

namespace ImoutoRebirth.Navigator.Slices.Updates.Services;

internal class UpdateService : IUpdateService
{
    private const string GitHubApiBaseUrl = "https://api.github.com/repos/ImoutoChan/ImoutoRebirth/releases";

    private readonly HttpClient _httpClient;

    public UpdateService(HttpClient httpClient) => _httpClient = httpClient;

    public async Task<ReleaseInfo?> GetLatestStableAsync(CancellationToken ct = default)
    {
        var release = await _httpClient.GetFromJsonAsync<GitHubRelease>(
            $"{GitHubApiBaseUrl}/latest",
            ct);

        return release is null ? null : ReleaseInfo.FromGitHubRelease(release);
    }

    public async Task<ReleaseInfo?> GetLatestAlphaAsync(CancellationToken ct = default)
    {
        var releases = await _httpClient.GetFromJsonAsync<GitHubRelease[]>(
            GitHubApiBaseUrl,
            ct);

        if (releases is null)
            return null;

        var latestPrerelease = releases
            .OrderByDescending(r => r.PublishedAt)
            .FirstOrDefault();

        return latestPrerelease is null ? null : ReleaseInfo.FromGitHubRelease(latestPrerelease);
    }

    public async Task<string> DownloadInstallerAsync(
        ReleaseInfo release,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var signatureUrl = release.InstallerSignatureUrl
                           ?? throw new InvalidDataException("This release has no installer signature.");
        var signature = await DownloadSignatureAsync(signatureUrl, ct);
        var publicKey = ReadReleasePublicKey();

        var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "ImoutoRebirth Update"));
        if (directory.Exists)
            directory.Delete(recursive: true);

        directory.Create();
        var destinationPath = Path.Combine(directory.FullName, release.InstallerName);
        var downloadPath = destinationPath + ".download";
        var installer = File.Open(
            downloadPath,
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous
            });
        try
        {
            await using (installer)
            {
                await DownloadFileAsync(
                    release.InstallerUrl,
                    installer,
                    progress,
                    ct);

                installer.Position = 0;
                if (!await MinisignSignature.VerifyAsync(
                        installer,
                        signature,
                        publicKey,
                        release.InstallerName,
                        ct))
                {
                    throw new InvalidDataException("The installer signature could not be verified.");
                }
            }

            File.Move(downloadPath, destinationPath);
            return destinationPath;
        }
        finally
        {
            File.Delete(downloadPath);
        }
    }

    private async Task<string> DownloadSignatureAsync(string url, CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("This release has no installer signature.");

        response.EnsureSuccessStatusCode();
        await using var content = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[2048];
        var length = await content.ReadAtLeastAsync(
            buffer,
            buffer.Length,
            throwOnEndOfStream: false,
            ct);

        if (length == buffer.Length)
            throw new InvalidDataException("The installer signature is too large.");

        return Encoding.UTF8.GetString(buffer, 0, length);
    }

    private async Task DownloadFileAsync(
        string url,
        Stream destination,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            ct);

        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? -1;
        var downloadedBytes = 0L;
        await using var contentStream = await response.Content.ReadAsStreamAsync(ct);

        var buffer = new byte[81920];
        int bytesRead;

        while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
            downloadedBytes += bytesRead;

            if (totalBytes > 0 && progress is not null)
            {
                var percentage = (double)downloadedBytes / totalBytes * 100;
                progress.Report(percentage);
            }
        }
    }

    public SemVersion GetCurrentVersion()
    {
        var semVer = Assembly
            .GetEntryAssembly()
            ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (semVer is not null && SemVersion.TryParse(semVer, SemVersionStyles.Any, out var version))
            return version;

        var assemblyVersion = Assembly
            .GetEntryAssembly()
            ?.GetName().Version;

        if (assemblyVersion is not null)
        {
            return new SemVersion(
                assemblyVersion.Major,
                assemblyVersion.Minor,
                assemblyVersion.Build);
        }

        return new SemVersion(0, 0, 0);
    }

    private static string ReadReleasePublicKey()
    {
        using var stream = typeof(UpdateService).Assembly.GetManifestResourceStream("ImoutoRebirth.ReleasePublicKey")
                           ?? throw new InvalidOperationException("The release public key is missing.");
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        return reader.ReadLine() ?? throw new InvalidOperationException("The release public key is empty.");
    }
}
