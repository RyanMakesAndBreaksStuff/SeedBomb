using System.Globalization;
using System.Windows.Data;
using SeedBomb.Services.Ui;
using Wpf.Ui.Controls;

namespace SeedBomb.Converters;

/// <summary>Maps a <see cref="RunOutcomeGlyph"/> to its WPF-UI icon.</summary>
[ValueConversion(typeof(RunOutcomeGlyph), typeof(SymbolRegular))]
public sealed class RunOutcomeGlyphConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        RunOutcomeGlyph.Warning => SymbolRegular.Warning24,
        RunOutcomeGlyph.Error => SymbolRegular.ErrorCircle24,
        _ => SymbolRegular.CheckmarkCircle24,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
