namespace Bennewitz.Ninja.AgentForge.Core.Schema;

/// <summary>
/// How a schema description named an environment variable.
/// </summary>
public enum EnvVarCandidateSource
{
    /// <summary>
    /// An upper-case token in a description that mentions "environment variable". Most of these are
    /// not variables at all (<c>PATH</c>, <c>JSON</c>, <c>URL</c>), so a product keeps only its own.
    /// </summary>
    EnvironmentVariableProse,

    /// <summary>
    /// A token written as an assignment, <c>NAME=value</c>, which names a variable in any prose.
    /// </summary>
    Assignment,
}

/// <summary>
/// An environment-variable name a schema description mentions, and how it was mentioned.
/// </summary>
/// <remarks>
/// ⭐ <b>Collected unfiltered, by design.</b> Which prose tokens are worth suggesting is a product's
/// call: ClaudeForge keeps the ones naming <c>ANTHROPIC_</c> or <c>CLAUDE</c>, and that rule lived
/// here until plans/00008 step 12 moved it to the product. The source is kept so the product can
/// treat an assignment, which names a variable whatever it is called, differently from prose.
/// </remarks>
/// <param name="Name">The token as written.</param>
/// <param name="Source">How the description named it.</param>
public sealed record EnvVarCandidate(string Name, EnvVarCandidateSource Source);
