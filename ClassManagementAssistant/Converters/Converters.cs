using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ClassManagementAssistant.Converters;

/// <summary>bool → Visibility（true 可见）</summary>
public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility.Visible;
}

/// <summary>bool → Visibility（true 隐藏）</summary>
public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is not Visibility.Visible;
}

/// <summary>数量为 0 时折叠（用于空状态提示）</summary>
public class ZeroToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var n = value switch
        {
            int i => i,
            long l => (int)l,
            double d => (int)d,
            _ => 0
        };
        var invert = parameter as string == "invert";
        var empty = n == 0;
        if (invert) empty = !empty;
        return empty ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>分值 → 颜色（正绿负红）</summary>
public class ScoreToBrushConverter : IValueConverter
{
    private static readonly Brush Positive = new SolidColorBrush(Color.FromRgb(0x22, 0xC0, 0x8A));
    private static readonly Brush Negative = new SolidColorBrush(Color.FromRgb(0xFF, 0x5F, 0x6D));
    private static readonly Brush Neutral = new SolidColorBrush(Color.FromRgb(0x7C, 0x83, 0x99));

    static ScoreToBrushConverter()
    {
        Positive.Freeze();
        Negative.Freeze();
        Neutral.Freeze();
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var n = System.Convert.ToInt32(value ?? 0);
        return n > 0 ? Positive : n < 0 ? Negative : Neutral;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>分值 → 带正号的字符串</summary>
public class SignedNumberConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var n = System.Convert.ToInt32(value ?? 0);
        return n > 0 ? $"+{n}" : n.ToString();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>库存 -1 → 不限量</summary>
public class StockTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var n = System.Convert.ToInt32(value ?? 0);
        return n < 0 ? "不限量" : $"库存 {n}";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>空字符串 → 折叠</summary>
public class EmptyStringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>比较参数与当前值是否相等 → Visibility（用于多选工具条的显隐）</summary>
public class EqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => Equals(value?.ToString(), parameter?.ToString()) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>导航选中态：SelectedNav 字符串 ↔ RadioButton.IsChecked</summary>
public class NavSelectedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => Equals(value?.ToString(), parameter?.ToString());

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is string key) return key;
        return Binding.DoNothing;
    }
}
