using Bennewitz.Ninja.AgentForge.Abstractions.Configuration;
using Bennewitz.Ninja.AgentForge.Core.Backup;
using Bennewitz.Ninja.AgentForge.Core.FileIO;
using Bennewitz.Ninja.AgentForge.Core.Schema;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Backup;
using Bennewitz.Ninja.AgentForge.Testing;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;

// A copy of AgentForge.Sdk.Tests' TestConfigClient: plans/00008 step 4's "neutral test client". It
// is copied rather than shared so each test project keeps its own; the remarks below are the
// original's and apply here unchanged.

/// <summary>
/// A concrete <see cref="AgentConfigClientCore"/> for tests that need <i>a</i>
/// client in order to exercise product-neutral behaviour — the workspace and
/// scope model, save / validate, the threading and cancellation contracts,
/// backup, MCP servers, env.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists.</b> <c>AgentForge.Sdk</c> ships no concrete client: the two
/// real ones are Claude's and live in <c>ClaudeForge.Sdk.Claude</c>. Before this
/// type, every test in this project that needed a live client constructed a
/// <c>ClaudeCodeClient</c>, which meant a project named <c>AgentForge.*</c> had a
/// <c>ProjectReference</c> to a product — the exact inversion
/// <c>AssemblyLayeringTests</c> exists to prevent, and one it does not currently
/// catch (it scans <c>src/</c> only). Routing these tests through a local subclass
/// removes the reference.
/// </para>
/// <para>
/// <b>How neutral it is.</b> The <c>bool IsClaudeCode</c> that used to select between exactly
    /// two Claude schemas is gone — <see cref="Product"/> is a <see cref="ProductDescriptor"/>,
    /// so this type could name any product's schema. Since <c>plans/00008</c> step 11 nothing
    /// here is Claude's: it discovers the neutral test product's own files through
    /// <see cref="NeutralTestProduct.DiscoverFiles"/>, and validates against that product's
    /// schema. Only its ladder is still the default one; see <see cref="Scopes"/>.
/// </para>
/// <para>
/// <b>When to use the real client instead.</b> If a test asserts something about
/// Claude specifically — discovery order, a Claude accessor, schema-declared hook
/// vocabulary, permission rule syntax — it belongs in
/// <c>ClaudeForge.Sdk.Claude.Tests</c> against the real client. Using this type
/// there would assert against a copy of the thing under test.
/// </para>
/// </remarks>
internal sealed class TestConfigClient : AgentConfigClientCore
{
    // Overload rather than a defaulted parameter: ConfigScope is a struct as of Phase 3,
    // and a default parameter value must be a compile-time constant.
    public TestConfigClient()
        : this(NeutralTestProduct.Personal)
    {
    }

    public TestConfigClient(ConfigScope defaultScope)
        : base(defaultScope, schemaRegistry: null)
    {
    }

    /// <summary>
    /// <see cref="NeutralTestProduct.Ladder"/>, and — unlike <c>TestMergePolicy</c> — deliberately
    /// <b>not</b> a distinct ladder.
    /// </summary>
    /// <remarks>
    /// A test double normally proves neutral code makes no assumption by stating something
    /// different from the real product, which is exactly what <c>TestMergePolicy</c> does. A
    /// ladder cannot play that game yet: the neutral test product's
    /// discovery stamps its documents with default-ladder scopes, and a ladder that disagreed with
    /// the scopes its own documents carry would be an incoherent double, not a stricter one. The
    /// product gets a ladder of its own in <c>plans/00008</c> step 13c.
    /// </remarks>
    protected override ScopeLadder Scopes => NeutralTestProduct.Ladder;

    public TestConfigClient(ConfigScope defaultScope, SchemaRegistry schemaRegistry)
        : base(defaultScope, schemaRegistry)
    {
    }

    private TestConfigClient(
        ConfigScope defaultScope,
        SchemaRegistry schemaRegistry,
        SettingsWorkspace preLoaded)
        : base(defaultScope, schemaRegistry, preLoaded)
    {
    }

    /// <summary>
    /// Wrap an already-loaded workspace, skipping the disk load
    /// <see cref="AgentConfigClientCore.OpenAsync"/> would do. Mirrors the real
    /// clients' <c>FromExistingWorkspace</c> so tests of the wrap path read the same.
    /// </summary>
    public static TestConfigClient FromExistingWorkspace(
        SettingsWorkspace workspace,
        ConfigScope defaultScope,
        SchemaRegistry schemaRegistry)
    {
        return new TestConfigClient(defaultScope, schemaRegistry, workspace);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The neutral test product's own layout, from <see cref="NeutralTestProduct.DiscoverFiles"/>.
    /// Until <c>plans/00008</c> step 11 this was Claude's <c>ConfigFileDiscoverer</c>.
    /// </remarks>
    protected override IReadOnlyList<DiscoveredFile> DiscoverFiles(string? projectRoot) =>
        NeutralTestProduct.DiscoverFiles(projectRoot);

    /// <inheritdoc/>
    /// <remarks>
    /// The neutral test product, with its home where <see cref="DiscoverFiles"/> finds the user
    /// settings, so a backup through this client archives the files it edits. Measured
    /// 2026-11-19 on the Sdk copy: switching from Claude Code's descriptor changed no test's
    /// outcome except the backup round-trip, which needed exactly that home.
    /// </remarks>
    protected override ProductDescriptor Product { get; } =
        NeutralTestProduct.WithHome(() => NeutralTestProduct.UserHome);

    /// <inheritdoc/>
    /// <remarks>
    /// A local policy, not Claude's: <c>ClaudeMergePolicy</c> lives in
    /// <c>ClaudeForge.Sdk.Claude</c>, and referencing it from here would be the assembly
    /// inversion this whole type exists to avoid. It unions any all-array path, which is
    /// what these tests' merge expectations were written against.
    /// </remarks>
    protected override IMergePolicy MergePolicy => TestMergePolicy.Instance;

    /// <inheritdoc/>
    protected override IBackupClient CreateBackupClient()
    {
        return new BackupClient(new BackupEngine([Product]), [Product]);
    }
}
