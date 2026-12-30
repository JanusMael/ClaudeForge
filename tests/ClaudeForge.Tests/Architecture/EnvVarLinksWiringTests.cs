using System.Text.RegularExpressions;
using Bennewitz.Ninja.ClaudeForge.ViewModels;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// The environment variables that settings' descriptions name are links that say what the variable is for
/// and go to it.
/// </summary>
/// <remarks>
/// ⛔ The package shows a name as plain text until the host sets <c>LinkifiedTextBlock.EnvVarLinks</c>, with
/// no error and no log line, and no test can build <c>MainWindow</c>. So the binding is read from its markup.
/// </remarks>
public sealed class EnvVarLinksWiringTests
{
    [Fact]
    public void TheMainWindowGivesEveryDescriptionItsLinks()
    {
        string path = Path.Combine(FindRepoRoot(), "src", "ClaudeForge", "Views", "MainWindow.axaml");
        string markup = Regex.Replace(File.ReadAllText(path), "<!--.*?-->", " ", RegexOptions.Singleline);
        string root = markup[..markup.IndexOf('>', StringComparison.Ordinal)];

        MessageAssert.Contains(
            $"LinkifiedTextBlock.EnvVarLinks=\"{{Binding {nameof(MainWindowViewModel.EnvVarLinks)}}}\"", root,
            "MainWindow's root element does not bind LinkifiedTextBlock.EnvVarLinks, so the variables that "
            + "descriptions name are plain text.");
    }

    [Fact]
    public void ALinkDescribesTheVariablesTheAppKnows_AndNavigatesByName()
    {
        List<string> shown = [];
        EnvVarLinks links = new(shown.Add);

        Assert.False(string.IsNullOrWhiteSpace(links.Describe("ANTHROPIC_API_KEY")));
        Assert.Null(links.Describe("NOT_A_VARIABLE_1"));

        links.Navigate("ANTHROPIC_API_KEY");
        Assert.Equal(["ANTHROPIC_API_KEY"], shown);
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ClaudeForge.slnx")))
        {
            dir = dir.Parent;
        }

        MessageAssert.NotNull(dir, "could not locate the repository root (ClaudeForge.slnx)");
        return dir.FullName;
    }
}
