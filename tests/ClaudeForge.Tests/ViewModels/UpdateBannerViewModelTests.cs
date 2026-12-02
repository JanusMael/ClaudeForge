using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.AgentForge.Core.Updates;
using Bennewitz.Ninja.ClaudeForge.Services;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels;

/// <summary>
/// Tests for <see cref="UpdateBannerViewModel"/>'s decision logic.
/// Each test isolates persisted state via
/// <see cref="PlatformPaths.TestUserProfileOverride"/> so the real
/// <c>~/.claude/cache/ClaudeForge-gui-state.json</c> is never touched.
///
/// <para>
/// Three contracts:
/// </para>
/// <list type="number">
///   <item>ApplyResult routes UpdateAvailable → IsVisible=true with
///         tag + URL populated.</item>
///   <item>ApplyResult suppresses the banner when the tag is in the
///         persisted dismissed-versions list (per-version dismiss).</item>
///   <item>Dismiss adds the current tag to the list, persists it,
///         and hides the banner.  Idempotent — second Dismiss with
///         the same tag does NOT duplicate-add.</item>
/// </list>
/// </summary>
public sealed class UpdateBannerViewModelTests : IDisposable
{
    private string _sandbox = null!;

    public UpdateBannerViewModelTests() => Init();

    private void Init()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), "claudetest_updatebanner_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandbox);
        PlatformPaths.TestUserProfileOverride = _sandbox;
    }

    private void Cleanup()
    {
        PlatformPaths.TestUserProfileOverride = null;
        if (Directory.Exists(_sandbox))
        {
            try { Directory.Delete(_sandbox, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _ = ex; }
        }
    }

    public void Dispose()
    {
        Cleanup();
        GC.SuppressFinalize(this);
    }

    // ── Default state ───────────────────────────────────────────────────

    [Fact]
    public void Default_State_HasBannerHidden()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);

        Assert.False(vm.IsVisible, "Banner must default to hidden.");
        Assert.Null(vm.LatestTagName);
        Assert.Null(vm.ReleaseUrl);
        Assert.False(vm.HasReleaseUrl);
    }

    // ── ApplyResult contracts ───────────────────────────────────────────

    [Fact]
    public void ApplyResult_NoUpdate_LeavesBannerHidden()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.NoUpdate());

        Assert.False(vm.IsVisible);
        Assert.Null(vm.LatestTagName);
    }

    [Fact]
    public void ApplyResult_UpdateAvailable_NotDismissed_SurfacesBanner()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));

        Assert.True(vm.IsVisible,
            "Banner must surface when a tagged update is available and not previously dismissed.");
        Assert.Equal("v2.0.0", vm.LatestTagName);
        Assert.Equal("https://github.com/x/y/releases/tag/v2.0.0", vm.ReleaseUrl);
        Assert.True(vm.HasReleaseUrl,
            "HasReleaseUrl must reflect the populated URL — bound to the View's HyperlinkButton IsVisible.");
    }

    [Fact]
    public void ApplyResult_UpdateAvailable_NoReleaseUrl_SurfacesBannerWithoutLinkButton()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            releaseUrl: null));

        Assert.True(vm.IsVisible,
            "Missing html_url must not block the banner — the user still needs to know about the update.");
        Assert.Null(vm.ReleaseUrl);
        Assert.False(vm.HasReleaseUrl,
            "HasReleaseUrl=false drives the HyperlinkButton's IsVisible binding — button hides cleanly.");
    }

    [Fact]
    public void ApplyResult_TagAlreadyDismissed_SuppressesBanner()
    {
        // Seed the persisted dismiss list with the tag we're about to apply.
        WindowState state = new() { DismissedUpdateVersions = ["v2.0.0"] };
        WindowStateService.Save(ClaudeEnvironment.Empty, state);

        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));

        Assert.False(vm.IsVisible,
            "Banner must stay hidden when the tag is in the persisted dismiss list — " +
            "per-version dismiss contract.");
    }

    [Fact]
    public void ApplyResult_NewerTagThanDismissed_StillSurfaces()
    {
        // User dismissed v1.0.0 earlier; v2.0.0 is now available.
        // The dismiss is irrelevant — v2.0.0 should surface.
        WindowState state = new() { DismissedUpdateVersions = ["v1.0.0"] };
        WindowStateService.Save(ClaudeEnvironment.Empty, state);

        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));

        Assert.True(vm.IsVisible,
            "A NEWER tag than the dismissed one must surface — dismiss is per-version, not 'dismiss forever'.");
        Assert.Equal("v2.0.0", vm.LatestTagName);
    }

    [Fact]
    public void ApplyResult_EmptyTagName_LeavesBannerHidden()
    {
        // Defensive: an UpdateAvailable result with empty tag (shouldn't
        // happen via the production checker, but the result factory
        // doesn't enforce a non-empty tag) must not crash.
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(new UpdateCheckResult(
            IsUpdateAvailable: true,
            LatestTagName: "",
            LatestVersion: new Version(2, 0, 0),
            ReleaseUrl: "https://x"));

        Assert.False(vm.IsVisible,
            "Empty tag must not surface a banner — we'd have no value to render in the title.");
    }

    // ── Dismiss contracts ───────────────────────────────────────────────

    [Fact]
    public void Dismiss_HidesBannerAndPersistsTag()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));
        Assert.True(vm.IsVisible, "Setup: banner must be visible before dismiss.");

        vm.DismissCommand.Execute(null);

        Assert.False(vm.IsVisible, "Dismiss must hide the banner.");

        WindowState persisted = WindowStateService.Load(ClaudeEnvironment.Empty);
        MessageAssert.Contains("v2.0.0", persisted.DismissedUpdateVersions,
            "Dismissed tag MUST be persisted so the next launch suppresses the banner for this version.");
    }

    [Fact]
    public void Dismiss_TagAlreadyInList_DoesNotDuplicate()
    {
        // Seed with the tag already dismissed (could happen via an
        // out-of-band write between sessions).
        WindowState state = new() { DismissedUpdateVersions = ["v2.0.0"] };
        WindowStateService.Save(ClaudeEnvironment.Empty, state);

        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));
        // (banner stays hidden — the seed already dismissed it.  But we
        // can still poke the command — defensive surface.)

        vm.DismissCommand.Execute(null);

        WindowState persisted = WindowStateService.Load(ClaudeEnvironment.Empty);
        MessageAssert.Equal(1, persisted.DismissedUpdateVersions.Count(t => t == "v2.0.0"),
            "Dismiss must be idempotent — the tag must appear exactly once in the list.");
    }

    [Fact]
    public void Dismiss_WithNullTagName_JustHidesBanner_NoPersistenceChange()
    {
        // Defensive: banner is normally hidden when LatestTagName is
        // null, but the command can still be invoked programmatically.
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty) { IsVisible = true, LatestTagName = null };
        WindowStateService.Save(ClaudeEnvironment.Empty, new WindowState());  // baseline: empty list

        vm.DismissCommand.Execute(null);

        Assert.False(vm.IsVisible);
        WindowState persisted = WindowStateService.Load(ClaudeEnvironment.Empty);
        MessageAssert.Equal(0, persisted.DismissedUpdateVersions.Count,
            "Dismissing with no tag must not pollute the persisted list with empty / null entries.");
    }

    // ── Dismissed event (stops the host's periodic re-check loop) ────────

    [Fact]
    public void Dismiss_RaisesDismissedEvent_SoHostCanStopRecheckTimer()
    {
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty);
        vm.ApplyResult(UpdateCheckResult.UpdateAvailable(
            "v2.0.0",
            new Version(2, 0, 0),
            "https://github.com/x/y/releases/tag/v2.0.0"));
        Assert.True(vm.IsVisible, "Setup: banner must be visible before dismiss.");

        int raised = 0;
        vm.Dismissed += (_, _) => raised++;

        vm.DismissCommand.Execute(null);

        MessageAssert.Equal(1, raised,
            "A genuine dismiss MUST raise Dismissed exactly once so MainWindowViewModel stops the " +
            "4-hourly re-check loop.");
    }

    [Fact]
    public void Dismiss_WithNullTagName_DoesNotRaiseDismissedEvent()
    {
        // The defensive null-tag hide is not a genuine dismiss — it must not
        // stop the host's re-check loop.
        UpdateBannerViewModel vm = new(ClaudeEnvironment.Empty) { IsVisible = true, LatestTagName = null };
        bool raised = false;
        vm.Dismissed += (_, _) => raised = true;

        vm.DismissCommand.Execute(null);

        Assert.False(raised,
            "The null-tag defensive hide must NOT raise Dismissed — no real banner was dismissed, so " +
            "the periodic loop should keep running.");
    }
}
