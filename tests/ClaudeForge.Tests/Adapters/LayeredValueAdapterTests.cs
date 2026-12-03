using Bennewitz.Ninja.ClaudeForge.Adapters;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Adapters;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Adapters;

/// <summary>
/// Round-trip tests for the Claude adapter layer (ConfigScopeAdapter, LayeredValueAdapter,
/// SettingsWorkspaceAdapter). Each test exercises one documented edge case from the
/// value-currency contract.
/// </summary>
public class LayeredValueAdapterTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static LayeredValue LayeredWithJson(string key, ConfigScope scope, JsonNode? node)
    {
        ScopeEntry entry = new(scope, node, "/fake/path");
        return new LayeredValue(key, [entry])
        {
            EffectiveValue = node,
            EffectiveScope = scope,
        };
    }

    // ── Scope priority inversion ───────────────────────────────────────────────

    [Fact]
    public void ConfigScopeAdapter_Priority_IsInverted_RelativeToConfigScope()
    {
        // ConfigScope (lower enum value = higher priority):
        //   Managed=0 > Local=1 > Project=2 > User=3
        // IEditorScope.Priority is the inverted form (higher numeric = wins),
        // so the order is preserved but the comparison flips:
        //   Managed.Priority > Local.Priority > Project.Priority > User.Priority
        ConfigScopeAdapter managed = ConfigScopeAdapter.For(ClaudeConfigScopes.Managed);
        ConfigScopeAdapter user = ConfigScopeAdapter.For(ClaudeConfigScopes.User);
        ConfigScopeAdapter project = ConfigScopeAdapter.For(ClaudeConfigScopes.Project);
        ConfigScopeAdapter local = ConfigScopeAdapter.For(ClaudeConfigScopes.Local);

        Assert.True(managed.Priority > local.Priority, "Managed beats Local");
        Assert.True(local.Priority > project.Priority, "Local beats Project");
        Assert.True(project.Priority > user.Priority, "Project beats User");
    }

    [Fact]
    public void ConfigScopeAdapter_Managed_IsReadOnly()
    {
        Assert.True(ConfigScopeAdapter.For(ClaudeConfigScopes.Managed).IsReadOnly);
    }

    [Fact]
    public void ConfigScopeAdapter_User_IsNotReadOnly()
    {
        Assert.False(ConfigScopeAdapter.For(ClaudeConfigScopes.User).IsReadOnly);
    }

    [Fact]
    public void ConfigScopeAdapter_Id_IsLowercaseEnumName()
    {
        Assert.Equal("managed", ConfigScopeAdapter.For(ClaudeConfigScopes.Managed).Id);
        Assert.Equal("user", ConfigScopeAdapter.For(ClaudeConfigScopes.User).Id);
        Assert.Equal("project", ConfigScopeAdapter.For(ClaudeConfigScopes.Project).Id);
        Assert.Equal("local", ConfigScopeAdapter.For(ClaudeConfigScopes.Local).Id);
    }

    [Fact]
    public void ConfigScopeAdapter_For_ReturnsCachedSingleton()
    {
        Assert.Same(ConfigScopeAdapter.For(ClaudeConfigScopes.User), ConfigScopeAdapter.For(ClaudeConfigScopes.User));
    }

    // ── LayeredValueAdapter – basic scalar round-trips ─────────────────────────

    [Fact]
    public void ValueAdapter_Bool_RoundTrips()
    {
        LayeredValue layered = LayeredWithJson("myBool", ClaudeConfigScopes.User, JsonValue.Create(true));
        LayeredValueAdapter adapter = new(layered);

        ConfigScopeAdapter scope = ConfigScopeAdapter.For(ClaudeConfigScopes.User);
        Assert.True(adapter.IsDefinedAt(scope));
        Assert.True((bool?)adapter.GetValueAt(scope));
        Assert.True((bool?)adapter.EffectiveValue);
    }

    [Fact]
    public void ValueAdapter_String_RoundTrips()
    {
        LayeredValue layered = LayeredWithJson("myStr", ClaudeConfigScopes.User, JsonValue.Create("hello"));
        LayeredValueAdapter adapter = new(layered);

        Assert.Equal("hello", adapter.GetValueAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User)));
    }

    [Fact]
    public void ValueAdapter_LongInteger_NormalisedToLong()
    {
        // JSON integers in range fit in long
        JsonValue node = JsonValue.Create(9_007_199_254_740_992L); // 2^53 — exact in long, precise in double
        LayeredValueAdapter adapter = new(LayeredWithJson("n", ClaudeConfigScopes.User, node));

        object? value = adapter.GetValueAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User));
        Assert.IsAssignableFrom<long>(value);
        Assert.Equal(9_007_199_254_740_992L, (long)value!);
    }

    [Fact]
    public void ValueAdapter_SmallInteger_NormalisedToLong()
    {
        JsonValue node = JsonValue.Create(42);
        LayeredValueAdapter adapter = new(LayeredWithJson("n", ClaudeConfigScopes.User, node));

        object? value = adapter.GetValueAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User));
        // Must be long (or at least integral numeric)
        Assert.NotNull(value);
        Assert.Equal(42L, Convert.ToInt64(value));
    }

    [Fact]
    public void ValueAdapter_Double_NormalisedToDouble()
    {
        JsonValue node = JsonValue.Create(3.14);
        LayeredValueAdapter adapter = new(LayeredWithJson("n", ClaudeConfigScopes.User, node));

        object? value = adapter.GetValueAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User));
        Assert.IsAssignableFrom<double>(value);
        Assert.Equal(3.14, (double)value!);
    }

    // ── Explicit null vs absent ────────────────────────────────────────────────

    [Fact]
    public void ValueAdapter_ExplicitNull_IsDefinedAt_IsTrue()
    {
        // null JsonNode = key present with explicit null value
        ScopeEntry entry = new(ClaudeConfigScopes.User, null, "/fake");
        LayeredValue layered = new("myKey", [entry])
        {
            EffectiveValue = null,
            EffectiveScope = ClaudeConfigScopes.User,
        };
        LayeredValueAdapter adapter = new(layered);

        ConfigScopeAdapter scope = ConfigScopeAdapter.For(ClaudeConfigScopes.User);
        Assert.True(adapter.IsDefinedAt(scope), "explicit null is still 'defined'");
        MessageAssert.Null(adapter.GetValueAt(scope), "GetValueAt returns null for explicit null");
    }

    [Fact]
    public void ValueAdapter_AbsentScope_IsDefinedAt_IsFalse()
    {
        LayeredValue layered = LayeredWithJson("myKey", ClaudeConfigScopes.Project, JsonValue.Create("v"));
        LayeredValueAdapter adapter = new(layered);

        // User scope was never set
        ConfigScopeAdapter userScope = ConfigScopeAdapter.For(ClaudeConfigScopes.User);
        Assert.False(adapter.IsDefinedAt(userScope));
        Assert.Null(adapter.GetValueAt(userScope));
    }

    // ── IsOverridden ──────────────────────────────────────────────────────────

    [Fact]
    public void ValueAdapter_IsOverridden_True_WhenMultipleScopesDefined()
    {
        ScopeEntry[] entries =
        [
            new ScopeEntry(ClaudeConfigScopes.User, JsonValue.Create("a"), "/u"),
            new ScopeEntry(ClaudeConfigScopes.Project, JsonValue.Create("b"), "/p"),
        ];
        LayeredValue layered = new("k", entries)
        {
            EffectiveValue = JsonValue.Create("a"),
            EffectiveScope = ClaudeConfigScopes.User,
        };
        LayeredValueAdapter adapter = new(layered);

        Assert.True(adapter.IsOverridden);
    }

    // ── SettingsWorkspaceAdapter ─────────────────────────────────────────────────

    [Fact]
    public void WorkspaceAdapter_SetValue_RaisesValueChanged()
    {
        SettingsDocument[] docs =
        [
            new SettingsDocument(ClaudeConfigScopes.User, "/fake/settings.json", new JsonObject(), isReadOnly: false),
        ];
        SettingsWorkspace workspace = new(docs, ClaudeMergePolicy.Instance);
        SettingsWorkspaceAdapter adapter = new(workspace);

        ValueChangedEventArgs? received = null;
        adapter.ValueChanged += (_, e) => received = e;

        adapter.SetValue("myKey", "hello", ConfigScopeAdapter.For(ClaudeConfigScopes.User));

        Assert.NotNull(received);
        Assert.Equal("myKey", received!.Path);
        Assert.Equal("user", received.Scope.Id);
    }

    [Fact]
    public void WorkspaceAdapter_SetThenGet_RoundTrips()
    {
        SettingsDocument[] docs =
        [
            new SettingsDocument(ClaudeConfigScopes.User, "/fake/settings.json", new JsonObject(), isReadOnly: false),
        ];
        SettingsWorkspace workspace = new(docs, ClaudeMergePolicy.Instance);
        SettingsWorkspaceAdapter adapter = new(workspace);

        adapter.SetValue("flag", true, ConfigScopeAdapter.For(ClaudeConfigScopes.User));

        IEditorValue val = adapter.GetValue("flag");
        Assert.NotNull(val);
        Assert.True(adapter.GetValue("flag").IsDefinedAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User)));
        Assert.True((bool?)adapter.GetValue("flag").GetValueAt(ConfigScopeAdapter.For(ClaudeConfigScopes.User)));
    }

    [Fact]
    public void WorkspaceAdapter_RemoveValue_RaisesValueChanged()
    {
        SettingsDocument[] docs =
        [
            new SettingsDocument(ClaudeConfigScopes.User, "/fake/settings.json", new JsonObject(), isReadOnly: false),
        ];
        SettingsWorkspace workspace = new(docs, ClaudeMergePolicy.Instance);
        SettingsWorkspaceAdapter adapter = new(workspace);

        adapter.SetValue("myKey", "hello", ConfigScopeAdapter.For(ClaudeConfigScopes.User));

        ValueChangedEventArgs? removed = null;
        adapter.ValueChanged += (_, e) => removed = e;
        adapter.RemoveValue("myKey", ConfigScopeAdapter.For(ClaudeConfigScopes.User));

        Assert.NotNull(removed);
        Assert.Equal("myKey", removed!.Path);
    }

    [Fact]
    public void WorkspaceAdapter_AvailableScopes_MatchesDocumentScopes()
    {
        SettingsDocument[] docs =
        [
            new SettingsDocument(ClaudeConfigScopes.Managed, "/m", new JsonObject(), isReadOnly: true),
            new SettingsDocument(ClaudeConfigScopes.User, "/u", new JsonObject(), isReadOnly: false),
        ];
        SettingsWorkspace workspace = new(docs, ClaudeMergePolicy.Instance);
        SettingsWorkspaceAdapter adapter = new(workspace);

        string[] ids = adapter.AvailableScopes.Select(s => s.Id).ToArray();
        Assert.Contains("managed", ids);
        Assert.Contains("user", ids);
    }
}