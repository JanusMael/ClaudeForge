namespace Bennewitz.Ninja.Testing;

/// <summary>
/// The only assemblies outside its family that AgentForge may grant its internals to: ClaudeForge
/// test assemblies that drive an AgentForge seam with Claude's own data (plans/00011 decision 6).
/// </summary>
/// <remarks>
/// The one copy of the list, linked by both guards that read it: <c>SharedFriendGrantsTests</c>
/// checks the grants file against it, and AgentForge's <c>AssemblyQualityTests</c> (BNAQ1005) checks
/// the grants compiled into the assemblies. ⛔ Never derive it from the grants file: a list built
/// from what it checks cannot fail.
/// </remarks>
internal static class AgentForgeExternalFriends
{
    public static readonly string[] TestAssemblies =
    [
        "ClaudeForge.Sdk.Claude.Tests", // AgentForge.Core's SchemaRegistry over Claude's schemas
        "ClaudeForge.Tests",            // the Shell's SearchViewModel.ExecuteSearch over Claude's rows
    ];
}
