using System.IO;
using System.Linq;
using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.AgentForge.Sdk.Memory;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Memory;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Memory;

/// <summary>
/// Locks the scope-aware discovery contract for the editor pages
/// (see <c>docs/SKILLS-AGENTS-COMMANDS-PLAN.md</c>, group #2): User +
/// Project scopes are writable, Plugin scope is read-only, skills are
/// keyed by their parent directory name, and the front-matter
/// <c>description</c> surfaces as the list subtitle.
/// </summary>
public sealed class EditableMemoryServiceTests : IDisposable
{
    private string _sandbox = string.Empty;
    private string _project = string.Empty;

    public EditableMemoryServiceTests() => Setup();

    private void Setup()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), "claudetest_editmem_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandbox);
        PlatformPaths.TestUserProfileOverride = _sandbox;

        _project = Path.Combine(Path.GetTempPath(), "claudetest_editmem_proj_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_project);
    }

    private void Cleanup()
    {
        PlatformPaths.TestUserProfileOverride = null;
        foreach (string dir in new[] { _sandbox, _project })
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _ = ex;
            }
        }
    }

    public void Dispose()
    {
        Cleanup();
        GC.SuppressFinalize(this);
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private string Home => Path.Combine(_sandbox, ".claude");

    [Fact]
    public void Snapshot_UserScopeAgent_IsDiscoveredWritable()
    {
        WriteFile(Path.Combine(Home, "agents", "reviewer.md"),
            "---\nname: reviewer\ndescription: Reviews code\n---\n\nBody.\n");

        var entries = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty));

        EditableMemoryEntry agent = entries.Single(e => e.Category == UserMemoryCategory.Subagent);
        Assert.Equal("reviewer", agent.DisplayName);
        Assert.Equal(EditableMemoryScope.User, agent.Scope);
        Assert.True(agent.IsWritable, "User-scope agents must be writable.");
        MessageAssert.Equal("User", agent.Source, "User-scope source label is 'User'.");
        // Description is loaded lazily now (stat-only snapshot) — see LoadDescription tests.
    }

    [Fact]
    public void Snapshot_UserScopeSkill_DisplayNameIsParentDirectory()
    {
        WriteFile(Path.Combine(Home, "skills", "pdf-tools", "SKILL.md"),
            "---\nname: pdf-tools\ndescription: Work with PDFs\n---\n\nBody.\n");

        var entries = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty));

        EditableMemoryEntry skill = entries.Single(e => e.Category == UserMemoryCategory.Skill);
        MessageAssert.Equal("pdf-tools", skill.DisplayName,
            "A skill's display name is its parent directory, not the literal 'SKILL'.");
        Assert.Equal(EditableMemoryScope.User, skill.Scope);
        Assert.True(skill.IsWritable);
    }

    [Fact]
    public void Snapshot_UserScopeSlashCommand_IsDiscovered()
    {
        WriteFile(Path.Combine(Home, "commands", "summarise.md"),
            "---\ndescription: Summarise the PR\n---\n\nPrompt.\n");

        var entries = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty));

        EditableMemoryEntry cmd = entries.Single(e => e.Category == UserMemoryCategory.SlashCommand);
        Assert.Equal("summarise", cmd.DisplayName);
        Assert.Equal("User", cmd.Source);
    }

    [Fact]
    public void Snapshot_ProjectScope_DiscoveredWhenProjectRootGiven()
    {
        WriteFile(Path.Combine(_project, ".claude", "agents", "proj-agent.md"),
            "---\nname: proj-agent\n---\n\nBody.\n");

        // Without projectRoot → not found.
        Assert.False(EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty)).Any(e => e.DisplayName == "proj-agent"),
            "Project-scope artifacts must NOT appear when no projectRoot is passed.");

        // With projectRoot → found, Project scope, writable.
        EditableMemoryEntry entry = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty), _project)
            .Single(e => e.DisplayName == "proj-agent");
        Assert.Equal(EditableMemoryScope.Project, entry.Scope);
        Assert.True(entry.IsWritable, "Project-scope artifacts are writable.");
    }

    [Fact]
    public void Snapshot_PluginSkill_IsReadOnly()
    {
        // Plugin layout nests SKILL.md at varying depth; the walk is recursive.
        WriteFile(Path.Combine(Home, "plugins", "some-marketplace", "cool-plugin", "skills", "widget", "SKILL.md"),
            "---\nname: widget\ndescription: A plugin skill\n---\n\nBody.\n");

        EditableMemoryEntry skill = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty))
            .Single(e => e.Category == UserMemoryCategory.Skill && e.Scope == EditableMemoryScope.Plugin);

        Assert.Equal("widget", skill.DisplayName);
        Assert.False(skill.IsWritable, "Plugin-provided skills must be read-only.");
        MessageAssert.Equal("some-marketplace/cool-plugin", skill.Source,
            "Plugin source is the path segments under plugins/ before the skills/ dir.");
    }

    [Fact]
    public void Snapshot_PluginSkill_MarketplacesSegmentStripped()
    {
        // Claude Code installs marketplace plugins at plugins/marketplaces/<mkt>/<plugin>/…
        // The "marketplaces" directory level is an installation detail; the UI
        // should show "<mkt>/<plugin>", not "marketplaces/<mkt>/<plugin>".
        WriteFile(Path.Combine(Home, "plugins", "marketplaces", "acme-mkt", "cool-plugin", "skills", "widget", "SKILL.md"),
            "---\nname: widget\ndescription: A plugin skill\n---\n\nBody.\n");

        EditableMemoryEntry skill = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty))
            .Single(e => e.Category == UserMemoryCategory.Skill && e.Scope == EditableMemoryScope.Plugin);

        MessageAssert.Equal("acme-mkt/cool-plugin", skill.Source,
            "'marketplaces/' prefix must be stripped; only the marketplace name + plugin id are shown.");
    }

    [Fact]
    public void Snapshot_PluginAgentsAndCommands_AreReadOnly()
    {
        WriteFile(Path.Combine(Home, "plugins", "p", "agents", "pa.md"), "---\nname: pa\n---\n\nB.\n");
        WriteFile(Path.Combine(Home, "plugins", "p", "commands", "pc.md"), "---\ndescription: d\n---\n\nB.\n");

        var plugin = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty))
            .Where(e => e.Scope == EditableMemoryScope.Plugin)
            .ToList();

        Assert.Contains(plugin, e => e is { Category: UserMemoryCategory.Subagent, DisplayName: "pa", IsWritable: false });
        Assert.Contains(plugin, e => e is { Category: UserMemoryCategory.SlashCommand, DisplayName: "pc", IsWritable: false });
    }

    [Fact]
    public void Snapshot_AllThreeScopes_CoexistInOneSnapshot()
    {
        WriteFile(Path.Combine(Home, "agents", "user-a.md"), "---\nname: user-a\n---\n\nB.\n");
        WriteFile(Path.Combine(_project, ".claude", "agents", "proj-a.md"), "---\nname: proj-a\n---\n\nB.\n");
        WriteFile(Path.Combine(Home, "plugins", "x", "skills", "plug-s", "SKILL.md"), "---\nname: plug-s\n---\n\nB.\n");

        var entries = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty), _project);

        Assert.Contains(entries, e => e is { DisplayName: "user-a", Scope: EditableMemoryScope.User });
        Assert.Contains(entries, e => e is { DisplayName: "proj-a", Scope: EditableMemoryScope.Project });
        Assert.Contains(entries, e => e is { DisplayName: "plug-s", Scope: EditableMemoryScope.Plugin });
    }

    [Fact]
    public void Snapshot_NoClaudeDir_ReturnsEmpty_NeverThrows()
    {
        // Fresh sandbox with no ~/.claude content at all.
        var entries = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty));
        Assert.Empty(entries);
    }

    [Fact]
    public void LoadDescription_ReturnsFrontMatterDescription()
    {
        string path = Path.Combine(Home, "agents", "d.md");
        WriteFile(path, "---\nname: d\ndescription: The description\n---\n\nBody.\n");

        Assert.Equal("The description", EditableMemoryService.LoadDescription(path));
    }

    [Fact]
    public void LoadDescription_AbsentKey_ReturnsNull()
    {
        string path = Path.Combine(Home, "agents", "nd.md");
        WriteFile(path, "---\nname: nd\n---\n\nBody.\n");

        MessageAssert.Null(EditableMemoryService.LoadDescription(path),
            "Absent description front-matter key → null (UI shows '(no description)').");
    }

    [Fact]
    public void LoadDescription_MissingFile_ReturnsNull()
    {
        Assert.Null(EditableMemoryService.LoadDescription(Path.Combine(Home, "agents", "ghost.md")));
    }

    /// <summary>
    /// ⛔ Before block scalars were read, this returned the literal <c>"&gt;-"</c> as the row's
    /// subtitle — the shape 14 of the measured skills use.
    /// </summary>
    [Fact]
    public void LoadDescription_FoldedBlockScalar_ReturnsTheFoldedText()
    {
        string path = Path.Combine(Home, "agents", "folded.md");
        WriteFile(path,
            "---\nname: folded\ndescription: >-\n  Reviews code and\n  reports findings.\n---\n\nBody.\n");

        Assert.Equal("Reviews code and reports findings.",
            EditableMemoryService.LoadDescription(path));
    }

    /// <summary>
    /// ⚠ Clip chomping (a bare <c>&gt;</c>) legitimately ends the value in a newline. This is a
    /// one-line subtitle, so it is trimmed rather than inheriting it.
    /// </summary>
    [Fact]
    public void LoadDescription_ClipChompedBlockScalar_HasNoTrailingNewline()
    {
        string path = Path.Combine(Home, "agents", "clipped.md");
        WriteFile(path, "---\nname: clipped\ndescription: >\n  Reviews code.\n---\n\nBody.\n");

        MessageAssert.Equal("Reviews code.", EditableMemoryService.LoadDescription(path),
            "A subtitle must not carry the block scalar's trailing newline.");
    }

    [Fact]
    public void LoadDescription_EmptyBlockScalar_ReturnsNull()
    {
        string path = Path.Combine(Home, "agents", "empty-block.md");
        WriteFile(path, "---\nname: empty-block\ndescription: >-\n---\n\nBody.\n");

        MessageAssert.Null(EditableMemoryService.LoadDescription(path),
            "A block scalar with no body declares nothing — the row must show '(no description)', "
            + "not the marker.");
    }

    [Fact]
    public void Snapshot_IsStatOnly_DoesNotPopulateDescriptionEagerly()
    {
        // The entry record no longer carries a description — discovery is
        // stat-only.  This test documents that contract: callers must use
        // LoadDescription for the subtitle.  (Compile-time guarantee: the
        // record has no Description member; the assertion below pins Source.)
        WriteFile(Path.Combine(Home, "agents", "x.md"), "---\nname: x\ndescription: y\n---\n\nB.\n");
        EditableMemoryEntry e = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty)).Single(x => x.DisplayName == "x");
        Assert.Equal("User", e.Source);
    }

    [Fact]
    public void Snapshot_PluginWalk_SkipsNodeModules()
    {
        // A SKILL.md buried in node_modules must NOT be picked up — the walk
        // skips dependency dirs so it doesn't crawl a plugin's deps.
        WriteFile(Path.Combine(Home, "plugins", "p", "node_modules", "dep", "skills", "x", "SKILL.md"),
            "---\nname: x\n---\n\nB.\n");
        // A legit one at a normal depth IS found.
        WriteFile(Path.Combine(Home, "plugins", "p", "skills", "real", "SKILL.md"),
            "---\nname: real\n---\n\nB.\n");

        var skills = EditableMemoryService.Snapshot(ClaudeArtifactLayout.For(ClaudeEnvironment.Empty))
            .Where(e => e.Category == UserMemoryCategory.Skill)
            .Select(e => e.DisplayName)
            .ToList();

        Assert.Contains("real", skills);
        MessageAssert.DoesNotContain("x", skills, "node_modules must be skipped during the plugin walk.");
    }

    [Fact]
    public async Task ReadAsync_ReturnsContent_ThenNullForMissing()
    {
        string path = Path.Combine(Home, "agents", "r.md");
        WriteFile(path, "---\nname: r\n---\n\nHello.\n");

        string? content = await EditableMemoryService.ReadAsync(path, CancellationToken.None);
        Assert.NotNull(content);
        OrdinalAssert.Contains("Hello.", content!);

        string? missing = await EditableMemoryService.ReadAsync(
            Path.Combine(Home, "agents", "does-not-exist.md"), CancellationToken.None);
        MessageAssert.Null(missing, "ReadAsync returns null for a missing file rather than throwing.");
    }
}
