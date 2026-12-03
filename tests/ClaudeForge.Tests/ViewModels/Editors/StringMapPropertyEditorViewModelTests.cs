namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels.Editors;

/// <summary>
/// Locks the typed string→string map editor's contract:
/// - hydrates rows from a JsonObject scope value
/// - rebuilds a JsonObject on ToJsonValue (skipping blank keys)
/// - tolerates pre-existing bad data (bare strings) without crashing
/// - Add / Remove flows propagate IsModified
/// - duplicate-key Add overwrites existing entry
/// - Reset clears rows and Add inputs
/// </summary>
public class StringMapPropertyEditorViewModelTests
{
    private static SchemaNode ComplexSchema(string name = "modelOverrides")
    {
        return new SchemaNode(name, name) { ValueType = SchemaValueType.Complex };
    }

    private static LayeredValue Empty(string key = "modelOverrides")
    {
        return new LayeredValue(key, []);
    }

    private static LayeredValue WithObject(string key, ConfigScope scope, JsonObject obj)
    {
        ScopeEntry entry = new(scope, obj.DeepClone(), "/fake");
        return new LayeredValue(key, [entry])
        {
            EffectiveValue = obj.DeepClone(),
            EffectiveScope = scope,
        };
    }

    private static StringMapPropertyEditorViewModel NewVm(IReadOnlyList<string>? suggestions = null)
    {
        return new StringMapPropertyEditorViewModel(ComplexSchema(), ClaudeConfigScopes.User, suggestions);
    }

    // -----------------------------------------------------------------------

    [Fact]
    public void Initial_NoLayeredEntry_NoRows_NotModified()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        Assert.Empty(vm.Items);
        Assert.False(vm.IsModified);
        Assert.Null(vm.ToJsonValue());
    }

    [Fact]
    public void LoadFromLayered_HydratesRowsFromObject()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        JsonObject obj = new()
        {
            ["sonnet"] = "anthropic.claude-3.5-sonnet",
            ["opus"] = "anthropic.claude-3-opus",
        };
        vm.LoadFromLayered(WithObject("modelOverrides", ClaudeConfigScopes.User, obj), ClaudeConfigScopes.User);

        Assert.Equal(2, vm.Items.Count);
        Assert.True(vm.IsModified);

        StringMapEntryViewModel sonnet = vm.Items.First(i => i.Key == "sonnet");
        Assert.Equal("anthropic.claude-3.5-sonnet", sonnet.Value);
    }

    [Fact]
    public void ToJsonValue_RebuildsJsonObject_FromRows()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        vm.NewKeyText = "sonnet";
        vm.NewValueText = "anthropic.claude-3.5-sonnet";
        vm.AddEntryCommand.Execute(null);

        Assert.True(vm.IsModified);

        JsonObject written = (JsonObject)vm.ToJsonValue()!;
        Assert.Single(written);
        Assert.Equal("anthropic.claude-3.5-sonnet", written["sonnet"]?.GetValue<string>());
    }

    [Fact]
    public void BareStringScope_HydratesEmpty_NoCrash()
    {
        // Repro of the user's pre-existing bad on-disk data:
        //   "modelOverrides": "test"
        // Editor must tolerate the shape mismatch and start with no rows.
        StringMapPropertyEditorViewModel vm = NewVm();
        ScopeEntry entry = new(ClaudeConfigScopes.User, JsonValue.Create("test"), "/fake");
        LayeredValue bad = new("modelOverrides", [entry])
        {
            EffectiveValue = JsonValue.Create("test"),
            EffectiveScope = ClaudeConfigScopes.User,
        };

        vm.LoadFromLayered(bad, ClaudeConfigScopes.User);

        Assert.Empty(vm.Items);
        Assert.False(vm.IsModified);
        Assert.Null(vm.ToJsonValue());
    }

    [Fact]
    public void Add_FlagsModified_AndPropagatesEntryEdits()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        vm.NewKeyText = "sonnet";
        vm.AddEntryCommand.Execute(null);
        Assert.True(vm.IsModified);

        int modifiedFireCount = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StringMapPropertyEditorViewModel.IsModified))
            {
                modifiedFireCount++;
            }
        };

        // Editing an existing entry's value must re-fire IsModified so the
        // live-write path picks up the change (CommunityToolkit elides equal
        // bool assignments without the force-fire in MarkModified).
        vm.Items[0].Value = "anthropic.claude-3.5-sonnet";
        Assert.True(modifiedFireCount > 0);
    }

    [Fact]
    public void Add_DuplicateKey_OverwritesExistingValue()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        vm.NewKeyText = "sonnet";
        vm.NewValueText = "first";
        vm.AddEntryCommand.Execute(null);

        vm.NewKeyText = "sonnet";
        vm.NewValueText = "second";
        vm.AddEntryCommand.Execute(null);

        Assert.Single(vm.Items);
        Assert.Equal("second", vm.Items[0].Value);
    }

    [Fact]
    public void Add_DisabledWhenKeyBlank()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        Assert.False(vm.AddEntryCommand.CanExecute(null), "blank key");
        vm.NewKeyText = "  ";
        Assert.False(vm.AddEntryCommand.CanExecute(null), "whitespace key");
        vm.NewKeyText = "sonnet";
        Assert.True(vm.AddEntryCommand.CanExecute(null));
    }

    [Fact]
    public void Remove_ShrinksItemsAndFlagsModified()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        JsonObject obj = new()
        {
            ["sonnet"] = "a",
            ["opus"] = "b",
        };
        vm.LoadFromLayered(WithObject("modelOverrides", ClaudeConfigScopes.User, obj), ClaudeConfigScopes.User);

        int modifiedFireCount = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StringMapPropertyEditorViewModel.IsModified))
            {
                modifiedFireCount++;
            }
        };

        StringMapEntryViewModel first = vm.Items[0];
        vm.RemoveEntryCommand.Execute(first);

        Assert.Single(vm.Items);
        Assert.True(modifiedFireCount > 0);
    }

    [Fact]
    public void ToJsonValue_SkipsBlankKeys()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.LoadFromLayered(Empty(), ClaudeConfigScopes.User);

        vm.NewKeyText = "sonnet";
        vm.AddEntryCommand.Execute(null);

        // Direct mutation to simulate a row whose key was blanked after add —
        // ToJsonValue must skip it rather than emit "" : "".
        vm.Items[0].Key = string.Empty;

        Assert.Null(vm.ToJsonValue());
    }

    [Fact]
    public void ResetCommand_AfterLoad_RestoresOnDiskRows_NotClearsThem()
    {
        // Reset semantic consistency.  See
        // McpServerListEditorViewModelTests for the rationale and pattern.
        StringMapPropertyEditorViewModel vm = NewVm();
        JsonObject obj = new() { ["sonnet"] = "a", ["opus"] = "b" };
        vm.LoadFromLayered(WithObject("modelOverrides", ClaudeConfigScopes.User, obj), ClaudeConfigScopes.User);
        MessageAssert.Equal(2, vm.Items.Count, "precondition: load populated 2 rows");

        // User edits transient inputs.
        vm.NewKeyText = "haiku";
        vm.NewValueText = "c";

        vm.ResetToInheritedCommand.Execute(null);

        MessageAssert.Equal(2, vm.Items.Count,
            "Reset must restore the original on-disk rows, not wipe to empty.");
        MessageAssert.Equal(string.Empty, vm.NewKeyText, "Reset clears transient input.");
        MessageAssert.Equal(string.Empty, vm.NewValueText, "Reset clears transient input.");
    }

    [Fact]
    public void ResetCommand_WithoutPriorLoad_FallsBackToClear()
    {
        StringMapPropertyEditorViewModel vm = NewVm();
        vm.IsModified = true;
        vm.NewKeyText = "k";
        vm.NewValueText = "v";

        vm.ResetToInheritedCommand.Execute(null);

        Assert.Empty(vm.Items);
        Assert.Equal(string.Empty, vm.NewKeyText);
        Assert.Equal(string.Empty, vm.NewValueText);
        Assert.False(vm.IsModified);
        Assert.Null(vm.ToJsonValue());
    }

    [Fact]
    public void KeySuggestions_PassedThrough()
    {
        string[] suggestions = ["sonnet", "opus", "haiku"];
        StringMapPropertyEditorViewModel vm = NewVm(suggestions);
        Assert.Equal(suggestions, vm.KeySuggestions.ToArray());
    }
}