using Bennewitz.Ninja.ClaudeForge.Converters;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.ClaudeForge.ViewModels;

/// <summary>
/// Makes the environment variables that settings' descriptions name into links: the tooltip says what the
/// variable is for, and a press shows it on the Environment page.
/// </summary>
/// <remarks>
/// ⚠ <c>MainWindow.axaml</c> binds one to <c>LinkifiedTextBlock.EnvVarLinks</c>, which every description in the
/// window inherits. Without that binding the names are plain text, with no error and no log line.
/// </remarks>
/// <param name="navigate">Shows the variable of the given name.</param>
internal sealed class EnvVarLinks(Action<string> navigate) : IEnvVarLinks
{
    /// <inheritdoc />
    public string? Describe(string name) => EnvVarTooltipConverter.GetDescription(name);

    /// <inheritdoc />
    public void Navigate(string name) => navigate(name);
}
