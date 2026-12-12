using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ImoutoRebirth.Navigator.ViewModel;

namespace ImoutoRebirth.Navigator.View.Flyouts;

public partial class AlternativeMd5sView : UserControl
{
    private long _lastScroll;

    public AlternativeMd5sView() => InitializeComponent();

    private double RowHeight => Alternatives.ActualHeight / Alternatives.Items.Count;

    private void OnGripMouseDown(object sender, MouseButtonEventArgs e) => ((UIElement)sender).Focus();

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;

        if (!Alternatives.HasItems || Alternatives.ActualHeight < InsertionLine.Height
            || !e.Data.TryGetData<AlternativeRow>(out var row))
            return;

        ScrollAtEdge(e.GetPosition(Viewport).Y);

        var gap = InsertionGap(e);
        InsertionPosition.Y = Math.Clamp(gap * RowHeight - 1, 0, Alternatives.ActualHeight - InsertionLine.Height);
        InsertionLine.Visibility = gap == row.Number || gap == row.Number - 1
            ? Visibility.Collapsed
            : Visibility.Visible;
        e.Effects = DragDropEffects.Move;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => InsertionLine.Visibility = Visibility.Collapsed;

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        InsertionLine.Visibility = Visibility.Collapsed;

        if (!Alternatives.HasItems || Alternatives.ActualHeight < InsertionLine.Height
            || !e.Data.TryGetData<AlternativeRow>(out var row))
            return;

        var gap = InsertionGap(e);
        var number = gap < row.Number ? gap + 1 : gap;
        if (MoveTo(row, number))
            e.Effects = DragDropEffects.Move;
    }

    private int InsertionGap(DragEventArgs e)
        => Math.Clamp((int)Math.Round(e.GetPosition(Alternatives).Y / RowHeight), 0, Alternatives.Items.Count);

    private void ScrollAtEdge(double y)
    {
        var direction = y < 24 ? -1 : y > Viewport.ActualHeight - 24 ? 1 : 0;
        var now = Environment.TickCount64;
        if (direction == 0 || now - _lastScroll < 40)
            return;

        _lastScroll = now;
        Viewport.ScrollToVerticalOffset(Viewport.VerticalOffset + direction * RowHeight / 2);
    }

    private void OnGripKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || e.Key is not (Key.Up or Key.Down))
            return;

        if (sender is FrameworkElement { DataContext: AlternativeRow row })
        {
            e.Handled = true;
            MoveTo(row, row.Number + (e.Key == Key.Up ? -1 : 1));
        }
    }

    private bool MoveTo(AlternativeRow row, int number)
    {
        if (DataContext is not AlternativeMd5sVM vm || !vm.MoveTo(row, number))
            return false;

        Alternatives.UpdateLayout();
        if (Alternatives.ItemContainerGenerator.ContainerFromIndex(number - 1) is FrameworkElement item)
        {
            item.BringIntoView();
            item.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }

        return true;
    }
}
