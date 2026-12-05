using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Settings;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;
using Bennewitz.Ninja.AgentForge.Core.Settings;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.ClaudeForge.Converters;

/// <summary>
/// Converts a scope value to a colored brush for the scope badge. Accepts either
/// an <see cref="IEditorScope"/> (editor abstraction) or a <see cref="ConfigScope"/>
/// enum value (used by <c>EffectivePropertyRow</c>).
/// Looks up <c>scope-brush-{id}</c> from application resources, through the constant
/// <see cref="AppBrushKeys"/> names for that id; falls back to grey.
/// </summary>
/// <remarks>
/// A <c>MultiBinding</c> converter: the scope, then the element's <c>ActualThemeVariant</c>. See
/// <see cref="ThemedBrushLookup"/> for why the theme is bound rather than read.
/// </remarks>
public sealed class ScopeToBrushConverter : IMultiValueConverter
{
    private static readonly IBrush FallbackBrush = new SolidColorBrush(Color.Parse("#9E9E9E"));

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        BrushFor(ThemedBrushLookup.ValueFrom(values), ThemedBrushLookup.ThemeFrom(values));

    /// <summary>The badge brush for <paramref name="scope"/> under <paramref name="theme"/>, else grey.</summary>
    public static IBrush BrushFor(object? scope, ThemeVariant? theme)
    {
        string? id = scope switch
        {
            IEditorScope s => s.Id,
            ConfigScope cs => ConfigScopeId(cs),
            var _ => null,
        };

        // Claude's four scope ids. Any other id has no badge colour and takes the grey, as the
        // interpolated key this replaced did by finding nothing. One lookup per arm, because
        // CodeQuality's BNCQ1011 does not narrow a nullable key past an `is null` test.
        IBrush? found = id switch
        {
            "managed" => ThemedBrushLookup.Find(AppBrushKeys.ScopeManaged, theme),
            "user" => ThemedBrushLookup.Find(AppBrushKeys.ScopeUser, theme),
            "project" => ThemedBrushLookup.Find(AppBrushKeys.ScopeProject, theme),
            "local" => ThemedBrushLookup.Find(AppBrushKeys.ScopeLocal, theme),
            var _ => null,
        };

        return found ?? FallbackBrush;
    }

    /// <summary>
    /// Map a <see cref="ConfigScope"/> enum to the lowercase id used in
    /// <c>scope-brush-*</c> resource keys (see <c>ScopeTheme.axaml</c>).
    /// </summary>
    internal static string ConfigScopeId(ConfigScope scope)
    {
        // The switch this replaces listed the four scopes explicitly and then fell back to
        // exactly this expression, so every arm was already returning what the fallback
        // returns. ConfigScope.ToString() is the single source of that name — see its
        // remarks, which pin the strings precisely because this lookup consumes them.
        return scope.ToString().ToLowerInvariant();
    }
}