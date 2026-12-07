using System.Windows;
using System.Windows.Controls;

namespace ImoutoRebirth.Navigator.View.Flyouts;

/// <summary>
/// Interaction logic for SettingsView.xaml
/// </summary>
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void Backups_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.ShowBackups();

    private void BackupStatusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (BackupStatus.IsVisible)
            BackupStatus.Text = Slices.Backups.BackupsView.Summary();
    }

    private void TagSourcesButton_Click(object sender, RoutedEventArgs e)
    {
        var mainWindow = Window.GetWindow(this) as MainWindow;
        mainWindow?.OpenTagSourcesFlyout();
    }

    private void IntegrityReportsButton_Click(object sender, RoutedEventArgs e)
    {
        var mainWindow = Window.GetWindow(this) as MainWindow;
        mainWindow?.OpenIntegrityReportsFlyout();
    }
}
