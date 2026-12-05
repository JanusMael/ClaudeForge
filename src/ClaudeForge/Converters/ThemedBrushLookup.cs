using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Bennewitz.Ninja.ClaudeForge.Converters;

/// <summary>
/// The themed resource lookup behind the brush converters, with the theme passed in.
/// </summary>
/// <remarks>
/// <para>
/// ⛔ <b>The theme comes from the binding, never from <see cref="Application.ActualThemeVariant"/>.</b>
/// That getter checks the thread and throws off the UI thread (CodeQuality's <c>BNCQ3006</c>), so a
/// converter that read it failed wherever it was called outside a binding. Each view now binds the
/// element's own <c>ActualThemeVariant</c> as a <c>MultiBinding</c>'s second value, which also
/// re-runs the converter when the theme changes; the old lookup resolved once.
/// </para>
/// <para>
/// The resource dictionary itself reads fine on any thread, so the lookup still goes through
/// <see cref="Application.Current"/>.
/// </para>
/// </remarks>
internal static class ThemedBrushLookup
{
    /// <summary>The brush under <paramref name="key"/> for <paramref name="theme"/>, or <c>null</c>.</summary>
    /// <remarks>
    /// A <c>null</c> theme finds only keys outside <c>ThemeDictionaries</c>, so a themed key then
    /// misses and the caller's fallback applies.
    /// </remarks>
    internal static IBrush? Find([ResourceKey(typeof(AppBrushKeys))] string key, ThemeVariant? theme) =>
        Application.Current is { } app
        && app.Resources.TryGetResource(key, theme, out object? res)
        && res is IBrush brush
            ? brush
            : null;

    /// <summary>The bound value: a <c>MultiBinding</c>'s first value.</summary>
    internal static object? ValueFrom(IList<object?> values) => values.Count > 0 ? values[0] : null;

    /// <summary>The bound theme: a <c>MultiBinding</c>'s second value, when it is one.</summary>
    internal static ThemeVariant? ThemeFrom(IList<object?> values) =>
        values.Count > 1 ? values[1] as ThemeVariant : null;
}
