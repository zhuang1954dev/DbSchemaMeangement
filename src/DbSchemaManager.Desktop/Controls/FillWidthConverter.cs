using System.Globalization;
using Avalonia.Data.Converters;

namespace DbSchemaManager.Desktop.Controls;

/// <summary>
/// 把可視寬度換算成欄位的最小寬度，讓表格內容較短時仍佔滿寬度，內容較長時撐開並左右捲動。
/// 參數格式「扣除寬度;比例;下限」，例如 "188;0.5;200"：(可視寬度 - 188) × 0.5，至少 200。
/// </summary>
public sealed class FillWidthConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var width = value is double w && double.IsFinite(w) ? w : 0;
        var parts = ((string)parameter!).Split(';');
        var offset = double.Parse(parts[0], CultureInfo.InvariantCulture);
        var ratio = double.Parse(parts[1], CultureInfo.InvariantCulture);
        var min = double.Parse(parts[2], CultureInfo.InvariantCulture);
        return Math.Max(min, Math.Floor((width - offset) * ratio));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
