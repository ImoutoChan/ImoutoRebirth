using System.Windows;
using System.Windows.Controls;

namespace ImoutoRebirth.Navigator.View.Flyouts;

public partial class TagSourcesView : UserControl
{
    public TagSourcesView() => InitializeComponent();

    private void UpdateLayoutMode(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 432;
        Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SourceList.Tag = compact ? "Compact" : null;
    }
}
