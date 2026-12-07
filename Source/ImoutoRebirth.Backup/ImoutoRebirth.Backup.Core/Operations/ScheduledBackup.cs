using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Xml.Linq;
using ImoutoRebirth.Backup.Core.Configuration;

namespace ImoutoRebirth.Backup.Core.Operations;

[SupportedOSPlatform("windows")]
public static class ScheduledBackup
{
    private const string TaskName = "Automatic Backup";

    private static dynamic Service()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        return service;
    }

    public static string Executable(string config) =>
        Path.GetFullPath(Path.Combine(config, "..", "ImoutoRebirth.Backup.exe"));

    public static string Arguments(string config, string kind) =>
        $"create --settings \"{Path.Combine(config, "backup.settings.json")}\" " +
        $"--connections \"{Path.Combine(config, "backup.connections.json")}\" --kind {kind}";

    public static void Register(string config, BackupSettings settings, string sid)
    {
        settings.Validate();
        var service = Service();
        dynamic folder;
        var acl = $"D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;{sid})";
        try
        {
            folder = service.GetFolder(@"\ImoutoRebirth");
        }
        catch (COMException)
        {
            folder = service.GetFolder(@"\").CreateFolder("ImoutoRebirth", acl);
        }
        catch (IOException)
        {
            folder = service.GetFolder(@"\").CreateFolder("ImoutoRebirth", acl);
        }

        dynamic definition = CreateDefinition(config, settings, sid);
        folder.RegisterTaskDefinition(TaskName, definition, 6, sid, null, 3, acl);
    }

    public static object CreateDefinition(string config, BackupSettings settings, string sid)
    {
        var definition = Service().NewTask(0);

        definition.Principal.UserId = sid;
        definition.Principal.LogonType = 3;
        definition.Principal.RunLevel = 0;

        definition.Settings.Enabled = settings.Enabled;
        definition.Settings.StartWhenAvailable = true;
        definition.Settings.MultipleInstances = 2;

        definition.Settings.DisallowStartIfOnBatteries = false;
        definition.Settings.StopIfGoingOnBatteries = false;
        definition.Settings.WakeToRun = false;

        definition.Settings.RestartInterval = "PT15M";
        definition.Settings.RestartCount = 3;

        var schedule = settings.Schedule;
        var trigger = definition.Triggers.Create(schedule.Frequency switch { "Weekly" => 3, "Hourly" => 1, _ => 2 });
        trigger.StartBoundary = schedule.Next(DateTime.Now).ToString("yyyy-MM-dd'T'HH:mm:ss");
        if (schedule.Frequency == "Weekly")
        {
            trigger.DaysOfWeek = (short)schedule.Days!.Distinct().Sum(d => 1 << (int)d);
            trigger.WeeksInterval = (short)1;
        }
        else if (schedule.Frequency == "Hourly")
        {
            trigger.Repetition.Interval = $"PT{schedule.Hours}H";
        }

        var action = definition.Actions.Create(0);
        action.Path = Executable(config);
        action.Arguments = Arguments(config, "automatic");

        definition.RegistrationInfo.Description = Description(settings);

        return definition;
    }

    public static bool Exists()
    {
        try
        {
            Service().GetFolder(@"\ImoutoRebirth").GetTask(TaskName);
            return true;
        }
        catch (Exception error) when (error.HResult is unchecked((int)0x80070002) or unchecked((int)0x80070003))
        {
            return false;
        }
    }

    public static void Remove(string config)
    {
        var folder = Service().GetFolder(@"\ImoutoRebirth");
        if (folder.GetTask(TaskName).Definition.Actions.Item(1).Path == Executable(config))
            folder.DeleteTask(TaskName, 0);
    }

    public static void Run() => Service().GetFolder(@"\ImoutoRebirth").GetTask(TaskName).Run(null);

    private static string Description(BackupSettings settings) =>
        "ImoutoRebirth automatic backup " + System.Text.Json.JsonSerializer.Serialize(settings.Schedule);

    public static bool Matches(BackupSettings settings)
    {
        try
        {
            var task = Service().GetFolder(@"\ImoutoRebirth").GetTask(TaskName);
            var actual = XDocument.Parse((string)task.Xml);

            dynamic expected = CreateDefinition(Storage.Config, settings, (string)task.Definition.Principal.UserId);
            var reference = XDocument.Parse((string)expected.XmlText);
            return task.Enabled == settings.Enabled
                   && task.Definition.Settings.StartWhenAvailable
                   && task.Definition.RegistrationInfo.Description == Description(settings)
                   && task.Definition.Actions.Item(1).Path == Executable(Storage.Config)
                   && task.Definition.Actions.Item(1).Arguments == Arguments(Storage.Config, "automatic")
                   && TriggersMatch(actual, reference);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool TriggersMatch(XDocument actual, XDocument expected)
        => XNode.DeepEquals(NormalizeTriggers(actual), NormalizeTriggers(expected));

    private static XElement NormalizeTriggers(XDocument task)
    {
        var triggers = new XElement(task.Descendants().Single(x => x.Name.LocalName == "Triggers"));

        foreach (var trigger in triggers.Elements())
        {
            var ns = trigger.Name.Namespace;
            if ((bool?)trigger.Element(ns + "Enabled") == true)
                trigger.Element(ns + "Enabled")!.Remove();

            var repetition = trigger.Element(ns + "Repetition");
            if ((bool?)repetition?.Element(ns + "StopAtDurationEnd") == false)
                repetition.Element(ns + "StopAtDurationEnd")!.Remove();

            if (trigger.Element(ns + "StartBoundary") is not { } boundary)
                continue;

            var start = (DateTime)boundary;
            var period = (TimeSpan?)repetition?.Element(ns + "Interval") ?? TimeSpan.FromDays(1);
            boundary.SetValue(start.Ticks % period.Ticks);
        }

        foreach (var parent in triggers.DescendantsAndSelf().Where(x => x.HasElements).Reverse().ToArray())
            parent.ReplaceNodes(parent.Elements().OrderBy(x => x.Name.LocalName, StringComparer.Ordinal).ToArray());

        return triggers;
    }

    public static void Authorize(bool include)
    {
        var access = Storage.Read<Connections>(Storage.ConnectionsPath);
        var root = Path.GetFullPath(Path.Combine(Storage.Config, "..", ".."));
        var json = File.ReadAllText(Path.Combine(root, "configuration.json"));
        Storage.Save(
            Storage.ConnectionsPath,
            access with
            {
                CredentialsAvailable = include,
                Configuration = Storage.Protect(include ? json : Profiles.Sanitize(json), true)
            });
    }
}
