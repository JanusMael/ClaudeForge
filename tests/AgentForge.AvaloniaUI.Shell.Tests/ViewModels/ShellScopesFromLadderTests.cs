using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Settings;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;
using Bennewitz.Ninja.AgentForge.Testing;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// The shell takes its scopes from the ladder, never from Claude's statics (plans/00008 step 13a).
/// </summary>
/// <remarks>
/// The ladder here is the test's own, with rungs Claude's does not have, so a fallback to
/// Claude's <c>User</c> (then <c>ConfigScope.User</c>) would be visible as a scope from the wrong
/// ladder. Since step 13c Shell cannot name that static at all; this stays as the behavioural pin.
/// </remarks>
public sealed class ShellScopesFromLadderTests
{
    private static readonly ScopeLadder NeutralLadder = new(
        "neutral-13a",
        new ScopeRung("Policy", IsReadOnly: true),
        new ScopeRung("Workspace", IsReadOnly: false),
        new ScopeRung("Machine", IsReadOnly: false),
        new ScopeRung("Archive", IsReadOnly: true));

    private static SettingsWorkspace WorkspaceAt(ConfigScope scope)
    {
        SettingsDocument doc = new(scope, $"{scope}.json", new JsonObject(), isReadOnly: false);
        return new SettingsWorkspace([doc], TestMergePolicy.Instance);
    }

    [Fact]
    public void SharedScopeContext_OffersOnlyItsInitialScope_UntilTheHostWidensIt()
    {
        ConfigScope workspaceRung = NeutralLadder.ScopeAt(1);

        SharedScopeContext context = new(workspaceRung);

        Assert.Equal(workspaceRung, context.EditingScope);
        Assert.Equal([workspaceRung], context.AvailableScopes);
    }

    [Fact]
    public void ConvenienceOverload_WithNoScope_StartsAtTheLaddersDefaultEditableScope()
    {
        // The lowest-priority editable rung is Machine: Archive below it is read-only.
        ConfigScope expected = NeutralLadder.DefaultEditableScope;
        Assert.Equal("Machine", expected.ToString());

        SettingsGroupEditorViewModel vm = new(
            "General", [], WorkspaceAt(NeutralLadder.ScopeAt(1)), new TestEditorFactory(),
            TestSettingsGroupText.Create());

        Assert.Equal(expected, vm.EditingScope);
        Assert.Same(NeutralLadder, vm.EditingScope.Ladder);
    }

    [Fact]
    public void ConvenienceOverload_WithAnEmptyWorkspaceAndNoScope_Throws()
    {
        SettingsWorkspace empty = new([], TestMergePolicy.Instance);

        ArgumentException ex = Assert.Throws<ArgumentException>(() => new SettingsGroupEditorViewModel(
            "General", [], empty, new TestEditorFactory(), TestSettingsGroupText.Create()));
        Assert.Equal("workspace", ex.ParamName);
    }
}
