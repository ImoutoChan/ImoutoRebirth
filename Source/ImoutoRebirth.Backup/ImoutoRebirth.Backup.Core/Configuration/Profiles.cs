using System.ComponentModel;
using System.Configuration;
using System.Text.Json;
using System.Xml.Linq;

namespace ImoutoRebirth.Backup.Core.Configuration;

public static class Profiles
{
    public static string Sanitize(string json)
    {
        var data = JsonSerializer.Deserialize<Dictionary<string, string?>>(json)
                   ?? throw new InvalidDataException("Missing service configuration.");
        foreach (var key in data.Keys.ToArray())
        {
            if (key.EndsWith("ConnectionString", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var source = new Npgsql.NpgsqlConnectionStringBuilder(data[key] ?? "");
                    data[key] = new Npgsql.NpgsqlConnectionStringBuilder
                    {
                        Host = source.Host,
                        Port = source.Port,
                        Database = source.Database
                    }.ConnectionString;
                }
                catch (ArgumentException)
                {
                    data[key] = "";
                }

                continue;
            }

            if (key == "OpenSearchUri" && Uri.TryCreate(data[key], UriKind.Absolute, out var endpoint)
                && endpoint.Scheme is "http" or "https")
            {
                data[key] = new UriBuilder(endpoint.Scheme, endpoint.Host, endpoint.Port).Uri.AbsoluteUri;
                continue;
            }

            if (key is not ("RoomPort" or "LilinPort" or "KekkaiPort" or "HarpySavePath"
                or "HarpyFavoritesSaveJobRepeatEveryMinutes" or "MeidoMetadataActualizerRepeatEveryMinutes"
                or "MeidoFaultToleranceRepeatEveryMinutes" or "MeidoFaultToleranceIsEnabled"
                or "InstallLocation" or "FFmpegPath" or "JaegerPort" or "JaegerHost"))
                data[key] = "";
        }

        return JsonSerializer.Serialize(data, Storage.Json);
    }

    public static void ImportStaged()
    {
        var restore = Path.Combine(Storage.State, "Restore");
        foreach (var name in new[] { "Navigator.json", "Viewer.json", "initial.key" })
        {
            var source = Path.Combine(Storage.Config, name);
            if (!File.Exists(source))
                continue;

            Directory.CreateDirectory(restore);
            if (name == "initial.key")
            {
                Storage.Save(Storage.PasswordPath, Storage.Protect(Storage.Reveal(Storage.Read<string>(source), true)));
            }
            else
            {
                File.Copy(source, Path.Combine(restore, name), true);
            }

            File.Delete(source);
        }
    }

    public static Dictionary<string, SettingValue> Export(string app)
    {
        var pending = Path.Combine(Storage.State, "Restore", app + ".json");
        if (File.Exists(pending))
            return Storage.Read<Dictionary<string, SettingValue>>(pending);

        using var resource = typeof(Profiles).Assembly.GetManifestResourceStream(app + ".settings")!;
        var document = XDocument.Load(resource);
        var result = document.Descendants().Where(x => x.Name.LocalName == "Setting")
            .ToDictionary(x => (string)x.Attribute("Name")!, x => new SettingValue((string)x.Attribute("Type")!, x.Value));
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var name = app == "Viewer" ? "ImoutoViewer" : "ImoutoRebirth.Navigator";
        var pointer = Path.Combine(Storage.State, app + ".profile");
        var path = File.Exists(pointer) ? File.ReadAllText(pointer) : null;

        if (!File.Exists(path))
        {
            path = Directory.EnumerateDirectories(root, "Imouto*")
                .SelectMany(x => Directory.EnumerateDirectories(x, name + "*_Url_*")
                    .Concat(Directory.EnumerateDirectories(x, name + "*_Path_*")))
                .SelectMany(Directory.EnumerateDirectories)
                .Select(x => Path.Combine(x, "user.config")).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }

        if (path == null)
            return result;

        foreach (var setting in XDocument.Load(path).Descendants("setting"))
        {
            var key = (string)setting.Attribute("name")!;
            if (result.TryGetValue(key, out var original) && setting.Element("value") is { } value)
                result[key] = original with { Value = value.Value };
        }

        return result;
    }

    public static void Initialize(string app, ApplicationSettingsBase settings)
    {
        try
        {
            InitializeProfile(app, settings);
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.TraceError("Backup profile import failed: {0}", e.Message);
        }
    }

    private static void InitializeProfile(string app, ApplicationSettingsBase settings)
    {
        ImportStaged();
        Directory.CreateDirectory(Storage.State);

        var config = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal);
        File.WriteAllText(Path.Combine(Storage.State, app + ".profile"), config.FilePath);

        var path = Path.Combine(Storage.State, "Restore", app + ".json");

        if (!File.Exists(path))
            return;

        var values = Storage.Read<Dictionary<string, SettingValue>>(path);
        foreach (SettingsProperty property in settings.Properties)
        {
            if (property.IsReadOnly || property.Name is "IsUpgradeRequired" or "IsSlideshowDelayMigrated"
                || !values.TryGetValue(property.Name, out var value))
                continue;

            var converter = TypeDescriptor.GetConverter(property.PropertyType);
            settings[property.Name] = converter.ConvertFromInvariantString(value.Value);
        }

        settings.Save();
        File.Delete(path);
    }
}

public record SettingValue(string Type, string Value);
