using Bennewitz.Ninja.AgentForge.Sdk.Memory;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Memory;

/// <summary>
/// Pins Claude's footprint catalog, <see cref="ClaudeFootprint.Catalog"/>.
/// </summary>
/// <remarks>
/// <para>
/// ⛔ <b>These pin a compatibility surface, not an implementation.</b> The conversion from an
/// enum is only safe because the categories still equal the ones a service hands out, the order
/// is still the render order, and <c>ToString()</c> still returns the former enum member names.
/// Each of those failing is silent — a wrong label, a row in the wrong place, a mismatched
/// comparison — so each gets a test that names what breaks.
/// </para>
/// <para>
/// These lived in <c>AgentForge.Sdk.Tests</c> as tests of <c>FootprintCatalog.Default</c> until
/// plans/00008 step 13c moved the catalog here. The tests of the catalog type stay there.
/// </para>
/// </remarks>
public sealed class FootprintCatalogTests
{
    [Fact]
    public void CategoriesFromTheDefaultCatalog_EqualTheStatics()
    {
        // Without the null normalisation in CategoryAt, a category handed out by a service holding
        // an explicit ClaudeFootprint.Catalog would compare UNEQUAL to the static of the same
        // name — and every call site naming a static would look independently broken.
        Assert.Equal(ClaudeFootprint.Todos, ClaudeFootprint.Catalog.CategoryAt(5));
        Assert.Equal(ClaudeFootprint.SessionMetadata, ClaudeFootprint.Catalog.CategoryAt(1));
    }

    [Fact]
    public void DefaultCatalog_KeepsTheFormerEnumsOrderAndNames()
    {
        // ⛔ Declaration order was load-bearing for the enum: the footprint table renders in it,
        // because the old code iterated Enum.GetValues which returns declaration order.
        string[] expected =
        [
            "SessionTranscripts",
            "SessionMetadata",
            "PromptHistory",
            "BashCommandLog",
            "CostTrackerLog",
            "Todos",
            "FileEditHistory",
        ];

        MessageAssert.SequenceEqual(
            expected,
            ClaudeFootprint.All.Select(c => c.ToString()).ToArray(),
            "ToString() is consumed as data — these are the former enum member names, in order.");
    }

    [Fact]
    public void DefaultCatalog_IdsAreStable()
    {
        // The ids key the app's resx label lookup. Renaming one silently drops a category's label
        // to its ToString() fallback, which looks like a translation gap rather than a rename.
        string[] expected =
        [
            "session-transcripts",
            "session-metadata",
            "prompt-history",
            "bash-command-log",
            "cost-tracker-log",
            "todos",
            "file-edit-history",
        ];

        Assert.Equal(expected, ClaudeFootprint.All.Select(c => c.Id).ToArray());
    }

    [Fact]
    public void SessionMetadata_CoversThreeDirectories_ButRevealsTheirParent()
    {
        // ⚠ The anchor is deliberately NOT Sources[0]: a reveal must show all three siblings at
        // once, so it points at ~/.claude rather than at ~/.claude/sessions.
        FootprintCategoryDefinition definition = ClaudeFootprint.SessionMetadata.Definition;
        FootprintRoots roots = FootprintRoots.Single(FootprintRoots.Home, Path.Combine("/profile", ".claude"));

        Assert.Equal(3, definition.Sources.Count);
        MessageAssert.SameElements(
            new[] { "sessions", "session-data", "session-env" },
            definition.Sources.Select(s => s.RelativePath).ToArray());

        MessageAssert.Equal(
            Path.Combine("/profile", ".claude"),
            definition.Anchor.Resolve(roots),
            "SessionMetadata reveals the parent so all three siblings are visible.");
    }

    [Fact]
    public void OnlySessionTranscripts_IsExcludedFromTheStandardBackup()
    {
        // Mirrors BackupEngine.ShouldSkipHomeSubdir: ~/.claude/projects is the one subdirectory
        // Standard mode skips. If a skip rule is added there, this test is the tripwire.
        FootprintCategory[] excluded =
            [.. ClaudeFootprint.All.Where(c => !c.IsInStandardBackup)];

        Assert.Equal(new[] { ClaudeFootprint.SessionTranscripts }, excluded);
    }

    [Fact]
    public void TryGetById_FindsACategory_AndReturnsNullForAnUnknownId()
    {
        Assert.Equal(ClaudeFootprint.Todos, ClaudeFootprint.Catalog.TryGetById("todos"));
        MessageAssert.Null(ClaudeFootprint.Catalog.TryGetById("Todos"), "Ids are ordinal machine keys.");
        Assert.Null(ClaudeFootprint.Catalog.TryGetById("no-such-category"));
    }
}
