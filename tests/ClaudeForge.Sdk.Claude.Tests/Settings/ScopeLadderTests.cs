namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Settings;

/// <summary>
/// Pins Claude's <see cref="ScopeLadder"/>, <see cref="ClaudeConfigScopes.Ladder"/>.
/// </summary>
/// <remarks>
/// These lived in <c>AgentForge.Core.Tests</c> as tests of <c>ScopeLadder.Default</c> until
/// plans/00008 step 13c moved that ladder here. The tests of the ladder type itself stay there.
/// </remarks>
public sealed class ScopeLadderTests
{
    [Fact]
    public void DefaultLadder_ProducesExactlyTheConfigScopeStatics()
    {
        // The invariant that keeps ~1,100 existing test sites meaningful: a scope obtained
        // from the default ladder must be indistinguishable from the matching static. Every
        // scope carries its ladder instance, so this holds by reference equality.
        Assert.Equal(
            new[] { ClaudeConfigScopes.Managed, ClaudeConfigScopes.Local, ClaudeConfigScopes.Project, ClaudeConfigScopes.User },
            ClaudeConfigScopes.Ladder.All.ToArray());

        Assert.Equal(ClaudeConfigScopes.User, ClaudeConfigScopes.Ladder.ScopeAt(3));
        MessageAssert.NotEqual(default, ClaudeConfigScopes.Ladder.ScopeAt(0),
            "default(ConfigScope) must NOT equal Managed since plans/00008 step 13b: a default "
            + "names no ladder. Phase 3 measured why a silent default is dangerous — a shape "
            + "that changed its meaning passed 2,791 of 2,792 tests.");
    }

    [Fact]
    public void DefaultLadder_IsClaudesFourRungs()
    {
        Assert.Equal(4, ClaudeConfigScopes.Ladder.Count);
        MessageAssert.Equal("claude", ClaudeConfigScopes.Ladder.Id,
            "Named for what it is. AgentForge.Core must not grow a Claude vocabulary in its "
            + "API, but pretending the default ladder is product-neutral would be worse — a "
            + "second product is meant to supply its own, not inherit this.");
    }
}
