using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ImoutoRebirth.Navigator.Converters;

public class WindowTitleIsLightConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values[0] is not bool isActive || values[isActive ? 1 : 2] is not SolidColorBrush brush)
            return false;

        var color = brush.Color;
        var luminance = 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB;

        return luminance >= 0.35;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
