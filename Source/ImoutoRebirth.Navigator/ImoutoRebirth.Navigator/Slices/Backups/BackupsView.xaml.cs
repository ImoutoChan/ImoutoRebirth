using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Backup.Core.RetentionPolicy;
using ImoutoRebirth.Common;
using MahApps.Metro.Controls.Dialogs;

namespace ImoutoRebirth.Navigator.Slices.Backups;

public partial class BackupsView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    private BackupSettings _settings = new();
    private Catalog _catalog = new();

    private IReadOnlyCollection<BackupItem> _items = [];
    private int _pid;

    private DateTime _lastResult;

    public BackupsView()
    {
        InitializeComponent();

        Sort.ItemsSource = new[] { "Newest", "Largest" };
        Filter.ItemsSource = new[] { "All backups", "Daily", "Weekly", "Monthly", "Yearly", "Manual", "Pinned", "Unreadable", "Other installation" };
        Filter.SelectedIndex = Sort.SelectedIndex = 0;

        _timer.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) => _timer.IsEnabled = IsVisible;
    }

    private MainWindow Host => (MainWindow)Window.GetWindow(this);

    public IReadOnlyCollection<BackupItem> Current => Rows.SelectedItems.Cast<BackupRow>().Select(x => x.Item).ToArray();

    public static string Format(long size) => size switch
    {
        >= 1073741824 => $"{size / 1073741824d:0.##} GB",
        >= 1048576 => $"{size / 1048576d:0.##} MB",
        _ => $"{size / 1024d:0.#} KB"
    };

    public static string NextRun(Schedule schedule)
    {
        var now = DateTime.Now;
        var next = schedule.Next(now);

        if (next.Date == now.Date)
            return $"Next · Today at {next:HH:mm}";

        if (next.Date == now.Date.AddDays(1))
            return $"Next · Tomorrow at {next:HH:mm}";

        return $"Next · {next:MMM d} at {next:HH:mm}";
    }

    public static (bool? Succeeded, string Detailed, string IndicatorDetails) ReadSummary()
    {
        string? settingsStatus = null;

        try
        {
            if (!File.Exists(Storage.SettingsPath))
            {
                const string unavailable = "Backup component unavailable. Run the installer to configure backups.";
                return (null, unavailable, unavailable);
            }

            if (!Storage.Read<BackupSettings>(Storage.SettingsPath).Enabled)
                settingsStatus = "Automatic backups disabled";

            if (!File.Exists(Storage.ResultPath))
            {
                var message = settingsStatus ?? "Waiting for the first backup";
                return (null, message, message);
            }

            var result = Storage.Read<RunStatus>(Storage.ResultPath);
            var last = result.Started.LocalDateTime;
            var time = last.Date == DateTime.Today ? $"today at {last:HH:mm}" : $"· {last:MMM d, yyyy} at {last:HH:mm}";

            var succeeded = result.Error is null;
            var detailed = settingsStatus ?? result.Error ?? $"Last backup {time}";
            var indicatorDetails = succeeded
                ? $"Last successful backup {time}"
                : $"Last backup failed {time}\n{result.Error}";

            if (settingsStatus != null)
                indicatorDetails += $"\n{settingsStatus}";

            return (succeeded, detailed, indicatorDetails);
        }
        catch (Exception e)
        {
            return (null, settingsStatus ?? e.Message, $"Backup status unavailable\n{e.Message}");
        }
    }

    private void Tick()
    {
        try
        {
            var progress = File.Exists(Storage.ProgressPath) ? Storage.Read<RunStatus>(Storage.ProgressPath) : null;
            _pid = progress?.ProcessId ?? 0;
            if (progress != null)
            {
                using var process = Process.GetProcessById(_pid);
                if (!process.HasExited && process.ProcessName == "ImoutoRebirth.Backup")
                {
                    Running.Visibility = Visibility.Visible;
                    Start.IsEnabled = false;
                    Progress.Text = $"{progress.Stage} · {Format(progress.Bytes)} · {DateTimeOffset.Now - progress.Started:hh\\:mm\\:ss}";
                    return;
                }
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException)
        {
            _pid = 0;
        }

        Running.Visibility = Visibility.Collapsed;
        Start.IsEnabled = File.Exists(Storage.ConnectionsPath);

        if (_lastResult != File.GetLastWriteTimeUtc(Storage.ResultPath))
            Refresh();
    }

    public async void Refresh()
    {
        try
        {
            _lastResult = File.GetLastWriteTimeUtc(Storage.ResultPath);
            Status.Text = ReadSummary().Detailed;

            if (!File.Exists(Storage.SettingsPath))
            {
                Start.IsEnabled = false;
                return;
            }

            _settings = Storage.Read<BackupSettings>(Storage.SettingsPath);
            var access = Storage.Read<Connections>(Storage.ConnectionsPath);
            _catalog = Storage.LoadCatalog();

            Folder.Text = _settings.Folder;
            var drive = new DriveInfo(Path.GetPathRoot(_settings.Folder)!);

            _items = await Task.Run(() => History.Scan(_settings.Folder));
            History.Classify(_items, access.InstallationId, _catalog, _settings.Retention);

            Timing.Text = !_settings.Enabled ? "Manual backups are still available" :
                ScheduledBackup.Matches(_settings) ? NextRun(_settings.Schedule)
                : "Schedule needs repair. Open Settings and save again.";

            var last = _items.FirstOrDefault(x => x.Header?.InstallationId == access.InstallationId && !_catalog.Corrupt.Contains(x.Id));

            if (last != null && File.Exists(Storage.ResultPath) && Storage.Read<RunStatus>(Storage.ResultPath).Error != null)
                Timing.Text += $"\nLast successful backup {last.Date:g}";

            var count = _items.Count == 1 ? "1 backup" : $"{_items.Count} backups";
            Total.Text = $"{count} · {Format(_items.Sum(x => x.Size))} used · {Format(drive.AvailableFreeSpace)} available";

            ApplyFilter();
        }
        catch (Exception e)
        {
            Status.Text = e.Message;
        }
    }

    private void FilterChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var selected = Current.Select(x => x.Path).ToHashSet();
        var list = _items.Where(x => Filter.SelectedIndex <= 0 || x.Reasons.Contains(Filter.SelectedItem?.ToString() ?? ""));

        if (Sort.SelectedIndex == 1)
            list = list.OrderByDescending(x => x.Size);

        var rows = list.Select(x => new BackupRow(
            x,
            x.Category + (x.Header?.Encrypted == true ? " · AES-256" : "") +
            (_catalog.Verified.ContainsKey(x.Id) && !_catalog.Corrupt.Contains(x.Id) ? " · Verified" : ""))).ToArray();
        var scroller = FindScrollViewer(Rows);
        var offset = scroller?.VerticalOffset ?? 0;

        Rows.ItemsSource = rows;
        Empty.Visibility = rows.Any() ? Visibility.Collapsed : Visibility.Visible;
        scroller?.ScrollToVerticalOffset(offset);

        foreach (var row in rows.Where(x => selected.Contains(x.Item.Path)))
            Rows.SelectedItems.Add(row);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            var viewer = child as ScrollViewer ?? FindScrollViewer(child);

            if (viewer != null)
                return viewer;
        }

        return null;
    }

    private void ResizeHeader(object sender, SizeChangedEventArgs e)
        => Overview.MaxHeight = Math.Max(120, e.NewSize.Height - 254);

    private void Selection(object sender, SelectionChangedEventArgs e)
    {
        var items = Current;

        RestoreHelp.Visibility = items.Any() ? Visibility.Collapsed : Visibility.Visible;
        Actions.Visibility = items.Any() ? Visibility.Visible : Visibility.Collapsed;
        DetailsAction.Visibility = items.Count == 1 ? Visibility.Visible : Visibility.Collapsed;

        Selected.Text = $"{items.Count} selected · {Format(items.Sum(x => x.Size))}";
        PinAction.Content = items.Any() && items.All(x => _catalog.Pinned.Contains(x.Id)) ? "Unpin" : "Keep forever";
    }

    private void Details(object sender, RoutedEventArgs e)
    {
        if (Current.Count == 1)
            Host.ShowBackupDetails();
    }

    private void Cancel(object sender, RoutedEventArgs e) => File.WriteAllText(Path.Combine(Storage.State, $"cancel-{_pid}"), "");

    private void Edit(object sender, RoutedEventArgs e) => Host.ShowBackupSettings();

    private void Create(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ScheduledBackup.Executable(Storage.Config))
            {
                Arguments = ScheduledBackup.Arguments(Storage.Config, "manual"),
                UseShellExecute = false,
                CreateNoWindow = true
            })?.Dispose();

            Start.IsEnabled = false;
        }
        catch (Exception error)
        {
            Status.Text = error.Message;
        }
    }

    private void Open(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_settings.Folder);
            Process.Start("explorer.exe", $"\"{_settings.Folder}\"");
        }
        catch (Exception error)
        {
            Status.Text = error.Message;
        }
    }

    public async void Restore(object sender, RoutedEventArgs e) =>
        await Host.ShowMessageAsync(
            "Restore from backup",
            "Copy your .imoutorebirth.backup file and original media to a safe drive. On a clean installation open Tori, choose Restore from backup on the Prerequisites screen, select the archive and review the restored locations in Navigator. Encrypted backups require their original password.");

    public async void Verify(object sender, RoutedEventArgs e)
    {
        var items = Current;

        try
        {
            foreach (var item in items)
            {
                string? password = null;

                if (item.Header?.Encrypted == true)
                {
                    var login = await Host.ShowLoginAsync(
                        "Verify encrypted backup",
                        item.Date.ToString("g"),
                        new LoginDialogSettings { ShouldHideUsername = true });
                    if (login == null)
                        return;

                    password = login.Password;
                }

                using var operation = Storage.Lock();
                var catalog = Storage.LoadCatalog();

                try
                {
                    await Task.Run(() => BackupArchive.Verify(item.Path, password));
                    catalog.Verified[item.Id] = await Task.Run(item.Fingerprint);
                    catalog.Corrupt.Remove(item.Id);
                }
                catch
                {
                    if (item.Header?.Encrypted != true)
                        catalog.Corrupt.Add(item.Id);

                    throw;
                }
                finally
                {
                    Storage.Save(Storage.CatalogPath, catalog);
                }
            }

            if (items.Any())
                await Host.ShowMessageAsync("Verification complete", $"{items.Count} backups verified.");
        }
        catch (Exception error)
        {
            await Host.ShowMessageAsync("Verification failed", error.Message);
        }

        Host.ShowBackups();
    }

    public async void Pin(object sender, RoutedEventArgs e)
    {
        try
        {
            using var operation = Storage.Lock();
            var catalog = Storage.LoadCatalog();
            var remove = Current.All(x => catalog.Pinned.Contains(x.Id));

            foreach (var item in Current.Where(x => x.Header != null))
            {
                if (remove)
                {
                    catalog.Pinned.Remove(item.Id);
                }
                else
                {
                    catalog.Pinned.Add(item.Id);
                }
            }

            Storage.Save(Storage.CatalogPath, catalog);

            Host.ShowBackups();
        }
        catch (Exception error)
        {
            await Host.ShowMessageAsync("Cannot update history", error.Message);
        }
    }

    public async void Delete(object sender, RoutedEventArgs e)
    {
        var items = Current;

        if (items.None())
            return;

        var last = _items.Except(items).None(x => x.Header != null && !_catalog.Corrupt.Contains(x.Id) && _catalog.Verified.ContainsKey(x.Id));
        var message = $"Permanently delete {items.Count} backups and free {Format(items.Sum(x => x.Size))}?";

        if (await Host.ShowMessageAsync("Delete backups", message, MessageDialogStyle.AffirmativeAndNegative) != MessageDialogResult.Affirmative)
            return;

        if (last && await Host.ShowMessageAsync("Last backup", "No verified backup will remain. Continue?", MessageDialogStyle.AffirmativeAndNegative) != MessageDialogResult.Affirmative)
            return;

        try
        {
            using var operation = Storage.Lock();

            foreach (var item in items)
                File.Delete(item.Path);
        }
        catch (Exception error)
        {
            await Host.ShowMessageAsync("Cannot delete backup", error.Message);
        }

        Host.ShowBackups();
    }
}

internal record BackupRow(BackupItem Item, string Label)
{
    public string Date => Item.Date.ToString("MMM d, yyyy  ·  HH:mm");

    public string Size => BackupsView.Format(Item.Size);
}
