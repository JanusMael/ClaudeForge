using System.Text.Json;

namespace Bennewitz.Ninja.ClaudeForge.Tests.ViewModels.Editors;

/// <summary>
/// regression tests for the Permissions editor's preservation
/// of sub-fields the editor doesn't natively render
/// (<c>disableBypassPermissionsMode</c>, <c>additionalDirectories</c>,
/// future schema additions).
/// </summary>
/// <remarks>
/// Same bug class as the McpServer description fix: the editor's
/// <c>ToJsonValue</c> built a fresh JsonObject containing only modeled
/// fields, dropping unknowns on every save flush. Fix: capture
/// non-modeled keys during <c>LoadFromLayered</c>, replay them during
/// <c>ToJsonValue</c>.
/// </remarks>
public sealed class PermissionsEditorRoundTripTests
{
    private static SchemaNode PermissionsSchema()
    {
        return new SchemaNode("permissions", "permissions") { ValueType = SchemaValueType.Complex };
    }

    private static LayeredValue LayeredWith(JsonObject obj)
    {
        ScopeEntry entry = new(ClaudeConfigScopes.User, obj, "/fake");
        return new LayeredValue("permissions", [entry])
        {
            EffectiveValue = obj,
            EffectiveScope = ClaudeConfigScopes.User,
        };
    }

    [Fact]
    public void RoundTrip_PreservesAdditionalDirectories()
    {
        JsonObject input = new()
        {
            ["defaultMode"] = "default",
            ["allow"] = new JsonArray("Read"),
            ["additionalDirectories"] = new JsonArray("/Users/alice/projects", "~/work"),
        };

        PermissionsEditorViewModel vm = new(PermissionsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWith(input), ClaudeConfigScopes.User);
        JsonObject output = (JsonObject)vm.ToJsonValue()!;

        Assert.True(output.ContainsKey("additionalDirectories"),
            "additionalDirectories must round-trip. Output:\n" +
            output.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        JsonArray dirs = output["additionalDirectories"]!.AsArray();
        Assert.Equal(2, dirs.Count);
        Assert.Equal("/Users/alice/projects", dirs[0]!.GetValue<string>());
    }

    [Fact]
    public void RoundTrip_PreservesDisableBypassPermissionsMode()
    {
        // disableBypassPermissionsMode is a tri-state bool property on the editor, but
        // the schema persists it as the STRING enum "disable" (or absent) — never a
        // boolean — so the round-trip must preserve "disable", not a bool.
        JsonObject input = new()
        {
            ["defaultMode"] = "default",
            ["disableBypassPermissionsMode"] = "disable",
        };

        PermissionsEditorViewModel vm = new(PermissionsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWith(input), ClaudeConfigScopes.User);
        JsonObject output = (JsonObject)vm.ToJsonValue()!;

        Assert.Equal("disable",
            output["disableBypassPermissionsMode"]!.GetValue<string>());
    }

    [Fact]
    public void RoundTrip_TypedPropertyEditsApply_UnknownsPreserved()
    {
        // Lock the contract: the editor's modeled fields ARE the source of
        // truth (user can edit them), and preserved fields are the fallback
        // for unknowns. Both must coexist correctly.
        JsonObject input = new()
        {
            ["defaultMode"] = "default",
            ["allow"] = new JsonArray("Read"),
            ["additionalDirectories"] = new JsonArray("/old/path"),
        };

        PermissionsEditorViewModel vm = new(PermissionsSchema(), ClaudeConfigScopes.User);
        vm.LoadFromLayered(LayeredWith(input), ClaudeConfigScopes.User);

        // Simulate user editing the modeled DefaultMode.
        vm.DefaultMode = "acceptEdits";

        JsonObject output = (JsonObject)vm.ToJsonValue()!;
        Assert.Equal("acceptEdits", output["defaultMode"]!.GetValue<string>());
        Assert.Equal("/old/path",
            output["additionalDirectories"]!.AsArray()[0]!.GetValue<string>());
    }
}