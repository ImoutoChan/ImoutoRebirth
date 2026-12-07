using ImoutoRebirth.Common;
using Semver;

namespace ImoutoRebirth.Navigator.Slices.Updates.Models;

public class ReleaseInfo
{
    public required string TagName { get; init; }

    public required SemVersion Version { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }

    public required string InstallerUrl { get; init; }

    public string? InstallerSignatureUrl { get; init; }

    public required bool IsPrerelease { get; init; }

    public string InstallerName => $"ImoutoRebirth-{Version}.exe";

    public string VersionDisplay => Version.ToString();

    public static ReleaseInfo? FromGitHubRelease(GitHubRelease release)
    {
        var version = release.TagName.StartsWithIgnoreCase("v") ? release.TagName[1..] : release.TagName;
        if (!SemVersion.TryParse(version, SemVersionStyles.Strict, out var semver))
            return null;

        var installerName = $"ImoutoRebirth-{semver}.exe";
        var installerAsset = release.Assets.FirstOrDefault(a => a.Name == installerName);

        if (installerAsset is null)
            return null;

        var signatureAsset = release.Assets.FirstOrDefault(a => a.Name == installerName + ".minisig");

        return new ReleaseInfo
        {
            TagName = release.TagName,
            Version = semver,
            PublishedAt = release.PublishedAt,
            InstallerUrl = installerAsset.BrowserDownloadUrl,
            InstallerSignatureUrl = signatureAsset?.BrowserDownloadUrl,
            IsPrerelease = release.Prerelease
        };
    }

    public bool IsNewerThan(SemVersion currentVersion) => Version > currentVersion;
}
