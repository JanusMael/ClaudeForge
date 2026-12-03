using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Backup;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Navigation;
using Bennewitz.Ninja.AppServices.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using StubDialogService = Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels.BackupRestoreViewModelTests.StubDialogService;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// The Backup / Restore page's host-supplied extra tab (plans/00008 step 12): built once from the
/// options, refreshed with the page, shown when it says so, and reachable by its own deep-link id.
/// </summary>
public sealed partial class BackupPageExtraTabTests
{
    private sealed partial class FakeTab : ObservableObject, IBackupPageExtraTab
    {
        public FakeTab(BackupRestoreViewModel page, IDialogService dialogs)
        {
            Page = page;
            Dialogs = dialogs;
        }

        public BackupRestoreViewModel Page { get; }
        public IDialogService Dialogs { get; }
        public int Refreshes { get; private set; }

        public string TabId => "neutral-extra";

        [ObservableProperty] private bool _isShown;

        public void Refresh() => Refreshes++;
    }

    private static (BackupRestoreViewModel Page, FakeTab Tab, IDialogService Dialogs) Build()
    {
        int built = 0;
        FakeTab? tab = null;
        BackupPageOptions options = BackupPageTestOptions.Create() with
        {
            ExtraTab = (page, dialogs) =>
            {
                built++;
                return tab = new FakeTab(page, dialogs);
            },
        };
        StubDialogService dialogs = new();
        BackupRestoreViewModel page = new(dialogs, options);
        MessageAssert.Equal(1, built, "The factory runs once, from the page's constructor.");
        return (page, tab!, dialogs);
    }

    [Fact]
    public void Factory_GetsThePageAndItsDialogService()
    {
        (BackupRestoreViewModel page, FakeTab tab, IDialogService dialogs) = Build();

        Assert.Same(tab, page.ExtraTab);
        Assert.Same(page, tab.Page);
        Assert.Same(dialogs, tab.Dialogs);
    }

    [Fact]
    public void PageRefresh_RefreshesTheTab()
    {
        (BackupRestoreViewModel page, FakeTab tab, IDialogService _) = Build();

        page.Refresh();
        page.Refresh();

        Assert.Equal(2, tab.Refreshes);
    }

    [Fact]
    public void ShowExtraTab_FollowsTheTab_AndIsRaised()
    {
        (BackupRestoreViewModel page, FakeTab tab, IDialogService _) = Build();
        List<string?> raised = [];
        page.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.False(page.ShowExtraTab);
        tab.IsShown = true;

        Assert.True(page.ShowExtraTab);
        Assert.Contains(nameof(BackupRestoreViewModel.ShowExtraTab), raised);
    }

    [Fact]
    public async Task DeepLink_ToAShownTab_SelectsItsSlot_AndCapturesItsId()
    {
        (BackupRestoreViewModel page, FakeTab tab, IDialogService _) = Build();
        tab.IsShown = true;

        bool restored = await page.TryRestoreDeepPathAsync(
            ["NEUTRAL-EXTRA"], DeepRestoreMode.Locate, null, CancellationToken.None);

        Assert.True(restored);
        Assert.Equal(2, page.SelectedTabIndex);
        Assert.Equal(["neutral-extra"], page.CaptureDeepPath());
    }

    [Fact]
    public async Task DeepLink_ToAHiddenTab_IsRefused_AndLeavesThePageWhereItWas()
    {
        (BackupRestoreViewModel page, FakeTab _, IDialogService _) = Build();
        page.SelectedTabIndex = 1;

        bool restored = await page.TryRestoreDeepPathAsync(
            ["neutral-extra"], DeepRestoreMode.Locate, null, CancellationToken.None);

        Assert.False(restored);
        Assert.Equal(1, page.SelectedTabIndex);
    }

    [Fact]
    public async Task DeepLink_ToTheOldMsixId_IsUnknown_OnAPageWithoutThatTab()
    {
        // The id was the page's own constant until step 12; now it is ClaudeForge's tab's, so a
        // page whose host supplies no such tab does not know it.
        BackupRestoreViewModel page = new(new StubDialogService(), BackupPageTestOptions.Create());

        bool restored = await page.TryRestoreDeepPathAsync(
            ["msix-fix"], DeepRestoreMode.Locate, null, CancellationToken.None);

        Assert.False(restored);
        Assert.Equal(0, page.SelectedTabIndex);
        page.SelectedTabIndex = 2;
        Assert.Equal([BackupRestoreViewModel.TabBackupId], page.CaptureDeepPath());
    }
}
