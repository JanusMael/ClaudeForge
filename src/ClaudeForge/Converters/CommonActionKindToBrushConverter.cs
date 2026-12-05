using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;
using Bennewitz.Ninja.ClaudeForge.ViewModels.Editors;

namespace Bennewitz.Ninja.ClaudeForge.Converters;

/// <summary>
/// Converts a <see cref="CommonActionKind"/> value to the chiclet brush
/// rendered behind the kind label in the Permissions › Common Actions
/// row template.  Looks up <c>common-action-brush-{kind}</c>, as the constant
/// <see cref="AppBrushKeys"/> names for that kind, from
/// application resources (defined in <c>Resources/CommonActionKindTheme.axaml</c>);
/// falls back to neutral grey on miss.
/// </summary>
/// <remarks>
/// Modeled on <see cref="ScopeToBrushConverter"/> so the resource-key
/// convention is consistent (<c>scope-brush-{id}</c> ↔
/// <c>common-action-brush-{kind}</c>) and the fallback behaviour is
/// identical.
/// <para>
/// A <c>MultiBinding</c> converter: the kind, then the element's <c>ActualThemeVariant</c>. See
/// <see cref="ThemedBrushLookup"/> for why the theme is bound rather than read.
/// </para>
/// </remarks>
public sealed class CommonActionKindToBrushConverter : IMultiValueConverter
{
    private static readonly IBrush FallbackBrush = new SolidColorBrush(Color.Parse("#9E9E9E"));

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        BrushFor(ThemedBrushLookup.ValueFrom(values), ThemedBrushLookup.ThemeFrom(values));

    /// <summary>The chiclet brush for <paramref name="kind"/> under <paramref name="theme"/>, else grey.</summary>
    public static IBrush BrushFor(object? kind, ThemeVariant? theme)
    {
        if (kind is not CommonActionKind k)
        {
            return FallbackBrush;
        }

        string key = k switch
        {
            CommonActionKind.Read => AppBrushKeys.CommonActionRead,
            CommonActionKind.Write => AppBrushKeys.CommonActionWrite,
            CommonActionKind.Network => AppBrushKeys.CommonActionNetwork,
            var _ => AppBrushKeys.CommonActionDestructive,
        };
        return ThemedBrushLookup.Find(key, theme) ?? FallbackBrush;
    }
}