using System.Windows;
using System.Windows.Controls;
using ImoutoRebirth.Navigator.Slices.TagSources.ViewModels;

namespace ImoutoRebirth.Navigator.Slices.TagSources;

public partial class SourceAccountView : UserControl
{
    public SourceAccountView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Details.ScrollToHome();
    }

    private void LoadPassword(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: SourceFieldVM field } box)
            box.Password = field.Value;
    }

    private void ClearPassword(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox box)
        {
            box.PasswordChanged -= UpdatePassword;
            box.Clear();
            box.PasswordChanged += UpdatePassword;
        }
    }

    private void UpdatePassword(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { IsLoaded: true, DataContext: SourceFieldVM field } box)
            field.Value = box.Password;
    }
}
