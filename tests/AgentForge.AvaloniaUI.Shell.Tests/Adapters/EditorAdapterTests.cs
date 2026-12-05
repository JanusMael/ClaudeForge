using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Adapters;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;
using Bennewitz.Ninja.AgentForge.Testing;
using Bennewitz.Ninja.ScopedEditors.Abstractions;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Adapters;

/// <summary>
/// The three adapters that present the settings engine to the editor library —
/// <see cref="SchemaNodeAdapter"/>, <see cref="LayeredValueAdapter"/> and
/// <see cref="SettingsWorkspaceAdapter"/> — over the neutral product's ladder (plans/00008 step 15).
/// Ported in spirit from ClaudeForge.Tests' <c>SchemaNodeAdapterTests</c> and
/// <c>LayeredValueAdapter*Tests</c>, which use Claude's scopes and stay as they are.
/// </summary>
public sealed class EditorAdapterTests
{
    private static SettingsWorkspace Workspace(params (ConfigScope Scope, string Json)[] entries) =>
        new(entries.Select(e =>
                new SettingsDocument(e.Scope, $"{e.Scope}.json", (JsonObject)JsonNode.Parse(e.Json)!, isReadOnly: false)),
            TestMergePolicy.Instance);

    private static IEditorScope Personal => ConfigScopeAdapter.For(NeutralTestProduct.Personal);

    private static IEditorScope WorkspaceScope => ConfigScopeAdapter.For(NeutralTestProduct.Workspace);

    // ── SchemaNodeAdapter ────────────────────────────────────────────────────

    [Theory]
    [InlineData(SchemaValueType.Boolean, EditorValueType.Boolean)]
    [InlineData(SchemaValueType.String, EditorValueType.String)]
    [InlineData(SchemaValueType.Path, EditorValueType.Path)]
    [InlineData(SchemaValueType.Enum, EditorValueType.Enum)]
    [InlineData(SchemaValueType.Integer, EditorValueType.Integer)]
    [InlineData(SchemaValueType.Number, EditorValueType.Number)]
    [InlineData(SchemaValueType.Array, EditorValueType.StringArray)]
    [InlineData(SchemaValueType.Object, EditorValueType.Object)]
    [InlineData(SchemaValueType.Complex, EditorValueType.Complex)]
    [InlineData(SchemaValueType.Unknown, EditorValueType.Unknown)]
    public void SchemaNode_ValueType_MapsToTheLibrarysType(SchemaValueType input, EditorValueType expected)
    {
        Assert.Equal(expected, new SchemaNodeAdapter(new SchemaNode("p", "p") { ValueType = input }).ValueType);
    }

    [Fact]
    public void SchemaNode_PassesEveryDescriptiveFieldThrough()
    {
        SchemaNode node = new("widget.size", "size")
        {
            Title = "Size",
            Description = "How big.",
            EnumValues = ["s", "m"],
            Examples = ["m"],
            EnumValueDescriptions = new Dictionary<string, string> { ["s"] = "Small." },
            Minimum = 1,
            Maximum = 9,
            IsManagedOnly = true,
            IsNew = true,
            IsDeprecated = true,
            IsUndocumented = true,
        };

        SchemaNodeAdapter a = new(node);

        Assert.Equal("widget.size", a.Path);
        Assert.Equal("size", a.Name);
        Assert.Equal("Size", a.Title);
        Assert.Equal("How big.", a.Description);
        Assert.Equal(new[] { "s", "m" }, a.EnumValues);
        Assert.Equal(new[] { "m" }, a.Examples);
        Assert.Equal("Small.", a.EnumValueDescriptions["s"]);
        Assert.Equal(1, a.Minimum);
        Assert.Equal(9, a.Maximum);
        MessageAssert.Equal(true, a.IsReadOnly, "A managed-only property is read-only to the editor.");
        Assert.True(a.IsNew);
        Assert.True(a.IsDeprecated);
        Assert.True(a.IsUndocumented);
    }

    [Fact]
    public void SchemaNode_EmptyEnum_IsNull_AndBareNodeHasNoMetadata()
    {
        SchemaNodeAdapter a = new(new SchemaNode("p", "p"));

        MessageAssert.Null(a.EnumValues, "No enum values means 'not an enum', expressed as null.");
        Assert.Empty(a.Metadata);
        Assert.Empty(a.Properties);
        Assert.Null(a.ItemsSchema);
        Assert.Null(a.DefaultValue);
        Assert.False(a.IsReadOnly);
    }

    [Fact]
    public void SchemaNode_Metadata_CarriesFormatPatternNullableRequired()
    {
        SchemaNodeAdapter a = new(new SchemaNode("p", "p")
        {
            Format = "uri",
            Pattern = "^x$",
            IsNullable = true,
            IsRequired = true,
        });

        Assert.Equal("uri", a.Metadata["Format"]);
        Assert.Equal("^x$", a.Metadata["Pattern"]);
        Assert.Equal(true, a.Metadata["IsNullable"]);
        Assert.Equal(true, a.Metadata["IsRequired"]);
    }

    [Fact]
    public void SchemaNode_ChildrenAndItems_AreWrappedRecursively()
    {
        SchemaNodeAdapter a = new(new SchemaNode("root", "root")
        {
            ValueType = SchemaValueType.Object,
            Properties = [new SchemaNode("root.child", "child") { ValueType = SchemaValueType.Integer }],
            ItemsSchema = new SchemaNode("root[]", "item") { ValueType = SchemaValueType.String },
        });

        IEditorSchema child = Assert.Single(a.Properties);
        Assert.Equal("root.child", child.Path);
        Assert.Equal(EditorValueType.Integer, child.ValueType);
        Assert.Equal("item", a.ItemsSchema!.Name);
        Assert.Equal(EditorValueType.String, a.ItemsSchema.ValueType);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("\"dark\"", "dark")]
    [InlineData("not json {", "not json {")]
    public void SchemaNode_DefaultValue_IsParsedToCurrency_OrKeptRawWhenNotJson(string json, object expected)
    {
        Assert.Equal(expected, new SchemaNodeAdapter(new SchemaNode("p", "p") { DefaultValue = json }).DefaultValue);
    }

    [Fact]
    public void SchemaNode_NumericDefault_IsALong()
    {
        Assert.Equal(3L, new SchemaNodeAdapter(new SchemaNode("p", "p") { DefaultValue = "3" }).DefaultValue);
    }

    // ── LayeredValueAdapter ──────────────────────────────────────────────────

    [Fact]
    public void LayeredValue_ReportsTheWinningScopeAndValue_AndPerScopeValues()
    {
        SettingsWorkspace ws = Workspace(
            (NeutralTestProduct.Workspace, """{"theme":"light"}"""),
            (NeutralTestProduct.Personal, """{"theme":"dark"}"""));

        LayeredValueAdapter a = new(ws.GetLayeredValue("theme"));

        Assert.Equal("theme", a.Path);
        MessageAssert.Same(WorkspaceScope, a.EffectiveScope,
            "The workspace rung outranks the personal one, and the adapter reports it as the library's scope.");
        Assert.Equal("light", a.EffectiveValue);
        MessageAssert.Equal(true, a.IsOverridden, "Two scopes define the key, so one overrides the other.");
        Assert.Equal("dark", a.GetValueAt(Personal));
        Assert.Equal("light", a.GetValueAt(WorkspaceScope));
        Assert.True(a.IsDefinedAt(Personal));
        Assert.True(a.IsDefinedAt(WorkspaceScope));
        MessageAssert.SameElements(new[] { Personal, WorkspaceScope }, a.EnumerateDefinedScopes().ToArray(),
            "Every scope with an explicit entry is enumerated, as the library's adapter scope.");
    }

    [Fact]
    public void LayeredValue_UnsetKey_HasNoScopeNoValueAndNoDefinitions()
    {
        LayeredValueAdapter a = new(Workspace((NeutralTestProduct.Personal, "{}")).GetLayeredValue("missing"));

        Assert.Null(a.EffectiveScope);
        Assert.Null(a.EffectiveValue);
        Assert.False(a.IsOverridden);
        Assert.Null(a.GetValueAt(Personal));
        Assert.False(a.IsDefinedAt(Personal));
        Assert.Empty(a.EnumerateDefinedScopes());
    }

    [Fact]
    public void LayeredValue_ConversionAliases_AgreeWithJsonCurrency()
    {
        Assert.Equal(5L, LayeredValueAdapter.Normalise(JsonValue.Create(5)));
        Assert.Equal("[1,\"a\"]", LayeredValueAdapter.Coerce((IReadOnlyList<object?>)[1L, "a"])!.ToJsonString());
    }

    // ── SettingsWorkspaceAdapter ─────────────────────────────────────────────

    [Fact]
    public void Workspace_ListsItsScopesHighestPriorityFirst()
    {
        SettingsWorkspaceAdapter a = new(Workspace(
            (NeutralTestProduct.Machine, "{}"),
            (NeutralTestProduct.Personal, "{}"),
            (NeutralTestProduct.Workspace, "{}")));

        MessageAssert.SequenceEqual(
            new[] { NeutralTestProduct.Machine.Id, NeutralTestProduct.Workspace.Id, NeutralTestProduct.Personal.Id },
            a.AvailableScopes.Select(s => s.Id).ToArray(),
            "The library expects the highest-priority scope first, whatever order the documents arrived in.");
    }

    [Fact]
    public void Workspace_SetAndRemove_WriteThroughAndRaiseValueChanged()
    {
        SettingsWorkspace ws = Workspace((NeutralTestProduct.Personal, "{}"));
        SettingsWorkspaceAdapter a = new(ws);
        List<(string Path, IEditorScope Scope)> events = [];
        a.ValueChanged += (_, e) => events.Add((e.Path, e.Scope));

        a.SetValue("theme", "dark", Personal);

        Assert.Equal("dark", a.GetValue("theme").EffectiveValue);
        Assert.Equal("dark", ws.GetLayeredValue("theme").EffectiveValue!.GetValue<string>());

        a.RemoveValue("theme", Personal);

        Assert.Null(a.GetValue("theme").EffectiveValue);
        MessageAssert.SequenceEqual(
            new[] { ("theme", Personal), ("theme", Personal) },
            events,
            "Every mutation is announced once, with the path and scope it touched.");
    }

    [Fact]
    public void Workspace_RejectsAScopeItDidNotIssue()
    {
        SettingsWorkspaceAdapter a = new(Workspace((NeutralTestProduct.Personal, "{}")));

        Assert.Throws<ArgumentException>(() => a.SetValue("theme", "dark", new ForeignScope()));
        Assert.Throws<ArgumentException>(() => a.RemoveValue("theme", new ForeignScope()));
    }

    private sealed class ForeignScope : IEditorScope
    {
        public string Id => "foreign";

        public int Priority => 0;

        public string DisplayName => "Foreign";

        public bool IsReadOnly => false;
    }
}
