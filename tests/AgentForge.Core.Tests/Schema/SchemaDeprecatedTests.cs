using Bennewitz.Ninja.AgentForge.Core.Schema;
using Json.Schema;

namespace Bennewitz.Ninja.AgentForge.Core.Tests.Schema;

/// <summary>
/// properties whose description begins with
/// "DEPRECATED" (or which carry the JSON-Schema Draft-2019-09
/// <c>deprecated</c> keyword) must surface <see cref="SchemaNode.IsDeprecated"/>
/// = <c>true</c>. The host uses this flag to hide obsolete settings from the
/// editor list unless a value is already set at some scope (so users can
/// still remove legacy values).
/// </summary>
/// <remarks>
/// Synthetic schemas only. The two tests that check the heuristic against Claude Code's bundled
/// schema live in <c>ClaudeForge.Sdk.Claude.Tests</c> under the same class name.
/// </remarks>
public sealed class SchemaDeprecatedTests
{
    private static IReadOnlyList<string> Names(IReadOnlyList<EnvVarCandidate> candidates) =>
        candidates.Select(c => c.Name).ToList();

    [Fact]
    public void ExplicitDeprecatedKeyword_Wins_OverDescriptionHeuristic()
    {
        // A tiny synthetic schema proves the JSON-Schema keyword is honored
        // independently of the description prefix.
        const string schemaJson = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "legacyField": {
                                        "type": "string",
                                        "deprecated": true,
                                        "description": "No prefix here."
                                      }
                                    }
                                  }
                                  """;

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        JsonSchema schema = JsonSchema.FromText(schemaJson, opts);
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(schema.Root!);

        SchemaNode legacy = top.Single(n => n.Name == "legacyField");
        Assert.True(legacy.IsDeprecated,
            "deprecated:true keyword must set IsDeprecated=true regardless of description.");
    }

    // ── IsUndocumented ────────────────────────────────────────────────────────

    [Fact]
    public void UndocumentedPrefix_SetsFlag_AndStripsPrefix()
    {
        const string schemaJson = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "hiddenProp": {
                                        "type": "string",
                                        "description": "UNDOCUMENTED. Internal property for testing."
                                      }
                                    }
                                  }
                                  """;

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        JsonSchema schema = JsonSchema.FromText(schemaJson, opts);
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(schema.Root!);

        SchemaNode node = top.Single(n => n.Name == "hiddenProp");
        Assert.True(node.IsUndocumented,
            "Description starting with 'UNDOCUMENTED' must set IsUndocumented=true.");
        Assert.False(node.Description?.StartsWith("UNDOCUMENTED", StringComparison.OrdinalIgnoreCase) ?? false,
            "The 'UNDOCUMENTED' prefix must be stripped from the Description.");
        Assert.True(node.Description?.Contains("Internal property") ?? false,
            "The rest of the description must be preserved.");
    }

    [Fact]
    public void NonUndocumented_NotFlagged()
    {
        const string schemaJson = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "normalProp": { "type": "string", "description": "Normal documented property." }
                                    }
                                  }
                                  """;

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        JsonSchema schema = JsonSchema.FromText(schemaJson, opts);
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(schema.Root!);

        Assert.False(top.Single().IsUndocumented);
    }

    [Fact]
    public void MidDescriptionUndocumented_SetsFlag_AndStripsMarker()
    {
        // When "UNDOCUMENTED:" appears mid-description (not at the start) the flag
        // must still be set and only the marker word stripped — the rest of the text
        // (including the sentence that follows) must be preserved.
        const string schemaJson = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "modeEnum": {
                                        "type": "string",
                                        "description": "Mode options.\n\"fast\": quick mode.\nUNDOCUMENTED. \"turbo\": experimental hidden mode."
                                      }
                                    }
                                  }
                                  """;

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        JsonSchema schema = JsonSchema.FromText(schemaJson, opts);
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(schema.Root!);

        SchemaNode node = top.Single(n => n.Name == "modeEnum");
        Assert.True(node.IsUndocumented,
            "UNDOCUMENTED mid-description must set IsUndocumented=true.");
        Assert.False(
            node.Description?.Contains("UNDOCUMENTED", StringComparison.OrdinalIgnoreCase) ?? false,
            "The UNDOCUMENTED marker must be stripped from Description.");
        Assert.True(node.Description?.Contains("\"turbo\"") ?? false,
            "The text that followed the UNDOCUMENTED marker must be preserved.");
        Assert.True(node.Description?.Contains("\"fast\"") ?? false,
            "Earlier parts of the description (before the marker) must be preserved.");
        Assert.True(node.Description?.Contains("experimental hidden mode") ?? false,
            "The sentence after the marker must be preserved in full.");
    }

    // ── EnvVarCandidates ──────────────────────────────────────────────────────

    [Fact]
    public void ExtractEnvVarCandidates_FindsClaudeAndAnthropicTokens()
    {
        // Simulates the real `env` property description.
        const string desc = "Configure environment variables for the session.\n" +
                            "CLAUDE_CODE_PLUGIN_GIT_TIMEOUT_MS controls the timeout.\n" +
                            "ANTHROPIC_API_KEY is the API key.";

        IReadOnlyList<string> result = Names(SchemaTreeBuilder.ExtractEnvVarCandidates(desc));

        Assert.Contains("CLAUDE_CODE_PLUGIN_GIT_TIMEOUT_MS", result.ToList());
        Assert.Contains("ANTHROPIC_API_KEY", result.ToList());
    }

    [Fact]
    public void ExtractEnvVarCandidates_ReturnsEmpty_WhenNoEnvVarPhrase()
    {
        // Without "environment variable" in the text, no suggestions should be returned.
        const string desc = "CLAUDE_CODE_TIMEOUT_MS controls something.";
        IReadOnlyList<string> result = Names(SchemaTreeBuilder.ExtractEnvVarCandidates(desc));
        MessageAssert.Equal(0, result.Count,
            "Tokens should only be extracted when description mentions 'environment variable'.");
    }

    [Fact]
    public void ExtractEnvVarCandidates_ReturnsGenericProseTokens_Unfiltered()
    {
        // The tree no longer knows any product's prefixes, so every upper-case token in
        // "environment variable" prose is a candidate. Dropping PATH and friends is the product's
        // job: ClaudeEnvVarSuggestionsTests pins Claude's rule.
        const string desc = "Set environment variables like PATH, HOME, NODE_ENV.";
        IReadOnlyList<EnvVarCandidate> result = SchemaTreeBuilder.ExtractEnvVarCandidates(desc);
        Assert.Equal(["PATH", "HOME", "NODE_ENV"], result.Select(c => c.Name));
        Assert.All(result, c => Assert.Equal(EnvVarCandidateSource.EnvironmentVariableProse, c.Source));
    }

    [Fact]
    public void ExtractEnvVarCandidates_TokenFoundBothWays_IsReturnedOncePerWay()
    {
        const string desc = "The environment variable NEUTRAL_LIMIT caps it; set NEUTRAL_LIMIT=5.";
        IReadOnlyList<EnvVarCandidate> result = SchemaTreeBuilder.ExtractEnvVarCandidates(desc);
        Assert.Equal(
            [
                new EnvVarCandidate("NEUTRAL_LIMIT", EnvVarCandidateSource.EnvironmentVariableProse),
                new EnvVarCandidate("NEUTRAL_LIMIT", EnvVarCandidateSource.Assignment),
            ],
            result);
    }

    [Fact]
    public void ExtractEnvVarCandidates_ExtractsFromAssignmentSyntax_WithoutEnvVarPhrase()
    {
        // Variables documented as "Set NAME=value" (e.g. from Claude Code's updater channel
        // description: "Set DISABLE_AUTOUPDATER=1 to disable updates entirely.") must be
        // extracted even when the description does not contain "environment variable".
        const string desc = "Set DISABLE_AUTOUPDATER=1 to disable updates entirely.";
        IReadOnlyList<string> result = Names(SchemaTreeBuilder.ExtractEnvVarCandidates(desc));
        MessageAssert.Equal(1, result.Count,
            "Assignment-syntax env var should be extracted.");
        Assert.Equal("DISABLE_AUTOUPDATER", result[0]);
    }

    [Fact]
    public void ExtractEnvVarCandidates_ExtractsMultipleAssignmentVars()
    {
        // Multiple "NAME=value" assignments in one description should all be extracted.
        const string desc = "Set MAX_THINKING_TOKENS=8000 or API_TIMEOUT_MS=30000 to tune behavior.";
        IReadOnlyList<string> result = Names(SchemaTreeBuilder.ExtractEnvVarCandidates(desc));
        Assert.True(result.Contains("MAX_THINKING_TOKENS"), "MAX_THINKING_TOKENS should be extracted.");
        Assert.True(result.Contains("API_TIMEOUT_MS"), "API_TIMEOUT_MS should be extracted.");
    }

    [Fact]
    public void CollectEnvVarCandidates_Deduplicates_AcrossNodes()
    {
        const string schemaJson = """
                                  {
                                    "type": "object",
                                    "properties": {
                                      "propA": {
                                        "type": "string",
                                        "description": "Set environment variables like CLAUDE_CODE_X and ANTHROPIC_Y."
                                      },
                                      "propB": {
                                        "type": "string",
                                        "description": "Also set environment variable CLAUDE_CODE_X for the timeout."
                                      }
                                    }
                                  }
                                  """;

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        JsonSchema schema = JsonSchema.FromText(schemaJson, opts);
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(schema.Root!);
        IReadOnlyList<string> all = SchemaTreeBuilder.CollectEnvVarCandidates(top).Select(c => c.Name).ToList();

        // CLAUDE_CODE_X appears in both nodes — should only be in the result once.
        MessageAssert.Equal(1, all.Count(v => v == "CLAUDE_CODE_X"),
            "Duplicate suggestions across nodes must be de-duplicated.");
        OrdinalAssert.Contains("ANTHROPIC_Y", all);
    }

    // Note: a bundled-schema smoke test for IsUndocumented was removed because all
    // UNDOCUMENTED descriptions in claude-code-settings.json appear inside specialized
    // nodes (hooks, permissions) that are classified as SchemaValueType.Complex and
    // whose children are intentionally not walked by BuildTopLevel.  The synthetic
    // tests above fully cover the detection and stripping logic.
}