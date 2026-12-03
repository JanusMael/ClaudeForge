using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Settings;
using PropertyEditorViewModel = Bennewitz.Ninja.ScopedEditors.ViewModels.PropertyEditorViewModel;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.TestSupport;
using Bennewitz.Ninja.AgentForge.Testing;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.ViewModels;

/// <summary>
/// deprecated properties must be hidden from
/// <see cref="SettingsGroupEditorViewModel.FilteredEditors"/> unless a value is
/// already set at some scope (so the user can still unset it).
/// </summary>
public sealed class DeprecatedFilterTests
{
    private static SettingsWorkspace MakeWorkspace(params (ConfigScope Scope, string Json)[] entries)
    {
        IEnumerable<SettingsDocument> docs = entries.Select(e =>
        {
            JsonObject root = (JsonObject)JsonNode.Parse(e.Json)!;
            return new SettingsDocument(e.Scope, $"{e.Scope}.json", root, isReadOnly: false);
        });
        return new SettingsWorkspace(docs, TestMergePolicy.Instance);
    }

    [Fact]
    public void DeprecatedUnset_IsHiddenFromFilteredEditors()
    {
        List<SchemaNode> nodes =
        [
            new("includeCoAuthoredBy", "includeCoAuthoredBy")
            {
                ValueType = SchemaValueType.Boolean,
                IsDeprecated = true,
            },

            new("model", "model") { ValueType = SchemaValueType.String },

        ];
        SettingsWorkspace workspace = MakeWorkspace((NeutralTestProduct.Personal, "{}"));

        SettingsGroupEditorViewModel vm = new("Git", nodes, workspace,new TestEditorFactory(), TestSettingsGroupText.Create());

        List<PropertyEditorViewModel> filtered = vm.FilteredEditors.ToList();
        MessageAssert.Equal(1, filtered.Count,
            "Deprecated+unset property must not appear in the filtered list.");
        Assert.Equal("model", filtered[0].Path);
    }

    [Fact]
    public void DeprecatedSet_IsVisibleSoUserCanUnsetIt()
    {
        List<SchemaNode> nodes =
        [
            new("includeCoAuthoredBy", "includeCoAuthoredBy")
            {
                ValueType = SchemaValueType.Boolean,
                IsDeprecated = true,
            },

        ];
        SettingsWorkspace workspace = MakeWorkspace(
            (NeutralTestProduct.Personal, """{"includeCoAuthoredBy":true}"""));

        SettingsGroupEditorViewModel vm = new("Git", nodes, workspace,new TestEditorFactory(), TestSettingsGroupText.Create());

        List<PropertyEditorViewModel> filtered = vm.FilteredEditors.ToList();
        MessageAssert.Equal(1, filtered.Count,
            "Deprecated property that is set at a scope must still be visible so the user can remove it.");
        Assert.Equal("includeCoAuthoredBy", filtered[0].Path);
    }

    [Fact]
    public void NonDeprecated_IsAlwaysVisible()
    {
        List<SchemaNode> nodes =
        [
            new("model", "model") { ValueType = SchemaValueType.String },
        ];
        SettingsWorkspace workspace = MakeWorkspace((NeutralTestProduct.Personal, "{}"));

        SettingsGroupEditorViewModel vm = new("Models", nodes, workspace,new TestEditorFactory(), TestSettingsGroupText.Create());

        Assert.Single(vm.FilteredEditors);
    }
}