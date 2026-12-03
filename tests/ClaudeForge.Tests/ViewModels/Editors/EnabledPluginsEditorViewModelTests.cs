using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Plugins;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels.Editors;

public class EnabledPluginsEditorViewModelTests
{
    private static SchemaNode PluginsSchema()
    {
        return new SchemaNode("enabledPlugins", "enabledPlugins") { ValueType = SchemaValueType.Complex };
    }

    private static LayeredValue LayeredWithPlugins(ConfigScope scope, JsonObject obj)
    {
        ScopeEntry entry = new(scope, obj, "/fake");
        return new LayeredValue("enabledPlugins", [entry])
        {
            EffectiveValue = obj,
            EffectiveScope = scope,
        };
    }

    // -----------------------------------------------------------------------
    // LoadFromLayered
    // -----------------------------------------------------------------------

    [Fact]
    public void LoadFromLayered_EmptyObject_LeavesPluginsEmpty()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, new JsonObject()), ClaudeConfigScopes.User);

        Assert.Empty(vm.Plugins);
        Assert.False(vm.IsModified);
    }

    [Fact]
    public void LoadFromLayered_PopulatesEnabledAndDisabledPlugins()
    {
        JsonObject obj = new()
        {
            ["a@m"] = true,
            ["b@m"] = false,
        };

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, obj), ClaudeConfigScopes.User);

        Assert.Equal(2, vm.Plugins.Count);

        PluginEntry pluginA = vm.Plugins.First(p => p.PluginRef == "a@m");
        PluginEntry pluginB = vm.Plugins.First(p => p.PluginRef == "b@m");

        Assert.True(pluginA.Enabled);
        Assert.False(pluginB.Enabled);
        Assert.True(vm.IsModified);
    }

    // -----------------------------------------------------------------------
    // AddPlugin
    // -----------------------------------------------------------------------

    [Fact]
    public void AddPlugin_AddsEntryWithEnabledTrue()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.NewPluginRef = "p@market";
        vm.AddPluginCommand.Execute(null);

        Assert.Single(vm.Plugins);
        Assert.Equal("p@market", vm.Plugins[0].PluginRef);
        Assert.True(vm.Plugins[0].Enabled);
    }

    [Fact]
    public void AddPlugin_DoesNotAddEmpty()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.NewPluginRef = "  ";
        vm.AddPluginCommand.Execute(null);

        Assert.Empty(vm.Plugins);
    }

    [Fact]
    public void AddPlugin_DoesNotAddDuplicate()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);

        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        Assert.Single(vm.Plugins);
    }

    [Fact]
    public void AddPlugin_ClearsNewPluginRef()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        Assert.Equal(string.Empty, vm.NewPluginRef);
    }

    [Fact]
    public void AddPlugin_SetsIsModified()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);

        Assert.False(vm.IsModified);

        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        Assert.True(vm.IsModified);
    }

    // -----------------------------------------------------------------------
    // RemovePlugin
    // -----------------------------------------------------------------------

    [Fact]
    public void RemovePlugin_RemovesEntry()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        vm.RemovePluginCommand.Execute(vm.Plugins[0]);

        Assert.Empty(vm.Plugins);
    }

    // -----------------------------------------------------------------------
    // ResetToInherited — regression test for the HIGH bug that was fixed
    // -----------------------------------------------------------------------

    [Fact]
    public void OnResetToInherited_ClearsPlugins_AndSetsIsModifiedFalse()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.NewPluginRef = "p@m";
        vm.AddPluginCommand.Execute(null);

        Assert.True(vm.IsModified, "Precondition: IsModified should be true after adding a plugin.");

        vm.ResetToInheritedCommand.Execute(null);

        Assert.Empty(vm.Plugins);
        Assert.False(vm.IsModified);
    }

    [Fact]
    public void OnResetToInherited_AfterLoad_RestoresOnDiskPlugins_NotClearsThem()
    {
        // Regression: prior to the fix, OnResetToInherited called Plugins.Clear()
        // unconditionally, silently destroying the user's saved plugin list when they
        // hit Reset after editing. The fix introduces _lastLayered/_lastScope caching
        // (mirrors McpServers / Permissions / Hooks pattern) so Reset reloads the
        // on-disk state instead. Locks the contract that "Reset = undo unsaved edits,
        // not wipe everything".
        JsonObject loaded = new()
        {
            ["x@m"] = true,
            ["y@m"] = false,
        };

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, loaded), ClaudeConfigScopes.User);
        MessageAssert.Equal(2, vm.Plugins.Count, "Precondition: load populated 2 plugins.");
        Assert.True(vm.IsModified);

        // User edits: add a third plugin.
        vm.NewPluginRef = "z@m";
        vm.AddPluginCommand.Execute(null);
        Assert.Equal(3, vm.Plugins.Count);

        // User clicks Reset: must restore the original 2-plugin state, NOT clear.
        vm.ResetToInheritedCommand.Execute(null);

        MessageAssert.Equal(2, vm.Plugins.Count,
            "Reset must restore the on-disk state, not wipe to empty. The two original " +
            "plugins (x@m, y@m) must be back.");
        HashSet<string> loadedRefs = vm.Plugins.Select(p => p.PluginRef).ToHashSet();
        OrdinalAssert.Contains("x@m", loadedRefs);
        OrdinalAssert.Contains("y@m", loadedRefs);
        Assert.False(loadedRefs.Contains("z@m"),
            "The unsaved 'z@m' addition must have been discarded.");
    }

    // -----------------------------------------------------------------------
    // ToJsonValue
    // -----------------------------------------------------------------------

    [Fact]
    public void ToJsonValue_ReturnsNull_WhenEmpty()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);

        Assert.Null(vm.ToJsonValue());
    }

    [Fact]
    public void ToJsonValue_IncludesEnabledAndDisabledEntries()
    {
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);

        // Add an enabled entry via the command
        vm.NewPluginRef = "enabled@m";
        vm.AddPluginCommand.Execute(null);

        // Add a disabled entry by manipulating the collection directly
        vm.NewPluginRef = "disabled@m";
        vm.AddPluginCommand.Execute(null);
        vm.Plugins.First(p => p.PluginRef == "disabled@m").Enabled = false;

        JsonObject? json = vm.ToJsonValue() as JsonObject;

        Assert.NotNull(json);
        Assert.True(json!["enabled@m"]!.GetValue<bool>());
        Assert.False(json["disabled@m"]!.GetValue<bool>());
    }

    // -----------------------------------------------------------------------
    // SDK-backed read path
    // -----------------------------------------------------------------------

    [Fact]
    public async Task LoadFromLayered_WithSdkClient_ReadsThroughTypedAccessor()
    {
        // Verifies that when a client is supplied, the editor's initial state
        // comes from client.Plugins.GetAt(scope) — not from the LayeredValue
        // argument. We make the two diverge intentionally so the test can
        // tell which path won: the SDK has "from-sdk@m"; the layered value
        // has "from-layered@m". The SDK path must be the source of truth.

        string tempDir = Path.Combine(Path.GetTempPath(), "claudeforge-edit-sdk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string? previousOverride = PlatformPaths.TestUserProfileOverride;
        PlatformPaths.TestUserProfileOverride = tempDir;
        try
        {
            using ClaudeCodeClient client = new(ClaudeEnvironment.Empty);
            await client.OpenAsync(projectRoot: null, ct: CancellationToken.None);

            client.Plugins.Set(new EnabledPlugin("from-sdk@m", Enabled: true));

            // A LayeredValue carrying a DIFFERENT plugin — the editor should
            // ignore this and read from the SDK instead.
            JsonObject divergent = new() { ["from-layered@m"] = false };
            LayeredValue layered = LayeredWithPlugins(ClaudeConfigScopes.User, divergent);

            EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User, client);
            vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

            MessageAssert.Equal(1, vm.Plugins.Count, "SDK path should yield exactly 1 plugin (the SDK-set entry).");
            MessageAssert.Equal("from-sdk@m", vm.Plugins[0].PluginRef,
                "Editor must read from the SDK accessor, not the LayeredValue argument.");
            Assert.True(vm.Plugins[0].Enabled);
        }
        finally
        {
            PlatformPaths.TestUserProfileOverride = previousOverride;
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch (IOException)
            {
                /* best-effort */
            }
        }
    }

    [Fact]
    public void LoadFromLayered_WithoutSdkClient_FallsBackToLegacyJsonPath()
    {
        // Inverse of the previous test: when no client is passed, the
        // editor's initial state must come from the LayeredValue argument
        // (the pre-4.3.6b behaviour). This guards the fallback path that
        // unit-test fixtures and any non-migrated call site rely on.
        JsonObject legacy = new() { ["legacy-only@m"] = true };
        LayeredValue layered = LayeredWithPlugins(ClaudeConfigScopes.User, legacy);

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User, client: null);
        vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

        Assert.Single(vm.Plugins);
        Assert.Equal("legacy-only@m", vm.Plugins[0].PluginRef);
        Assert.True(vm.Plugins[0].Enabled);
    }

    [Fact]
    public void ToJsonValue_RoundTrip()
    {
        JsonObject original = new()
        {
            ["a@m"] = true,
            ["b@m"] = false,
        };

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, original), ClaudeConfigScopes.User);

        JsonObject? result = vm.ToJsonValue() as JsonObject;

        Assert.NotNull(result);
        Assert.True(result!.ContainsKey("a@m"));
        Assert.True(result.ContainsKey("b@m"));
        Assert.True(result["a@m"]!.GetValue<bool>());
        Assert.False(result["b@m"]!.GetValue<bool>());
    }

    // -----------------------------------------------------------------------
    // Non-bool (array) value preservation — schema allows anyOf[array, bool]
    // -----------------------------------------------------------------------

    [Fact]
    public void LoadFromLayered_ArrayValuePlugin_PreservedVerbatimOnRoundTrip()
    {
        // The enabledPlugins schema allows an array-of-strings value (enable
        // specific components) alongside the bool form. The editor has no typed
        // affordance for it, but must NOT coerce it to a bool on save — doing so
        // silently destroyed the array (and flipped the plugin's meaning to false).
        JsonObject loaded = new()
        {
            ["bool@m"] = true,
            ["array@m"] = new JsonArray("comp-a", "comp-b"),
        };

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, loaded), ClaudeConfigScopes.User);

        JsonObject? result = vm.ToJsonValue() as JsonObject;
        Assert.NotNull(result);

        // The plain bool round-trips as a bool.
        Assert.True(result!["bool@m"] is JsonValue bv && bv.GetValue<bool>());

        // The array round-trips verbatim — NOT coerced to `false`.
        MessageAssert.IsAssignableFrom<JsonArray>(result["array@m"], "An array-valued plugin must survive the round-trip as an array, not be coerced to a bool.");
        JsonArray arr = (JsonArray)result["array@m"]!;
        Assert.Equal(2, arr.Count);
        Assert.Equal("comp-a", arr[0]!.GetValue<string>());
        Assert.Equal("comp-b", arr[1]!.GetValue<string>());
    }

    [Fact]
    public void ToJsonValue_ArrayValuePlugin_PreservedEvenWhenToggled()
    {
        // Re-audit HIGH regression lock: toggling the checkbox must NOT silently
        // destroy the component array. The array always wins on save (the view
        // disables the checkbox for such rows); a net-zero toggle-and-back — which
        // leaves the UI visually unchanged — must not lose data either.
        JsonObject loaded = new() { ["array@m"] = new JsonArray("comp-a") };

        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, loaded), ClaudeConfigScopes.User);

        PluginEntry entry = vm.Plugins.Single(p => p.PluginRef == "array@m");
        Assert.True(entry.HasPreservedValue, "An array-valued row must carry its preserved value.");
        Assert.True(entry.Enabled, "An array-valued plugin surfaces as enabled (checked, disabled checkbox).");

        entry.Enabled = !entry.Enabled; // one toggle
        entry.Enabled = !entry.Enabled; // and back — net-zero, UI looks untouched

        JsonObject? result = vm.ToJsonValue() as JsonObject;
        Assert.NotNull(result);
        MessageAssert.IsAssignableFrom<JsonArray>(result!["array@m"], "The array must survive checkbox toggling — no silent coercion to bool.");
        Assert.Equal("comp-a", ((JsonArray)result["array@m"]!)[0]!.GetValue<string>());
    }

    [Fact]
    public async Task LoadFromLayered_WithSdkClient_NonBoolValue_RecoveredFromRawScope()
    {
        // The SDK accessor's entry list (PluginRef + Enabled) does not carry the array
        // payload to the editor, so the editor recovers non-bool values from the raw scope
        // JSON and round-trips them verbatim. Here the accessor (empty) and the raw scope
        // (has the array) diverge intentionally — same technique as
        // LoadFromLayered_WithSdkClient_ReadsThroughTypedAccessor — to prove the editor
        // recovers a key the accessor's list omits.
        string tempDir = Path.Combine(Path.GetTempPath(), "claudeforge-edit-arr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string? previousOverride = PlatformPaths.TestUserProfileOverride;
        PlatformPaths.TestUserProfileOverride = tempDir;
        try
        {
            using ClaudeCodeClient client = new(ClaudeEnvironment.Empty);
            await client.OpenAsync(projectRoot: null, ct: CancellationToken.None);

            // Accessor sees no plugins; the raw scope carries an array-valued one.
            JsonObject rawScope = new() { ["array@m"] = new JsonArray("comp-a", "comp-b") };
            LayeredValue layered = LayeredWithPlugins(ClaudeConfigScopes.User, rawScope);

            EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User, client);
            vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

            Assert.True(vm.Plugins.Any(p => p.PluginRef == "array@m"),
                "An array-valued plugin omitted by the SDK accessor must be recovered from the raw scope JSON.");

            JsonObject? result = vm.ToJsonValue() as JsonObject;
            Assert.NotNull(result);
            MessageAssert.IsAssignableFrom<JsonArray>(result!["array@m"], "The recovered array must round-trip verbatim — not be dropped or coerced.");
            Assert.Equal(2, ((JsonArray)result["array@m"]!).Count);
        }
        finally
        {
            PlatformPaths.TestUserProfileOverride = previousOverride;
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch (IOException)
            {
                /* best-effort */
            }
        }
    }

    [Fact]
    public async Task LoadFromLayered_WithSdkClient_ArrayInWorkspace_AttachesPreservedAndRoundTrips()
    {
        // Companion to the recovery test: here the SDK workspace genuinely holds an
        // array-valued plugin (Set with Components), so GetAt surfaces it and the
        // SDK-path loop creates the entry — then the reconcile loop must ATTACH
        // PreservedValue from the raw scope so ToJsonValue re-emits the array. Guards the
        // reconcile loop against removal (its job is to attach the verbatim value, since
        // the SDK-path entry carries only PluginRef + Enabled).
        string tempDir = Path.Combine(Path.GetTempPath(), "claudeforge-edit-arr2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string? previousOverride = PlatformPaths.TestUserProfileOverride;
        PlatformPaths.TestUserProfileOverride = tempDir;
        try
        {
            using ClaudeCodeClient client = new(ClaudeEnvironment.Empty);
            await client.OpenAsync(projectRoot: null, ct: CancellationToken.None);
            client.Plugins.Set(new EnabledPlugin("comp/plugin", Enabled: true, Components: ["a", "b"]));

            JsonObject rawScope = new() { ["comp/plugin"] = new JsonArray("a", "b") };
            LayeredValue layered = LayeredWithPlugins(ClaudeConfigScopes.User, rawScope);

            EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User, client);
            vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

            PluginEntry entry = vm.Plugins.Single(p => p.PluginRef == "comp/plugin");
            Assert.True(entry.HasPreservedValue, "The SDK-surfaced array row must get PreservedValue attached.");

            JsonObject? result = vm.ToJsonValue() as JsonObject;
            Assert.NotNull(result);
            MessageAssert.IsAssignableFrom<JsonArray>(result!["comp/plugin"], "An array-valued plugin in the SDK workspace must round-trip as an array through the editor.");
            Assert.Equal(2, ((JsonArray)result["comp/plugin"]!).Count);
        }
        finally
        {
            PlatformPaths.TestUserProfileOverride = previousOverride;
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch (IOException)
            {
                /* best-effort */
            }
        }
    }

    // ── Force-fire delete-after-load ──────────────

    [Fact]
    public void DeleteAfterLoad_FiresIsModified_ForceFireContract()
    {
        // Locks the force-fire contract — see PermissionsEditorViewModelTests
        // for the full rationale.
        JsonObject loaded = new()
        {
            ["x@m"] = true,
            ["y@m"] = false,
        };
        EnabledPluginsEditorViewModel vm = new(PluginsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWithPlugins(ClaudeConfigScopes.User, loaded), ClaudeConfigScopes.User);
        Assert.True(vm.IsModified, "Precondition: load with two plugins flags IsModified=true.");

        int fired = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EnabledPluginsEditorViewModel.IsModified))
            {
                fired++;
            }
        };

        // Delete one loaded plugin — collection still non-empty so
        // IsModified stays latched true.
        vm.Plugins.RemoveAt(0);

        Assert.True(fired >= 1,
            "Deleting a loaded plugin must fire PropertyChanged(IsModified) — locks the force-fire " +
            "contract symmetric to the MCP delete-after-load contract.");
    }
}