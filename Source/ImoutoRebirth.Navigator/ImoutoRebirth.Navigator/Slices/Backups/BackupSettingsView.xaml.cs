using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
using System.Windows;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;
using ImoutoRebirth.Backup.Core.RetentionPolicy;
using ImoutoRebirth.Common;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Win32;

namespace ImoutoRebirth.Navigator.Slices.Backups;

public partial class BackupSettingsView : UserControl
{
    private bool _loading = true;

    private IReadOnlyCollection<BackupItem> _items = [];
    private Connections? _access;

    public BackupSettingsView()
    {
        InitializeComponent();

        Frequency.ItemsSource = new[] { "Every day", "Every few hours", "Selected weekdays" };

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var box = new CheckBox
            {
                Content = day.ToString()[..3],
                Tag = day,
                Margin = new Thickness(0, 0, 12, 6)
            };

            box.Checked += Changed;
            box.Unchecked += Changed;
            Days.Children.Add(box);
        }
    }

    private MainWindow Host => (MainWindow)Window.GetWindow(this);

    public async void LoadSettings()
    {
        try
        {
            _access = Storage.Read<Connections>(Storage.ConnectionsPath);
            var settings = Storage.Read<BackupSettings>(Storage.SettingsPath);

            Populate(settings);

            _items = await Task.Run(() => History.Scan(settings.Folder));
            Preview();
        }
        catch (Exception e)
        {
            Next.Text = "";
            Free.Text = "";

            ValidationMessage.Text = e.Message;
            Validation.Visibility = Visibility.Visible;
        }
    }

    private void Populate(BackupSettings settings)
    {
        _loading = true;
        Enabled.IsChecked = settings.Enabled;

        RetentionSection.IsExpanded = false;
        PrivacySection.IsExpanded = false;
        AdvancedSection.IsExpanded = false;

        Destination.Text = settings.Destination;
        Frequency.SelectedIndex = settings.Schedule.Frequency switch { "Hourly" => 1, "Weekly" => 2, _ => 0 };
        Time.Text = settings.Schedule.Time;
        Hours.Text = settings.Schedule.Hours.ToString();

        foreach (var box in Days.Children.OfType<CheckBox>())
            box.IsChecked = settings.Schedule.Days?.Contains((DayOfWeek)box.Tag) == true;

        Daily.Text = settings.Retention.Daily.ToString();
        Weekly.Text = settings.Retention.Weekly.ToString();
        Monthly.Text = settings.Retention.Monthly.ToString();
        Yearly.Text = settings.Retention.Yearly.ToString();

        Credentials.IsChecked = settings.Privacy.IncludeCredentials;
        Encrypt.IsChecked = settings.Privacy.Encrypt;

        Success.IsChecked = settings.Notifications.OnSuccess;
        Failure.IsChecked = settings.Notifications.OnFailure;
        Check.IsChecked = settings.VerifyAfterCreation;

        Password.Clear();
        Confirm.Clear();
        VisiblePassword.Text = "";

        PasswordHint.Text = File.Exists(Storage.PasswordPath)
            ? "Leave both fields blank to keep your password. Older archives still need their original password."
            : "You will need this password to restore a backup. Lost passwords cannot be recovered.";

        RevealPassword.IsChecked = false;
        Scroll.ScrollToHome();

        _loading = false;
        Preview();
    }

    private BackupSettings Read()
    {
        static int? Period(TextBox box)
        {
            if (string.IsNullOrWhiteSpace(box.Text))
                return null;

            if (!int.TryParse(box.Text, out var value) || value < 1)
                throw new InvalidDataException("Enter a positive retention period or leave it blank to keep backups forever.");

            return value;
        }

        if (!TimeOnly.TryParseExact(Time.Text, "HH:mm", out _))
            throw new InvalidDataException("Enter the start time in 24-hour format, for example 03:00.");

        var hours = 6;
        if (Frequency.SelectedIndex == 1 && (!int.TryParse(Hours.Text, out hours) || hours is < 1 or > 24))
            throw new InvalidDataException("Choose an interval from 1 to 24 hours.");

        var days = Days.Children.OfType<CheckBox>().Where(x => x.IsChecked == true).Select(x => (DayOfWeek)x.Tag).ToArray();
        var settings = new BackupSettings
        {
            Enabled = Enabled.IsChecked == true,
            Destination = Destination.Text.Trim(),
            Schedule = new Schedule(
                Frequency.SelectedIndex switch { 1 => "Hourly", 2 => "Weekly", _ => "Daily" },
                Time.Text,
                hours,
                days),
            Retention = new Retention(Period(Daily), Period(Weekly), Period(Monthly), Period(Yearly)),
            Privacy = new Privacy(Credentials.IsChecked == true, Encrypt.IsChecked == true),
            Notifications = new Notifications(Failure.IsChecked == true, Success.IsChecked == true),
            VerifyAfterCreation = Check.IsChecked == true
        };

        settings.Validate();

        return settings;
    }

    private void Changed(object sender, RoutedEventArgs e) => Preview();

    private void Preview()
    {
        if (_loading || _access == null)
            return;

        PrivacySummary.Text = (Encrypt.IsChecked == true ? "AES-256 encryption" : "No encryption")
            + (Credentials.IsChecked == true ? " · Account credentials included" : " · Account credentials excluded");

        Plaintext.Visibility = Credentials.IsChecked == true && Encrypt.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
        Passwords.Visibility = Encrypt.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        Interval.Visibility = Frequency.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        Days.Visibility = Frequency.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        try
        {
            var settings = Read();
            Next.Text = settings.Enabled
                ? BackupsView.NextRun(settings.Schedule)
                : "Automatic backups are off. You can still back up manually.";

            Free.Text = BackupsView.Format(new DriveInfo(Path.GetPathRoot(settings.Folder)!).AvailableFreeSpace) + " available";

            var expired = History.Classify(_items, _access.InstallationId, Storage.LoadCatalog(), settings.Retention);
            var average = (long)_items.Select(x => x.Size).DefaultIfEmpty().Average();
            var policy = settings.Retention;

            RetentionSummary.Text = $"{policy.Daily?.ToString() ?? "∞"} daily · {policy.Weekly?.ToString() ?? "∞"} weekly · " +
                                    $"{policy.Monthly?.ToString() ?? "∞"} monthly · {policy.Yearly?.ToString() ?? "∞"} yearly";

            var estimate = average * ((long)(policy.Daily ?? 365) + (policy.Weekly ?? 52) + (policy.Monthly ?? 12) + (policy.Yearly ?? 1));
            Estimate.Text = average == 0
                ? "Storage estimates will appear after your first backup."
                : $"About {BackupsView.Format(estimate)} total · {BackupsView.Format(average)} per year after that.";

            CleanupAction.Content = expired.Any()
                ? $"Review {expired.Count} {(expired.Count == 1 ? "backup" : "backups")} · {BackupsView.Format(expired.Sum(x => x.Size))}"
                : "Review cleanup";

            Validation.Visibility = Visibility.Collapsed;
        }
        catch (Exception e)
        {
            Next.Text = "";
            Free.Text = "";

            ValidationMessage.Text = e.Message;
            Validation.Visibility = Visibility.Visible;
        }
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = Read();
            var access = Storage.Read<Connections>(Storage.ConnectionsPath);

            if (settings.Privacy.Encrypt && (Password.Password != Confirm.Password ||
                Password.Password.Length == 0 && !File.Exists(Storage.PasswordPath)))
                throw new InvalidDataException("Enter and confirm the encryption password.");

            using var installation = Storage.AcquireInstallationLock();
            using var operation = Storage.Lock();
            Directory.CreateDirectory(settings.Folder);
            using (File.Create(Path.Combine(settings.Folder, Path.GetRandomFileName()), 1, FileOptions.DeleteOnClose))
            {
            }

            if (access.CredentialsAvailable != settings.Privacy.IncludeCredentials)
            {
                using var process = Process.Start(new ProcessStartInfo(ScheduledBackup.Executable(Storage.Config))
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    Arguments = settings.Privacy.IncludeCredentials ? "authorize --include" : "authorize"
                })!;
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Credential export authorization failed.");
            }

            var password = settings.Privacy.Encrypt && Password.Password.Length > 0
                ? Storage.Protect(Password.Password)
                : null;
            BackupSettingsWriter.Save(
                Storage.SettingsPath,
                Storage.PasswordPath,
                settings,
                password,
                () => ScheduledBackup.Register(Storage.Config, settings, access.Owner));

            Password.Clear();
            Confirm.Clear();
            VisiblePassword.Text = "";

            Host.ShowBackups();
        }
        catch (Exception error)
        {
            await Host.ShowMessageAsync("Cannot save backup settings", error.Message);
        }
    }

    private async void Cleanup(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = Read();
            using var operation = Storage.Lock();
            var preview = History.Cleanup(settings, _access!.InstallationId, true);

            if (preview.None())
            {
                await Host.ShowMessageAsync("Clean up", "No backups are eligible for removal.");
                return;
            }

            var message = $"Delete {preview.Count} backups · {BackupsView.Format(preview.Sum(x => x.Size))}?\n" +
                string.Join("\n", preview.Select(x => Path.GetFileName(x.Path)));
            if (await Host.ShowMessageAsync("Clean up backups", message, MessageDialogStyle.AffirmativeAndNegative) != MessageDialogResult.Affirmative)
                return;

            await Task.Run(() => History.Cleanup(settings, _access.InstallationId, false));
            LoadSettings();
        }
        catch (Exception error)
        {
            await Host.ShowMessageAsync("Cleanup failed", error.Message);
        }
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
            Destination.Text = dialog.FolderName;
    }

    private void PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (RevealPassword?.IsChecked == true)
            VisiblePassword.Text = Password.Password;
    }

    private void Reveal(object sender, RoutedEventArgs e) =>
        VisiblePassword.Text = ((CheckBox)sender).IsChecked == true ? Password.Password : "";

    private void Logs(object sender, RoutedEventArgs e) =>
        Process.Start("explorer.exe", Directory.CreateDirectory(Path.Combine(Storage.State, "logs")).FullName);

    private void Defaults(object sender, RoutedEventArgs e) => Populate(new());

    private void Back(object sender, RoutedEventArgs e) => Host.ShowBackups();
}
