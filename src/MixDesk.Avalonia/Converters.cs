using System;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using MixDesk.Controls;

namespace MixDesk;

/// <summary>True when the bound value's text equals the parameter (screen page, latency key …).</summary>
public sealed class EqualsConverter : IValueConverter
{
    public static readonly EqualsConverter Instance = new();
    public object? Convert(object? value, Type t, object? parameter, CultureInfo c) =>
        string.Equals(System.Convert.ToString(value, CultureInfo.InvariantCulture), parameter as string, StringComparison.OrdinalIgnoreCase);
    public object? ConvertBack(object? value, Type t, object? parameter, CultureInfo c) => BindingOperations.DoNothing;
}

/// <summary>Formats a value like the console's displays: "db", "pan", "hz" … as parameter.</summary>
public sealed class FormatConverter : IValueConverter
{
    public static readonly FormatConverter Instance = new();
    public object? Convert(object? value, Type t, object? parameter, CultureInfo c)
    {
        try { return Gfx.FormatValue(parameter as string ?? "db", System.Convert.ToDouble(value, CultureInfo.InvariantCulture)); }
        catch { return ""; }
    }
    public object? ConvertBack(object? value, Type t, object? parameter, CultureInfo c) => BindingOperations.DoNothing;
}
