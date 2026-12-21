using System.Diagnostics.CodeAnalysis;
using ImoutoRebirth.Common;
using ImoutoRebirth.Tori.Configuration;
using ImoutoRebirth.Tori.Services;

namespace ImoutoRebirth.Tori.Tests;

public class InstallationDetectionTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingConfigurationRequiresFreshInstallation(bool createRegisteredDirectory)
    {
        var installLocation = _root.CombineToDirectory("previous-installation");
        if (createRegisteredDirectory)
            installLocation.Create();

        var registry = new RegisteredInstallation(installLocation);

        var result = registry.GetInstallationForUpdate(out var isRegistered);

        Assert.Null(result);
        Assert.True(isRegistered);
    }

    [Fact]
    public void ExistingConfigurationUsesRegisteredLocation()
    {
        File.WriteAllText(_root.CombineToFilePath(ConfigurationService.ConfigurationFilename), "{}");
        var registry = new RegisteredInstallation(_root);

        var result = registry.GetInstallationForUpdate(out var isRegistered);

        Assert.Equal(_root.FullName, result?.FullName);
        Assert.True(isRegistered);
    }

    [Fact]
    public void MissingRegistrationRequiresFreshInstallation()
    {
        var registry = new RegisteredInstallation(null);

        var result = registry.GetInstallationForUpdate(out var isRegistered);

        Assert.Null(result);
        Assert.False(isRegistered);
    }

    public void Dispose() => _root.Delete(recursive: true);

    private class RegisteredInstallation : IRegistryService
    {
        private readonly DirectoryInfo? _installLocation;

        public RegisteredInstallation(DirectoryInfo? installLocation) => _installLocation = installLocation;

        public bool IsInstalled([NotNullWhen(true)] out DirectoryInfo? installLocation)
        {
            installLocation = _installLocation;
            return installLocation != null;
        }

        public void SetInstalled(DirectoryInfo installLocation) => throw new NotSupportedException();

        public void RemoveInstallation(DirectoryInfo location) => throw new NotSupportedException();
    }
}
