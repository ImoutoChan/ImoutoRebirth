using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Common.WPF.Commands;

namespace ImoutoViewer.ViewModel;

internal class EditProgram
{
    private readonly MainWindowVM _parent;
    private readonly string _executable;

    public EditProgram(MainWindowVM parent, string name, string executable, string? resource = null)
    {
        _parent = parent;
        _executable = executable;
        Name = name;
        Icon = resource == null
            ? LoadIcon(executable)
            : new BitmapImage(new Uri($"pack://application:,,,/Resources/img/edit/{resource}"));

        ClickCommand = new RelayCommand<string>(Open, path => !string.IsNullOrWhiteSpace(path));
    }

    public string Name { get; }

    public ImageSource Icon { get; }

    public ICommand ClickCommand { get; }

    private void Open(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            using var process = Process.Start(new ProcessStartInfo(_executable) { ArgumentList = { path } });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            _parent.View.ShowMessageDialog($"Unable to open image in {Name}", e.Message);
        }
    }

    private static ImageSource LoadIcon(string executable)
    {
        using var icon = ExtractIcon(executable);
        return Imaging.CreateBitmapSourceFromHIcon(
            (icon ?? SystemIcons.Application).Handle,
            Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
    }

    private static Icon? ExtractIcon(string executable)
    {
        try
        {
            return System.Drawing.Icon.ExtractIcon(executable, 0, 64);
        }
        catch (Exception e) when (e is Win32Exception or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
