using System.Text;
using System.Text.RegularExpressions;
using Bennewitz.Ninja.AgentForge.Core.Schema;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Env;
using Json.Schema;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Env;

/// <summary>
/// Claude's half of the Environment editor's suggestions: which of the schema tree's unfiltered
/// <see cref="EnvVarCandidate"/>s it offers.
/// </summary>
public sealed class ClaudeEnvVarSuggestionsTests
{
    private static EnvVarCandidate Prose(string name) => new(name, EnvVarCandidateSource.EnvironmentVariableProse);

    private static EnvVarCandidate Assigned(string name) => new(name, EnvVarCandidateSource.Assignment);

    [Fact]
    public void From_KeepsClaudeAndAnthropicProseTokens()
    {
        IReadOnlyList<string> result = ClaudeEnvVarSuggestions.From(
            [Prose("CLAUDE_CODE_PLUGIN_GIT_TIMEOUT_MS"), Prose("ANTHROPIC_API_KEY"), Prose("DISABLE_CLAUDE_X")]);

        Assert.Equal(["ANTHROPIC_API_KEY", "CLAUDE_CODE_PLUGIN_GIT_TIMEOUT_MS", "DISABLE_CLAUDE_X"], result);
    }

    [Fact]
    public void From_DropsGenericProseTokens()
    {
        // Moved from AgentForge.Core.Tests' ExtractSuggestedEnvVarNames_ReturnsEmpty_ForGenericTokens,
        // when the rule moved here: a token in prose without ANTHROPIC_ or CLAUDE is not a Claude
        // setting, so PATH and NODE_ENV are never offered.
        IReadOnlyList<string> result = ClaudeEnvVarSuggestions.From(
            SchemaTreeBuilder.ExtractEnvVarCandidates("Set environment variables like PATH, HOME, NODE_ENV."));

        Assert.Empty(result);
    }

    [Fact]
    public void From_PrefixMatchIsCaseSensitive()
    {
        Assert.Empty(ClaudeEnvVarSuggestions.From([Prose("Claude_X"), Prose("anthropic_y")]));
    }

    [Fact]
    public void From_KeepsAssignmentsWhateverTheirName()
    {
        IReadOnlyList<string> result = ClaudeEnvVarSuggestions.From(
            SchemaTreeBuilder.ExtractEnvVarCandidates("Set DISABLE_AUTOUPDATER=1 or API_TIMEOUT_MS=30000."));

        Assert.Equal(["API_TIMEOUT_MS", "DISABLE_AUTOUPDATER"], result);
    }

    [Fact]
    public void From_NameFoundBothWays_IsSuggestedOnce()
    {
        Assert.Equal(["CLAUDE_X"], ClaudeEnvVarSuggestions.From([Prose("CLAUDE_X"), Assigned("CLAUDE_X")]));
    }

    [Fact]
    public void FromSchema_OverTheBundledSchema_MatchesTheRuleThatLivedInTheTreeBuilder()
    {
        // The oracle is SchemaTreeBuilder.ExtractSuggestedEnvVarNames as it stood on main at
        // c5a4650a, copied verbatim apart from its name, and run over the same descriptions the
        // tree carries. Moving the filter out of Core must not change a single suggestion.
        IReadOnlyList<SchemaNode> top = SchemaTreeBuilder.BuildTopLevel(LoadBundledClaudeCodeRoot());

        SortedSet<string> expected = new(StringComparer.Ordinal);
        Walk(top, node => expected.UnionWith(OldExtractSuggestedEnvVarNames(node.Description)));

        IReadOnlyList<string> actual = ClaudeEnvVarSuggestions.FromSchema(top);

        Assert.True(expected.Count > 0,
            "The bundled schema must name at least one environment variable, or this comparison proves nothing.");
        Assert.Equal(expected, actual);
    }

    private static JsonSchemaNode LoadBundledClaudeCodeRoot()
    {
        byte[]? bytes = BundledProduct.ClaudeFiles.TryRead("claude-code-settings.json");
        MessageAssert.NotNull(bytes, "Claude's bundled files must carry claude-code-settings.json.");

        BuildOptions opts = new() { SchemaRegistry = new Json.Schema.SchemaRegistry() };
        return JsonSchema.FromText(Encoding.UTF8.GetString(bytes!), opts).Root!;
    }

    private static void Walk(IEnumerable<SchemaNode> nodes, Action<SchemaNode> visit)
    {
        foreach (SchemaNode node in nodes)
        {
            visit(node);
            Walk(node.Properties, visit);
            if (node.ItemsSchema is not null)
            {
                Walk([node.ItemsSchema], visit);
            }
        }
    }

    private static readonly Regex OldUpperCaseToken = new(@"\b([A-Z][A-Z0-9_]{2,})\b");
    private static readonly Regex OldEnvAssignment = new(@"\b([A-Z][A-Z0-9_]{2,})=");

    private static List<string> OldExtractSuggestedEnvVarNames(string? description)
    {
        if (description == null)
        {
            return [];
        }

        List<string> result = new();
        HashSet<string> seen = new(StringComparer.Ordinal);
        if (description.Contains("environment variable", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Match m in OldUpperCaseToken.Matches(description))
            {
                string token = m.Groups[1].Value;
                if ((token.Contains("ANTHROPIC_") || token.Contains("CLAUDE")) && seen.Add(token))
                {
                    result.Add(token);
                }
            }
        }

        foreach (Match m in OldEnvAssignment.Matches(description))
        {
            string token = m.Groups[1].Value;
            if (token.Contains('_') && seen.Add(token))
            {
                result.Add(token);
            }
        }

        return result;
    }
}
