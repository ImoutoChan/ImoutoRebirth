using System.Security.Cryptography;
using System.Text.Json;

namespace ImoutoRebirth.Tori.Services;

public record DotnetRuntime(string Framework, string Component, string Package)
{
    private static readonly HttpClient Client = new();

    public static DotnetRuntime AspNet { get; } = new("Microsoft.AspNetCore.App", "aspnetcore-runtime", "aspnetcore-runtime");

    public static DotnetRuntime Desktop { get; } = new("Microsoft.WindowsDesktop.App", "windowsdesktop", "windowsdesktop-runtime");

    public async Task<VerifiedInstaller> Resolve(Version required)
    {
        var url = $"https://builds.dotnet.microsoft.com/dotnet/release-metadata/{required.Major}.{required.Minor}/releases.json";
        using var metadata = JsonDocument.Parse(await Client.GetByteArrayAsync(url));

        return SelectInstaller(metadata.RootElement, required);
    }

    public VerifiedInstaller SelectInstaller(JsonElement metadata, Version required)
    {
        var version = Version.Parse(metadata.GetProperty("latest-runtime").GetString()!);
        if (version.Major != required.Major || version.Minor != required.Minor || version < required)
            throw new InvalidDataException($"No compatible stable runtime for {Framework} {required}");

        var runtime = metadata.GetProperty("releases").EnumerateArray()
            .Where(x => x.TryGetProperty(Component, out _))
            .Select(x => x.GetProperty(Component))
            .First(x => x.GetProperty("version").GetString() == version.ToString());

        var file = runtime.GetProperty("files").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == $"{Package}-win-x64.exe");

        var url = new Uri(file.GetProperty("url").GetString()!);
        if (url.Scheme != Uri.UriSchemeHttps || url.Host != "builds.dotnet.microsoft.com"
            || url.Segments.Last() != $"{Package}-{version}-win-x64.exe")
        {
            throw new InvalidDataException($"Unexpected installer location for {Framework}");
        }

        return new VerifiedInstaller(url, HashAlgorithmName.SHA512, file.GetProperty("hash").GetString()!);
    }
}
