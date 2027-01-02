using System.Globalization;
using System.Windows.Data;
using SeedBomb.ViewModels;

namespace SeedBomb.Converters;

/// <summary>True when the bound row is a <see cref="ColumnGroupHeader"/>.</summary>
[ValueConversion(typeof(object), typeof(bool))]
public sealed class IsColumnGroupHeaderConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ColumnGroupHeader;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
