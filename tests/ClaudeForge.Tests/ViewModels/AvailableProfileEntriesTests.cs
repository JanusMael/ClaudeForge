using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.ClaudeForge.Tests.TestSupport;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Bennewitz.Ninja.AppServices.Abstractions;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels;

/// <summary>
/// Tests for <see cref="MainWindowViewModel.AvailableProfileEntries"/>,
/// <see cref="MainWindowViewModel.SelectedProfileEntry"/>, and the
/// <see cref="MainWindowViewModel.CanDeleteProfile"/> gate.
/// </summary>
public sealed class AvailableProfileEntriesTests : IAsyncDisposable
{
    private string _sandbox = null!;
    private SchemaRegistry _schemaRegistry = null!;
    private MainWindowViewModel _vm = null!;

    public AvailableProfileEntriesTests() => Init();

    private void Init()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandbox);
        PlatformPaths.TestUserProfileOverride = _sandbox;

        // Held in a field, not inlined, so Cleanup can await the registry's disk-cache sync.
        _schemaRegistry = new SchemaRegistry();

        // Instantiate without triggering InitializeAsync (no workspace load needed).
        _vm = new MainWindowViewModel(ClaudeEnvironment.Empty, _schemaRegistry, new NullDialogService());
    }

    private async Task Cleanup()
    {
        // Drain the two fire-and-forget hops a test in this class can start before deleting the
        // sandbox they write into. Assigning SelectedProfile runs OnSelectedProfileChanged, which
        // kicks ReloadCoreAsync; that loads the schema, which kicks the registry's disk-cache
        // sync. Neither is awaited in the app — both are deliberately off the UI path — so
        // without this the writes outlive the test and Windows refuses to delete the directory
        // with "the process cannot access the file 'claude-code-settings.json'".
        if (_vm.LastAutomaticReload is { } reload)
        {
            // Teardown needs the reload to have FINISHED, not to have succeeded — its outcome is
            // the test body's business. Waiting through a continuation rather than awaiting the
            // task directly means a fault never rethrows here and fails an otherwise-green test,
            // and reading Exception marks it observed so it cannot resurface later as an
            // unobserved-task crash. Deliberately not a try/catch: catching every exception type
            // just to discard it is the generic-catch anti-pattern in AGENTS.md §4.
            await reload.ContinueWith(
                static finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }

        // ⛔ WAS: await _schemaRegistry.WhenDiskCacheIdleAsync(); — dropped in the 2026-09-12 merge
        // of main, NOT because the race it drained was imagined but because the thing that raced no
        // longer exists. Network-first removed the disk cache outright, so there is no
        // fire-and-forget disk write left for a reload to start, and the method it awaited went
        // with it. The belt-and-braces DeleteDirectoryWithRetry below still covers the other
        // writer main's fix named — the FileSystemWatcher completion-port handle.
        //
        // ⚠ THIS COMES BACK. The disk cache is being reinstated as the resolved-artifact store
        // (fetch-or-bundled, stripped, overlaid, written atomically at launch), and the moment a
        // launch writes to disk again this teardown races that write exactly as it used to.
        // Reinstate the drain with the single-writer guard rather than rediscovering the flake.

        _vm.Dispose();
        _schemaRegistry.Dispose();
        PlatformPaths.TestUserProfileOverride = null;

        // Belt to the braces above: the MainWindowViewModel constructor also wires a
        // FileSystemWatcher against the sandbox, and its ReadDirectoryChangesW completion-port
        // handle can outlive Dispose() by tens of milliseconds on the CI windows-latest runner.
        // The helper absorbs that with a forced GC pass and retry-with-backoff.
        TestCleanupHelpers.DeleteDirectoryWithRetry(_sandbox);
    }

    public async ValueTask DisposeAsync()
    {
        await Cleanup();
        GC.SuppressFinalize(this);
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private void CreateCliProfile(string name)
    {
        Directory.CreateDirectory(Path.Combine(ClaudePaths.ProfilesDirectory(ClaudeEnvironment.Empty), name));
    }

    private void CreateDesktopProfile(string name)
    {
        string dir = Path.Combine(ClaudePaths.DesktopProfilesDirectory, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "claude_desktop_config.json"), "{}");
    }

    // -----------------------------------------------------------------------
    // AvailableProfileEntries — structure
    // -----------------------------------------------------------------------

    [Fact]
    public void AvailableProfileEntries_AlwaysStartsWithGlobal()
    {
        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;

        Assert.True(entries.Count >= 1);
        Assert.Equal(UnifiedProfileEntry.GlobalName, entries[0].Name);
        Assert.True(entries[0].IsGlobal);
    }

    [Fact]
    public void AvailableProfileEntries_NoProfiles_ContainsOnlyGlobal()
    {
        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;

        Assert.Single(entries);
    }

    [Fact]
    public void AvailableProfileEntries_CliOnlyProfile_HasCliTrueHasDesktopFalse()
    {
        CreateCliProfile("work");

        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;
        UnifiedProfileEntry work = entries.Single(e => e.Name == "work");

        Assert.True(work.HasCli);
        Assert.False(work.HasDesktop);
    }

    [Fact]
    public void AvailableProfileEntries_DesktopOnlyProfile_HasCliTrueIsFalse()
    {
        CreateDesktopProfile("home");

        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;
        UnifiedProfileEntry home = entries.Single(e => e.Name == "home");

        Assert.False(home.HasCli);
        Assert.True(home.HasDesktop);
    }

    [Fact]
    public void AvailableProfileEntries_SharedProfile_MergedWithBothFlags()
    {
        CreateCliProfile("work");
        CreateDesktopProfile("work");

        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;
        UnifiedProfileEntry work = entries.Single(e => e.Name == "work");

        Assert.True(work.HasCli);
        Assert.True(work.HasDesktop);
        // Must appear only once in the list
        Assert.Single(entries, e => e.Name == "work");
    }

    [Fact]
    public void AvailableProfileEntries_CliOnlyBeforeDesktopOnly()
    {
        // "zzz" CLI-only should sort before "aaa" Desktop-only in the merged list
        // because CLI profiles come first as a group, then Desktop-only.
        CreateCliProfile("zzz-cli");
        CreateDesktopProfile("aaa-desktop");

        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;
        int cliIdx = entries.ToList().FindIndex(e => e.Name == "zzz-cli");
        int dtIdx = entries.ToList().FindIndex(e => e.Name == "aaa-desktop");

        Assert.True(cliIdx < dtIdx,
            "CLI-only profiles must appear before Desktop-only profiles regardless of alphabetical order.");
    }

    [Fact]
    public void AvailableProfileEntries_SharedProfileSortedWithinCliGroup()
    {
        CreateCliProfile("beta");
        CreateCliProfile("alpha");

        IReadOnlyList<UnifiedProfileEntry> entries = _vm.AvailableProfileEntries;
        // skip global at index 0
        List<string> names = entries.Skip(1).Select(e => e.Name).ToList();

        Assert.Equal("alpha", names[0]);
        Assert.Equal("beta", names[1]);
    }

    // -----------------------------------------------------------------------
    // SelectedProfileEntry
    // -----------------------------------------------------------------------

    [Fact]
    public void SelectedProfileEntry_DefaultsToGlobal()
    {
        // SelectedProfile is initialised from saved state; sandbox has no state file
        // so it falls back to GlobalProfileSentinel.
        Assert.True(_vm.SelectedProfileEntry!.IsGlobal);
    }

    [Fact]
    public void SelectedProfileEntry_ReturnsMatchingEntry()
    {
        CreateCliProfile("work");
        _vm.SelectedProfile = "work";

        UnifiedProfileEntry? entry = _vm.SelectedProfileEntry;

        Assert.NotNull(entry);
        Assert.Equal("work", entry.Name);
        Assert.True(entry.HasCli);
    }

    [Fact]
    public void SelectedProfileEntry_CaseInsensitiveMatch()
    {
        CreateCliProfile("Work");
        _vm.SelectedProfile = "work"; // lowercase, profile dir is "Work"

        UnifiedProfileEntry? entry = _vm.SelectedProfileEntry;

        Assert.NotNull(entry);
        Assert.Equal("Work", entry.Name); // returns the canonical name from the filesystem
    }

    [Fact]
    public void SelectedProfileEntry_Set_UpdatesSelectedProfile()
    {
        CreateCliProfile("personal");
        UnifiedProfileEntry entry = new("personal", HasCli: true, HasDesktop: false);

        _vm.SelectedProfileEntry = entry;

        Assert.Equal("personal", _vm.SelectedProfile);
    }

    [Fact]
    public void SelectedProfileEntry_SetNull_ResetsToGlobalSentinel()
    {
        _vm.SelectedProfileEntry = null;

        Assert.Equal(UnifiedProfileEntry.GlobalName, _vm.SelectedProfile);
    }

    // -----------------------------------------------------------------------
    // CanDeleteProfile
    // -----------------------------------------------------------------------

    [Fact]
    public void CanDeleteProfile_FalseWhenGlobalIsSelected()
    {
        // SelectedProfile is "(global)" by default in a clean sandbox
        Assert.False(_vm.DeleteProfileCommand.CanExecute(null));
    }

    [Fact]
    public void CanDeleteProfile_TrueForCliProfile()
    {
        CreateCliProfile("work");
        _vm.SelectedProfile = "work";

        Assert.True(_vm.DeleteProfileCommand.CanExecute(null));
    }

    [Fact]
    public void CanDeleteProfile_FalseForDesktopOnlyProfile()
    {
        // Desktop-only profiles cannot be deleted from the toolbar — use the Profiles page.
        CreateDesktopProfile("home");
        _vm.SelectedProfile = "home";

        Assert.False(_vm.DeleteProfileCommand.CanExecute(null));
    }

    // -----------------------------------------------------------------------
    // Test double
    // -----------------------------------------------------------------------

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