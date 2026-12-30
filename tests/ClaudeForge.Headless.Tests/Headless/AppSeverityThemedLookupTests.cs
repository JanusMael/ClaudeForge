using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Bennewitz.Ninja.ScopedEditors.Abstractions;
using Bennewitz.Ninja.ScopedEditors.AvaloniaUI.Themes;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Headless;

/// <summary>
/// Text given a severity is drawn in the colour THIS APP declares for it, in the theme on screen.
///
/// <para>
/// ⛔⛔ <b>Why this needs a headless app when the other severity tests do not.</b>
/// <c>AppSeverityTokenCoverageTests</c> proves the tokens are declared, by reading the AXAML as text.
/// The declaration is half the contract. Since ScopedEditors 2026.4.1230 the package declares the same
/// four keys in its own palette, <c>Themes/EditorColors.axaml</c>, and colours through a style for the
/// class <c>EditorClasses.Severity</c> gives. If the package's value were found first, or the class
/// were not given, the app would show a plausible colour that is not the one it chose, with nothing in
/// the log.
/// </para>
/// <para>
/// ⭐ So the package's own palette is loaded here, as the app loads it, and the sentinels match none of
/// its values: finding the package's colour, or none, fails the assertion instead of passing it.
/// </para>
/// <para>
/// ⚠ The dictionary and the palette are installed on the SHARED headless application and removed in a
/// <c>finally</c>. Leaving them behind would re-theme every later headless test in the assembly.
/// </para>
/// </summary>
public sealed class AppSeverityThemedLookupTests
{
    private static HeadlessUnitTestSession Session =>
        HeadlessUnitTestSession.GetOrStartForAssembly(Assembly.GetExecutingAssembly());

    private static readonly Uri Palette = new("avares://ScopedEditors.AvaloniaUI/Themes/EditorColors.axaml");

    /// <summary>The keys the package colours each severity by, one sentinel for each and each theme.</summary>
    private static readonly (AppSeverity Severity, string Key, string Light, string Dark)[] Sentinels =
    [
        (AppSeverity.Critical, EditorColors.AppSeverityCriticalBrush, "#010203", "#0A0B0C"),
        (AppSeverity.Caution, EditorColors.AppSeverityCautionBrush, "#111213", "#1A1B1C"),
        (AppSeverity.Info, EditorColors.AppSeverityInfoBrush, "#212223", "#2A2B2C"),
        (AppSeverity.Neutral, EditorColors.AppSeverityNeutralBrush, "#313233", "#3A3B3C"),
    ];

    [Fact]
    public Task ASeveritysTextTakesTheAppsColour_NotThePackages() => Session.Dispatch(() =>
    {
        Assert.Equal(Enum.GetValues<AppSeverity>().Order(), Sentinels.Select(s => s.Severity).Order());

        WithPaletteAndSentinels((app, window) =>
        {
            foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = variant;

                foreach ((AppSeverity severity, string key, string light, string dark) in Sentinels)
                {
                    TextBlock text = new() { Text = "x" };
                    EditorClasses.SetSeverity(text, severity);
                    window.Content = text;
                    Dispatcher.UIThread.RunJobs();

                    string expected = variant == ThemeVariant.Light ? light : dark;
                    MessageAssert.Equal(Color.Parse(expected), ColourOf(text),
                        $"{severity} under {variant}: expected the app's {key} ({expected}). The "
                        + "package's own value for the key was found first, or the severity's class "
                        + "no longer sets the text's colour.");
                }
            }
        });
    }, CancellationToken.None);

    /// <summary>
    /// Text already on screen follows a change of theme.
    /// </summary>
    /// <remarks>
    /// Reported once, 2026-09-14: a brush looked up as a binding ran kept its glyph in the colour of the
    /// theme it was built in, so one screen showed both palettes. The package's converters then tracked
    /// the theme themselves; its styles do it through their <c>DynamicResource</c>.
    /// </remarks>
    [Fact]
    public Task TextOnScreenFollowsAChangeOfTheme() => Session.Dispatch(() =>
        WithPaletteAndSentinels((app, window) =>
        {
            (AppSeverity severity, string _, string light, string dark) = Sentinels[0];
            app.RequestedThemeVariant = ThemeVariant.Light;

            TextBlock text = new() { Text = "x" };
            EditorClasses.SetSeverity(text, severity);
            window.Content = text;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse(light), ColourOf(text));

            app.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse(dark), ColourOf(text));
        }), CancellationToken.None);

    private static Color? ColourOf(TextBlock text) => (text.Foreground as ISolidColorBrush)?.Color;

    private static void WithPaletteAndSentinels(Action<Application, Window> check)
    {
        Application app = Application.Current
            ?? throw new InvalidOperationException("no Application in the headless session");

        ResourceDictionary light = [];
        ResourceDictionary dark = [];
        foreach ((AppSeverity _, string key, string ofLight, string ofDark) in Sentinels)
        {
            light[key] = new SolidColorBrush(Color.Parse(ofLight));
            dark[key] = new SolidColorBrush(Color.Parse(ofDark));
        }

        ResourceDictionary themed = [];
        themed.ThemeDictionaries[ThemeVariant.Light] = light;
        themed.ThemeDictionaries[ThemeVariant.Dark] = dark;

        StyleInclude palette = new(Palette) { Source = Palette };
        ThemeVariant? original = app.RequestedThemeVariant;
        app.Styles.Add(palette);
        app.Resources.MergedDictionaries.Add(themed);
        Window window = new();

        try
        {
            window.Show();
            check(app, window);
        }
        finally
        {
            window.Close();
            app.Resources.MergedDictionaries.Remove(themed);
            app.Styles.Remove(palette);
            app.RequestedThemeVariant = original;
        }
    }
}
