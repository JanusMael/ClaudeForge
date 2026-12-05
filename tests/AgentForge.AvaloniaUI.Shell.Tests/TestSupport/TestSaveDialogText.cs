namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;

/// <summary>
/// The save dialog's wording as a neutral host would supply it (plans/00008 step 15): each string
/// is its own property name, plus the placeholders the format slots expect.
/// </summary>
/// <remarks>
/// Every value is distinct, so a test can tell which slot the dialog read: "restore mode picks the
/// restore title" is then distinguishable from "both modes happen to read the same string".
/// ClaudeForge's real wording stays under test in <c>ClaudeForge.Tests</c>.
/// </remarks>
internal static class TestSaveDialogText
{
    internal static SaveDialogText Create() => new()
    {
        SaveTitle = nameof(SaveDialogText.SaveTitle),
        RestoreTitle = nameof(SaveDialogText.RestoreTitle),
        SaveConfirmButton = nameof(SaveDialogText.SaveConfirmButton),
        RestoreConfirmButton = nameof(SaveDialogText.RestoreConfirmButton),
        CancelButton = nameof(SaveDialogText.CancelButton),
        SaveSummaryFormat = nameof(SaveDialogText.SaveSummaryFormat) + " {0} {1}",
        RestoreSummaryFormat = nameof(SaveDialogText.RestoreSummaryFormat) + " {0} {1}",
        WillBeWrittenTo = nameof(SaveDialogText.WillBeWrittenTo),
        WillBeRestoredTo = nameof(SaveDialogText.WillBeRestoredTo),
        KindAdded = nameof(SaveDialogText.KindAdded),
        KindRemoved = nameof(SaveDialogText.KindRemoved),
        KindModified = nameof(SaveDialogText.KindModified),
        UnsafeChangeWarningFormat = nameof(SaveDialogText.UnsafeChangeWarningFormat) + " {0}",
    };
}
