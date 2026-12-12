using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ImoutoRebirth.Navigator.ViewModel;

namespace ImoutoRebirth.Navigator.View.Flyouts;

/// <summary>
///     Interaction logic for TagsEditView.xaml
/// </summary>
public partial class TagsEditView : UserControl
{
    public TagsEditView()
    {
        InitializeComponent();
    }

    private void TagSearch_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || !FoundTagsListBox.HasItems)
            return;

        if (e.Key == Key.Enter && FoundTagsListBox.SelectedItem is SearchTagVM tag)
        {
            ((TagsEditVM)DataContext).AddTagsCommand.Execute(tag);
            e.Handled = true;
        }
        else if (sender == SearchTagTextBox && e.Key is Key.Down or Key.Up)
        {
            var index = FoundTagsListBox.SelectedIndex;
            var lastIndex = FoundTagsListBox.Items.Count - 1;

            FoundTagsListBox.SelectedIndex = e.Key == Key.Down
                ? Math.Min(index + 1, lastIndex)
                : Math.Max(index - 1, 0);
            FoundTagsListBox.ScrollIntoView(FoundTagsListBox.SelectedItem);
            e.Handled = true;
        }
    }

    private void TagsEditView_OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SearchTagTextBox.Focus();
            }), DispatcherPriority.Render);
        }
    }
}
