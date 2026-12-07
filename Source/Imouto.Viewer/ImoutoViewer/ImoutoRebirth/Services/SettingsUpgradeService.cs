using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using ImoutoViewer.Properties;

namespace ImoutoViewer.ImoutoRebirth.Services;

internal static class SettingsUpgradeService
{
    public static void UpgradeSettingsIfRequired()
    {
        try
        {
            var settings = Settings.Default;
            var settingsChanged = settings.IsUpgradeRequired;
            if (settingsChanged)
            {
                var config = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal);
                var currentFile = new FileInfo(config.FilePath);

                if (!currentFile.Exists)
                {
                    settings.Upgrade();

                    if (!File.Exists(currentFile.FullName))
                        UpgradeFromPreviousProfile(settings, currentFile);
                }

                settings.IsUpgradeRequired = false;
            }

            if (!settings.IsSlideshowDelayMigrated)
            {
                MigrateSlideshowDelay(settings);
                settingsChanged = true;
            }

            if (settingsChanged)
                settings.Save();
        }
        catch (Exception ex)
        {
            Trace.TraceError("Failed to upgrade viewer settings: {0}", ex);
        }
    }

    private static void MigrateSlideshowDelay(Settings settings)
    {
        if (settings.SlideshowDelay == 3)
            settings.SlideshowDelay = 3000;

        settings.IsSlideshowDelayMigrated = true;
    }

    private static void UpgradeFromPreviousProfile(Settings settings, FileInfo currentFile)
    {
        var versionDirectory = currentFile.Directory;
        var profileDirectory = versionDirectory?.Parent;
        var companyDirectory = profileDirectory?.Parent;

        if (profileDirectory is null
            || companyDirectory is not { Exists: true }
            || !Version.TryParse(versionDirectory?.Name, out var currentVersion))
            return;

        var previousFiles = companyDirectory.EnumerateDirectories("ImoutoViewer_Url_*")
            .Concat(companyDirectory.EnumerateDirectories("ImoutoViewer_Path_*"))
            .Where(profile => !StringComparer.OrdinalIgnoreCase.Equals(profile.FullName, profileDirectory.FullName))
            .SelectMany(profile => profile.EnumerateDirectories())
            .Select(directory => new
            {
                Version = Version.TryParse(directory.Name, out var version) ? version : null,
                File = new FileInfo(Path.Combine(directory.FullName, currentFile.Name))
            })
            .Where(candidate => candidate.Version is not null && candidate.Version <= currentVersion && candidate.File.Exists)
            .OrderByDescending(candidate => candidate.Version)
            .ThenByDescending(candidate => candidate.File.LastWriteTimeUtc)
            .Select(candidate => candidate.File);

        foreach (var file in previousFiles)
        {
            if (TryImportSettings(settings, file))
                return;
        }
    }

    private static bool TryImportSettings(Settings settings, FileInfo file)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(file.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            Trace.TraceWarning("Failed to read previous viewer settings from {0}: {1}", file.FullName, ex.Message);
            return false;
        }

        var section = document.Root?.Element("userSettings")?.Element(typeof(Settings).FullName!);
        if (section is null)
            return false;

        var imported = false;
        foreach (var element in section.Elements("setting"))
        {
            var name = (string?)element.Attribute("name");
            var serializedValue = (string?)element.Element("value");

            if (name is null || name == nameof(Settings.IsUpgradeRequired) || serializedValue is null)
                continue;

            var property = settings.Properties[name];
            if (property is null || property.SerializeAs != SettingsSerializeAs.String || (string?)element.Attribute("serializeAs") != "String")
                continue;

            var value = new SettingsPropertyValue(property) { SerializedValue = serializedValue };
            settings[name] = value.PropertyValue;
            imported = true;
        }

        return imported;
    }
}
