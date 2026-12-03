using System.ComponentModel;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Backup;
using Bennewitz.Ninja.AppServices.Abstractions;
using Bennewitz.Ninja.AppServices.Abstractions.Dialogs;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bennewitz.Ninja.ClaudeForge.ViewModels;

/// <summary>
/// The Backup / Restore page's Windows MSIX fix tab: shown when Claude Desktop is installed as an
/// MSIX package and its standard AppData path is not yet a junction to the virtualised one.
/// </summary>
/// <remarks>
/// <para>
/// ClaudeForge's since plans/00008 step 12. The page lives in the product-neutral shell, which hosts
/// this as its extra tab (<see cref="IBackupPageExtraTab"/>); the probe, the paths and the wording
/// are Claude Desktop's, so they live here. Behaviour is unchanged from when the page held it.
/// </para>
/// <para>
/// The fix shares the page's <see cref="BackupRestoreViewModel.IsBusy"/>, progress and status
/// line, so it cannot start while a backup or restore runs, and neither can they while it does.
/// </para>
/// </remarks>
public sealed partial class MsixFixTabViewModel : ObservableObject, IBackupPageExtraTab
{
    /// <summary>The tab's deep-link id, unchanged from when the page owned it.</summary>
    public const string TabMsixFixId = "msix-fix";

    private readonly BackupRestoreViewModel _page;
    private readonly IDialogService _dialogService;
    private readonly Func<MsixStatus?> _probe;
    private readonly Func<CancellationToken, Task<MsixFixResult>> _createJunction;

    /// <summary>The tab over the real probe: <see cref="MsixPathProbe.Instance"/>, on Windows only.</summary>
    public MsixFixTabViewModel(BackupRestoreViewModel page, IDialogService dialogService)
        : this(page, dialogService,
            static () => OperatingSystem.IsWindows() ? MsixPathProbe.Instance.Probe() : null,
            // FixMsixAsync returns before this off Windows; the guard is here for the analyser.
            static ct => OperatingSystem.IsWindows()
                ? MsixPathProbe.Instance.CreateJunctionAsync(ct)
                : Task.FromResult(new MsixFixResult(false, "MSIX fix is only applicable on Windows.")))
    {
    }

    /// <summary>The tab over a supplied probe, so tests can stand in for an MSIX install.</summary>
    internal MsixFixTabViewModel(
        BackupRestoreViewModel page,
        IDialogService dialogService,
        Func<MsixStatus?> probe,
        Func<CancellationToken, Task<MsixFixResult>> createJunction)
    {
        _page = page ?? throw new ArgumentNullException(nameof(page));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _createJunction = createJunction ?? throw new ArgumentNullException(nameof(createJunction));
        _page.PropertyChanged += OnPagePropertyChanged;
    }

    /// <inheritdoc />
    public string TabId => TabMsixFixId;

    /// <summary>Current MSIX status (Windows-only). Null on other platforms and before the first refresh.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private MsixStatus? _msixStatus;

    /// <inheritdoc />
    /// <remarks>Windows only, and only while there is something to fix.</remarks>
    public bool IsShown => OperatingSystem.IsWindows() && MsixStatus?.NeedsFix == true;

    /// <summary>The page's busy flag, so the tab's button disables while any operation runs.</summary>
    public bool IsBusy => _page.IsBusy;

    /// <inheritdoc />
    public void Refresh()
    {
        MsixStatus = _probe();
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(BackupRestoreViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    [RelayCommand]
    private async Task FixMsixAsync()
    {
        if (!OperatingSystem.IsWindows() || _page.IsBusy)
        {
            return;
        }

        if (MsixStatus?.NeedsFix != true)
        {
            return;
        }

        DialogMessage msixMsg = DialogMessage.Builder()
                                             .Text("Create an NTFS junction from ").Path(MsixStatus.StandardPath)
                                             .Text(" to ").Path(MsixStatus.VirtualisedPath).Text("?\n\n")
                                             .Text(
                                                 "If a real folder already exists at the standard path, its contents will be ")
                                             .Text(
                                                 "merged into the MSIX path (MSIX wins on conflict) and then removed. ")
                                             .Text("This does not require admin rights.")
                                             .Build();
        bool? confirm = await _dialogService.ShowConfirmAsync(
            "Create MSIX junction?", msixMsg,
            confirmLabel: "Create junction");
        if (confirm != true)
        {
            return;
        }

        _page.IsBusy = true;
        _page.ProgressMessage = Strings.ProgressCreatingJunction;
        try
        {
            // Not registered with the page's operation token on purpose: the junction merges a real
            // folder into the MSIX path and then removes it, and a cancel between the two would leave
            // it half-merged. The token was a default before plans/00010 made it required.
            MsixFixResult result = await _createJunction(CancellationToken.None);
            _page.StatusMessage = result.Message;
            MsixStatus = _probe();
        }
        finally
        {
            _page.IsBusy = false;
            _page.ProgressMessage = null;
        }
    }
}
