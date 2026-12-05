using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;
using Bennewitz.Ninja.AgentForge.Sdk.Diagnostics;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Save;

/// <summary>
/// The save dialog's model and its wording record, against neutral text whose every slot is
/// distinct (plans/00008 step 15). Ported from ClaudeForge.Tests' <c>SaveChangesDialogViewModelTests</c>
/// and <c>SaveDialogTextTests</c>; those stay, asserting the app's real labels.
/// </summary>
public sealed class SaveChangesDialogViewModelTests
{
    private static SaveDialogText Text => TestSaveDialogText.Create();

    private static SaveChangesDialogViewModel BuildDialog(SaveDialogMode mode, int[] counts)
    {
        List<SaveChangeSectionViewModel> sections = [];
        for (int i = 0; i < counts.Length; i++)
        {
            List<SaveChangeEntryViewModel> entries = [];
            for (int j = 0; j < counts[i]; j++)
            {
                entries.Add(new SaveChangeEntryViewModel
                {
                    Kind = ChangeKind.Modified,
                    Key = $"key{i}_{j}",
                    OldValue = "old",
                    NewValue = "new",
                    KindAccessibleName = "KindModified",
                });
            }

            sections.Add(new SaveChangeSectionViewModel
            {
                WorkspaceName = "Product",
                ScopeText = "personal",
                Entries = entries,
                ActionVerb = Text.ActionVerbFor(mode),
            });
        }

        return new SaveChangesDialogViewModel { Sections = sections, Mode = mode, Text = Text };
    }

    // ── SaveDialogText: which slot each mode and kind reads ──────────────────

    [Fact]
    public void EveryModeDependentLookup_PicksTheMatchingHalf()
    {
        SaveDialogText t = Text;

        Assert.Equal("SaveTitle", t.TitleFor(SaveDialogMode.Save));
        Assert.Equal("RestoreTitle", t.TitleFor(SaveDialogMode.Restore));
        Assert.Equal("SaveConfirmButton", t.ConfirmButtonFor(SaveDialogMode.Save));
        Assert.Equal("RestoreConfirmButton", t.ConfirmButtonFor(SaveDialogMode.Restore));
        Assert.Equal("SaveSummaryFormat {0} {1}", t.SummaryFormatFor(SaveDialogMode.Save));
        Assert.Equal("RestoreSummaryFormat {0} {1}", t.SummaryFormatFor(SaveDialogMode.Restore));
        Assert.Equal("WillBeWrittenTo", t.ActionVerbFor(SaveDialogMode.Save));
        Assert.Equal("WillBeRestoredTo", t.ActionVerbFor(SaveDialogMode.Restore));
    }

    [Fact]
    public void AccessibleName_IsDistinctPerChangeKind()
    {
        SaveDialogText t = Text;

        Assert.Equal("KindAdded", t.AccessibleNameFor(ChangeKind.Added));
        Assert.Equal("KindRemoved", t.AccessibleNameFor(ChangeKind.Removed));
        Assert.Equal("KindModified", t.AccessibleNameFor(ChangeKind.Modified));
    }

    [Fact]
    public void Text_IsAValueRecord()
    {
        MessageAssert.Equal(Text, TestSaveDialogText.Create(), "Two records with the same wording are equal.");
        Assert.NotEqual(Text, Text with { CancelButton = "other" });
    }

    // ── Dialog: labels by mode ───────────────────────────────────────────────

    [Fact]
    public void TitleButtonsAndVerb_VaryByMode_CancelDoesNot()
    {
        SaveChangesDialogViewModel save = new() { Mode = SaveDialogMode.Save, Text = Text };
        SaveChangesDialogViewModel restore = new() { Mode = SaveDialogMode.Restore, Text = Text };

        Assert.Equal("SaveTitle", save.WindowTitle);
        Assert.Equal("RestoreTitle", restore.WindowTitle);
        Assert.Equal("SaveConfirmButton", save.ConfirmButtonLabel);
        Assert.Equal("RestoreConfirmButton", restore.ConfirmButtonLabel);
        Assert.Equal("WillBeWrittenTo", save.ActionVerb);
        Assert.Equal("WillBeRestoredTo", restore.ActionVerb);
        MessageAssert.Equal("CancelButton", save.CancelButtonLabel, "Cancel reads the same in both modes.");
        Assert.Equal("CancelButton", restore.CancelButtonLabel);
    }

    [Fact]
    public void Defaults_AreSaveModeNoSectionsAndShowAgain()
    {
        SaveChangesDialogViewModel dlg = new() { Text = Text };

        Assert.Equal(SaveDialogMode.Save, dlg.Mode);
        Assert.Empty(dlg.Sections);
        Assert.True(dlg.ShowDialogAgain, "The dialog shows again unless the user opts out.");
        dlg.ShowDialogAgain = false;
        Assert.False(dlg.ShowDialogAgain);
        Assert.Equal("SaveSummaryFormat 0 0", dlg.SummaryLine);
        Assert.False(dlg.HasUnsafeChanges);
        Assert.Equal(string.Empty, dlg.UnsafeChangeWarning);
    }

    [Fact]
    public void SummaryLine_SubstitutesChangeCountThenFileCount_PerMode()
    {
        MessageAssert.Equal("SaveSummaryFormat 5 2", BuildDialog(SaveDialogMode.Save, [2, 3]).SummaryLine,
            "{0} is the total change count across sections; {1} is the number of sections.");
        Assert.Equal("RestoreSummaryFormat 1 1", BuildDialog(SaveDialogMode.Restore, [1]).SummaryLine);
    }

    [Fact]
    public void ChangesOnlyText_JoinsEverySectionAndEntry()
    {
        string text = BuildDialog(SaveDialogMode.Save, [2, 1]).ChangesOnlyText;

        Assert.Equal(
            "Product  —  personal scope:\n~ key0_0:  old  →  new\n~ key0_1:  old  →  new"
            + "\n\nProduct  —  personal scope:\n~ key1_0:  old  →  new",
            text);
    }

    // ── Section ──────────────────────────────────────────────────────────────

    [Fact]
    public void Section_DefaultsAndRoundTrip()
    {
        SaveChangeSectionViewModel blank = new() { ActionVerb = "WillBeRestoredTo" };
        Assert.Equal(string.Empty, blank.FilePath);
        Assert.Equal(string.Empty, blank.WorkspaceName);
        Assert.Null(blank.Scope);
        Assert.Equal("WillBeRestoredTo", blank.ActionVerb);

        SaveChangeSectionViewModel section = new() { FilePath = "~/.neutral/settings.json", ActionVerb = "x" };
        Assert.Equal("~/.neutral/settings.json", section.FilePath);
    }

    // ── Entry: the three text forms per kind ─────────────────────────────────

    [Fact]
    public void Entry_Added_FormatsWithNewValue()
    {
        SaveChangeEntryViewModel e = new() { Kind = ChangeKind.Added, Key = "k", NewValue = "1", KindAccessibleName = "a" };

        Assert.Equal("+ k: 1", e.FormattedText);
        Assert.Equal("+ k: 1", e.ChangeLine);
        Assert.Equal("+", e.KindLabel);
    }

    [Fact]
    public void Entry_Removed_ChangeLineCarriesTheOldValue()
    {
        SaveChangeEntryViewModel e = new() { Kind = ChangeKind.Removed, Key = "k", OldValue = "9", KindAccessibleName = "r" };

        Assert.Equal("− k  (removed)", e.FormattedText);
        MessageAssert.Equal("− k: 9  (removed)", e.ChangeLine,
            "The clipboard line is self-contained, so a removal carries what was removed.");
        Assert.Equal("-", e.KindLabel);
    }

    [Fact]
    public void Entry_Modified_ShowsBothSides()
    {
        SaveChangeEntryViewModel e = new()
        {
            Kind = ChangeKind.Modified, Key = "k", OldValue = "1", NewValue = "2",
            FullOldValue = "1", FullNewValue = "2", KindAccessibleName = "m",
        };

        Assert.Equal("~ k:  1  →  2", e.FormattedText);
        Assert.Equal("~ k:  1  →  2", e.ChangeLine);
        Assert.Equal("~", e.KindLabel);
        Assert.Equal("1", e.FullOldValue);
        Assert.Equal("2", e.FullNewValue);
    }

    [Fact]
    public void Entry_MissingValues_RenderAsNullPlaceholder()
    {
        SaveChangeEntryViewModel added = new() { Kind = ChangeKind.Added, Key = "k", KindAccessibleName = "a" };
        SaveChangeEntryViewModel removed = new() { Kind = ChangeKind.Removed, Key = "k", KindAccessibleName = "r" };
        SaveChangeEntryViewModel modified = new() { Kind = ChangeKind.Modified, Key = "k", KindAccessibleName = "m" };

        Assert.Equal("+ k: (null)", added.FormattedText);
        Assert.Equal("+ k: (null)", added.ChangeLine);
        Assert.Equal("− k: (null)  (removed)", removed.ChangeLine);
        Assert.Equal("~ k:  (null)  →  (null)", modified.FormattedText);
        Assert.Equal("~ k:  (null)  →  (null)", modified.ChangeLine);
    }

    [Fact]
    public void Entry_UnknownKind_FallsBackToTheKey()
    {
        SaveChangeEntryViewModel e = new() { Kind = (ChangeKind)99, Key = "k", KindAccessibleName = "?" };

        Assert.Equal("k", e.FormattedText);
        Assert.Equal("k", e.ChangeLine);
        Assert.Equal("~", e.KindLabel);
        Assert.False(e.HasDangerSeverity, "No policy means no severity dot.");
    }
}
