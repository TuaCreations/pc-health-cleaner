using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PcHealth.Core.Health;

namespace PcHealth.App;

/// <summary>Colors a health status: green good, amber check, red fix, grey info.</summary>
public sealed class StatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var key = value switch
        {
            HealthStatus.Good => "Positive",
            HealthStatus.Warning => "Warning",
            HealthStatus.Problem => "Accent",
            _ => "Muted",
        };
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
