using System.ComponentModel;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels.Editors;

/// <summary>
/// focused tests for the App-side
/// <see cref="ObjectPropertyEditorViewModel"/>'s nested-object behaviour:
/// <c>ToJsonValue</c> recursion, per-scope projection in
/// <c>LoadFromLayered</c>, and child <c>IsModified</c> propagation
/// (including the force-fire path).
/// </summary>
/// <remarks>
/// Uses a <see cref="FakeLeafEditor"/> that directly inherits the App-bridge
/// <see cref="PropertyEditorViewModel"/> so test assertions don't depend on
/// the concrete library leaves' internals.
/// </remarks>
public sealed class ObjectPropertyEditorNestedTests
{
    /// <summary>
    /// Construct a SchemaNode with explicit (path, name) — IMPORTANT: the
    /// object editor's <c>LoadFromLayered</c> projects from <c>parent[name]</c>
    /// using <c>child.Schema.Name</c>, so the leaf name MUST be just the
    /// last path segment, not the full dotted path.
    /// </summary>
    private static SchemaNode S(string path, string name)
    {
        return new SchemaNode(path, name);
    }

    private static FakeLeafEditor Leaf(string name)
    {
        return new FakeLeafEditor(S("settings.nested." + name, name), ClaudeConfigScopes.User);
    }

    private static ObjectPropertyEditorViewModel Parent(params PropertyEditorViewModel[] children)
    {
        return new ObjectPropertyEditorViewModel(S("settings.nested", "nested"), ClaudeConfigScopes.User, children);
    }

    // ── ToJsonValue recursion ────────────────────────────────────────

    [Fact]
    public void ToJsonValue_AllChildrenReturnNull_ReturnsNull()
    {
        ObjectPropertyEditorViewModel vm = Parent(Leaf("a"), Leaf("b"));
        // FakeLeaf default Value is null → ToJsonValue() = null per leaf.
        MessageAssert.Null(vm.ToJsonValue(),
            "Object editor must return null when every child returns null — otherwise "
            + "save would emit an empty {} which the workspace then strips, masking the "
            + "real 'no children set' state.");
    }

    [Fact]
    public void ToJsonValue_SomeChildrenNull_OmitsThem()
    {
        FakeLeafEditor a = Leaf("a");
        a.Value = JsonValue.Create(1);
        FakeLeafEditor b = Leaf("b"); // value stays null → omitted
        FakeLeafEditor c = Leaf("c");
        c.Value = JsonValue.Create("x");
        ObjectPropertyEditorViewModel vm = Parent(a, b, c);

        JsonObject? json = vm.ToJsonValue() as JsonObject;
        Assert.NotNull(json);
        Assert.True(json.ContainsKey("a"));
        Assert.False(json.ContainsKey("b"),
            "Children whose ToJsonValue returns null must NOT appear in the parent JSON.");
        Assert.True(json.ContainsKey("c"));
    }

    [Fact]
    public void ToJsonValue_RecursivelyAssemblesNestedObjects()
    {
        // Two ObjectPropertyEditors chained: outer has [inner] as child;
        // inner has [leaf]. Confirms the recursion works at depth > 1.
        // Leaf name is "flag" (must match the JSON key used by the parent's
        // ToJsonValue when assembling its object).
        FakeLeafEditor leaf = new(S("settings.nested.inner.flag", "flag"), ClaudeConfigScopes.User);
        leaf.Value = JsonValue.Create(true);

        ObjectPropertyEditorViewModel inner = new(
            S("settings.nested.inner", "inner"), ClaudeConfigScopes.User, [leaf]);

        ObjectPropertyEditorViewModel outer = new(
            S("settings.nested", "nested"), ClaudeConfigScopes.User, [inner]);

        JsonObject? json = outer.ToJsonValue() as JsonObject;
        Assert.NotNull(json);
        JsonObject? innerJson = json["inner"] as JsonObject;
        Assert.NotNull(innerJson);
        Assert.True(innerJson["flag"]!.GetValue<bool>());
    }

    // ── LoadFromLayered per-scope projection ──────────────────────────

    [Fact]
    public void LoadFromLayered_ProjectsParentScopesOntoChildren()
    {
        // Parent has entries at User and Local scopes; each entry is a JsonObject
        // with two child keys. The object editor must project these so each child
        // sees its own LayeredValue with two entries.
        JsonObject userParent = new() { ["a"] = "user-a", ["b"] = "user-b" };
        JsonObject localParent = new() { ["a"] = "local-a", ["b"] = "local-b" };

        LayeredValue layered = new(
            "settings.nested",
            [
                new ScopeEntry(ClaudeConfigScopes.Local, localParent, "/loc.json"),
                new ScopeEntry(ClaudeConfigScopes.User, userParent, "/usr.json"),
            ])
        {
            EffectiveValue = localParent,
            EffectiveScope = ClaudeConfigScopes.Local,
        };

        FakeLeafEditor a = Leaf("a");
        FakeLeafEditor b = Leaf("b");
        ObjectPropertyEditorViewModel vm = Parent(a, b);

        vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

        // Each child should see a JsonValue projected from its parent key.
        Assert.NotNull(a.Value);
        Assert.NotNull(b.Value);
        MessageAssert.Equal("local-a", a.Value!.GetValue<string>(),
            "Child 'a' should observe the highest-priority projected value (Local in this fixture).");
        Assert.Equal("local-b", b.Value!.GetValue<string>());
    }

    [Fact]
    public void LoadFromLayered_ChildAbsentFromAllScopes_StaysUnmodified()
    {
        // Parent has an entry but it doesn't contain "absent" — child stays null + unmodified.
        JsonObject parent = new() { ["present"] = "x" };
        LayeredValue layered = new(
            "settings.nested",
            [new ScopeEntry(ClaudeConfigScopes.User, parent, "/usr.json")])
        {
            EffectiveValue = parent,
            EffectiveScope = ClaudeConfigScopes.User,
        };

        FakeLeafEditor present = Leaf("present");
        FakeLeafEditor absent = Leaf("absent");
        ObjectPropertyEditorViewModel vm = Parent(present, absent);

        vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

        MessageAssert.NotNull(present.Value, "Child 'present' must receive its projected value.");
        MessageAssert.Null(absent.Value,
            "Child whose key is missing from every parent scope must remain null.");
        Assert.False(absent.IsModified,
            "Absent child must NOT be flagged as modified after LoadFromLayered.");
    }

    [Fact]
    public void LoadFromLayered_IsModifiedReflects_AnyChildModified()
    {
        JsonObject parent = new() { ["a"] = "x" };
        LayeredValue layered = new(
            "settings.nested",
            [new ScopeEntry(ClaudeConfigScopes.User, parent, "/usr.json")])
        {
            EffectiveValue = parent,
            EffectiveScope = ClaudeConfigScopes.User,
        };

        FakeLeafEditor a = Leaf("a");
        FakeLeafEditor b = Leaf("b"); // never set in any scope
        ObjectPropertyEditorViewModel vm = Parent(a, b);

        vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

        Assert.True(vm.IsModified,
            "Object editor IsModified must be true when ANY child is modified after load.");

        // Empty parent — no child gets a value, no child is modified.
        LayeredValue emptyLayered = new("settings.nested", []);
        a.Value = null;
        a.IsModified = false;
        b.Value = null;
        b.IsModified = false;
        vm.LoadFromLayered(emptyLayered, ClaudeConfigScopes.User);
        Assert.False(vm.IsModified,
            "Object editor IsModified must be false when no child has a value at any scope.");
    }

    // ── Child IsModified propagation ──────────────────────────────────

    [Fact]
    public void ChildIsModified_FlippingTrue_PropagatesToParent()
    {
        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);

        Assert.False(vm.IsModified);

        // Trigger the propagation by setting child IsModified directly. The fake
        // leaf inherits from the bridge whose IsModified is observable via
        // CommunityToolkit, so PropertyChanged fires.
        a.IsModified = true;

        Assert.True(vm.IsModified,
            "Parent must observe a child going from unmodified → modified.");
    }

    [Fact]
    public void ChildIsModified_SecondChildFlipsTrue_StillFiresPropertyChanged()
    {
        // The force-fire contract: when a SECOND child becomes modified while
        // the parent's IsModified was already true, CommunityToolkit elides
        // the equal-value setter — but the View needs to know about every
        // change so it re-invokes ToJsonValue. The handler force-fires.
        FakeLeafEditor a = Leaf("a");
        FakeLeafEditor b = Leaf("b");
        ObjectPropertyEditorViewModel vm = Parent(a, b);

        a.IsModified = true;
        Assert.True(vm.IsModified, "Sanity: first child flips parent.");

        int fires = 0;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(ObjectPropertyEditorViewModel.IsModified))
            {
                fires++;
            }
        };
        vm.PropertyChanged += handler;
        try
        {
            b.IsModified = true;
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }

        Assert.True(fires >= 1,
            "Parent must fire PropertyChanged(IsModified) when a second child becomes "
            + "modified, even though the parent's bool value did not change.");
    }

    // ── Reset cascade ─────────────────────────────────────────────────

    [Fact]
    public void ResetToInherited_CascadesToAllChildren()
    {
        // Construct parent BEFORE flipping children so the propagation handler
        // is wired up at the moment IsModified=true fires — otherwise the
        // parent misses the events that bring CanReset to true.
        FakeLeafEditor a = Leaf("a");
        a.Value = JsonValue.Create(1);
        FakeLeafEditor b = Leaf("b");
        b.Value = JsonValue.Create(2);
        ObjectPropertyEditorViewModel vm = Parent(a, b);
        a.IsModified = true;
        b.IsModified = true;

        Assert.True(vm.CanReset, "Pre-condition: parent should be resettable when modified.");

        vm.ResetToInheritedCommand.Execute(null);

        Assert.False(a.IsModified, "Reset must clear child A's IsModified.");
        Assert.False(b.IsModified, "Reset must clear child B's IsModified.");
        Assert.False(vm.IsModified,
            "After cascading reset, the parent's IsModified must also be false.");
    }

    // ── F9 · unmodelled keys survive an edit ──────────────────────────
    //
    // The object editor renders only the children the schema gave it. Everything else in
    // the same object at the editing scope used to vanish the moment ONE modelled key was
    // edited, because ToJsonValue rebuilt the object from Children and the writer read the
    // absent keys as removals. Measured on `env`: changing ANTHROPIC_API_KEY deleted
    // MY_CUSTOM_TOOL_PATH and RETEST_MARKER from the file.

    /// <summary>
    /// Build a LayeredValue holding one object at one scope.
    /// </summary>
    private static LayeredValue At(ConfigScope scope, JsonObject value)
    {
        return new LayeredValue(
            "settings.nested",
            [new ScopeEntry(scope, value, "/usr.json")])
        {
            EffectiveValue = value,
            EffectiveScope = scope,
        };
    }

    [Fact]
    public void ToJsonValue_AfterLoad_KeepsKeysNoChildModels()
    {
        // Two modelled keys, two the editor has no child for.
        JsonObject onDisk = new()
        {
            ["a"] = "known-a",
            ["MY_CUSTOM_TOOL_PATH"] = "/opt/thing",
            ["b"] = "known-b",
            ["RETEST_MARKER"] = "marker",
        };

        FakeLeafEditor a = Leaf("a");
        FakeLeafEditor b = Leaf("b");
        ObjectPropertyEditorViewModel vm = Parent(a, b);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        // Premise: the editor really did ignore them — if it had children for these keys
        // the test would be asserting the ordinary path and proving nothing.
        MessageAssert.Equal(2, vm.Children.Count,
            "Premise: only 'a' and 'b' are modelled; the other two keys have no child.");

        // The user edits ONE modelled key. This is the whole repro.
        a.Value = JsonValue.Create("edited");
        a.IsModified = true;

        JsonObject? json = vm.ToJsonValue() as JsonObject;
        Assert.NotNull(json);
        MessageAssert.Equal("edited", json["a"]!.GetValue<string>(), "The edit must land.");
        MessageAssert.Equal("/opt/thing", json["MY_CUSTOM_TOOL_PATH"]?.GetValue<string>(),
            "An unmodelled key must survive an edit to a modelled sibling — the writer "
            + "diffs this object against the on-disk baseline, so a key missing here is a "
            + "key DELETED from the user's file.");
        MessageAssert.Equal("marker", json["RETEST_MARKER"]?.GetValue<string>(),
            "Every unmodelled key survives, not just the first.");
    }

    [Fact]
    public void ToJsonValue_UnmodelledNonScalarValues_SurviveStructurally()
    {
        // An unmodelled key is not always a string — a hand-written block the app has
        // never heard of has to come back with its structure intact, not flattened.
        JsonObject nested = new() { ["deep"] = new JsonArray(1, 2, 3) };
        JsonObject onDisk = new()
        {
            ["a"] = "known",
            ["customBlock"] = nested.DeepClone(),
        };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        a.Value = JsonValue.Create("edited");

        JsonObject? json = vm.ToJsonValue() as JsonObject;
        Assert.NotNull(json);
        Assert.True(JsonNode.DeepEquals(nested, json["customBlock"]),
            "An unmodelled object/array value must round-trip structurally, not as text.");
    }

    [Fact]
    public void ToJsonValue_UnmodelledKeys_AreClonedNotShared()
    {
        // Sharing the node would let a later edit of the emitted object reach back into
        // the loaded snapshot, which is how "preserved" quietly becomes "mutated".
        JsonObject onDisk = new() { ["a"] = "known", ["opaque"] = "original" };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        JsonObject first = (JsonObject)vm.ToJsonValue()!;
        first["opaque"] = "mutated";

        JsonObject second = (JsonObject)vm.ToJsonValue()!;
        MessageAssert.Equal("original", second["opaque"]!.GetValue<string>(),
            "Each emission must carry its own clone of the preserved value.");
    }

    [Fact]
    public void ToJsonValue_ModelledChildWins_OverASameNamedCarriedKey()
    {
        // A key that IS modelled must never be captured as unmodelled — otherwise the
        // stale load-time value could shadow the user's edit.
        JsonObject onDisk = new() { ["a"] = "on-disk" };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        a.Value = JsonValue.Create("edited");

        JsonObject json = (JsonObject)vm.ToJsonValue()!;
        MessageAssert.Equal("edited", json["a"]!.GetValue<string>(),
            "The child's current value wins; the load-time copy must not shadow it.");
    }

    [Fact]
    public void ToJsonValue_UnmodelledKeysAtOtherScopes_AreNotCarried()
    {
        // This editor writes ONE scope. Hoisting another scope's keys into it would
        // manufacture an override the user never asked for.
        JsonObject userObj = new() { ["a"] = "user-a" };
        JsonObject localObj = new() { ["a"] = "local-a", ["LOCAL_ONLY"] = "x" };

        LayeredValue layered = new(
            "settings.nested",
            [
                new ScopeEntry(ClaudeConfigScopes.Local, localObj, "/loc.json"),
                new ScopeEntry(ClaudeConfigScopes.User, userObj, "/usr.json"),
            ])
        {
            EffectiveValue = localObj,
            EffectiveScope = ClaudeConfigScopes.Local,
        };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(layered, ClaudeConfigScopes.User);

        JsonObject json = (JsonObject)vm.ToJsonValue()!;
        Assert.False(json.ContainsKey("LOCAL_ONLY"),
            "A key that exists only at another scope must NOT be written into the editing "
            + "scope — that would promote an inherited value into an explicit override.");
    }

    [Fact]
    public void ToJsonValue_UnmodelledKeysOnly_StillEmitsTheObject()
    {
        // No child has a value, but the scope's file holds keys this editor never showed.
        // Returning null here would tell the workspace to REMOVE the property — deleting
        // the very keys this fix exists to keep.
        JsonObject onDisk = new() { ["UNSEEN"] = "keep me" };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        MessageAssert.Null(a.Value, "Premise: no child took a value from this object.");

        JsonObject? json = vm.ToJsonValue() as JsonObject;
        MessageAssert.NotNull(json,
            "An object holding only unmodelled keys must not serialise as 'remove me'.");
        Assert.Equal("keep me", json["UNSEEN"]!.GetValue<string>());
    }

    [Fact]
    public void ToJsonValue_NoUnmodelledKeys_StillReturnsNullWhenEmpty()
    {
        // The AGENTS.md §7 contract, unchanged: empty means "remove the key", never "{}".
        JsonObject onDisk = new() { ["a"] = "known" };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        a.Value = null;

        MessageAssert.Null(vm.ToJsonValue(),
            "With nothing carried and no child value, the editor must still return null so "
            + "the workspace removes the property rather than writing an empty object.");
    }

    [Fact]
    public void ResetToInherited_DropsCarriedKeys_SoThePropertyIsRemoved()
    {
        // Reset means "remove this property at this scope". Carrying keys through it would
        // leave behind a property the user believes they cleared.
        JsonObject onDisk = new() { ["a"] = "known", ["UNSEEN"] = "x" };

        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);
        vm.LoadFromLayered(At(ClaudeConfigScopes.User, onDisk), ClaudeConfigScopes.User);

        Assert.True(vm.CanReset, "Premise: there is something to reset.");
        Assert.True(((JsonObject)vm.ToJsonValue()!).ContainsKey("UNSEEN"),
            "Premise: the carried key is being emitted before the reset — without this the "
            + "assertion below would pass on an editor that never carried anything.");

        vm.ResetToInheritedCommand.Execute(null);

        // Whether the object collapses to null also depends on the CHILDREN clearing
        // themselves, which is each leaf's own contract (and the fake here keeps its value).
        // What this object editor owes is that the keys it carried do not survive a reset.
        JsonObject? json = vm.ToJsonValue() as JsonObject;
        Assert.False(json?.ContainsKey("UNSEEN") ?? false,
            "A reset must drop the carried keys; otherwise a property the user believes "
            + "they cleared survives, rebuilt from keys the editor never showed them.");
    }

    [Fact]
    public void ReloadingADifferentScope_ReplacesTheCarriedKeys()
    {
        // The capture is per-load. A stale set from a previous scope would write another
        // scope's keys into this one.
        FakeLeafEditor a = Leaf("a");
        ObjectPropertyEditorViewModel vm = Parent(a);

        vm.LoadFromLayered(At(ClaudeConfigScopes.User, new JsonObject { ["FIRST"] = "1" }), ClaudeConfigScopes.User);
        Assert.True(((JsonObject)vm.ToJsonValue()!).ContainsKey("FIRST"),
            "Premise: the first load carried FIRST.");

        vm.LoadFromLayered(At(ClaudeConfigScopes.Local, new JsonObject { ["SECOND"] = "2" }), ClaudeConfigScopes.Local);

        JsonObject json = (JsonObject)vm.ToJsonValue()!;
        Assert.False(json.ContainsKey("FIRST"),
            "A re-load must replace the carried set, not accumulate it.");
        Assert.True(json.ContainsKey("SECOND"));
    }

    // ── Collapse into prefix categories (large-object load perf) ──────

    private static ObjectPropertyEditorViewModel ParentWithNames(params string[] names)
    {
        PropertyEditorViewModel[] kids = new PropertyEditorViewModel[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            kids[i] = Leaf(names[i]);
        }

        return Parent(kids);
    }

    private static string[] Prefixed(string prefix, int count)
    {
        string[] names = new string[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = prefix + i;
        }

        return names;
    }

    /// <summary>
    /// A "pathological" object: over the threshold, with real prefix structure — mirrors
    /// <c>env</c> (a couple of dominant prefixes plus a short tail). 80 + 70 + 2 = 152.
    /// </summary>
    private static ObjectPropertyEditorViewModel HugePrefixedParent()
    {
        List<string> names = new();
        names.AddRange(Prefixed("CLAUDE_", 80));
        names.AddRange(Prefixed("OTEL_", 70));
        names.Add("misc1");
        names.Add("misc2");
        return ParentWithNames(names.ToArray());
    }

    [Fact]
    public void SmallObject_RendersInline_NoCategories()
    {
        ObjectPropertyEditorViewModel vm = ParentWithNames("a", "b", "c");

        Assert.False(vm.IsCollapsible, "A small object renders inline, not as categories.");
        Assert.Empty(vm.Categories);
        Assert.Equal(3, vm.Children.Count);
    }

    [Fact]
    public void MidSizedObject_StillRendersInline_NoAccordionImposed()
    {
        // A sandbox-sized object (35 children) must render inline exactly as it always did.
        // The accordion is reserved for the pathological case (env's ~305): a list this size
        // renders in acceptable time, so we must NOT impose a collapsed accordion on it.
        ObjectPropertyEditorViewModel vm = ParentWithNames(Prefixed("field", 35));

        Assert.False(vm.IsCollapsible,
            "A mid-sized object must NOT be forced into a collapsed accordion.");
        Assert.Empty(vm.Categories);
        Assert.Equal(35, vm.Children.Count);
    }

    [Fact]
    public void HugeObject_NoUsefulPrefixes_SingleAllCategory_Collapsed()
    {
        // No shared prefix → one bounded "All" section (still collapsed → zero realized),
        // never a pile of singleton categories.
        ObjectPropertyEditorViewModel vm = ParentWithNames(Prefixed("field", 200));

        Assert.True(vm.IsCollapsible);
        Assert.Single(vm.Categories);
        Assert.Equal("All", vm.Categories[0].Name);
        Assert.Equal(200, vm.Categories[0].Count);
        Assert.False(vm.Categories[0].IsExpanded, "Sections start collapsed.");
        MessageAssert.Equal(0, vm.Categories[0].VisibleChildren.Count,
            "Collapsed → zero realized child editors (the multi-second-load fix).");
    }

    [Fact]
    public void HugeObject_GroupsByBareNamePrefix_WithOther_AllCollapsed()
    {
        ObjectPropertyEditorViewModel vm = HugePrefixedParent();

        Assert.True(vm.IsCollapsible);
        MessageAssert.SequenceEqual(
            new[] { "CLAUDE", "OTEL", "Other" },
            vm.Categories.Select(c => c.Name).ToArray(),
            "Categories are the BARE prefix (no trailing '_'), alphabetical, with Other last.");
        Assert.Equal(2, vm.Categories.First(c => c.Name == "Other").Count);
        MessageAssert.Equal(0, vm.Categories.Sum(c => c.VisibleChildren.Count),
            "Every section starts collapsed → nothing realized on page load.");
    }

    [Fact]
    public void ExpandingOneCategory_RealizesOnlyItsChildren()
    {
        ObjectPropertyEditorViewModel vm = HugePrefixedParent();

        PropertyCategoryViewModel claude = vm.Categories.First(c => c.Name == "CLAUDE");
        claude.IsExpanded = true;

        MessageAssert.Equal(80, claude.VisibleChildren.Count, "Expanded section binds its own children.");
        MessageAssert.Equal(0, vm.Categories.Where(c => c.Name != "CLAUDE").Sum(c => c.VisibleChildren.Count),
            "Other sections stay collapsed → still nothing realized there.");
        OrdinalAssert.Contains("80", claude.Header);
        OrdinalAssert.Contains("CLAUDE", claude.Header);
    }

    // ── Test plumbing ────────────────────────────────────────────────

    /// <summary>
    /// Minimal concrete leaf inheriting the App-bridge editor base directly.
    /// Lets each test wire up exactly the JSON value and modification flag
    /// it cares about, without depending on any concrete library leaf
    /// (Boolean, String, etc.).
    /// </summary>
    private sealed class FakeLeafEditor : PropertyEditorViewModel
    {
        public FakeLeafEditor(SchemaNode schema, ConfigScope scope) : base(schema, scope)
        {
        }

        public JsonNode? Value { get; set; }

        public override JsonNode? ToJsonValue()
        {
            return Value?.DeepClone();
        }

        public override void LoadFromLayered(LayeredValue layered, ConfigScope editingScope)
        {
            SetScopeState(layered, editingScope);
            // Mirror the projection done by ObjectPropertyEditor: take the
            // highest-priority entry's value (entries are ordered priority-first).
            Value = layered.Entries.Count > 0
                ? layered.Entries[0].Value?.DeepClone()
                : null;
            IsModified = Value is not null;
        }
    }
}