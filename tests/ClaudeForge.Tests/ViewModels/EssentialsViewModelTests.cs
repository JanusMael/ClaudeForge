using Bennewitz.Ninja.AgentForge.Core.Platform;
using System.Collections;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.ScopedEditors.Abstractions;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Raw;
using Bennewitz.Ninja.ClaudeForge.Services;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Bennewitz.Ninja.AppServices.Abstractions;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Essentials;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Env;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels;

/// <summary>
/// Pins the Essentials page contract:
/// curated card list shape, value bindings round-trip through the SDK
/// client, danger-banner predicates, env-var source attribution, and the
/// amber-callout deep-link surface.
/// <para>
/// Uses a real <see cref="Bennewitz.Ninja.AgentForge.Sdk.ClaudeConfigClientBase"/> over an
/// in-memory <see cref="Bennewitz.Ninja.AgentForge.Core.Settings.SettingsWorkspace"/> via
/// <c>FromExistingWorkspace</c> — same pattern as
/// <c>EnvironmentEditorViewModelTests</c> — to avoid disk I/O while still
/// exercising the production SetValue / GetEffective / Env path.
/// </para>
/// </summary>
public sealed class EssentialsViewModelTests
{
    /// <summary>Builds a ClaudeCodeClient over an in-memory User workspace.</summary>
    private static ClaudeConfigClientBase MakeClient(string userJson = "{}")
    {
        JsonObject root = (JsonObject)JsonNode.Parse(userJson)!;
        SettingsDocument doc = new(ClaudeConfigScopes.User, "user.json", root, isReadOnly: false);
        SettingsWorkspace ws = new([doc], ClaudeMergePolicy.Instance);
        return ClaudeCodeClient.FromExistingWorkspace(ClaudeEnvironment.Empty, 
            ws, ClaudeConfigScopes.User, schemaRegistry: new SchemaRegistry());
    }

    private static EssentialsViewModel MakeVm(
        ClaudeConfigClientBase? client = null,
        FakeEnvironmentProvider? envProvider = null)
    {
        return new EssentialsViewModel(client ?? MakeClient(), envProvider ?? new FakeEnvironmentProvider());
    }

    // ── Card list shape ──────────────────────────────────────────────────

    [Fact]
    public void Cards_PinnedSet_HasFourteenCards()
    {
        EssentialsViewModel vm = MakeVm();
        MessageAssert.Equal(14, vm.Cards.Count,
            "Pinned set is hand-curated; promoting / demoting a card must update both " +
            "EssentialsViewModel.BuildCards and this test in lock-step.");
    }

    [Fact]
    public void Cards_AllIdsAreUnique()
    {
        EssentialsViewModel vm = MakeVm();
        List<string> ids = vm.Cards.Select(c => c.Id).ToList();
        int unique = ids.Distinct().Count();
        MessageAssert.Equal(ids.Count, unique, "Each card Id must be unique — search deep-links use Id as key.");
    }

    /// <summary>
    /// Every card carries a real severity, and none of them is <see cref="AppSeverity.Neutral"/>.
    /// </summary>
    /// <remarks>
    /// ⛔⛔ <b>This replaces <c>Cards_AllHaveSeverityBrush</c>, which could not fail.</b> That test
    /// asserted <c>SeverityBrush</c> was non-null while the constructor assigned it
    /// unconditionally — parsing a hex string and falling back to grey when the parse failed. So
    /// it passed for a card whose colour was <c>"not-a-colour"</c> just as happily as for a
    /// correct one, which is the opposite of what it looked like it was checking.
    /// <para>
    /// The severity is an enum now, so "is it present" is answered by the compiler and is not
    /// worth a test. What is worth asserting is the thing the type cannot enforce: a card is on
    /// the Essentials page precisely BECAUSE it matters, so <c>Neutral</c> — the zero value, and
    /// therefore what a forgotten argument would produce — is never right here.
    /// </para>
    /// </remarks>
    [Fact]
    public void EveryCardHasANonNeutralSeverity()
    {
        EssentialsViewModel vm = MakeVm();

        Assert.True(vm.Cards.Count > 0, "no cards built — the assertion below would be vacuous");

        foreach (EssentialsCardViewModel c in vm.Cards)
        {
            Assert.True(Enum.IsDefined(c.Severity),
                $"card '{c.Id}' has severity {(int)c.Severity}, which is not a declared member");
            MessageAssert.NotEqual(AppSeverity.Neutral, c.Severity,
                $"card '{c.Id}' is pinned to the Essentials page, so it is not unremarkable — "
                + "Neutral is the enum's zero value and reads as a forgotten argument");
        }
    }

    /// <summary>
    /// The severities actually spread across the scale rather than collapsing to one value.
    /// </summary>
    /// <remarks>
    /// A migration that mapped every card to the same member would satisfy every per-card
    /// assertion above and quietly destroy the distinction the dot exists to draw. The old hex
    /// strings were three distinct values; the enum must still be.
    /// </remarks>
    [Fact]
    public void TheCardsUseMoreThanOneSeverity()
    {
        EssentialsViewModel vm = MakeVm();
        List<AppSeverity> distinct = vm.Cards.Select(c => c.Severity).Distinct().ToList();

        Assert.True(distinct.Count >= 3,
            "expected at least three distinct severities across the cards (the migration replaced "
            + "#D32F2F / #F4B400 / #1976D2), got: "
            + string.Join(", ", distinct.OrderBy(d => d)));
    }

    /// <summary>
    /// pin the user-specified display order so a future
    /// reordering of the BuildCards list doesn't silently regress UX.
    /// Order groups cards by user mental model: day-to-day tunables
    /// first, security knobs in the middle, rarely-touched update knob
    /// at the end.
    /// </summary>
    [Fact]
    public void Cards_AreInUserSpecifiedOrder()
    {
        EssentialsViewModel vm = MakeVm();
        List<string> ids = vm.Cards.Select(c => c.Id).ToList();

        string[] expected =
        [
            EssentialsViewModel.CardIdAutoMemoryEnabled, // 1
            EssentialsViewModel.CardIdMaxOutputTokens, // 2
            EssentialsViewModel.CardIdMaxThinkingTokens, // 3
            EssentialsViewModel.CardIdEffortLevel, // 4
            EssentialsViewModel.CardIdFastMode, // 5
            EssentialsViewModel.CardIdModel, // 6
            EssentialsViewModel.CardIdDisableWorkflows, // 7
            EssentialsViewModel.CardIdWorkflowKeywordTrigger, // 8
            EssentialsViewModel.CardIdWorkflowSizeGuideline, // 9
            EssentialsViewModel.CardIdDisableBypass, // 10
            EssentialsViewModel.CardIdEnableAllProjectMcp, // 11
            EssentialsViewModel.CardIdSandboxEnabled, // 12
            EssentialsViewModel.CardIdSandboxDomains, // 13
            EssentialsViewModel.CardIdAutoUpdatesChannel, // 14
        ];

        MessageAssert.SequenceEqual(expected, ids,
            "Display order is part of the design contract — BuildCards must produce these card ids in this exact sequence.");
    }

    // ── Round-trip through the SDK ───────────────────────────────────────

    [Fact]
    public async Task BoolCard_WriteThroughSdk_PersistsToWorkspace()
    {
        ClaudeConfigClientBase client = MakeClient();
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdEnableAllProjectMcp)!;

        // Set true → SDK SetValue is invoked via the auto-write partial OnBoolValueChanged.
        card.BoolValue = true;

        // Read back via the typed accessor we'd expect the GUI editor pages to use.
        Assert.True(client.GetEffective<bool?>("enableAllProjectMcpServers"),
            "Setting BoolValue=true must persist through SetValue to settings.json.");
    }

    [Fact]
    public async Task BoolCard_NullValue_RemovesProperty()
    {
        ClaudeConfigClientBase client = MakeClient("""{"enableAllProjectMcpServers": true}""");
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdEnableAllProjectMcp)!;
        Assert.True(card.BoolValue, "Initial read should pick up the User-scope value.");

        // null = inherit / remove — auto-write fires RemoveValue path.
        card.BoolValue = null;

        // After removal, the effective value falls back to default(bool?) = null.
        MessageAssert.Null(client.GetEffective<bool?>("enableAllProjectMcpServers"),
            "BoolValue=null must remove the key from the User document.");
    }

    [Fact]
    public async Task EnumCard_WriteThroughSdk_PersistsModel()
    {
        ClaudeConfigClientBase client = MakeClient();
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdModel)!;
        card.EnumValue = "opus";

        MessageAssert.Equal("opus", client.GetEffective<string>("model"),
            "EnumValue write must round-trip through the SDK.");
    }

    [Fact]
    public async Task IntCard_EnvVarRoundTrip_PersistsToEnvMap()
    {
        ClaudeConfigClientBase client = MakeClient();
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxThinkingTokens)!;
        card.IntValue = 32000;

        MessageAssert.Equal("32000", client.Env.Get(EnvVarKey.MaxThinkingTokens),
            "IntValue=32000 on the MAX_THINKING_TOKENS card must write to env.MAX_THINKING_TOKENS.");
    }

    [Fact]
    public async Task IntCard_NullValue_RemovesEnvKey()
    {
        ClaudeConfigClientBase client = MakeClient("""{"env": {"MAX_THINKING_TOKENS": "32000"}}""");
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxThinkingTokens)!;
        MessageAssert.Equal(32000, card.IntValue, "Initial read should parse the on-disk env value.");

        card.IntValue = null;

        MessageAssert.Null(client.Env.Get(EnvVarKey.MaxThinkingTokens),
            "IntValue=null must remove the env-map key.");
    }

    [Fact]
    public async Task StringListCard_AddEntry_PersistsArray()
    {
        ClaudeConfigClientBase client = MakeClient();
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdSandboxDomains)!;
        card.NewStringListEntry = "github.com";
        card.AddStringListEntryCommand.Execute(null);

        JsonArray? arr = client.GetEffective<JsonArray>("sandbox.network.allowedDomains");
        Assert.NotNull(arr);
        Assert.Equal(
            new[] { "github.com" },
            arr.Select(n => n!.GetValue<string>()).ToArray());
    }

    [Fact]
    public async Task StringListCard_RemoveEntry_PersistsRemoval()
    {
        ClaudeConfigClientBase client = MakeClient(
            """{"sandbox": {"network": {"allowedDomains": ["github.com", "registry.npmjs.org"]}}}""");
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdSandboxDomains)!;
        MessageAssert.Equal(2, card.StringListValues.Count, "Initial read should pick up both domains.");

        card.RemoveStringListEntryCommand.Execute("github.com");

        JsonArray? arr = client.GetEffective<JsonArray>("sandbox.network.allowedDomains");
        Assert.NotNull(arr);
        Assert.Equal(
            new[] { "registry.npmjs.org" },
            arr.Select(n => n!.GetValue<string>()).ToArray());
    }

    // ── Danger banner predicates ─────────────────────────────────────────

    [Fact]
    public async Task DangerBanner_EnableAllMcp_FiresOnTrue()
    {
        EssentialsViewModel vm = MakeVm();
        await vm.RefreshAsync();
        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdEnableAllProjectMcp)!;

        Assert.False(card.IsDanger, "Default (null) value must not show the danger banner.");

        card.BoolValue = true;
        Assert.True(card.IsDanger, "BoolValue=true on the auto-trust-MCP card MUST trigger the danger banner.");

        card.BoolValue = false;
        Assert.False(card.IsDanger, "BoolValue=false must clear the danger banner.");
    }

    [Fact]
    public async Task DangerBanner_SandboxEnabled_FiresOnFalse()
    {
        EssentialsViewModel vm = MakeVm();
        await vm.RefreshAsync();
        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdSandboxEnabled)!;

        Assert.False(card.IsDanger, "Default (null = inherit) must not show the banner.");

        card.BoolValue = false;
        Assert.True(card.IsDanger, "Sandbox disabled MUST trigger the danger banner.");

        card.BoolValue = true;
        Assert.False(card.IsDanger, "Sandbox enabled clears the banner.");
    }

    // ── Env-var source attribution ───────────────────────────────────────

    [Fact]
    public async Task EnvSource_PrefersSettingsJson_OverOsUser()
    {
        ClaudeConfigClientBase client = MakeClient("""{"env": {"MAX_THINKING_TOKENS": "1000"}}""");
        FakeEnvironmentProvider env = new();
        env.User["MAX_THINKING_TOKENS"] = "9999";

        EssentialsViewModel vm = MakeVm(client, env);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxThinkingTokens)!;
        Assert.True(card.HasSettingsJsonSource);
        Assert.True(card.HasOsUserSource);
        MessageAssert.Equal(
            Strings.LabelEssentialsEnvSourceSettings,
            card.EffectiveEnvSourceLabel,
            "settings.json must win over OS user-scope env.");
    }

    [Fact]
    public async Task EnvSource_OsUser_WhenSettingsJsonIsEmpty()
    {
        ClaudeConfigClientBase client = MakeClient();
        FakeEnvironmentProvider env = new();
        env.User["CLAUDE_CODE_MAX_OUTPUT_TOKENS"] = "8000";

        EssentialsViewModel vm = MakeVm(client, env);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxOutputTokens)!;
        Assert.False(card.HasSettingsJsonSource);
        Assert.True(card.HasOsUserSource);
        Assert.Equal(
            Strings.LabelEssentialsEnvSourceUser,
            card.EffectiveEnvSourceLabel);
    }

    [Fact]
    public async Task EnvSource_None_WhenNoneSet()
    {
        EssentialsViewModel vm = MakeVm();
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxThinkingTokens)!;
        Assert.False(card.HasSettingsJsonSource);
        Assert.False(card.HasOsUserSource);
        Assert.False(card.HasOsMachineSource);
        Assert.Equal(
            Strings.LabelEssentialsEnvSourceNone,
            card.EffectiveEnvSourceLabel);
    }

    /// <summary>
    /// Regression for the 2026-05-13 Bug B fix.  The OS env-var probe in
    /// <c>UpdateEnvSourceLabelsAsync</c> reads from
    /// <c>IEnvironmentProvider.GetVariables(EnvironmentVariableTarget.User|Machine)</c>
    /// — synchronous IO that, on Windows Machine scope, hits the registry.
    /// To keep the dispatcher responsive on every workspace reload, the
    /// reads must run on a thread-pool worker via Task.Run.  This test
    /// fails if anyone removes the wrap.
    /// </summary>
    [Fact]
    public async Task RefreshAsync_RunsEnvProbeOnThreadPool()
    {
        ThreadCapturingEnvProvider env = new();
        ClaudeConfigClientBase client = MakeClient();

        // Run RefreshAsync from a dedicated non-thread-pool thread so the
        // "caller is NOT the thread pool" baseline isn't accidentally
        // satisfied (a normal test method already runs on a thread-pool
        // worker, which would make any Task.Run-vs-no-Task.Run comparison
        // unreliable).
        Exception? threadFault = null;
        Thread callerThread = new(() =>
        {
            try
            {
                EssentialsViewModel vm = new(client, env);
                vm.RefreshAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                threadFault = ex;
            }
        });
        callerThread.Start();
        callerThread.Join();
        if (threadFault is not null)
        {
            throw threadFault;
        }

        Assert.True(env.SawProbe,
            "Test invariant: at least one env-var card must have called GetVariables.");
        Assert.True(env.AllProbesFromThreadPool,
            "GetVariables must run on a thread-pool thread — " +
            "did someone remove the Task.Run(...) wrap in EssentialsViewModel.UpdateEnvSourceLabelsAsync?");
    }

    /// <summary>
    /// Regression: The <c>IsLoading</c> guard on env-int cards prevents
    /// the read-path IntValue assignment from recursing through
    /// <c>OnIntValueChanged</c> → <c>WriteAsync</c>.  Before 89bdb68 the
    /// read body was synchronous so the guard's scope was nanoseconds;
    /// after the Task.Run wrap for the registry probe the body became
    /// truly async, and if the guard spans the await, a user typing into
    /// the NumericUpDown during the still-pending registry probe gets
    /// their <c>OnIntValueChanged</c> short-circuited.  Reported by user
    /// typed 60000 into MaxOutputTokens, value didn't appear
    /// in the Save dialog, was gone on return.  This test uses a gated
    /// env provider to keep the read in its async phase, then writes to
    /// the card and asserts the SDK reflects it — fails if anyone widens
    /// the IsLoading scope back over the await.
    /// </summary>
    [Fact]
    public void IntValueWrite_NotSuppressed_WhileReadIsInAsyncPhase()
    {
        // Gated env provider: GetVariables blocks the thread-pool worker
        // until we release the gate, keeping ReadEnvIntAsync suspended at
        // its `await UpdateEnvSourceLabelsAsync` — i.e. exactly the window
        // where the bug used to manifest.
        ManualResetEventSlim gate = new(initialState: false);
        GatedEnvProvider env = new(gate);
        ClaudeConfigClientBase client = MakeClient();

        // ctor fires RefreshAsync fire-and-forget; the synchronous portion
        // of ReadEnvIntAsync runs to completion (IsLoading=true → IntValue
        // assignment → IsLoading=false in the new fix's tight finally),
        // then the await yields and the worker thread blocks on the gate.
        EssentialsViewModel vm = new(client, env);

        // Simulate a user typing into the NumericUpDown.  With the bug,
        // IsLoading would still be true here and OnIntValueChanged would
        // short-circuit.  With the fix, the write propagates synchronously
        // through OnIntValueChanged → _ = WriteAsync() → WriteEnvIntAsync's
        // sync portion → _client.Env.Set.
        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxOutputTokens)!;
        card.IntValue = 60000;

        MessageAssert.Equal("60000", client.Env.Get(EnvVarKey.MaxOutputTokens),
            "User write into IntValue was silently suppressed.  " +
            "Either IsLoading guard scope widened back over the await, or " +
            "OnIntValueChanged short-circuit ran while IsLoading was still set.");

        // Release the gate so RefreshAsync's pending tasks can complete.
        // Without this, the test process leaves a dangling worker thread
        // blocked indefinitely (manageable, but unclean).
        gate.Set();
    }

    /// <summary>
    /// repro for the user-reported "Save dialog doesn't show
    /// my MaxOutputTokens change" bug.  Mimics the real reload flow:
    /// construct VM with client A, wait for initial refresh, call
    /// RefreshAsync(B) to simulate a profile switch, then write to
    /// IntValue and assert the new client picks it up.
    /// </summary>
    [Fact]
    public async Task IntValueWrite_AfterRefreshWithNewClient_PropagatesToNewClient()
    {
        ClaudeConfigClientBase clientA = MakeClient();
        FakeEnvironmentProvider env = new();
        EssentialsViewModel vm = new(clientA, env);
        await vm.RefreshAsync(); // first refresh completes

        // Simulate a profile switch — new SDK client over a different
        // in-memory workspace.
        ClaudeConfigClientBase clientB = MakeClient();
        await vm.RefreshAsync(clientB);

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxOutputTokens)!;
        MessageAssert.Null(card.IntValue, "Precondition: both clients have empty env, so card reads null.");

        // Simulate user typing 60000 into the spinner.
        card.IntValue = 60000;

        MessageAssert.Equal("60000", clientB.Env.Get(EnvVarKey.MaxOutputTokens),
            "After RefreshAsync(B), writes from the card should land on client B (the current one).");
        MessageAssert.Null(clientA.Env.Get(EnvVarKey.MaxOutputTokens),
            "Client A should NOT receive the write (it was superseded by client B).");
        Assert.True(clientB.HasUnsavedChanges,
            "Client B's workspace should be marked dirty by the env write.");
    }

    /// <summary>
    /// full Save-dialog-roundtrip simulation: write IntValue,
    /// then ask SaveDialogBuilder to render its preview.  Asserts the env
    /// change appears in the diff.  This is what the user's "Save dialog
    /// doesn't show my change" symptom is testing — if this test passes
    /// but the user still sees the symptom, the bug is upstream of the
    /// SDK / SaveDialogBuilder (binding, MWVM wiring, etc.).
    /// </summary>
    [Fact]
    public async Task IntValueWrite_AppearsInSaveDialogDiff()
    {
        ClaudeConfigClientBase client = MakeClient();
        FakeEnvironmentProvider env = new();
        EssentialsViewModel vm = new(client, env);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdMaxOutputTokens)!;
        card.IntValue = 60000;

        SaveChangesDialogViewModel? summary = SaveDialogBuilder.Build(
            [new DirtySource(client, "Claude Code")], ClaudeSaveDialogText.Create());
        MessageAssert.NotNull(summary,
            "SaveDialogBuilder returned null even though HasUnsavedChanges should be true — " +
            "this means JsonDiff didn't pick up the env change.");
        List<SaveChangeEntryViewModel> allEntries = summary.Sections.SelectMany(s => s.Entries).ToList();
        // JsonDiff for a newly-added top-level object emits ONE entry at the
        // key's own path with the whole subtree as NewValue (no recursion
        // for added objects).  When env was already present at baseline,
        // the diff recurses and emits "Added env.MAX_OUTPUT_TOKENS" instead.
        // Either form proves the env change is visible to the save dialog.
        bool envChangeVisible =
            allEntries.Any(e => e.Key.Contains("MAX_OUTPUT_TOKENS", StringComparison.Ordinal))
            || allEntries.Any(e => e.Key == "env"
                                   && (e.NewValue ?? "").Contains("MAX_OUTPUT_TOKENS", StringComparison.Ordinal));
        Assert.True(envChangeVisible,
            "Save dialog summary does not surface MAX_OUTPUT_TOKENS.  Entries: " +
            string.Join(", ", allEntries.Select(e => $"{e.Kind} {e.Key} → {e.NewValue}")));
    }

    /// <summary>
    /// IEnvironmentProvider that blocks <c>GetVariables</c> on a
    /// <see cref="ManualResetEventSlim"/> so a test can deterministically
    /// pause <c>UpdateEnvSourceLabelsAsync</c> at its async phase.
    /// </summary>
    private sealed class GatedEnvProvider : IEnvironmentProvider
    {
        private readonly ManualResetEventSlim _gate;
        private readonly ManualResetEventSlim? _entered;

        public GatedEnvProvider(ManualResetEventSlim gate, ManualResetEventSlim? entered = null)
        {
            _gate = gate;
            _entered = entered;
        }

        public IDictionary GetVariables(EnvironmentVariableTarget target)
        {
            _entered?.Set(); // signal the probe was reached, BEFORE blocking on the gate
            _gate.Wait();
            return new Dictionary<string, string>();
        }

        public void SetVariable(string name, string? value, EnvironmentVariableTarget target)
        {
        }
    }

    /// <summary>
    /// IEnvironmentProvider that records whether every GetVariables call
    /// happened on a thread-pool thread.  Mirrors the
    /// <c>ThreadCapturingFakeClient</c> pattern in MemoryEditorViewModelTests.
    /// </summary>
    private sealed class ThreadCapturingEnvProvider : IEnvironmentProvider
    {
        public bool SawProbe { get; private set; }
        public bool AllProbesFromThreadPool { get; private set; } = true;

        public IDictionary GetVariables(EnvironmentVariableTarget target)
        {
            SawProbe = true;
            if (!Thread.CurrentThread.IsThreadPoolThread)
            {
                AllProbesFromThreadPool = false;
            }

            return new Dictionary<string, string>();
        }

        public void SetVariable(string name, string? value, EnvironmentVariableTarget target)
        {
        }
    }

    // ── Amber callout (search deep-link target) ──────────────────────────

    [Fact]
    public async Task ActivateAmberCalloutFor_SetsFlagOnTargetCard()
    {
        EssentialsViewModel vm = MakeVm();
        await vm.RefreshAsync();

        Assert.True(vm.Cards.All(c => !c.ShowAmberCallout),
            "Precondition: no callout active before deep-link.");

        vm.ActivateAmberCalloutFor(EssentialsViewModel.CardIdSandboxEnabled);

        EssentialsCardViewModel sandbox = vm.GetCardById(EssentialsViewModel.CardIdSandboxEnabled)!;
        Assert.True(sandbox.ShowAmberCallout);
        // No spillage onto other cards.
        Assert.Single(vm.Cards, c => c.ShowAmberCallout);
    }

    [Fact]
    public async Task ActivateAmberCalloutFor_UnknownId_NoOp()
    {
        EssentialsViewModel vm = MakeVm();
        await vm.RefreshAsync();

        // Should not throw, should not flip any flag.
        vm.ActivateAmberCalloutFor("not-a-card-id");

        Assert.True(vm.Cards.All(c => !c.ShowAmberCallout));
    }

    // ── Deep-link target resolution ──────────────────────────────────────

    [Fact]
    public void Cards_AllHaveViewInGroupTitle()
    {
        // Every card must carry a non-empty home-group title so the
        // "View in <group>" deep-link button has a meaningful target.
        EssentialsViewModel vm = MakeVm();
        foreach (EssentialsCardViewModel c in vm.Cards)
        {
            Assert.False(string.IsNullOrEmpty(c.ViewInGroupTitle),
                $"Card {c.Id} must declare a home group.");
        }
    }

    // ── Reload contract ──────────────────────────────────────────────────

    [Fact]
    public async Task RefreshAsync_WithNewClient_RebindsValues()
    {
        ClaudeConfigClientBase firstClient = MakeClient("""{"model": "haiku"}""");
        EssentialsViewModel vm = MakeVm(firstClient);
        await vm.RefreshAsync();

        EssentialsCardViewModel modelCard = vm.GetCardById(EssentialsViewModel.CardIdModel)!;
        MessageAssert.Equal("haiku", modelCard.EnumValue, "Initial read.");

        // Simulate workspace reload: swap in a fresh client and re-bind.
        ClaudeConfigClientBase secondClient = MakeClient("""{"model": "opus"}""");
        await vm.RefreshAsync(secondClient);

        MessageAssert.Equal("opus", modelCard.EnumValue,
            "RefreshAsync(newClient) must rebind every card to the new client and re-read values.");
    }

    [Fact]
    public async Task DisableBypassCard_ReadsAndWritesDisableString_NotBoolean()
    {
        // permissions.disableBypassPermissionsMode is a STRING enum ["disable"], not a
        // bool. The Bool card must read "disable" -> checked and write checked ->
        // "disable" / unchecked -> remove. Writing a raw bool fails schema validation
        // (the reported bug).
        ClaudeConfigClientBase client =
            MakeClient("""{"permissions":{"disableBypassPermissionsMode":"disable"}}""");
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdDisableBypass)!;
        Assert.True(card.BoolValue, "\"disable\" on disk must read as checked.");

        card.BoolValue = false; // unchecking removes the key (no on-disk "false")
        MessageAssert.Null(client.GetScopeValue("permissions.disableBypassPermissionsMode", ClaudeConfigScopes.User),
            "Unchecking must remove the key, never write a boolean.");

        card.BoolValue = true; // checking writes the string "disable"
        MessageAssert.Equal("disable",
            client.GetScopeValue("permissions.disableBypassPermissionsMode", ClaudeConfigScopes.User)?.GetValue<string>(),
            "Checking must persist the string \"disable\", not a boolean.");
    }

    [Fact]
    public async Task ModelCard_WhitespaceValue_IsNotPinned()
    {
        // The free-form model combo, left as whitespace, must be treated as "unset" —
        // never pinned as model=" " (the Essentials sibling of the model="" ghost).
        ClaudeConfigClientBase client = MakeClient("""{"model":"opus"}""");
        EssentialsViewModel vm = MakeVm(client);
        await vm.RefreshAsync();

        EssentialsCardViewModel card = vm.GetCardById(EssentialsViewModel.CardIdModel)!;
        card.EnumValue = "   "; // user types only whitespace

        MessageAssert.Null(client.GetScopeValue("model", ClaudeConfigScopes.User),
            "A whitespace-only model value must be treated as unset, not pinned as model=\" \".");
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        EssentialsViewModel vm = MakeVm();
        vm.Dispose();
        vm.Dispose(); // second call must not throw
    }

    [Fact]
    public async Task RefreshAsync_AfterDispose_DoesNotThrow()
    {
        // The XML doc promises a refresh requested after disposal is a safe no-op.
        // The pre-fix gate regressed this: WaitAsync on the disposed gate threw
        // ObjectDisposedException. The top _disposed guard now short-circuits.
        EssentialsViewModel vm = MakeVm();
        vm.Dispose();

        await vm.RefreshAsync();
        await vm.RefreshAsync(MakeClient()); // also with a (would-be) rebind client
    }

    [Fact]
    public async Task Dispose_WhileRefreshSuspendedAtEnvProbe_DoesNotFault()
    {
        // Gate OPEN during construction: the ctor's fire-and-forget RefreshAsync
        // acquires the refresh gate synchronously (uncontended WaitAsync) and runs
        // through. Awaiting an explicit refresh then deterministically drains it —
        // the explicit refresh cannot acquire the gate until the ctor refresh
        // releases it — leaving nothing in flight.
        using ManualResetEventSlim gate = new(initialState: true);
        using ManualResetEventSlim entered = new(initialState: false);
        EssentialsViewModel vm = new(MakeClient(), new GatedEnvProvider(gate, entered));
        await vm.RefreshAsync();

        // Now park a *captured* refresh at the env probe: close the gate, start a
        // refresh that synchronously re-acquires the now-free gate and suspends at the
        // env-var registry probe (a Task.Run that blocks on the closed gate), holding
        // the refresh gate.
        gate.Reset();
        entered.Reset();
        Task parked = vm.RefreshAsync();

        // Deterministically wait until the probe is actually executing (inside
        // GetVariables, about to block on the closed gate) before disposing — so the
        // refresh is provably suspended at the probe, holding the refresh gate, when
        // Dispose runs.
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken),
            "The parked refresh never reached the env-var probe.");

        vm.Dispose();

        // Release the probe; the parked refresh resumes and runs its finally{ Release() }.
        // It must complete cleanly: the gate is intentionally NOT disposed, so Release
        // succeeds. (Re-introducing _refreshGate.Dispose() in Dispose would make this
        // Release throw ObjectDisposedException and fault `parked`, failing this test —
        // which is exactly the regression this guards.)
        gate.Set();
        await parked; // must complete without faulting
    }
}