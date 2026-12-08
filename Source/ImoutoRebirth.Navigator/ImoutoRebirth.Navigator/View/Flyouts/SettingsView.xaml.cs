using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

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

    private void BackupStatusVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (BackupsButton.IsVisible)
            RefreshBackupStatus();
    }

    private void BackupToolTipOpening(object sender, ToolTipEventArgs e) => RefreshBackupStatus();

    private void RefreshBackupStatus()
    {
        var summary = Slices.Backups.BackupsView.ReadSummary();

        BackupStatusDot.Fill = summary.Succeeded switch
        {
            true => Brushes.SeaGreen,
            false => Brushes.IndianRed,
            null => Brushes.Gray
        };

        BackupTooltipDetails.Text = summary.IndicatorDetails;
        AutomationProperties.SetHelpText(BackupsButton, summary.IndicatorDetails);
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
