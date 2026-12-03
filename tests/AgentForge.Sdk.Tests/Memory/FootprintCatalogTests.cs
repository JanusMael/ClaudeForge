using Bennewitz.Ninja.AgentForge.Sdk.Memory;
using Bennewitz.Ninja.AgentForge.Testing;

namespace Bennewitz.Ninja.AgentForge.Sdk.Tests.Memory;

/// <summary>
/// Guards for <see cref="FootprintCategory"/> and <see cref="FootprintCatalog"/> as types: default,
/// cross-catalog equality, multi-root resolution, construction.
/// </summary>
/// <remarks>
/// Claude's catalog — its ids, order and contents — is pinned by the class of the same name in
/// <c>ClaudeForge.Sdk.Claude.Tests</c>, where those tests moved with the catalog in plans/00008
/// step 13c. These use the neutral test product's catalog.
/// </remarks>
public sealed class FootprintCatalogTests
{
    // ── A default category is not a category ─────────────────────────────

    [Fact]
    public void DefaultCategory_NamesNoCatalog_AndThrowsFromEveryMemberThatNeedsOne()
    {
        // ⛔ It was SessionTranscripts until plans/00008 step 13b, through a null catalog field read
        // as Claude's. Red if a null catalog is read as Claude's again.
        FootprintCategory none = default;

        Assert.Throws<InvalidOperationException>(() => none.Catalog);
        Assert.Throws<InvalidOperationException>(() => none.Definition);
        Assert.Throws<InvalidOperationException>(() => none.Id);
        Assert.Throws<InvalidOperationException>(() => none.IsInStandardBackup);
        Assert.Equal(FootprintCategory.NoCategoryText, none.ToString());
        Assert.NotEqual(NeutralTestArtifactLayout.Transcripts, none);
    }

    [Fact]
    public void ACategoryFromAnotherCatalog_IsNotEqualToADefaultOne()
    {
        // The other half of the same invariant: two catalogs' ordinal-0 categories are different
        // things, and equality must say so. Otherwise one product's category would silently
        // match another's transcripts and delete the wrong files.
        FootprintCatalog other = new(
        [
            new FootprintCategoryDefinition(
                Id: NeutralTestArtifactLayout.Transcripts.Id,
                Sources: [FootprintSource.Directory("data", "sessions")],
                Anchor: FootprintSource.Directory("data", "sessions"),
                IsInStandardBackup: false),
        ]);

        MessageAssert.NotEqual(NeutralTestArtifactLayout.Transcripts, other.CategoryAt(0),
            "Same ordinal and same id, different catalog — these are not the same category.");
    }

    // ── Multi-root resolution, the reason the indirection exists ───────────

    [Fact]
    public void ACategoryCanSpanRootsAProductSupplies()
    {
        // The shape OpenCode needs: its footprint spans four unrelated XDG roots, and the largest
        // item on disk sits under a different root from the only irreplaceable one.
        FootprintRoots roots = new(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["config"] = Path.Combine("/home", "u", ".config", "opencode"),
            ["cache"] = Path.Combine("/home", "u", ".cache", "opencode"),
        });

        Assert.Equal(
            Path.Combine("/home", "u", ".config", "opencode", "node_modules"),
            FootprintSource.Directory("config", "node_modules").Resolve(roots));

        Assert.Equal(
            Path.Combine("/home", "u", ".cache", "opencode", "models.json"),
            FootprintSource.File("cache", "models.json").Resolve(roots));
    }

    [Fact]
    public void ASourceNamingAnUnsuppliedRoot_ResolvesToNull_RatherThanThrowing()
    {
        // ⚠ Null, not throw. GetStatsAsync walks every category in one pass, so a throw here would
        // take out the whole page over one mis-keyed catalog entry.
        FootprintRoots roots = FootprintRoots.Single(FootprintRoots.Home, "/profile/.claude");

        Assert.Null(FootprintSource.Directory("state", "locks").Resolve(roots));
    }

    [Fact]
    public void RelativePathsUsesForwardSlashes_AndLandOnThePlatformSeparator()
    {
        // Catalog entries read the same on every platform; Path.Combine puts them on the
        // platform's own separator. Never concatenate with a literal separator.
        FootprintRoots roots = FootprintRoots.Single(FootprintRoots.Home, Path.Combine("/profile", ".claude"));

        Assert.Equal(
            Path.Combine("/profile", ".claude", "a", "b", "c"),
            FootprintSource.Directory(FootprintRoots.Home, "a/b/c").Resolve(roots));
    }

    [Fact]
    public void AnEmptyCatalog_IsRejectedAtConstruction()
    {
        Assert.Throws<ArgumentException>(() => _ = new FootprintCatalog([]));
    }
}
