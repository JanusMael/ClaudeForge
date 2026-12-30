using System.Text.RegularExpressions;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Architecture;

/// <summary>
/// Every surface that renders a danger-annotated view-model must render its severity.
/// </summary>
/// <remarks>
/// <para>
/// ⛔⛔ <b>The view-model half and the markup half never reference each other.</b> The classifier
/// can be perfectly wired — and asserted green by the table, wiring and search tests — while a
/// template simply does not bind it. The result is a Critical setting rendering as an ordinary
/// row, and nothing goes red. This is the same two-independent-halves shape as a factory arm
/// without a matching <c>App.axaml</c> DataTemplate, and it gets the same treatment: read the
/// markup.
/// </para>
/// <para>
/// ⚠ <b>Both apps keep their own copy of the property wrapper.</b> OpenCodeForge renders the
/// shared one, which since plans/00005 ships in the <c>Bennewitz.Ninja.ScopedEditors.Avalonia</c>
/// package and is no longer source in this repository; ClaudeForge has its own under
/// <c>src/ClaudeForge/Controls/</c>. A "shared library" fix does not reach both apps, and
/// that asymmetry has already produced one live defect in this area — which is why the surfaces
/// here are DISCOVERED by their <c>x:DataType</c> rather than listed.
/// </para>
/// <para>
/// Reads source TEXT rather than loading AXAML, matching <c>ItemsSourceBoundTabsTests</c>: the
/// markup lives in several app assemblies and this test project references only some of them, so
/// a reflection- or loader-based scan would silently skip what it could not load.
/// </para>
/// </remarks>
public sealed class DangerSurfaceMarkupTests
{
    /// <summary>
    /// A kind of danger surface: how to recognise its templates, and how many must exist.
    /// </summary>
    /// <param name="DataType">
    /// The <c>x:DataType</c> suffix every such template declares. This is the discovery key
    /// because compiled bindings require it — a file binding these members without declaring the
    /// type would not compile.
    /// </param>
    /// <param name="Minimum">
    /// How many files must be found. A discovery scan that matches nothing passes vacuously,
    /// which is worse than no test: the zero gets quoted as evidence the surfaces are fine.
    /// </param>
    /// <param name="DelegatesTo">
    /// A control that already renders this surface's severity. A template whose job is to HOST
    /// that control satisfies the requirement by composition rather than by binding the members
    /// itself — <c>SettingsPageHost</c> and <c>GroupPropertiesView</c> declare the item type and
    /// then hand the row to <c>PropertyEditorWrapper</c>.
    /// <para>
    /// ⚠ <b>This is an escape hatch, and it is sound only because the delegate target is itself
    /// under guard here</b> (the minimum count below, plus
    /// <see cref="BothPropertyWrappersRenderTheIsDangerNowBanner"/>). A previous guard in this
    /// repo shipped a hatch resting on an unverified belief and would have vouched for a
    /// navigation tree that announced nothing — a hatch needs the thing it defers to to be
    /// checked, not assumed.
    /// </para>
    /// </param>
    private sealed record Surface(string DataType, int Minimum, string Description, string? DelegatesTo = null);

    private static readonly Surface[] Surfaces =
    [
        new("PropertyEditorViewModel", 2,
            "the settings row (both apps keep their own PropertyEditorWrapper)",
            DelegatesTo: "PropertyEditorWrapper"),
        // TWO-APP GUARD NARROWED — plans/00003 Phase 0. Was 2, "both apps render results"; only
        // ClaudeForge's MainWindow.axaml remains. Restore 2 when OpenCodeForge rejoins.
        new("SearchResultViewModel", 1, "a search hit (ClaudeForge's results list)"),
        // ⚠ ClaudeForge renders effective values TWICE — the group editor's Effective tab and the
        // standalone Effective Settings page — from the same row type through two unrelated
        // producers. OpenCodeForge draws no tab strip and hosts no such page, so both files are
        // ClaudeForge's; the minimum is 2 because a fix applied to one of them is the exact
        // failure this discovery-driven scan exists to catch.
        new("EffectivePropertyRow", 2,
            "an effective-value row (the group's Effective tab and the standalone page)"),
        // ⚠ Minimum 1: only ClaudeForge has a save dialog. OpenCodeForge has no
        // ISaveChangesPrompt or SaveDialogBuilder reference anywhere, which is why this surface
        // could not be built until Claude got a table.
        new("SaveChangeEntryViewModel", 1, "a pending change in the save-confirmation dialog"),
    ];

    /// <summary>
    /// What a template must bind. Both, not either: the glyph without the accessible text is a
    /// sighted-only signal, and the accessible text without the glyph is invisible.
    /// </summary>
    private static readonly string[] RequiredBindings = ["HasDangerSeverity", "DangerAccessibleText"];

    [Fact]
    public void EveryDangerSurfaceRendersItsSeverity()
    {
        string repoRoot = FindRepoRoot();
        List<string> problems = [];

        foreach (Surface surface in Surfaces)
        {
            List<string> found = [];

            foreach ((string relative, string text) in AxamlFiles(repoRoot))
            {
                if (!Regex.IsMatch(text, $@"x:DataType\s*=\s*""[^""]*:{Regex.Escape(surface.DataType)}"""))
                {
                    continue;
                }

                found.Add(relative);

                // Hosting the control that draws the severity is a valid way to render it.
                //
                // ⚠ The element carries an xmlns PREFIX that differs per file — `controls:` in
                // ClaudeForge, `lecontrols:` in OpenCodeForge — so a plain "<Name" test matches
                // none of them and the hatch never opens.
                //
                // ⛔⛔ A FILE CANNOT DELEGATE TO ITSELF, and this exclusion is load-bearing.
                // Both wrappers render nested object children by RECURSING into
                // `<ctrl:PropertyEditorWrapper />`, so without this the hatch opens for the very
                // two files it exists to check — a guard that vouches for its own subject.
                // Caught by canary C21, which removed the dot from ClaudeForge's wrapper and the
                // guard stayed green. This repo has shipped that shape of hole before.
                if (surface.DelegatesTo is { } control
                    && !Regex.IsMatch(text, $@"x:Class\s*=\s*""[^""]*\.{Regex.Escape(control)}""")
                    && Regex.IsMatch(text, $@"<\w+:{Regex.Escape(control)}\b"))
                {
                    continue;
                }

                string[] missing = RequiredBindings
                    .Where(binding => !text.Contains(binding, StringComparison.Ordinal))
                    .ToArray();

                if (missing.Length > 0)
                {
                    problems.Add(
                        $"{relative} renders {surface.Description} without its severity — "
                        + $"missing {string.Join(", ", missing)}");
                }
            }

            Assert.True(found.Count >= surface.Minimum,
                $"expected at least {surface.Minimum} template(s) with "
                + $"x:DataType=\"…:{surface.DataType}\", found {found.Count} "
                + $"({string.Join(", ", found)}). The discovery pattern has stopped matching and "
                + "this test is no longer checking anything.");
        }

        Assert.True(problems.Count == 0,
            $"{problems.Count} danger surface(s) render without severity:\n  "
            + string.Join("\n  ", problems)
            + "\n\nA row with no dot tells the user the setting is unremarkable. Bind "
            + "HasDangerSeverity (visibility) and DangerAccessibleText (HelpText + tooltip).");
    }

    /// <summary>
    /// ⛔ <c>AutomationProperties.Name</c> is IGNORED on a <c>TextBlock</c> — the <c>Text</c>
    /// always wins — so a severity glyph annotated that way announces the glyph character and
    /// nothing else. Measured via UIA; see XamlQuality's <c>docs/avalonia-gotchas.md</c>.
    /// </summary>
    [Fact]
    public void TheSeverityGlyphIsAnnotatedWithHelpTextNotName()
    {
        string repoRoot = FindRepoRoot();
        List<string> offenders = [];
        int checkedFiles = 0;

        foreach ((string relative, string text) in AxamlFiles(repoRoot))
        {
            if (!text.Contains("DangerAccessibleText", StringComparison.Ordinal))
            {
                continue;
            }

            checkedFiles++;
            if (Regex.IsMatch(text, @"AutomationProperties\.Name\s*=\s*""\{Binding DangerAccessibleText\}"""))
            {
                offenders.Add(relative);
            }
        }

        // TWO-APP GUARD NARROWED — plans/00003 Phase 0. Was 7; one of the two search templates was
        // OpenCodeForge's. Restore it when OpenCodeForge rejoins.
        // LIBRARY GUARD NARROWED — plans/00005. Was 6; the shared PropertyEditorWrapper moved to the
        // Bennewitz.Ninja.ScopedEditors package, and no markup scan there checks it yet. Restore that
        // coverage IN THAT REPOSITORY — the file is not coming back here as source. See PROGRESS.md.
        Assert.True(checkedFiles >= 5,
            $"only {checkedFiles} file(s) mention DangerAccessibleText; ClaudeForge's wrapper, one search "
            + "template, two effective-value grids and the save dialog carry it, so the scan has "
            + "lost its subjects and would pass without checking anything.");

        Assert.True(offenders.Count == 0,
            "AutomationProperties.Name is ignored on a TextBlock (its Text wins), so these "
            + $"annotations announce nothing:\n  {string.Join("\n  ", offenders)}\n\n"
            + "Use AutomationProperties.HelpText. Do not wrap the glyph to work around it — a "
            + "Border and a ContentControl both get no automation peer at all.");
    }

    /// <summary>
    /// The wrapper must carry the banner, not just the dot.
    /// </summary>
    /// <remarks>
    /// ⚠ The dot and the banner answer different questions — the tier versus "the value held
    /// right now is the unsafe one" — so a wrapper carrying only the dot silently drops the
    /// warning that matters most, on the rows where something is actually wrong.
    /// </remarks>
    [Fact]
    public void ThePropertyWrapperRendersTheIsDangerNowBanner()
    {
        string repoRoot = FindRepoRoot();

        List<string> wrappers = [.. AxamlFiles(repoRoot)
            .Where(f => Path.GetFileName(f.Relative).Equals("PropertyEditorWrapper.axaml", StringComparison.Ordinal))
            .Select(f => f.Relative)];

        // LIBRARY GUARD NARROWED — plans/00005. Was 2; the shared wrapper moved to the
        // Bennewitz.Ninja.ScopedEditors package. Its banner is unguarded until that repository
        // scans it — see PROGRESS.md. Exactly 1 still fails loudly if ClaudeForge's copy disappears.
        MessageAssert.Equal(1, wrappers.Count,
            $"expected exactly 1 PropertyEditorWrapper.axaml file (ClaudeForge's own), "
            + $"found {wrappers.Count}: "
            + string.Join(", ", wrappers));

        List<string> missing = [.. AxamlFiles(repoRoot)
            .Where(f => wrappers.Contains(f.Relative))
            .Where(f => !f.Text.Contains("IsDangerNow", StringComparison.Ordinal))
            .Select(f => f.Relative)];

        Assert.True(missing.Count == 0,
            $"wrapper(s) with no IsDangerNow banner: {string.Join(", ", missing)}. The dot alone "
            + "says the setting matters; only the banner says the current value is wrong.");
    }

    /// <summary>
    /// The banner is the package's template, shown for the whole assessment, so the wrapper has to
    /// present the assessment itself: with <c>Danger.Severity</c> it would draw a lone glyph.
    /// </summary>
    [Fact]
    public void TheBannerPresentsTheWholeAssessment()
    {
        string wrapper = AxamlFiles(FindRepoRoot())
            .Single(f => f.Relative.EndsWith("/PropertyEditorWrapper.axaml", StringComparison.Ordinal)).Text;

        Assert.True(
            Regex.IsMatch(wrapper, @"<ContentControl\s[^>]*Content=""\{Binding Danger\}""[^>]*IsVisible=""\{Binding IsDangerNow\}"""),
            "PropertyEditorWrapper.axaml has no ContentControl that shows {Binding Danger} while IsDangerNow");
    }

    /// <summary>
    /// A severity's class is on the package's banner too, so a style of this app's that names the class
    /// alone restyles the banner: a fill meant for the Essentials dot would paint the warning over.
    /// </summary>
    [Fact]
    public void AStyleForASeverityIsHeldToTheDotItIsFor()
    {
        string[] selectors =
        [
            .. AxamlFiles(FindRepoRoot())
                .SelectMany(f => Regex.Matches(f.Text, @"Selector\s*=\s*""(?<s>[^""]*\.Severity(?:Critical|Caution|Info|Neutral)\b[^""]*)"""))
                .Select(m => m.Groups["s"].Value),
        ];

        Assert.Equal(
            ["Border.SeverityDot.SeverityCaution", "Border.SeverityDot.SeverityCritical",
             "Border.SeverityDot.SeverityInfo", "Border.SeverityDot.SeverityNeutral"],
            selectors.Order(StringComparer.Ordinal));
    }

    private static IEnumerable<(string Relative, string Text)> AxamlFiles(string repoRoot)
    {
        foreach (string path in Directory.EnumerateFiles(
                     Path.Combine(repoRoot, "src"), "*.axaml", SearchOption.AllDirectories))
        {
            // Build output can hold copies of the markup; scanning those would double-count and
            // could vouch for a stale copy after the real file regressed.
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            yield return (
                Path.GetRelativePath(repoRoot, path).Replace('\\', '/'),
                StripXmlComments(File.ReadAllText(path)));
        }
    }

    /// <summary>
    /// Markup only. ⛔ Every check here is a text search, and the files document the very
    /// bindings they check in their own comments — <c>PropertyEditorWrapper.axaml</c> names
    /// <c>DangerAccessibleText</c> in the comment above its banner. Measured 2026-09-23: with
    /// all three <c>{Binding DangerAccessibleText}</c> removed, the comment kept this class green.
    /// </summary>
    private static string StripXmlComments(string text) =>
        Regex.Replace(text, "<!--.*?-->", " ", RegexOptions.Singleline);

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
