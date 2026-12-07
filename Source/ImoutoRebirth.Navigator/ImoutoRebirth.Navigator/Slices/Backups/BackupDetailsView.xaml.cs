using System.Diagnostics;
using System.Windows.Controls;
using System.Windows;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.RetentionPolicy;

namespace ImoutoRebirth.Navigator.Slices.Backups;

public partial class BackupDetailsView : UserControl
{
    private BackupsView _parent = null!;

    private BackupItem _item = null!;

    public BackupDetailsView() => InitializeComponent();

    public void Display(BackupsView parent)
    {
        _parent = parent;
        _item = parent.Current.Single();

        var header = _item.Header;
        var catalog = Storage.LoadCatalog();
        var verified = catalog.Verified.ContainsKey(_item.Id) && !catalog.Corrupt.Contains(_item.Id);

        Title.Text = _item.Date.ToString("f");
        Subtitle.Text = header == null
            ? BackupsView.Format(_item.Size)
            : $"{BackupsView.Format(_item.Size)} · Created in {header.DurationSeconds:0.#} seconds";
        PinAction.Content = catalog.Pinned.Contains(_item.Id) ? "Unpin" : "Keep forever";

        Info.ItemsSource = header == null
            ? new Dictionary<string, string> { ["Status"] = "Unreadable or unsupported backup" }
            : new Dictionary<string, string>
            {
                ["Status"] = verified ? "Verified" : "Not verified",
                ["Retention"] = string.Join(", ", _item.Reasons),
                ["Encryption"] = header.Encrypted ? "AES-256" : "None",
                ["Account credentials"] = header.IncludesCredentials ? "Included" : "Excluded",
                ["Application version"] = header.ApplicationVersion
            };

        Contents.ItemsSource = header?.Sizes.ToDictionary(x => ComponentName(x.Key), x => BackupsView.Format(x.Value));
    }

    private static string ComponentName(string path) => path switch
    {
        "databases/Room.dump" => "Room database",
        "databases/Lilin.dump" => "Lilin database",
        "databases/Meido.dump" => "Meido database",
        "settings/Navigator.json" => "Navigator settings",
        "settings/Viewer.json" => "Viewer settings",
        "settings/configuration.json" => "Service configuration",
        "settings/backup.settings.json" => "Backup settings",
        _ => path
    };

    private void Back(object sender, RoutedEventArgs e) => ((MainWindow)Window.GetWindow(this)).ShowBackups();

    private void Verify(object sender, RoutedEventArgs e) => _parent.Verify(sender, e);

    private void Pin(object sender, RoutedEventArgs e) => _parent.Pin(sender, e);

    private void Delete(object sender, RoutedEventArgs e) => _parent.Delete(sender, e);

    private void Restore(object sender, RoutedEventArgs e) => _parent.Restore(sender, e);

    private void Show(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"/select,\"{_item.Path}\"");
}
