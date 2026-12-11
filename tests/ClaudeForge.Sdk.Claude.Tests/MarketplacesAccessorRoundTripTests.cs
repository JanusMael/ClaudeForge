using Bennewitz.Ninja.AgentForge.Core.Platform;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core.Schema;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Marketplaces;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Raw;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests;

/// <summary>
/// regression tests for <see cref="MarketplacesAccessor"/>'s
/// preservation of fields the SDK doesn't natively model. Same bug class
/// as the McpServersAccessor fix in commit e39d97d.
/// </summary>
public sealed class MarketplacesAccessorRoundTripTests
{
    private static SettingsWorkspace MakeWorkspace(JsonObject marketplacesBlock)
    {
        JsonObject root = new() { ["extraKnownMarketplaces"] = (JsonObject)marketplacesBlock.DeepClone() };
        SettingsDocument doc = new(ClaudeConfigScopes.User, "settings.json", root, isReadOnly: false);
        return new SettingsWorkspace([doc], ClaudeMergePolicy.Instance);
    }

    private static ClaudeCodeClient MakeClient(SettingsWorkspace ws)
    {
        return ClaudeCodeClient.FromExistingWorkspace(ClaudeEnvironment.Empty, 
            ws, ClaudeConfigScopes.User, new SchemaRegistry());
    }

    [Fact]
    public void Get_PreservesOuterDescriptionField()
    {
        JsonObject input = new()
        {
            ["everything-claude-code"] = new JsonObject
            {
                ["source"] = new JsonObject
                {
                    ["source"] = "github",
                    ["repository"] = "affaan-m/everything-claude-code",
                },
                ["description"] = "Plugin marketplace for ECC",
            },
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        MarketplaceEntry? entry = client.Marketplaces.Get("everything-claude-code");
        Assert.NotNull(entry);
        Assert.NotNull(entry!.PreservedFields);
        Assert.Equal("Plugin marketplace for ECC",
            entry.PreservedFields!["description"]!.GetValue<string>());
    }

    [Fact]
    public void Set_RoundTrip_PreservesDescriptionField()
    {
        JsonObject input = new()
        {
            ["mp1"] = new JsonObject
            {
                ["source"] = new JsonObject
                {
                    ["source"] = "github",
                    ["repository"] = "user/repo",
                },
                ["description"] = "A description",
            },
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        MarketplaceEntry entry = client.Marketplaces.Get("mp1")!;
        client.Marketplaces.Set(entry);

        JsonObject output = (JsonObject)client.GetScopeValue("extraKnownMarketplaces", ClaudeConfigScopes.User)!;
        JsonObject mp = output["mp1"]!.AsObject();
        Assert.True(mp.ContainsKey("description"),
            "Description must round-trip. Output:\n" +
            mp.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Assert.Equal("A description", mp["description"]!.GetValue<string>());
    }

    [Fact]
    public void Set_RoundTrip_PreservesUnknownInnerSourceField()
    {
        // A future schema addition might add fields to the source object
        // (e.g. branch, ref). Verify those round-trip too.
        JsonObject input = new()
        {
            ["mp1"] = new JsonObject
            {
                ["source"] = new JsonObject
                {
                    ["source"] = "github",
                    ["repository"] = "user/repo",
                    ["futureField"] = "value",
                },
            },
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        MarketplaceEntry entry = client.Marketplaces.Get("mp1")!;
        client.Marketplaces.Set(entry);

        JsonObject output = (JsonObject)client.GetScopeValue("extraKnownMarketplaces", ClaudeConfigScopes.User)!;
        JsonObject sourceObj = output["mp1"]!.AsObject()["source"]!.AsObject();
        Assert.True(sourceObj.ContainsKey("futureField"));
        Assert.Equal("value", sourceObj["futureField"]!.GetValue<string>());
    }
}