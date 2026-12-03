using Bennewitz.Ninja.AgentForge.Core.Settings;
using Bennewitz.Ninja.AgentForge.Testing;

namespace Bennewitz.Ninja.AgentForge.Core.Tests.Settings;

/// <summary>
/// Pins the properties <see cref="ConfigScope"/> carries as a type, whatever ladder it comes
/// from: a default is no scope, equality is by value, ordering is by ordinal, and a nullable
/// scope tells "none" from the top rung.
/// <para>
/// Every assertion here exists because the corresponding failure is <b>silent</b>. The
/// compiler catches the loud half of the enum-to-struct conversion (Phase 3) — constant
/// patterns, <c>Enum.GetValues</c>, defaulted parameters — and the full suite was green before
/// any of these tests existed.
/// </para>
/// <para>
/// Claude's four scopes — names, ordinals, ids, order — are pinned by the class of the same
/// name in <c>ClaudeForge.Sdk.Claude.Tests</c>, where those tests moved with the statics in
/// plans/00008 step 13c. These use the neutral test product's ladder.
/// </para>
/// </summary>
public class ConfigScopeTests
{
    /// <summary>
    /// A default scope names no ladder (plans/00008 step 13b). It meant Claude's <c>Managed</c>
    /// until then, through a null ladder field read as the default ladder; a dozen
    /// <c>_lastScope</c> fields relied on that silently and now say what they start at. Red if a
    /// null ladder is read as Claude's again.
    /// </summary>
    [Fact]
    public void Default_NamesNoLadder_AndThrowsFromEveryMemberThatNeedsOne()
    {
        ConfigScope none = default;

        Assert.Throws<InvalidOperationException>(() => none.Ladder);
        Assert.Throws<InvalidOperationException>(() => none.Id);
        Assert.Throws<InvalidOperationException>(() => none.DisplayName);
        Assert.Throws<InvalidOperationException>(() => none.IsReadOnly);
    }

    /// <summary>
    /// <c>ToString</c> runs in logging and AXAML converters, including hidden views, so a default
    /// answers a visible sentinel rather than throwing; and equality stays field-based, so a
    /// default is a safe dictionary key that equals no real scope.
    /// </summary>
    [Fact]
    public void Default_ToStringIsASentinel_AndItEqualsNoRealScope()
    {
        ConfigScope none = default;

        Assert.Equal(ConfigScope.NoScopeText, none.ToString());
        Assert.DoesNotContain(none, NeutralTestProduct.Ladder.All);
        Assert.NotEqual(NeutralTestProduct.Policy, none);
        Assert.Equal(none, default(ConfigScope));
        Assert.Equal(default(ConfigScope).GetHashCode(), none.GetHashCode());
    }

    /// <summary>
    /// Two independently obtained values of the same scope must be equal and hash alike.
    /// Scopes are used as dictionary keys and set members throughout the editors; a struct
    /// whose equality covered a display string would still compile and would still mostly
    /// work, failing only where two instances were built differently.
    /// </summary>
    [Fact]
    public void Equality_IsByValue_SoScopesWorkAsDictionaryKeys()
    {
        ConfigScope a = NeutralTestProduct.Workspace;
        ConfigScope b = NeutralTestProduct.Workspace;

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(NeutralTestProduct.Workspace, NeutralTestProduct.Machine);

        Dictionary<ConfigScope, string> byScope = new()
        {
            [NeutralTestProduct.Personal] = "user",
            [NeutralTestProduct.Policy] = "managed",
        };
        Assert.Equal("user", byScope[NeutralTestProduct.Personal]);
        Assert.Equal(2, byScope.Count);
        Assert.False(byScope.ContainsKey(NeutralTestProduct.Workspace));

        HashSet<ConfigScope> set = [NeutralTestProduct.Machine, NeutralTestProduct.Machine];
        MessageAssert.Equal(1, set.Count, "The same scope added twice must collapse to one entry.");
    }

    /// <summary>
    /// Sorting by ordinal is how merge precedence is applied. Asserted end-to-end rather
    /// than per-value so a reordering of <see cref="NeutralTestProduct.Ladder.All"/> cannot pass by
    /// agreeing with itself.
    /// </summary>
    [Fact]
    public void SortingByOrdinal_PutsHighestPriorityFirst()
    {
        ConfigScope[] shuffled =
            [NeutralTestProduct.Personal, NeutralTestProduct.Workspace, NeutralTestProduct.Policy, NeutralTestProduct.Machine];

        Assert.Equal(
            new[] { NeutralTestProduct.Policy, NeutralTestProduct.Machine, NeutralTestProduct.Workspace, NeutralTestProduct.Personal },
            shuffled.OrderBy(s => (int)s).ToArray());
    }

    /// <summary>
    /// <c>MergeResult.EffectiveScope</c> and <c>LayeredValue.EffectiveScope</c> are
    /// <c>ConfigScope?</c>, where null means "no scope defines this". Managed is ordinal
    /// zero, so a nullable wrapper that confused the two would silently attribute every
    /// undefined setting to enterprise policy.
    /// </summary>
    [Fact]
    public void Nullable_DistinguishesNoScopeFromManaged()
    {
        ConfigScope? none = null;
        ConfigScope? managed = NeutralTestProduct.Policy;

        Assert.False(none.HasValue);
        Assert.True(managed.HasValue);
        Assert.NotEqual(none, managed);
        Assert.Equal(NeutralTestProduct.Policy, managed!.Value);
    }
}
