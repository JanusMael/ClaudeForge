using Bennewitz.Ninja.AgentForge.Core.Schema;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Env;

/// <summary>
/// Which environment variables named in Claude Code's schema the Environment editor suggests.
/// </summary>
/// <remarks>
/// <para>
/// The schema tree collects every candidate unfiltered (<see cref="EnvVarCandidate"/>); this is
/// Claude's half. An assignment (<c>DISABLE_AUTOUPDATER=1</c>) names a variable whatever it is
/// called, so it is kept. A token in "environment variable" prose is kept only when it contains
/// <c>ANTHROPIC_</c> or <c>CLAUDE</c>, case-sensitively, so that <c>PATH</c>, <c>HOME</c> and
/// <c>JSON</c> are not offered as Claude settings.
/// </para>
/// <para>
/// ⓘ The rule is unchanged from when it lived in <c>SchemaTreeBuilder</c>; plans/00008 step 12
/// moved it here, because a neutral library has no business knowing Claude's prefixes.
/// </para>
/// </remarks>
public static class ClaudeEnvVarSuggestions
{
    /// <summary>
    /// The names to suggest from <paramref name="candidates"/>: de-duplicated and sorted ordinally.
    /// </summary>
    public static IReadOnlyList<string> From(IEnumerable<EnvVarCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        SortedSet<string> result = new(StringComparer.Ordinal);
        foreach (EnvVarCandidate candidate in candidates)
        {
            if (IsSuggested(candidate))
            {
                result.Add(candidate.Name);
            }
        }

        return [..result];
    }

    /// <summary>
    /// The names to suggest from every candidate in the schema tree rooted at <paramref name="nodes"/>.
    /// </summary>
    public static IReadOnlyList<string> FromSchema(IEnumerable<SchemaNode> nodes) =>
        From(SchemaTreeBuilder.CollectEnvVarCandidates(nodes));

    private static bool IsSuggested(EnvVarCandidate candidate) =>
        candidate.Source == EnvVarCandidateSource.Assignment
        || candidate.Name.Contains("ANTHROPIC_", StringComparison.Ordinal)
        || candidate.Name.Contains("CLAUDE", StringComparison.Ordinal);
}
