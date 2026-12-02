using Bennewitz.Ninja.ClaudeForge.Tests.TestSupport;
using System.Reflection;
using Avalonia.Headless;
using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Bennewitz.Ninja.AppServices.Abstractions;
using Bennewitz.Ninja.ScopedEditors.ViewModels;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Headless;

/// <summary>
/// on a fresh install (no persisted
/// <c>~/.claude/cache/ClaudeForge-gui-state.json</c>), the Welcome page
/// flickered briefly before <c>RestoreSelectedNode</c> auto-selected the
/// first child of Claude Code — new users never got to read the orientation
/// content.
///
/// Fix: a dedicated top-of-tree Welcome nav node with no Editor (so
/// <c>ActiveEditor</c> stays null and the existing <c>WelcomeView</c>
/// renders), selected by default when <c>_lastNodeTitle == null</c>.
///
/// These tests lock both halves of the contract — the node's presence in
/// the navigation tree, and its selection on a fresh state.
/// </summary>
public sealed class NavigationTreeWelcomeNodeTests : IDisposable
{
    private static HeadlessUnitTestSession Session =>
        HeadlessUnitTestSession.GetOrStartForAssembly(Assembly.GetExecutingAssembly());

    private string _sandbox = string.Empty;

    public NavigationTreeWelcomeNodeTests() => Setup();

    private void Setup()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), "claudetest_welcomenode_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandbox);
        PlatformPaths.TestUserProfileOverride = _sandbox;

        string ccDir = Path.Combine(_sandbox, ".claude");
        Directory.CreateDirectory(ccDir);
        File.WriteAllText(Path.Combine(ccDir, "settings.json"), "{}");

        string dtDir = Path.GetDirectoryName(ClaudePaths.DesktopConfigPath)!;
        Directory.CreateDirectory(dtDir);
        File.WriteAllText(ClaudePaths.DesktopConfigPath, "{}");
    }

    private void Cleanup()
    {
        PlatformPaths.TestUserProfileOverride = null;
        try
        {
            if (Directory.Exists(_sandbox))
            {
                TestCleanupHelpers.DeleteDirectoryWithRetry(_sandbox);
            }
        }
        catch
        {
            /* best effort — file-system indexer may hold transient locks */
        }
    }

    public void Dispose()
    {
        Cleanup();
        GC.SuppressFinalize(this);
    }

    private static MainWindowViewModel BuildViewModel()
    {
        SchemaRegistry schemaRegistry = new();
        NullDialogService dialog = new();
        return new MainWindowViewModel(ClaudeEnvironment.Empty, schemaRegistry, dialog);
    }

    [Fact]
    public async Task NavigationTree_AfterFirstLoad_ContainsWelcomeNodeAsFirstTopLevelEntry()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();

            Assert.True(vm.NavigationTree.Count > 0,
                "NavigationTree must be populated after LoadAllWorkspacesAsync.");

            NavigationNodeViewModel first = vm.NavigationTree[0];
            MessageAssert.Equal("Welcome", first.Title,
                "Welcome node must be the first top-level entry — it's the orientation landing spot.");
            Assert.True(first.IsTopLevel);
            MessageAssert.Null(first.Editor,
                "Welcome node must have NO Editor so ActiveEditor stays null and WelcomeView renders.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task FreshState_NoPersistedSelection_SelectsWelcomeByDefault()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // The sandbox has no ~/.claude/cache/ClaudeForge-gui-state.json,
            // so _lastNodeTitle is null at construction time — the fresh-
            // install path through RestoreSelectedNode.
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();

            MessageAssert.NotNull(vm.SelectedNode,
                "Fresh-state SelectedNode must not be null — the user needs SOMETHING highlighted "
                + "in the tree so they can tell where they are.");
            MessageAssert.Equal("Welcome", vm.SelectedNode!.Title,
                "On a fresh install, the default selection must be the Welcome node so new users "
                + "see the orientation content instead of being dropped straight into the first "
                + "Claude Code editor before they know what they're editing.");
            MessageAssert.Null(vm.ActiveEditor,
                "Welcome node has no Editor, so ActiveEditor stays null and the existing "
                + "WelcomeView renders.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    // ── Opt-out via the Welcome page's "Show on launch" checkbox (2026-05-19) ──

    [Fact]
    public async Task ShowWelcomeOnLaunch_DefaultsToTrue_OnFreshState()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // Fresh sandbox → no persisted preference → defaults to true.
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();

            Assert.True(vm.ShowWelcomeOnLaunch,
                "Default for fresh state must be true so first-launch users see the Welcome page.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task ToggleOff_RemovesWelcomeNodeFromTree()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // User unchecks the "Show on launch" checkbox on the Welcome
            // page.  The node must disappear from the tree immediately
            // (without requiring a relaunch).
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();
            Assert.True(vm.NavigationTree.Any(n => n.Title == "Welcome"),
                "Pre-toggle baseline: Welcome node is in the tree.");

            vm.ShowWelcomeOnLaunch = false;

            Assert.False(vm.NavigationTree.Any(n => n.Title == "Welcome"),
                "After toggle-off, the Welcome node must be removed from the navigation tree.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task ToggleOff_WhileOnWelcomePage_MovesSelectionToEssentials()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // The user is currently SITTING on the Welcome page (default
            // selection on fresh state).  They uncheck the checkbox.
            // Selection must move to a different node (Essentials is the
            // natural top-of-tree successor) so the editor area doesn't
            // briefly bind to a stale removed node.
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();
            MessageAssert.Equal("Welcome", vm.SelectedNode!.Title, "Baseline: selected Welcome.");

            vm.ShowWelcomeOnLaunch = false;

            Assert.NotNull(vm.SelectedNode);
            MessageAssert.NotEqual("Welcome", vm.SelectedNode!.Title,
                "After Welcome is removed, selection must move off it.");
            MessageAssert.Equal("Essentials", vm.SelectedNode.Title,
                "Essentials is the natural successor — top-of-tree, user-actionable, has an Editor.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task ToggleBackOn_RestoresWelcomeNode()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // Round-trip: toggle off, then toggle back on.  The Welcome
            // node must reappear at the top of the tree.
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();

            vm.ShowWelcomeOnLaunch = false;
            Assert.DoesNotContain(vm.NavigationTree, n => n.Title == "Welcome");

            vm.ShowWelcomeOnLaunch = true;

            NavigationNodeViewModel first = vm.NavigationTree[0];
            MessageAssert.Equal("Welcome", first.Title,
                "Toggling back on must re-insert Welcome at the top of the tree.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task Construction_DoesNotPersistShowWelcomeNodeAsFalse_WithoutUserToggle()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // Regression for the user-reported "Welcome node disappeared
            // without me clicking anything" bug (2026-05-19).  Construct
            // a VM with default state, run LoadAllWorkspacesAsync, and
            // then inspect the persisted state file — ShowWelcomeNode
            // must NOT have been silently written as false by binding-
            // init round-trips.  If this fails, something is firing the
            // partial OnShowWelcomeOnLaunchChanged handler during
            // construction with value=false.
            using MainWindowViewModel vm = BuildViewModel();
            await vm.LoadAllWorkspacesAsync();

            // Force a SaveWindowState so any pending state is on disk
            // (no-op if everything has already been persisted, but
            // ensures the inspection below sees the current truth).
            // SaveWindowState is invoked internally by various paths;
            // explicitly invoke OnSelectedNodeChanged via assigning
            // SelectedNode to a non-Welcome node to drive a clean save.
            NavigationNodeViewModel? essentials = vm.NavigationTree.FirstOrDefault(n => n.Title == "Essentials");
            Assert.NotNull(essentials);
            vm.SelectedNode = essentials;

            // Read the persisted state file.
            string stateFile = Path.Combine(_sandbox, ".claude", "cache",
                "ClaudeForge-gui-state.json");
            Assert.True(File.Exists(stateFile),
                "Setup: SaveWindowState should have written the state file.");
            string json = await File.ReadAllTextAsync(stateFile);
            // Must either NOT contain showWelcomeNode (then it defaults true on load)
            // OR contain it set to true.  An explicit `"showWelcomeNode": false`
            // here proves the partial handler fired during construction.
            Assert.False(
                json.Contains("\"showWelcomeNode\": false") ||
                json.Contains("\"showWelcomeNode\":false"),
                $"State file must NOT persist showWelcomeNode=false without a user toggle. "
                + $"Actual JSON: {json}");

            // And on reload, ShowWelcomeOnLaunch must still be true.
            using MainWindowViewModel vm2 = BuildViewModel();
            await vm2.LoadAllWorkspacesAsync();
            Assert.True(vm2.ShowWelcomeOnLaunch,
                "Round-trip: reloading after no-toggle construction must keep ShowWelcomeOnLaunch=true.");
            Assert.True(vm2.NavigationTree.Any(n => n.Title == "Welcome"),
                "Round-trip: Welcome nav node must still be present after no-toggle reload.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task PersistedOptOut_PreventsNodeFromAppearing_OnReload()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // First session: opt out + this persists via WindowState.
            using MainWindowViewModel vm1 = BuildViewModel();
            await vm1.LoadAllWorkspacesAsync();
            vm1.ShowWelcomeOnLaunch = false;

            // Second session (simulated by constructing a fresh VM over the
            // same sandbox): the persisted preference must carry through —
            // the Welcome node must NOT appear, and the default selection
            // must fall through to Essentials.
            using MainWindowViewModel vm2 = BuildViewModel();
            await vm2.LoadAllWorkspacesAsync();

            Assert.False(vm2.ShowWelcomeOnLaunch,
                "Persisted opt-out must survive reconstruction.");
            Assert.False(vm2.NavigationTree.Any(n => n.Title == "Welcome"),
                "Welcome node must NOT be added when the user has opted out.");
            Assert.NotNull(vm2.SelectedNode);
            MessageAssert.Equal("Essentials", vm2.SelectedNode!.Title,
                "Default selection falls through to Essentials when Welcome is opted out.");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    [Fact]
    public async Task LastNodeWasWelcome_ButPrefIsOff_FallsThroughToEssentials()
    {
        bool ran = await Session.Dispatch(async () =>
        {
            // Edge case: user was on Welcome when they unchecked the
            // checkbox + closed the app.  WindowState.LastSelectedNodeTitle
            // == "Welcome" AND WindowState.ShowWelcomeNode == false.  On
            // relaunch, RestoreSelectedNode must NOT try to restore Welcome
            // (it's no longer in the tree) and must fall through to
            // Essentials.
            using MainWindowViewModel vm1 = BuildViewModel();
            await vm1.LoadAllWorkspacesAsync();
            // vm1 starts on Welcome (default).  Opt out, which moves
            // selection to Essentials, then move back to Welcome by direct
            // assignment to simulate the user re-clicking it after toggle —
            // but ShowWelcomeOnLaunch is still false, so the node was
            // removed.  Instead, fake the state-file scenario directly by
            // setting up _lastNodeTitle through a fresh construction with a
            // pre-written state file.
            vm1.ShowWelcomeOnLaunch = false;
            // At this point: SelectedNode is Essentials, lastNode persisted
            // is "Essentials".  To exercise the edge case I want, I need
            // the persisted state to literally say lastNode="Welcome" AND
            // showWelcomeNode=false.  Hand-write the state file:
            string stateFile = Path.Combine(_sandbox, ".claude", "cache",
                "ClaudeForge-gui-state.json");
            Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
            await File.WriteAllTextAsync(stateFile,
                """{"lastNode":"Welcome","showWelcomeNode":false}""");

            // Second session reads that crafted state file.
            using MainWindowViewModel vm2 = BuildViewModel();
            await vm2.LoadAllWorkspacesAsync();

            Assert.False(vm2.ShowWelcomeOnLaunch);
            Assert.DoesNotContain(vm2.NavigationTree, n => n.Title == "Welcome");
            Assert.NotNull(vm2.SelectedNode);
            MessageAssert.Equal("Essentials", vm2.SelectedNode!.Title,
                "When the saved lastNode is Welcome but the user opted out, fall through "
                + "to Essentials rather than the Claude-Code-first-child fallback (the user "
                + "explicitly chose to skip Welcome).");
            return true;
        }, CancellationToken.None);

        Assert.True(ran);
    }

    // ── Test doubles ────────────────────────────────────────────────────

    private sealed class NullDialogService : IDialogService
    {
        public Task<string?> PickFolderAsync(string? title = null)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<string?> PickFileAsync(string? title = null, IReadOnlyList<FilePickerFilter>? filters = null)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<string?> PickSaveFileAsync(string? title, string defaultFileName,
                                               IReadOnlyList<FilePickerFilter>? filters = null)
        {
            return Task.FromResult<string?>(null);
        }

        public Task ShowAlertAsync(string title, string message)
        {
            return Task.CompletedTask;
        }

        public Task<string?> ShowInputAsync(string title, string prompt, string? placeholder = null)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<bool?> ShowConfirmAsync(string title, string message, string? confirmLabel = null,
                                            string? cancelLabel = null)
        {
            return Task.FromResult<bool?>(false);
        }

        public Task<bool> ShowSaveChangesDialogAsync(ISaveChangesPrompt prompt)
        {
            return Task.FromResult(false);
        }
    }
}