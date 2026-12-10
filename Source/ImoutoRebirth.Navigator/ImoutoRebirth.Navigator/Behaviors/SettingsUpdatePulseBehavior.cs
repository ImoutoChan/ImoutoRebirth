using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Xaml.Behaviors;

namespace ImoutoRebirth.Navigator.Behaviors;

public class SettingsUpdatePulseBehavior : Behavior<Button>
{
    public static readonly DependencyProperty IsUpdateAvailableProperty = DependencyProperty.Register(
        nameof(IsUpdateAvailable),
        typeof(bool),
        typeof(SettingsUpdatePulseBehavior),
        new PropertyMetadata(false, (d, _) => ((SettingsUpdatePulseBehavior)d).RefreshPulse()));

    public static readonly DependencyProperty IsTitleLightProperty = DependencyProperty.Register(
        nameof(IsTitleLight),
        typeof(bool),
        typeof(SettingsUpdatePulseBehavior),
        new PropertyMetadata(false, (d, _) => ((SettingsUpdatePulseBehavior)d).RefreshPulse()));

    private static readonly Duration HalfCycle = new(TimeSpan.FromSeconds(1.2));

    private SolidColorBrush? _pulseBrush;

    public bool IsUpdateAvailable
    {
        get => (bool)GetValue(IsUpdateAvailableProperty);
        set => SetValue(IsUpdateAvailableProperty, value);
    }

    public bool IsTitleLight
    {
        get => (bool)GetValue(IsTitleLightProperty);
        set => SetValue(IsTitleLightProperty, value);
    }

    protected override void OnAttached()
    {
        base.OnAttached();

        AssociatedObject.Loaded += OnLoaded;
        AssociatedObject.Unloaded += OnUnloaded;
        RefreshPulse();
    }

    protected override void OnDetaching()
    {
        AssociatedObject.Loaded -= OnLoaded;
        AssociatedObject.Unloaded -= OnUnloaded;
        StopPulse();

        base.OnDetaching();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => RefreshPulse();

    private void OnUnloaded(object sender, RoutedEventArgs e) => StopPulse();

    private void RefreshPulse()
    {
        if (AssociatedObject is not { IsLoaded: true } button)
            return;

        StopPulse();
        if (!IsUpdateAvailable)
            return;

        var normalColor = (button.Foreground as SolidColorBrush)?.Color ?? Colors.White;
        var startColor = IsTitleLight ? Color.FromRgb(27, 34, 42) : normalColor;
        var peakColor = IsTitleLight ? Color.FromRgb(23, 55, 85) : Color.FromRgb(207, 234, 255);
        _pulseBrush = new SolidColorBrush(startColor);

        var color = new ColorAnimation(peakColor, HalfCycle);
        var opacity = new DoubleAnimation(1, HalfCycle);
        ConfigurePulse(color);
        ConfigurePulse(opacity);

        button.SetCurrentValue(FrameworkElement.ToolTipProperty, "Update available");
        button.SetCurrentValue(Control.ForegroundProperty, _pulseBrush);
        _pulseBrush.BeginAnimation(SolidColorBrush.ColorProperty, color);
        button.BeginAnimation(UIElement.OpacityProperty, opacity);
    }

    private static void ConfigurePulse(Timeline pulse)
    {
        pulse.AutoReverse = true;
        pulse.RepeatBehavior = RepeatBehavior.Forever;
        pulse.AccelerationRatio = 0.5;
        pulse.DecelerationRatio = 0.5;
    }

    private void StopPulse()
    {
        if (_pulseBrush is null)
            return;

        _pulseBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _pulseBrush = null;

        AssociatedObject.BeginAnimation(UIElement.OpacityProperty, null);
        AssociatedObject.InvalidateProperty(Control.ForegroundProperty);
        AssociatedObject.InvalidateProperty(FrameworkElement.ToolTipProperty);
    }
}
