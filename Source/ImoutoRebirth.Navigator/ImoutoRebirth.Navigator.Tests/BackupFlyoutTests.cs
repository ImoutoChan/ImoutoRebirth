using System.Windows;
using System.Windows.Controls;
using ImoutoRebirth.Navigator.Slices.Backups;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class BackupFlyoutTests
{
    [Fact]
    public async Task BackupPanelsLoadWithMediaWarningAndIndependentPrivacyControls()
    {
        // arrange
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var history = new BackupsView();
                var details = new BackupDetailsView();
                var settings = new BackupSettingsView();

                foreach (var panel in new UserControl[] { history, details, settings })
                {
                    panel.Measure(new Size(550, 760));
                    panel.Arrange(new Rect(0, 0, 550, 760));
                    Assert.True(panel.ActualWidth > 0);
                }

                Assert.Contains("NOT backed up", history.MediaWarning.Text);
                Assert.NotSame(settings.Credentials, settings.Encrypt);
                Assert.NotNull(details.Contents);

                completion.SetResult();
            }
            catch (Exception e)
            {
                completion.SetException(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);

        // act
        thread.Start();

        // assert
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(60));
    }
}
