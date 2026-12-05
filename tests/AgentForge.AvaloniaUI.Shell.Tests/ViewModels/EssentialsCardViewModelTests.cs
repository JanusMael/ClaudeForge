using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Essentials;
using Bennewitz.Ninja.ScopedEditors.Abstractions;
using Bennewitz.Ninja.ScopedEditors.Messages;
using CommunityToolkit.Mvvm.Messaging;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// The Essentials card's own mechanism — value routing to the host's writer, the loading guard,
/// danger recomputation, the list commands, option narrowing and the deep link — driven through
/// cards a neutral host would declare (plans/00008 step 15).
/// </summary>
/// <remarks>
/// ClaudeForge.Tests reaches the same mechanism through Claude's curated card list
/// (<c>EssentialsViewModelTests</c>); that list is the product's statement and stays there. These
/// cards exist only to make each rule observable.
/// </remarks>
public sealed class EssentialsCardViewModelTests
{
    /// <summary>A card of <paramref name="kind"/> that counts its reads and writes.</summary>
    private sealed class Probe
    {
        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public EssentialsCardOptions Options(
            EssentialsCardKind kind,
            Func<EssentialsCardViewModel, bool>? danger = null) => new()
            {
                Id = "probe",
                Title = "Title",
                Body = "Body",
                Severity = AppSeverity.Caution,
                Kind = kind,
                ReadAsync = _ =>
                {
                    Reads++;
                    return Task.CompletedTask;
                },
                WriteAsync = _ =>
                {
                    Writes++;
                    return Task.CompletedTask;
                },
                IsDangerPredicate = danger,
                DangerBannerText = "Danger",
                AmberCalloutText = "Amber",
            };
    }

    // ── Construction ─────────────────────────────────────────────────────────

    [Fact]
    public void Construction_CarriesTheOptions_AndDoesNotWrite()
    {
        Probe probe = new();
        IReadOnlyList<ModelSuggestionItem> suggestions = [new("m-1", "Model One", "m-1")];
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.Int) with
        {
            ViewInGroupTitle = "Parts",
            ViewInGroupLabelFormat = "Open {0}",
            IsEnvVarCard = true,
            IntMinimum = 2,
            IntMaximum = 9,
            IntIncrement = 3,
            ModelSuggestions = suggestions,
            JsonPathFilter = "parts.bolt",
        });

        Assert.Equal("probe", card.Id);
        Assert.Equal("Title", card.Title);
        Assert.Equal("Body", card.Body);
        Assert.Equal(AppSeverity.Caution, card.Severity);
        Assert.Equal("Parts", card.ViewInGroupTitle);
        MessageAssert.Equal("Open Parts", card.ViewInGroupLabel, "The label is the host's format applied to the title.");
        Assert.True(card.IsEnvVarCard);
        Assert.Equal(2m, card.IntMinimum);
        Assert.Equal(9m, card.IntMaximum);
        Assert.Equal(3m, card.IntIncrement);
        Assert.Same(suggestions, card.ModelSuggestions);
        Assert.Equal("parts.bolt", card.JsonPathFilter);
        Assert.Equal("Danger", card.DangerBannerText);
        Assert.Equal("Amber", card.AmberCalloutText);
        Assert.Empty(card.EnumOptions);
        Assert.Empty(card.FilteredOptions);
        Assert.Equal(0, probe.Writes);
    }

    [Fact]
    public void Construction_WithoutAGroup_HasNoDeepLinkLabel()
    {
        EssentialsCardViewModel card = new(new Probe().Options(EssentialsCardKind.Bool));

        Assert.Equal(string.Empty, card.ViewInGroupLabel);
    }

    [Fact]
    public void Construction_RefusesNullOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new EssentialsCardViewModel(null!));
    }

    [Fact]
    public void Construction_EvaluatesDangerAgainstTheInitialState()
    {
        EssentialsCardViewModel card = new(new Probe().Options(EssentialsCardKind.Bool, _ => true));

        MessageAssert.Equal(true, card.IsDanger,
            "The banner reflects the state the card starts in, before any edit.");
    }

    [Fact]
    public async Task ReadAsync_RunsTheHostsReader()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.Bool));

        await card.ReadAsync();
        await card.ReadAsync();

        Assert.Equal(2, probe.Reads);
    }

    // ── Value routing: each kind writes on an edit and not while loading ─────

    [Fact]
    public void BoolEdit_WritesAndRecomputesDanger_ButNotWhileLoading()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.Bool, c => c.BoolValue == false));

        card.IsLoading = true;
        card.BoolValue = false;
        card.IsLoading = false;
        MessageAssert.Equal(0, probe.Writes, "A value set while loading is a read, not an edit.");
        MessageAssert.Equal(true, card.IsDanger, "Danger is recomputed even on the read path.");

        card.BoolValue = true;
        Assert.Equal(1, probe.Writes);
        Assert.False(card.IsDanger);

        card.BoolValue = null;
        Assert.Equal(2, probe.Writes);
    }

    [Fact]
    public void IntEdit_WritesAndRecomputesDanger_ButNotWhileLoading()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.Int, c => c.IntValue > 10));

        card.IsLoading = true;
        card.IntValue = 50;
        card.IsLoading = false;
        Assert.Equal(0, probe.Writes);
        Assert.True(card.IsDanger);

        card.IntValue = 5;
        Assert.Equal(1, probe.Writes);
        Assert.False(card.IsDanger);
    }

    [Fact]
    public void EnumEdit_WritesAndRecomputesDanger_ButNotWhileLoading()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.EnumString, c => c.EnumValue == "off")
            with { EnumOptions = ["on", "off"] });

        card.IsLoading = true;
        card.EnumValue = "off";
        card.IsLoading = false;
        Assert.Equal(0, probe.Writes);
        Assert.True(card.IsDanger);

        card.EnumValue = "on";
        Assert.Equal(1, probe.Writes);
        Assert.False(card.IsDanger);

        card.EnumValue = null;
        Assert.Equal(2, probe.Writes);
    }

    // ── Enum presentation and narrowing ──────────────────────────────────────

    [Fact]
    public void EnumCard_IsStrictOrFreeForm_ByAllowsFreeForm()
    {
        Probe probe = new();
        EssentialsCardViewModel strict = new(probe.Options(EssentialsCardKind.EnumString) with { EnumOptions = ["a"] });
        EssentialsCardViewModel free = new(probe.Options(EssentialsCardKind.EnumString) with
        {
            EnumOptions = ["a"],
            AllowsFreeForm = true,
        });
        EssentialsCardViewModel other = new(probe.Options(EssentialsCardKind.Bool) with { AllowsFreeForm = true });

        Assert.True(strict.IsStrictEnumString);
        Assert.False(strict.IsFreeFormEnumString);
        Assert.True(free.IsFreeFormEnumString);
        Assert.False(free.IsStrictEnumString);
        MessageAssert.Equal(false, other.IsFreeFormEnumString || other.IsStrictEnumString,
            "Neither picker renders on a card that is not an enum.");
    }

    [Fact]
    public void SetFilteredOptions_KeepsAStillOfferedSelection_WithoutWriting()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.EnumString) with
        {
            EnumOptions = ["low", "mid", "high"],
        });
        card.IsLoading = true;
        card.EnumValue = "mid";
        card.IsLoading = false;

        card.SetFilteredOptions(["MID", "high"]);

        Assert.Equal(new[] { "MID", "high" }, card.FilteredOptions);
        MessageAssert.Equal("mid", card.EnumValue, "A selection still on offer (case-insensitively) survives.");
        MessageAssert.Equal(0, probe.Writes, "Narrowing the list is not an edit.");
        Assert.False(card.IsLoading);
        MessageAssert.SequenceEqual(new[] { "low", "mid", "high" }, card.EnumOptions,
            "The full option set is kept; only the offered list narrows.");
    }

    [Fact]
    public void SetFilteredOptions_RestoresAnOuterLoadingFlag()
    {
        EssentialsCardViewModel card = new(new Probe().Options(EssentialsCardKind.EnumString));
        card.IsLoading = true;

        card.SetFilteredOptions(["x"]);

        Assert.True(card.IsLoading);
    }

    // ── StringList ───────────────────────────────────────────────────────────

    [Fact]
    public void AddStringListEntry_TrimsAddsClearsAndWrites_SkippingBlanksAndDuplicates()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.StringList,
            c => c.StringListValues.Contains("*")));

        card.NewStringListEntry = "  example.test  ";
        card.AddStringListEntryCommand.Execute(null);

        Assert.Equal(new[] { "example.test" }, card.StringListValues);
        MessageAssert.Equal(string.Empty, card.NewStringListEntry, "The add box clears after an add.");
        Assert.Equal(1, probe.Writes);

        card.NewStringListEntry = "example.test";
        card.AddStringListEntryCommand.Execute(null);
        card.NewStringListEntry = "   ";
        card.AddStringListEntryCommand.Execute(null);

        MessageAssert.Equal(1, probe.Writes, "A duplicate or a blank entry is not an edit.");
        Assert.Single(card.StringListValues);

        card.NewStringListEntry = "*";
        card.AddStringListEntryCommand.Execute(null);
        MessageAssert.Equal(true, card.IsDanger, "Adding the unsafe entry raises the banner.");

        card.RemoveStringListEntryCommand.Execute("*");
        Assert.False(card.IsDanger);
        Assert.Equal(3, probe.Writes);

        card.RemoveStringListEntryCommand.Execute(null);
        Assert.Equal(3, probe.Writes);
    }

    [Fact]
    public void StringListChange_WhileLoading_DoesNotWrite()
    {
        Probe probe = new();
        EssentialsCardViewModel card = new(probe.Options(EssentialsCardKind.StringList));

        card.IsLoading = true;
        card.StringListValues.Add("loaded");
        card.IsLoading = false;

        Assert.Equal(0, probe.Writes);
    }

    // ── Callout and deep link ────────────────────────────────────────────────

    [Fact]
    public void ActivateAmberCallout_ShowsIt()
    {
        EssentialsCardViewModel card = new(new Probe().Options(EssentialsCardKind.Bool));
        Assert.False(card.ShowAmberCallout);

        card.ActivateAmberCallout();

        Assert.True(card.ShowAmberCallout);
    }

    [Fact]
    public void ViewInGroup_SendsTheGroupAndFilter_OnlyWhenThereIsAGroup()
    {
        Probe probe = new();
        EssentialsCardViewModel linked = new(probe.Options(EssentialsCardKind.Bool) with
        {
            ViewInGroupTitle = "Parts",
            JsonPathFilter = "parts.bolt",
        });
        EssentialsCardViewModel unlinked = new(probe.Options(EssentialsCardKind.Bool));
        List<NavigateToNavGroupMessage> received = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigateToNavGroupMessage>(recipient, (_, m) => received.Add(m));
        try
        {
            unlinked.ViewInGroupCommand.Execute(null);
            linked.ViewInGroupCommand.Execute(null);
        }
        finally
        {
            WeakReferenceMessenger.Default.Unregister<NavigateToNavGroupMessage>(recipient);
        }

        NavigateToNavGroupMessage message = Assert.Single(received);
        Assert.Equal("Parts", message.GroupTitle);
        Assert.Equal("parts.bolt", message.PropertyFilter);
    }

    // ── ModelSuggestionItem ──────────────────────────────────────────────────

    [Fact]
    public void ModelSuggestion_ToStringIsTheCommittedValue_NotTheLabel()
    {
        ModelSuggestionItem item = new("model-x[1m]", "Model X", "model-x[1m]");

        MessageAssert.Equal("model-x[1m]", item.ToString(),
            "The picker matches and commits ToString(), which must be the value written to the file.");
        Assert.Equal("Model X", item.Label);
        Assert.Equal("model-x[1m]", item.Detail);
        Assert.Null(new ModelSuggestionItem("v", "l").Detail);
    }
}
