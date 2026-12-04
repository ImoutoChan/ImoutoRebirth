using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ImoutoViewer.ViewModel;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;

namespace ImoutoViewer;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
partial class MainWindow
{
    public static MetroWindow CurrentWindow { get; private set; } = default!;

    #region Fields

    private bool _isFullscreen;
    private WindowState _lastState;
    private TimeSpan? _firstImageRenderingTime;
    private DispatcherOperation? _settingsPreparation;

    #endregion  Fields

    #region Constructors

    public MainWindow()
    {
        InitializeComponent();
        ViewPort.TargetUpdated += ViewPort_TargetUpdated;

        RenderOptions.SetBitmapScalingMode(ViewPort, BitmapScalingMode.Fant);

        CurrentWindow = this;
    }

    #endregion Constructors

    #region Event handlers

    //Fullscreen on f11, alt+enter doesn't work
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        ViewPort.TargetUpdated -= ViewPort_TargetUpdated;
        CompositionTarget.Rendering -= PrepareSettingsAfterImageRendering;
        _settingsPreparation?.Abort();

        base.OnClosed(e);
    }

    private void ViewPort_TargetUpdated(object? sender, DataTransferEventArgs e)
    {
        if (e.Property != Image.SourceProperty || ViewPort.Source == null)
            return;

        ViewPort.TargetUpdated -= ViewPort_TargetUpdated;
        if (SettingFlyout.Content == null)
            CompositionTarget.Rendering += PrepareSettingsAfterImageRendering;
    }

    private void PrepareSettingsAfterImageRendering(object? sender, EventArgs e)
    {
        var renderingTime = ((RenderingEventArgs)e).RenderingTime;
        if (_firstImageRenderingTime == null)
        {
            _firstImageRenderingTime = renderingTime;
            return;
        }

        if (_firstImageRenderingTime == renderingTime)
            return;

        CompositionTarget.Rendering -= PrepareSettingsAfterImageRendering;
        _settingsPreparation = Dispatcher.InvokeAsync(
            () => PrepareFlyoutContent(SettingFlyout),
            DispatcherPriority.ApplicationIdle);
    }

    private void ScrollViewerObject_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        //Enable or disable scrolling by mouse wheel (without any modify key)
        var dataContext = DataContext as MainWindowVM;
        if (dataContext != null)
        {
            dataContext.IsSimpleWheelNavigationEnable = (ScrollViewerObject.ComputedVerticalScrollBarVisibility != Visibility.Visible);
        }
    }

    //Open setting flyout
    private void Button_Click(object? sender, RoutedEventArgs? _)
    {
        OpenFlyout(SettingFlyout);
    }

    //Open OpenWith flyout
    private void ButtonBase_OnClick(object? sender, RoutedEventArgs? e)
    {
        OpenFlyout(EditWithFlyout);
    }

    //Close all flyouts
    private void Client_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        foreach (Flyout item in Flyouts.Items)
        {
            if (item.IsOpen)
            {
                e.Handled = true;
            }
            item.IsOpen = false;
        }
        Client.Focus();
    }

    //Disable click commands
    private void Disable_MouseButton(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    //Full screen
    private void MainWindow_OnKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S)
        {
            Button_Click(null, null);
        }
        else if (e.Key == Key.Escape)
        {
            ((MainWindowVM)DataContext).IsSlideShowActive = false;
            DeactivateFullscreen();
        }
    }

    //Open OpenWith flyout
    private void Client_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && e.ButtonState == MouseButtonState.Released)
        {
            ButtonBase_OnClick(null, null);
        }
    }

    //Toggle Slideshow
    private void SlideShowButton_OnClick(object sender, RoutedEventArgs e)
    {
        ((MainWindowVM)DataContext).ToggleSlideshowCommand?.Execute(null);
    }

    //Show add dialog
    private void ShowAddDialog(object sender, RoutedEventArgs e)
    {
        OpenFlyout(AddTagFlyout);
    }

    #endregion Event handlers
    
    #region Methods

    private void DeactivateFullscreen()
    {
        WindowState = WindowState.Normal;
        UseNoneWindowStyle = false;
        Topmost = false;
        ShowTitleBar = true;
        WindowState = _lastState;

        ShowMinButton = true;
        ShowMaxRestoreButton = true;
        ShowCloseButton = true;

        _isFullscreen = false;
    }

    private void ActivateFullscreen()
    {
        _lastState = WindowState;

        WindowState = WindowState.Normal;
        UseNoneWindowStyle = true;
        Topmost = true;
        ShowTitleBar = false;

        ShowMinButton = false;
        ShowMaxRestoreButton = false;
        ShowCloseButton = false;

        WindowState = WindowState.Maximized;

        _isFullscreen = true;
    }

    private void ToggleFullscreen()
    {
        if (_isFullscreen)
        {
            DeactivateFullscreen();
        }
        else
        {
            ActivateFullscreen();
        }
    }

    private void OpenFlyout(Flyout flyout)
    {
        CloseAllFlyouts();
        PrepareFlyoutContent(flyout);
        flyout.IsOpen = true;
    }

    private static void PrepareFlyoutContent(Flyout flyout)
    {
        if (flyout.Content == null && flyout.Tag is DataTemplate body)
            flyout.Content = body.LoadContent();
    }

    public void CloseAllFlyouts()
    {
        foreach (Flyout item in Flyouts.Items)
        {
            item.IsOpen = false;
        }
    }

    public async void ShowMessageDialog(string title, string message)
    {
        MetroDialogOptions.ColorScheme = MetroDialogColorScheme.Accented;

        var mySettings = new MetroDialogSettings()
        {
            AffirmativeButtonText = "Ok",
            ColorScheme = MetroDialogColorScheme.Accented
        };

        await this.ShowMessageAsync(title, message, MessageDialogStyle.Affirmative, mySettings);
    }

    public void ShowCreateTagFlyout()
    {
        OpenFlyout(CreateTagFlyout);
    }

    public void CloseCreateTagFlyout() => CreateTagFlyout.IsOpen = false;
    #endregion Methods
}
