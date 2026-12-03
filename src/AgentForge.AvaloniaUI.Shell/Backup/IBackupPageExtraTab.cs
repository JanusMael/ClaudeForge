using System.ComponentModel;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Backup;

/// <summary>
/// A tab the host adds to the Backup / Restore page, after the page's own Backup and Restore tabs.
/// </summary>
/// <remarks>
/// <para>
/// ClaudeForge supplies one: the Windows MSIX fix for Claude Desktop. That tab was the page's own
/// until plans/00008 step 12, which left a neutral library probing Claude Desktop's install. A
/// flag would have kept that knowledge in the package; a host-supplied tab moves it out.
/// </para>
/// <para>
/// The page owns the tab's slot (index 2), its deep-link id and its visibility test, so a deep link
/// to a hidden tab is refused the same way for every host. The host's view renders the content.
/// </para>
/// </remarks>
public interface IBackupPageExtraTab : INotifyPropertyChanged
{
    /// <summary>
    /// The tab's stable deep-link id, compared case-insensitively. Must differ from
    /// <see cref="BackupRestoreViewModel.TabBackupId"/> and <see cref="BackupRestoreViewModel.TabRestoreId"/>.
    /// </summary>
    string TabId { get; }

    /// <summary>
    /// Whether the tab is shown. Raise <see cref="INotifyPropertyChanged.PropertyChanged"/> when it
    /// changes; the view binds it.
    /// </summary>
    bool IsShown { get; }

    /// <summary>
    /// Re-reads whatever the tab shows. Called from <see cref="BackupRestoreViewModel.Refresh"/>.
    /// </summary>
    void Refresh();
}
