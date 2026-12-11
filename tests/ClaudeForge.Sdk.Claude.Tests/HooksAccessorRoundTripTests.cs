using Bennewitz.Ninja.AgentForge.Core.Platform;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core.Schema;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Hooks;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Raw;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests;

/// <summary>
/// regression tests for <see cref="HooksAccessor"/>'s
/// round-trip preservation of the no-matcher outer group.
/// </summary>
/// <remarks>
/// <para>
/// User-reported bug 2026-04-29: an unrelated edit
/// (<c>permissions.defaultMode</c>) produced 18 schema validation
/// errors at hook array indices that did not exist in the on-disk
/// settings.json. Root cause: <see cref="HooksAccessor.MaterializeFrom"/>
/// defaulted missing <c>matcher</c> to <c>"*"</c>, which caused the
/// editor's HookEventGroup grouping (which keys by matcher) to merge
/// the no-matcher outer group with the matcher="*" outer group on the
/// next save flush. The merged write produced phantom array entries
/// that the schema validator correctly flagged.
/// </para>
/// <para>
/// Fix: HooksAccessor now defaults missing matcher to empty string,
/// and Add/Remove omit the <c>matcher</c> key when it is empty. This
/// preserves the on-disk distinction between "matcher: \"*\"" and "no
/// matcher key" through every round-trip.
/// </para>
/// </remarks>
public sealed class HooksAccessorRoundTripTests
{
    private static SettingsWorkspace MakeWorkspace(JsonObject hooksBlock)
    {
        JsonObject root = new() { ["hooks"] = (JsonObject)hooksBlock.DeepClone() };
        SettingsDocument doc = new(ClaudeConfigScopes.User, "settings.json", root, isReadOnly: false);
        return new SettingsWorkspace([doc], ClaudeMergePolicy.Instance);
    }

    private static ClaudeCodeClient MakeClient(SettingsWorkspace ws)
    {
        return ClaudeCodeClient.FromExistingWorkspace(ClaudeEnvironment.Empty, 
            ws, ClaudeConfigScopes.User, new SchemaRegistry());
    }

    private static JsonObject Cmd(string command)
    {
        return new JsonObject
        {
            ["type"] = "command",
            ["command"] = command,
        };
    }

    private static JsonObject Group(string matcher, params JsonNode[] hooks)
    {
        return new JsonObject
        {
            ["matcher"] = matcher,
            ["hooks"] = new JsonArray(hooks),
        };
    }

    private static JsonObject GroupNoMatcher(params JsonNode[] hooks)
    {
        return new JsonObject
        {
            ["hooks"] = new JsonArray(hooks),
        };
    }

    [Fact]
    public void EventsAt_NoMatcherGroup_ReportsEmptyMatcherNotStar()
    {
        // The user's plugin-managed hooks have outer entries WITHOUT a
        // matcher key. MaterializeFrom must report these as empty-string
        // matcher (not as "*"), so the editor's HookEventGroup grouping
        // doesn't accidentally merge them with matcher="*" entries.
        JsonObject input = new()
        {
            ["Stop"] = new JsonArray(GroupNoMatcher(Cmd("gk-hook"))),
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        IReadOnlyList<HookEvent> events = client.Hooks.EventsAt(ClaudeConfigScopes.User);

        Assert.Single(events);
        MessageAssert.Equal(string.Empty, events[0].Matcher,
            "A hook from a no-matcher outer group must materialise with " +
            "Matcher == empty string, not \"*\".");
    }

    [Fact]
    public void Add_EmptyMatcher_DoesNotEmitMatcherKey()
    {
        // When adding a hook with empty Matcher, the SDK must produce an
        // outer entry WITHOUT a matcher key — preserving the schema's
        // optional-matcher contract.
        SettingsWorkspace ws = MakeWorkspace(new JsonObject()); // no hooks initially
        using ClaudeCodeClient client = MakeClient(ws);

        client.Hooks.Add(new HookEvent(
            EventName: "Stop",
            Matcher: string.Empty,
            CommandType: HookCommandType.Command,
            CommandValue: "echo hi"));

        JsonObject hooks = (JsonObject)client.GetScopeValue("hooks", ClaudeConfigScopes.User)!;
        JsonArray stop = hooks["Stop"]!.AsArray();
        Assert.Single(stop);
        JsonObject outer = stop[0]!.AsObject();
        Assert.False(outer.ContainsKey("matcher"),
            "Adding a hook with empty matcher must NOT emit a matcher key. " +
            "If it does, the on-disk shape diverges from the user's input.");
    }

    [Fact]
    public void Add_ExplicitMatcher_EmitsMatcherKey()
    {
        // Symmetric: a non-empty matcher MUST emit the matcher key.
        SettingsWorkspace ws = MakeWorkspace(new JsonObject());
        using ClaudeCodeClient client = MakeClient(ws);

        client.Hooks.Add(new HookEvent(
            EventName: "Stop",
            Matcher: "Bash",
            CommandType: HookCommandType.Command,
            CommandValue: "echo hi"));

        JsonObject hooks = (JsonObject)client.GetScopeValue("hooks", ClaudeConfigScopes.User)!;
        JsonObject outer = hooks["Stop"]!.AsArray()[0]!.AsObject();
        Assert.True(outer.ContainsKey("matcher"));
        Assert.Equal("Bash", outer["matcher"]!.GetValue<string>());
    }

    [Fact]
    public void RoundTrip_TwoOuterGroupsForSameEvent_PreservesBoth()
    {
        // The user's exact pattern: an event with a matcher="*" group AND
        // a no-matcher group. Materialise → re-Add must produce a
        // JsonObject byte-equal to the input (same outer-group count,
        // same hook counts per group, same matcher presence).
        JsonObject input = new()
        {
            ["Stop"] = new JsonArray(
                Group("*",
                    Cmd("hook-0"), Cmd("hook-1"), Cmd("hook-2"),
                    Cmd("hook-3"), Cmd("hook-4"), Cmd("hook-5")),
                GroupNoMatcher(Cmd("gk-stop"))),
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        // Round-trip: read, clear, re-add each event. Materialise FIRST to
        // a list (the LazyReadOnlyList re-evaluates on each enumeration —
        // after RemoveValue the list would yield zero entries).
        List<HookEvent> events = client.Hooks.EventsAt(ClaudeConfigScopes.User).ToList();
        client.RemoveValue("hooks", ClaudeConfigScopes.User);
        foreach (HookEvent evt in events)
        {
            client.Hooks.Add(evt);
        }

        JsonObject output = (JsonObject)client.GetScopeValue("hooks", ClaudeConfigScopes.User)!;
        JsonArray stop = output["Stop"]!.AsArray();

        MessageAssert.Equal(2, stop.Count,
            $"Stop must round-trip to exactly 2 outer groups. Got {stop.Count}.\n" +
            $"Output:\n{output.ToJsonString(new JsonSerializerOptions { WriteIndented = true })}");

        // First group: matcher="*" with 6 hooks
        JsonObject groupA = stop[0]!.AsObject();
        Assert.True(groupA.ContainsKey("matcher"));
        Assert.Equal("*", groupA["matcher"]!.GetValue<string>());
        Assert.Equal(6, groupA["hooks"]!.AsArray().Count);

        // Second group: no matcher key, 1 hook
        JsonObject groupB = stop[1]!.AsObject();
        Assert.False(groupB.ContainsKey("matcher"),
            "Second outer group must NOT have a matcher key.");
        Assert.Single(groupB["hooks"]!.AsArray());
    }

    [Fact]
    public void Add_PreservesPerHookFields_TimeoutAndStatusMessage()
    {
        // a hook entry can carry per-entry sub-fields the SDK
        // doesn't model (timeout, async, statusMessage, model, headers,
        // allowedEnvVars). Round-trip via Materialize → Add must preserve
        // them verbatim.
        JsonObject input = new()
        {
            ["Stop"] = new JsonArray(
                Group("Bash", new JsonObject
                {
                    ["type"] = "command",
                    ["command"] = "echo hi",
                    ["timeout"] = 30,
                    ["async"] = true,
                    ["statusMessage"] = "Running echo",
                })),
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        List<HookEvent> events = client.Hooks.EventsAt(ClaudeConfigScopes.User).ToList();
        client.RemoveValue("hooks", ClaudeConfigScopes.User);
        foreach (HookEvent evt in events)
        {
            client.Hooks.Add(evt);
        }

        JsonObject output = (JsonObject)client.GetScopeValue("hooks", ClaudeConfigScopes.User)!;
        JsonObject hook = output["Stop"]!.AsArray()[0]!.AsObject()
            ["hooks"]!.AsArray()[0]!.AsObject();

        Assert.Equal(30, hook["timeout"]!.GetValue<int>());
        Assert.True(hook["async"]!.GetValue<bool>());
        Assert.Equal("Running echo", hook["statusMessage"]!.GetValue<string>());
    }

    [Fact]
    public void Add_PreservesPerHookFields_HttpTypeWithHeadersAndAllowedEnvVars()
    {
        // The http-type hook has unique fields (headers, allowedEnvVars)
        // beyond what the SDK models. Verify those preserve too.
        JsonObject input = new()
        {
            ["PreToolUse"] = new JsonArray(
                Group("Bash", new JsonObject
                {
                    ["type"] = "http",
                    ["url"] = "https://example.com/hook",
                    ["headers"] = new JsonObject { ["Authorization"] = "Bearer x" },
                    ["allowedEnvVars"] = new JsonArray("SECRET_TOKEN"),
                    ["timeout"] = 60,
                })),
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        List<HookEvent> events = client.Hooks.EventsAt(ClaudeConfigScopes.User).ToList();
        client.RemoveValue("hooks", ClaudeConfigScopes.User);
        foreach (HookEvent evt in events)
        {
            client.Hooks.Add(evt);
        }

        JsonObject output = (JsonObject)client.GetScopeValue("hooks", ClaudeConfigScopes.User)!;
        JsonObject hook = output["PreToolUse"]!.AsArray()[0]!.AsObject()
            ["hooks"]!.AsArray()[0]!.AsObject();

        Assert.True(hook.ContainsKey("headers"));
        Assert.Equal("Bearer x", hook["headers"]!.AsObject()["Authorization"]!.GetValue<string>());
        Assert.True(hook.ContainsKey("allowedEnvVars"));
        Assert.Equal(60, hook["timeout"]!.GetValue<int>());
    }

    [Fact]
    public void Remove_NoMatcherEntry_RemovesFromCorrectOuterGroup()
    {
        // Matcher equality must treat "missing matcher" the same way
        // throughout: Remove targeting an empty-Matcher hook should
        // actually find and remove the no-matcher outer group entry.
        JsonObject input = new()
        {
            ["Stop"] = new JsonArray(
                Group("*", Cmd("keep-me")),
                GroupNoMatcher(Cmd("remove-me"))),
        };
        SettingsWorkspace ws = MakeWorkspace(input);
        using ClaudeCodeClient client = MakeClient(ws);

        IReadOnlyList<HookEvent> events = client.Hooks.EventsAt(ClaudeConfigScopes.User);
        HookEvent noMatcher = events.First(e => e.Matcher == string.Empty);
        bool removed = client.Hooks.Remove(noMatcher);

        Assert.True(removed, "Remove must find and remove the no-matcher hook.");

        JsonArray stop = client.GetScopeValue("hooks", ClaudeConfigScopes.User)!.AsObject()["Stop"]!.AsArray();
        MessageAssert.Equal(1, stop.Count, "Only the matcher=\"*\" group should remain.");
        JsonObject only = stop[0]!.AsObject();
        Assert.Equal("*", only["matcher"]!.GetValue<string>());
        Assert.Equal("keep-me", only["hooks"]!.AsArray()[0]!.AsObject()["command"]!.GetValue<string>());
    }
}