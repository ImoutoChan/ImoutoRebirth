using System.Text.Json;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Backup;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string Option(string key, string fallback)
        {
            var index = Array.IndexOf(args, "--" + key);
            return index < 0 ? fallback : args[index + 1];
        }

        var started = DateTimeOffset.UtcNow;
        var status = new RunStatus(Environment.ProcessId, started, "Starting", 0);

        var notifications = new Notifications();
        var create = args.FirstOrDefault() == "create";
        FileStream? operation = null;

        try
        {
            if (args.FirstOrDefault() == "authorize")
            {
                ScheduledBackup.Authorize(args.Contains("--include"));
                return 0;
            }

            if (args.FirstOrDefault() == "verify")
            {
                var archive = Option("archive", "");
                var password = BackupArchive.Inspect(archive).Encrypted ? ReadPassword() : null;

                return Output(BackupArchive.Verify(archive, password), 0);
            }

            using var installLock = Storage.AcquireInstallationLock();
            operation = Storage.Lock();

            Profiles.ImportStaged();

            var settings = Storage.Read<BackupSettings>(Option("settings", Storage.SettingsPath));
            var connectionPath = Option("connections", Storage.ConnectionsPath);
            var connections = Storage.Read<Connections>(connectionPath);
            settings.Validate();

            if (args.FirstOrDefault() == "cleanup")
                return Output(History.Cleanup(settings, connections.InstallationId, args.Contains("--dry-run")), 0);

            if (!create)
                throw new ArgumentException("Expected create, cleanup or verify.");

            var manual = Option("kind", "automatic").Equals("manual", StringComparison.OrdinalIgnoreCase);
            if (!settings.Enabled && !manual)
                return 0;

            notifications = settings.Notifications;

            using var cancellation = new CancellationTokenSource();
            var cancel = Path.Combine(Storage.State, $"cancel-{Environment.ProcessId}");
            File.Delete(cancel);

            string? target = null;
            using var timer = new System.Threading.Timer(ReportProgress, null, 0, 750);

            void ReportProgress(object? state)
            {
                try
                {
                    if (File.Exists(cancel))
                        cancellation.Cancel();

                    var path = target;
                    var bytes = Directory.Exists(path)
                        ? new DirectoryInfo(path).EnumerateFiles().Sum(x => x.Length)
                        : File.Exists(path) ? new FileInfo(path).Length : 0;
                    Storage.Save(Storage.ProgressPath, status with { Bytes = bytes });
                }
                catch (IOException)
                {
                    return;
                }
            }

            var pending = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(connectionPath))!, "initial.pending");
            var first = !manual && File.Exists(pending) && Storage.Read<Guid>(pending) == connections.InstallationId;
            if (first)
            {
                foreach (var name in BackupArchive.Databases)
                {
                    status = status with { Stage = $"Waiting for {name} initialization" };
                    await Postgres.WaitForInitialization(Storage.Reveal(connections.Databases[name], true), cancellation.Token);
                }
            }

            var result = await BackupJob.Create(
                settings,
                connections,
                manual,
                (stage, path) =>
                {
                    target = path;
                    status = status with { Stage = stage };
                },
                cancellation.Token);
            await timer.DisposeAsync();

            if (first)
                File.Delete(pending);

            File.Delete(cancel);
            status = status with { Stage = "Backup complete", Bytes = new FileInfo(result).Length };
            Finish(status, notifications.OnSuccess);
            return Output(new { Archive = result }, 0);
        }
        catch (Exception e)
        {
            status = status with { Error = e.Message };
            if (create && operation != null)
                Finish(status, notifications.OnFailure);

            return Output(status, 1);
        }
        finally
        {
            if (create && operation != null)
                File.Delete(Storage.ProgressPath);

            operation?.Dispose();
        }
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
        {
            using var input = new StreamReader(Console.OpenStandardInput());
            if (input.ReadLine() is { } password)
                return password;
        }

        return Storage.Password();
    }

    private static int Output(object result, int code)
    {
        Console.WriteLine(JsonSerializer.Serialize(result, Storage.Json));
        return code;
    }

    private static void Finish(RunStatus result, bool notify)
    {
        Storage.Save(Storage.ResultPath, result);
        var logs = Directory.CreateDirectory(Path.Combine(Storage.State, "logs"));
        File.AppendAllText(Path.Combine(logs.FullName, "backup.log"), $"{DateTimeOffset.Now:u} {result.Stage} {result.Error}\n");
        if (!notify)
            return;

        using var icon = new NotifyIcon { Icon = System.Drawing.SystemIcons.Information, Visible = true };
        icon.ShowBalloonTip(
            4000,
            "ImoutoRebirth backup",
            result.Error ?? result.Stage,
            result.Error == null ? ToolTipIcon.Info : ToolTipIcon.Warning);
        Thread.Sleep(4000);
    }
}
