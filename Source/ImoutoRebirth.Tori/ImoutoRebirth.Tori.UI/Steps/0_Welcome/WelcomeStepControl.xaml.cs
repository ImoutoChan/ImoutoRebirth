using System.IO;
using System.Windows;
using System.Windows.Controls;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.RetentionPolicy;
using ImoutoRebirth.Common;
using ImoutoRebirth.Tori.Services;
using Microsoft.Win32;

namespace ImoutoRebirth.Tori.UI.Steps;

public partial class WelcomeStepControl : UserControl
{
    public WelcomeStepControl(WelcomeStepViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        Password.Clear();
        ((WelcomeStepViewModel)DataContext).CustomizeCommand.Execute(null);
    }

    private void ChooseFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "ImoutoRebirth backup|*.imoutorebirth.backup" };

        if (dialog.ShowDialog() == true)
            Load(Path.GetDirectoryName(dialog.FileName)!, dialog.FileName);
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();

        if (dialog.ShowDialog() == true)
            Load(dialog.FolderName, null);
    }

    private async void Load(string directory, string? file)
    {
        try
        {
            var items = await Task.Run(() => History.Scan(directory));

            ArchiveInfo.Visibility = items.Any() ? Visibility.Visible : Visibility.Collapsed;
            Archives.ItemsSource = items;
            Archives.SelectedItem = items.FirstOrDefault(x => file == null || x.Path.Equals(file, StringComparison.OrdinalIgnoreCase));

            if (items.None())
                Error.Text = "No backups in this folder.";
        }
        catch (Exception error)
        {
            Error.Text = error.Message;
        }
    }

    private void SelectArchive(object sender, SelectionChangedEventArgs e)
    {
        Password.Clear();
        var item = Archives.SelectedItem as BackupItem;

        Restore.IsEnabled = item?.Header != null;
        Error.Text = "";

        Description.Text = item?.Header is { } header
            ? $"{item.Date:g} · {item.Size / 1048576d:0.##} MB · v{header.ApplicationVersion}\n" +
              $"Library metadata and settings · Accounts {(header.IncludesCredentials ? "included" : "excluded")}" +
              (header.Encrypted ? "\nEnter the original password. It will also protect future backups." : "")
            : "Unreadable or unsupported backup.";

        Password.Visibility = item?.Header?.Encrypted == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void RestoreArchive(object sender, RoutedEventArgs e)
    {
        if (Archives.SelectedItem is not BackupItem item)
            return;

        IsEnabled = false;

        try
        {
            Error.Text = "Verifying archive…";

            var model = (WelcomeStepViewModel)DataContext;
            var password = Password.Password;

            var session = await Task.Run(() => RestoreSession.Open(item.Path, password, model.NewVersion));
            Password.Clear();

            if (!Directory.Exists(session.Settings.Folder))
            {
                var picker = new OpenFolderDialog { Title = "Choose a new backup folder or cancel to use LocalAppData" };
                session.Settings = session.Settings with
                {
                    Destination = picker.ShowDialog() == true ? picker.FolderName : new BackupSettings().Destination
                };
            }

            session.Settings.Validate();
            Error.Text = "";
            model.UseRestore(session);
        }
        catch (Exception error)
        {
            RestoreSession.Current?.Dispose();
            Error.Text = error.Message;
        }
        finally
        {
            IsEnabled = true;
        }
    }
}
