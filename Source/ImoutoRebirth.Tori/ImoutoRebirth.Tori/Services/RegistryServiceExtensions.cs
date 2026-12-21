using ImoutoRebirth.Common;
using ImoutoRebirth.Tori.Configuration;

namespace ImoutoRebirth.Tori.Services;

public static class RegistryServiceExtensions
{
    public static DirectoryInfo? GetInstallationForUpdate(this IRegistryService registryService, out bool isRegistered)
    {
        isRegistered = registryService.IsInstalled(out var installLocation);
        if (installLocation == null)
            return null;

        var configurationPath = installLocation.CombineToFilePath(ConfigurationService.ConfigurationFilename);

        try
        {
            var attributes = File.GetAttributes(configurationPath);
            return attributes.HasFlag(FileAttributes.Directory) ? null : installLocation;
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
