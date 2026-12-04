using System.Globalization;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Backup;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Navigation;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using StubDialogService = Bennewitz.Ninja.ClaudeForge.Tests.ViewModels.BackupRestoreViewModelTests.StubDialogService;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels;

/// <summary>
/// The Backup / Restore page's MSIX fix, which ClaudeForge owns and the shell's page hosts as its
/// extra tab since plans/00008 step 12.
/// </summary>
/// <remarks>
/// The probe is supplied, so a status that needs a fix can be planted on a machine with no MSIX
/// install. The tab's own platform test is not: <see cref="MsixFixTabViewModel.IsShown"/> still
/// asks the real OS, which is the step's check — shown on Windows, and nowhere else.
/// </remarks>
public sealed class MsixFixTabViewModelTests
{
    private static readonly MsixStatus NeedsFix =
        new(HasMsixInstall: true, VirtualisedPath: @"C:\v\Claude", StandardPath: @"C:\s\Claude",
            IsJunctioned: false, NeedsFix: true);

    private static readonly MsixStatus AlreadyJunctioned = NeedsFix with { IsJunctioned = true, NeedsFix = false };

    private sealed class FakeProbe
    {
        public MsixStatus? Status { get; set; }
        public int Probes { get; private set; }
        public int JunctionCalls { get; private set; }
        public MsixFixResult Result { get; set; } =
            new(MsixFixOutcome.Created, NeedsFix.StandardPath, NeedsFix.VirtualisedPath);
        public Action? DuringJunction { get; set; }

        public MsixStatus? Probe()
        {
            Probes++;
            return Status;
        }

        public Task<MsixFixResult> CreateJunctionAsync(CancellationToken ct)
        {
            JunctionCalls++;
            DuringJunction?.Invoke();
            return Task.FromResult(Result);
        }
    }

    private static (BackupRestoreViewModel Page, MsixFixTabViewModel Tab) Build(
        FakeProbe probe, StubDialogService? dialog = null)
    {
        BackupPageOptions options = BackupPageTestOptions.Create() with
        {
            ExtraTab = (page, dialogs) => new MsixFixTabViewModel(page, dialogs, probe.Probe, probe.CreateJunctionAsync),
        };
        BackupRestoreViewModel page = new(dialog ?? new StubDialogService(), options);
        return (page, (MsixFixTabViewModel)page.ExtraTab!);
    }

    [Fact]
    public void ClaudeForgesPage_HostsTheMsixFixTab()
    {
        BackupRestoreViewModel page = new(new StubDialogService(), BackupPageTestOptions.Create());

        MsixFixTabViewModel tab = Assert.IsType<MsixFixTabViewModel>(page.ExtraTab);
        Assert.Equal("msix-fix", tab.TabId);
    }

    [Fact]
    public void PageRefresh_ProbesThroughTheTab_AndShowsItOnlyOnWindows()
    {
        FakeProbe probe = new() { Status = NeedsFix };
        (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(probe);
        List<string?> raised = [];
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        page.Refresh();

        MessageAssert.Equal(1, probe.Probes, "The page's Refresh must refresh its extra tab.");
        Assert.Same(NeedsFix, tab.MsixStatus);
        MessageAssert.Equal(OperatingSystem.IsWindows(), tab.IsShown,
            "An install that needs a fix shows the tab on Windows, and nowhere else.");
        MessageAssert.Equal(OperatingSystem.IsWindows(), page.ShowExtraTab,
            "The page's visibility must follow the tab's.");
        Assert.Contains(nameof(BackupRestoreViewModel.ShowExtraTab), raised);
    }

    [Fact]
    public void Tab_IsHidden_WhenThereIsNothingToFix()
    {
        foreach (MsixStatus? status in new[] { null, AlreadyJunctioned })
        {
            FakeProbe probe = new() { Status = status };
            (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(probe);

            page.Refresh();

            Assert.False(tab.IsShown);
            Assert.False(page.ShowExtraTab);
        }
    }

    [Fact]
    public async Task DeepLink_ToTheTab_SelectsItOnlyWhereItIsShown()
    {
        FakeProbe probe = new() { Status = NeedsFix };
        (BackupRestoreViewModel page, MsixFixTabViewModel _) = Build(probe);
        page.Refresh();

        bool restored = await page.TryRestoreDeepPathAsync(
            ["MSIX-FIX"], DeepRestoreMode.Locate, null, CancellationToken.None);

        MessageAssert.Equal(OperatingSystem.IsWindows(), restored,
            "The tab id matches case-insensitively, and a hidden tab is refused.");
        MessageAssert.Equal(OperatingSystem.IsWindows() ? 2 : 0, page.SelectedTabIndex,
            "A refused link must leave the page where it was.");
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(["msix-fix"], page.CaptureDeepPath());
        }
    }

    [Fact]
    public void IsBusy_FollowsThePage()
    {
        (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(new FakeProbe());
        List<string?> raised = [];
        tab.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        page.IsBusy = true;

        Assert.True(tab.IsBusy);
        Assert.Contains(nameof(MsixFixTabViewModel.IsBusy), raised);
    }

    [Fact]
    public async Task FixMsix_DoesNothing_WhileThePageIsBusy()
    {
        FakeProbe probe = new() { Status = NeedsFix };
        StubDialogService dialog = new() { ConfirmReturns = true };
        (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(probe, dialog);
        page.Refresh();
        page.IsBusy = true;

        await tab.FixMsixCommand.ExecuteAsync(null);

        MessageAssert.Equal(0, dialog.ConfirmCalls, "A busy page must not prompt for the junction.");
        MessageAssert.Equal(0, probe.JunctionCalls, "A busy page must not create the junction.");
    }

    [Fact]
    public async Task FixMsix_Declined_CreatesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The MSIX fix runs on Windows only.");

        FakeProbe probe = new() { Status = NeedsFix };
        StubDialogService dialog = new() { ConfirmReturns = false };
        (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(probe, dialog);
        page.Refresh();

        await tab.FixMsixCommand.ExecuteAsync(null);

        MessageAssert.Equal(1, dialog.ConfirmCalls, "The fix must ask first.");
        MessageAssert.Equal(0, probe.JunctionCalls, "A declined prompt must create nothing.");
        Assert.False(page.IsBusy);
    }

    [Fact]
    public async Task FixMsix_Confirmed_CreatesTheJunctionThroughThePagesBusyStateAndProbesAgain()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The MSIX fix runs on Windows only.");

        FakeProbe probe = new() { Status = NeedsFix };
        StubDialogService dialog = new() { ConfirmReturns = true };
        (BackupRestoreViewModel page, MsixFixTabViewModel tab) = Build(probe, dialog);
        page.Refresh();
        bool busyDuring = false;
        string? progressDuring = null;
        probe.DuringJunction = () =>
        {
            busyDuring = page.IsBusy;
            progressDuring = page.ProgressMessage;
            probe.Status = AlreadyJunctioned;
        };

        await tab.FixMsixCommand.ExecuteAsync(null);

        MessageAssert.Equal(1, probe.JunctionCalls, "A confirmed prompt must create the junction.");
        Assert.True(busyDuring, "The page must be busy while the junction is made.");
        Assert.Equal(Strings.ProgressCreatingJunction, progressDuring);
        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, Strings.StatusMsixJunctionCreatedFmt,
                NeedsFix.StandardPath, NeedsFix.VirtualisedPath),
            page.StatusMessage);
        Assert.False(page.IsBusy);
        Assert.Null(page.ProgressMessage);
        Assert.Same(AlreadyJunctioned, tab.MsixStatus);
        Assert.False(page.ShowExtraTab, "Once fixed, the tab hides itself.");
    }

    /// <summary>
    /// plans/00008 step 14: every outcome the probe can return is worded from resx, with the
    /// paths and the OS's own detail in it. The probe returned English sentences before.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryOutcome))]
    public void Describe_WordsEveryOutcomeFromResx(MsixFixOutcome outcome)
    {
        MsixFixResult result = new(outcome, @"C:\s\Claude", @"C:\v\Claude", "os-detail", 5);
        string expected = outcome switch
        {
            MsixFixOutcome.NotWindows => Strings.StatusMsixNotWindows,
            MsixFixOutcome.NoMsixInstall => Strings.StatusMsixNoInstall,
            MsixFixOutcome.AlreadyJunctioned => Strings.StatusMsixAlreadyJunctioned,
            MsixFixOutcome.UnsafePath => Strings.StatusMsixUnsafePath,
            MsixFixOutcome.MergeFailed => string.Format(CultureInfo.CurrentCulture,
                Strings.StatusMsixMergeFailedFmt, @"C:\s\Claude", @"C:\v\Claude", "os-detail"),
            MsixFixOutcome.CmdLaunchFailed => Strings.StatusMsixCmdLaunchFailed,
            MsixFixOutcome.MklinkFailed => string.Format(CultureInfo.CurrentCulture,
                Strings.StatusMsixMklinkExitFmt, 5, "os-detail"),
            MsixFixOutcome.MklinkInvokeFailed => string.Format(CultureInfo.CurrentCulture,
                Strings.StatusMsixMklinkInvokeFailedFmt, "os-detail"),
            MsixFixOutcome.StillRealFolder => Strings.StatusMsixStillRealFolder,
            MsixFixOutcome.Created => string.Format(CultureInfo.CurrentCulture,
                Strings.StatusMsixJunctionCreatedFmt, @"C:\s\Claude", @"C:\v\Claude"),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
        };

        string described = MsixFixTabViewModel.Describe(result);

        Assert.False(string.IsNullOrWhiteSpace(described));
        Assert.Equal(expected, described);
    }

    public static TheoryData<MsixFixOutcome> EveryOutcome() => [.. Enum.GetValues<MsixFixOutcome>()];
}
