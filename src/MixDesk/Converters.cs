using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using MixDesk.Controls;

namespace MixDesk;

/// <summary>True when the bound value's text equals the parameter (screen page, latency key …).</summary>
public sealed class EqualsConverter : IValueConverter
{
    public bool ToVisibility { get; set; }
    public object Convert(object value, Type t, object parameter, CultureInfo c)
    {
        bool eq = string.Equals(System.Convert.ToString(value, CultureInfo.InvariantCulture), parameter as string, StringComparison.OrdinalIgnoreCase);
        return ToVisibility ? (eq ? Visibility.Visible : Visibility.Collapsed) : eq;
    }
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => DependencyProperty.UnsetValue;
}

public sealed class FormatConverter : IValueConverter
{
    public object Convert(object value, Type t, object parameter, CultureInfo c) =>
        Gfx.FormatValue(parameter as string ?? "db", System.Convert.ToDouble(value, CultureInfo.InvariantCulture));
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => DependencyProperty.UnsetValue;
}

public sealed class BoolVisConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object parameter, CultureInfo c) => (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => DependencyProperty.UnsetValue;
}

public sealed class NullVisConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object parameter, CultureInfo c) => (value == null) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => DependencyProperty.UnsetValue;
}