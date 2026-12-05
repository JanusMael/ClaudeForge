using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Danger;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;
using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Diagnostics;
using Bennewitz.Ninja.AgentForge.Testing;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Save;

/// <summary>
/// <see cref="SaveDialogBuilder"/> driven through the neutral test client, ported from
/// ClaudeForge.Tests' <c>SaveDialogBuilderTests</c> and <c>SavePreviewDangerTests</c>
/// (plans/00008 step 15). The originals stay: they prove the app's wiring with its real wording.
/// </summary>
public sealed class SaveDialogBuilderTests
{
    private const string ToggleKey = "dangerToggle";
    private const string ArrayKey = "allowList";
    private const string SecretKey = "secretHelper";

    private static SaveDialogText Text => TestSaveDialogText.Create();

    private static AgentConfigClientCore Client(
        string filePath = "personal.json",
        ConfigScope? scope = null,
        string baselineJson = "{}")
    {
        ConfigScope s = scope ?? NeutralTestProduct.Personal;
        SettingsDocument doc = new(s, filePath, (JsonObject)JsonNode.Parse(baselineJson)!, isReadOnly: false);
        SettingsWorkspace ws = new([doc], TestMergePolicy.Instance);
        return TestConfigClient.FromExistingWorkspace(ws, s, new SchemaRegistry());
    }

    private static AgentConfigClientCore DirtyClient(string key = "theme", string value = "dark")
    {
        AgentConfigClientCore client = Client();
        client.SetValue(key, value);
        return client;
    }

    private static IDangerClassifier Table() => new TableDangerClassifier(
        new Dictionary<string, DangerRule>(StringComparer.Ordinal)
        {
            [ToggleKey] = new()
            {
                Tier = AppSeverity.Critical,
                Why = "Turns the guard off.",
                Unsafe = v => v is true,
            },
            [ArrayKey] = new()
            {
                Tier = AppSeverity.Critical,
                Why = "Decides what runs unasked.",
                Unsafe = v => v is IReadOnlyList<object?> items
                              && items.Any(i => i is string s && s.Contains('*', StringComparison.Ordinal)),
            },
            [SecretKey] = new()
            {
                Tier = AppSeverity.Caution,
                Why = "A credential helper.",
                EscalatesAt = id => string.Equals(id, NeutralTestProduct.Workspace.Id, StringComparison.OrdinalIgnoreCase),
                EscalatedTier = AppSeverity.Critical,
            },
        });

    private static SaveChangeEntryViewModel Entry(SaveChangesDialogViewModel dlg, string key) =>
        dlg.Sections.SelectMany(s => s.Entries).Single(e => e.Key == key);

    // ── Shape ────────────────────────────────────────────────────────────────

    [Fact]
    public void Build_NothingDirty_ReturnsNull()
    {
        MessageAssert.Null(SaveDialogBuilder.Build([new DirtySource(Client(), "Product")], Text),
            "A save with no content difference must not raise a dialog at all.");
    }

    [Fact]
    public void Build_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => SaveDialogBuilder.Build(null!, Text));
        Assert.Throws<ArgumentNullException>(() => SaveDialogBuilder.Build([], null!));
    }

    [Fact]
    public void Build_OneChange_ProducesOneSectionCarryingTheDiff()
    {
        SaveChangesDialogViewModel? dlg =
            SaveDialogBuilder.Build([new DirtySource(DirtyClient(), "Product")], Text);

        Assert.NotNull(dlg);
        SaveChangeSectionViewModel section = Assert.Single(dlg!.Sections);
        MessageAssert.Equal("Product", section.WorkspaceName,
            "The section is grouped under the name the caller paired with the client.");
        Assert.Equal(NeutralTestProduct.Personal.ToString().ToLowerInvariant(), section.ScopeText);
        Assert.Equal(NeutralTestProduct.Personal, section.Scope);
        Assert.Equal($"Product  —  {section.ScopeText} scope", section.Title);
        SaveChangeEntryViewModel entry = Assert.Single(section.Entries);
        Assert.Equal("theme", entry.Key);
        Assert.Equal(ChangeKind.Added, entry.Kind);
    }

    /// <summary>A builder that stopped after the first source would look healthy with one.</summary>
    [Fact]
    public void Build_TwoSources_ProducesASectionForEachInOrder_SkippingCleanOnes()
    {
        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build(
            [
                new DirtySource(DirtyClient("theme", "dark"), "First"),
                new DirtySource(Client(), "Clean"),
                new DirtySource(DirtyClient("neutral", "x"), "Second"),
            ],
            Text);

        Assert.NotNull(dlg);
        MessageAssert.SequenceEqual(
            new[] { "First", "Second" },
            dlg!.Sections.Select(s => s.WorkspaceName).ToArray(),
            "Both dirty sources contribute, in order; the clean one adds no empty section.");
    }

    [Fact]
    public void Build_RestoreContext_SwitchesModeAndEveryPieceOfWordingWithIt()
    {
        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build(
            [new DirtySource(DirtyClient(), "Product")], Text, isRestoreContext: true);

        Assert.NotNull(dlg);
        Assert.Equal(SaveDialogMode.Restore, dlg!.Mode);
        Assert.Equal(nameof(SaveDialogText.WillBeRestoredTo), dlg.ActionVerb);
        MessageAssert.Equal(nameof(SaveDialogText.WillBeRestoredTo), dlg.Sections[0].ActionVerb,
            "The section carries the verb too, so it renders without reaching back to the dialog.");
        Assert.Equal(nameof(SaveDialogText.RestoreTitle), dlg.WindowTitle);
        Assert.Equal(nameof(SaveDialogText.RestoreConfirmButton), dlg.ConfirmButtonLabel);
    }

    [Fact]
    public void Build_SaveContext_UsesTheSaveWording()
    {
        SaveChangesDialogViewModel? dlg =
            SaveDialogBuilder.Build([new DirtySource(DirtyClient(), "Product")], Text);

        Assert.NotNull(dlg);
        Assert.Equal(SaveDialogMode.Save, dlg!.Mode);
        Assert.Equal(nameof(SaveDialogText.WillBeWrittenTo), dlg.Sections[0].ActionVerb);
        Assert.Equal(nameof(SaveDialogText.SaveTitle), dlg.WindowTitle);
    }

    /// <summary>
    /// Asserts against literal slot names, not <c>Text.AccessibleNameFor</c>: a fixture computed by
    /// the thing under test cannot detect that thing moving.
    /// </summary>
    [Fact]
    public void Build_GivesEveryEntryTheAccessibleNameForItsOwnKind()
    {
        AgentConfigClientCore client = Client(baselineJson: """{"theme":"light","gone":1}""");
        client.SetValue("theme", "dark");
        client.SetValue("neutral", true);
        client.RemoveValue("gone", NeutralTestProduct.Personal);

        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build([new DirtySource(client, "Product")], Text);

        Assert.NotNull(dlg);
        Assert.Equal(ChangeKind.Modified, Entry(dlg!, "theme").Kind);
        Assert.Equal("KindModified", Entry(dlg, "theme").KindAccessibleName);
        Assert.Equal(ChangeKind.Added, Entry(dlg, "neutral").Kind);
        Assert.Equal("KindAdded", Entry(dlg, "neutral").KindAccessibleName);
        SaveChangeEntryViewModel removed = Entry(dlg, "gone");
        Assert.Equal(ChangeKind.Removed, removed.Kind);
        Assert.Equal("KindRemoved", removed.KindAccessibleName);
        MessageAssert.Null(removed.NewValue, "A removed key has no new value to show.");
        Assert.Equal("1", removed.OldValue);
    }

    [Fact]
    public void Build_ShortensPathsUnderTheHomeDirectory_AndLeavesOthersAlone()
    {
        string home = PlatformPaths.UserProfile;
        Assert.False(string.IsNullOrEmpty(home), "Precondition: a home directory is resolvable.");

        AgentConfigClientCore inside = Client(Path.Combine(home, NeutralTestProduct.HomeDirectoryName, "settings.json"));
        inside.SetValue("theme", "dark");

        // A path that cannot be under the home directory on any platform.
        string outsideFile = Path.Combine("/etc", "agent", "settings.json");
        AgentConfigClientCore outside = Client(outsideFile);
        outside.SetValue("theme", "dark");

        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build(
            [new DirtySource(inside, "Inside"), new DirtySource(outside, "Outside")], Text);

        Assert.NotNull(dlg);
        string insidePath = dlg!.Sections.Single(s => s.WorkspaceName == "Inside").FilePath;
        string outsidePath = dlg.Sections.Single(s => s.WorkspaceName == "Outside").FilePath;

        MessageAssert.Equal($"~/{NeutralTestProduct.HomeDirectoryName}/settings.json", insidePath,
            "A path under the home directory is shown with a leading '~' and '/' separators.");
        MessageAssert.Equal(outsideFile, outsidePath, "A path outside the user profile is shown verbatim.");
    }

    [Fact]
    public void Build_TruncatesLongValues_ButKeepsTheFullOneForTheTooltip()
    {
        string longValue = new('x', 200);
        AgentConfigClientCore client = Client();
        client.SetValue("theme", longValue);

        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build([new DirtySource(client, "Product")], Text);

        Assert.NotNull(dlg);
        SaveChangeEntryViewModel entry = Entry(dlg!, "theme");
        Assert.True(entry.NewValue!.EndsWith('…'), "The displayed value is truncated.");
        MessageAssert.Equal(81, entry.NewValue.Length, "80 characters plus the ellipsis.");
        OrdinalAssert.Contains(longValue, entry.FullNewValue!);
    }

    // ── Danger: classified per source, against the value that will be on disk ──

    /// <summary>
    /// <c>JsonDiff</c> carries only the added element for an array change; the rule must see the
    /// whole array as it will exist on disk.
    /// </summary>
    [Fact]
    public void ArrayChange_IsClassifiedAgainstTheWholeArray_NotTheChangedElement()
    {
        AgentConfigClientCore client = Client(baselineJson: $$"""{"{{ArrayKey}}":["safe"]}""");
        client.SetValue(ArrayKey, new JsonArray("safe", "run *"));

        SaveChangesDialogViewModel? dlg =
            SaveDialogBuilder.Build([new DirtySource(client, "Product", Table())], Text);

        Assert.NotNull(dlg);
        SaveChangeEntryViewModel entry = Entry(dlg!, ArrayKey);
        MessageAssert.Equal("\"run *\"", entry.FullNewValue,
            "precondition: the diff carries ONE ELEMENT, not the array.");
        Assert.Equal(AppSeverity.Critical, entry.Danger.Severity);
        Assert.True(entry.Danger.IsDangerNow, "the predicate must receive the whole array.");
    }

    [Fact]
    public void UnsafeScalarChange_IsFlaggedAndHeadlined()
    {
        AgentConfigClientCore client = Client();
        client.SetValue(ToggleKey, true);
        client.SetValue(SecretKey, "helper");

        SaveChangesDialogViewModel? dlg =
            SaveDialogBuilder.Build([new DirtySource(client, "Product", Table())], Text);

        Assert.NotNull(dlg);
        SaveChangeEntryViewModel toggle = Entry(dlg!, ToggleKey);
        Assert.True(toggle.Danger.IsDangerNow);
        Assert.True(toggle.HasDangerSeverity);
        Assert.Equal("Critical: Turns the guard off.", toggle.DangerAccessibleText);
        MessageAssert.Equal(1, dlg.UnsafeChangeCount,
            "Only the toggle holds an unsafe value; the credential key has no predicate.");
        Assert.True(dlg.HasUnsafeChanges);
        Assert.Equal("UnsafeChangeWarningFormat 1", dlg.UnsafeChangeWarning);
    }

    [Fact]
    public void EscalationUsesTheScopeOfTheFileBeingWritten()
    {
        AgentConfigClientCore atPersonal = Client();
        atPersonal.SetValue(SecretKey, "helper");
        AgentConfigClientCore atWorkspace = Client("workspace.json", NeutralTestProduct.Workspace);
        atWorkspace.SetValue(SecretKey, "helper");

        SaveChangesDialogViewModel? personal =
            SaveDialogBuilder.Build([new DirtySource(atPersonal, "Product", Table())], Text);
        SaveChangesDialogViewModel? workspace =
            SaveDialogBuilder.Build([new DirtySource(atWorkspace, "Product", Table())], Text);

        Assert.Equal(AppSeverity.Caution, Entry(personal!, SecretKey).Danger.Severity);
        MessageAssert.Equal(AppSeverity.Critical, Entry(workspace!, SecretKey).Danger.Severity,
            "the escalating scope is the one the document belongs to.");
    }

    [Fact]
    public void EachSourceIsClassifiedByItsOwnTable()
    {
        AgentConfigClientCore withTable = Client();
        withTable.SetValue(ToggleKey, true);
        AgentConfigClientCore without = Client();
        without.SetValue(ToggleKey, true);

        SaveChangesDialogViewModel? dlg = SaveDialogBuilder.Build(
            [new DirtySource(withTable, "Has A Table", Table()), new DirtySource(without, "Has No Table")],
            Text);

        Assert.NotNull(dlg);
        SaveChangeEntryViewModel flagged =
            dlg!.Sections.Single(s => s.WorkspaceName == "Has A Table").Entries.Single();
        SaveChangeEntryViewModel plain =
            dlg.Sections.Single(s => s.WorkspaceName == "Has No Table").Entries.Single();

        Assert.Equal(AppSeverity.Critical, flagged.Danger.Severity);
        Assert.Same(DangerAssessment.Unremarkable, plain.Danger);
        Assert.False(plain.HasDangerSeverity);
        Assert.Equal(string.Empty, plain.DangerAccessibleText);
    }

    [Fact]
    public void DirtySource_KeepsWhatItWasGiven()
    {
        AgentConfigClientCore client = Client();
        IDangerClassifier table = Table();

        DirtySource source = new(client, "Name", table);

        Assert.Same(client, source.Client);
        Assert.Equal("Name", source.DisplayName);
        Assert.Same(table, source.Danger);
        MessageAssert.Null(new DirtySource(client, "Name").Danger, "The policy is optional.");
    }
}
