using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ImoutoRebirth.Navigator.Converters;

public class ContrastForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not SolidColorBrush brush)
            return Brushes.White;

        var contrastWithWhite = 1.05 / (Luminance(brush.Color) + 0.05);
        return contrastWithWhite >= 4.5 ? Brushes.White : Brushes.Black;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    public static double Luminance(Color color)
        => 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB;
}
