using Bennewitz.Ninja.ScopedEditors.Abstractions;
using Bennewitz.Ninja.ScopedEditors.AvaloniaUI.Themes;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// The resource key the ScopedEditors package colours each severity by, in the package's own constants, so
/// that a test asserts against the string the running app looks up and not a second copy of it.
/// </summary>
internal static class SeverityKeys
{
    /// <summary>The key of <paramref name="severity"/>. Throws for a severity the package has added since.</summary>
    internal static string For(AppSeverity severity) => severity switch
    {
        AppSeverity.Critical => EditorColors.AppSeverityCriticalBrush,
        AppSeverity.Caution => EditorColors.AppSeverityCautionBrush,
        AppSeverity.Info => EditorColors.AppSeverityInfoBrush,
        AppSeverity.Neutral => EditorColors.AppSeverityNeutralBrush,
        var _ => throw new ArgumentOutOfRangeException(nameof(severity), severity,
            "The package has a severity these tests do not know. Add its key here, and declare the key "
            + "in App.axaml for Light and for Dark."),
    };
}
