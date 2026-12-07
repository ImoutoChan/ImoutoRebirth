using System.Diagnostics;
using System.Security.Cryptography;

namespace ImoutoRebirth.Tori.Services;

public record VerifiedInstaller(Uri Url, HashAlgorithmName Algorithm, string Checksum)
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(15) };

    public async Task<int> Run(IReadOnlyCollection<string> arguments)
    {
        var directory = Directory.CreateTempSubdirectory("ImoutoInstaller-");
        var installer = Path.Combine(directory.FullName, Url.Segments.Last());

        try
        {
            await Download(installer);

            await using var file = File.OpenRead(installer);
            await Verify(file);

            var startInfo = new ProcessStartInfo
            {
                FileName = installer,
                WorkingDirectory = directory.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                Environment = { ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1" }
            };

            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Cannot start installer");
            await process.WaitForExitAsync();

            return process.ExitCode;
        }
        finally
        {
            File.Delete(installer);
            directory.Delete();
        }
    }

    public async Task Verify(Stream file)
    {
        var hash = await CryptographicOperations.HashDataAsync(Algorithm, file);
        if (!Convert.ToHexString(hash).Equals(Checksum, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Installer checksum mismatch for {Url.Segments.Last()}");
    }

    private async Task Download(string installer)
    {
        await using var output = new FileStream(installer, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        await response.Content.CopyToAsync(output, timeout.Token);
    }
}
