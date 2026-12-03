namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Settings;

/// <summary>
/// Pins Claude's four scopes: the properties <see cref="ConfigScope"/> carried as an
/// <c>enum</c> and must keep carrying for Claude's ladder.
/// </summary>
/// <remarks>
/// <para>
/// Every assertion here exists because the corresponding failure is <b>silent</b>: nothing else
/// notices if <c>ToString</c> stops saying "User" or the order of <see cref="ClaudeConfigScopes.All"/>
/// changes. A change here means Claude's own scope ladder moved, which is a behavioural change
/// and not a refactor.
/// </para>
/// <para>
/// These lived in <c>AgentForge.Core.Tests</c> until plans/00008 step 13c moved the statics they
/// pin to <see cref="ClaudeConfigScopes"/>. The tests of the type itself — default, equality,
/// ordering, nullability — stay there, on the neutral test product's ladder.
/// </para>
/// </remarks>
public class ConfigScopeTests
{
    /// <summary>
    /// The ordinals are the merge precedence: lower wins. <c>LayeredValue</c>,
    /// <c>SettingsWorkspace</c> and <c>PermissionResolver</c> all sort by
    /// <c>(int)scope</c>, and <c>ConfigScopeAdapter.ToLibraryPriority</c> inverts it with
    /// <c>3 - (int)scope</c>. Change a number here and settings silently resolve to the
    /// wrong file.
    /// </summary>
    [Fact]
    public void Ordinals_AreUnchangedFromTheEnum()
    {
        Assert.Equal(0, (int)ClaudeConfigScopes.Managed);
        Assert.Equal(1, (int)ClaudeConfigScopes.Local);
        Assert.Equal(2, (int)ClaudeConfigScopes.Project);
        Assert.Equal(3, (int)ClaudeConfigScopes.User);
    }

    /// <summary>
    /// <c>ToString</c> is consumed as data, not shown as prose: <c>ConfigScopeAdapter</c> builds
    /// its <c>Id</c> from <c>ToLowerInvariant()</c> and its <c>DisplayName</c> from
    /// <c>ToUpperInvariant()</c>, and three AXAML converters resolve brushes, tooltips and
    /// labels from it. A record struct's compiler-generated <c>ToString</c> would emit
    /// <c>ConfigScope { … }</c> and break all of them without a single compile error.
    /// </summary>
    [Fact]
    public void ToString_ReturnsTheFormerEnumMemberNames()
    {
        Assert.Equal("Managed", ClaudeConfigScopes.Managed.ToString());
        Assert.Equal("Local", ClaudeConfigScopes.Local.ToString());
        Assert.Equal("Project", ClaudeConfigScopes.Project.ToString());
        Assert.Equal("User", ClaudeConfigScopes.User.ToString());
    }

    /// <summary>
    /// <c>All</c> replaced <c>Enum.GetValues&lt;ConfigScope&gt;()</c>, which enumerated in
    /// declaration order. The scope legend and the property editor's per-scope rows render
    /// in that order, so it is visible behaviour rather than an implementation detail.
    /// </summary>
    [Fact]
    public void All_IsEveryScopeInPriorityOrder()
    {
        Assert.Equal(
            new[] { ClaudeConfigScopes.Managed, ClaudeConfigScopes.Local, ClaudeConfigScopes.Project, ClaudeConfigScopes.User },
            ClaudeConfigScopes.All.ToArray());
    }

    /// <summary>
    /// <c>IsReadOnly</c> is what product-neutral code asks instead of comparing against
    /// <see cref="ClaudeConfigScopes.Managed"/>. Claude has exactly one policy rung; the point of
    /// the property is that a second product need not have exactly one, so the assertion
    /// is written as "the read-only scopes are precisely these" rather than "Managed is
    /// read-only".
    /// </summary>
    [Fact]
    public void IsReadOnly_MarksPreciselyThePolicyScopes()
    {
        MessageAssert.SequenceEqual(
            new[] { ClaudeConfigScopes.Managed },
            ClaudeConfigScopes.All.Where(s => s.IsReadOnly).ToArray(),
            "Managed is Claude's only policy-controlled scope.");

        Assert.False(ClaudeConfigScopes.User.IsReadOnly);
        Assert.False(ClaudeConfigScopes.Project.IsReadOnly);
        Assert.False(ClaudeConfigScopes.Local.IsReadOnly);
    }

    /// <summary>
    /// <see cref="ConfigScope.Id"/> is the stable machine key the scope-chiclet brush and
    /// tooltip converters are keyed by, and <c>ConfigScopeAdapter.Id</c> now takes it directly
    /// instead of lower-casing <see cref="ConfigScope.ToString"/> itself. Pinned to the
    /// literal strings rather than derived from <see cref="ConfigScope.DisplayName"/>, so a
    /// change to the casing rule cannot pass by agreeing with itself.
    /// </summary>
    [Fact]
    public void Id_IsTheLowerCasedMemberName_WhichAxamlLookupsKeyOn()
    {
        Assert.Equal(
            new[] { "managed", "local", "project", "user" },
            ClaudeConfigScopes.All.Select(s => s.Id).ToArray());
    }

    /// <summary>
    /// Phase 4f added <see cref="ConfigScope.DisplayName"/> alongside
    /// <see cref="ConfigScope.ToString"/>. They must agree — <c>ToString</c> is documented as
    /// consumed-as-data, and two spellings of the same fact drifting apart is how the load
    /// order in step 1h came to be stated backwards in four places.
    /// </summary>
    [Fact]
    public void DisplayName_AgreesWithToString_AndIsNotUpperCased()
    {
        foreach (ConfigScope scope in ClaudeConfigScopes.All)
        {
            Assert.Equal(scope.ToString(), scope.DisplayName);
        }

        MessageAssert.Equal("User", ClaudeConfigScopes.User.DisplayName,
            "Not \"USER\". The chiclets render in caps, but that upper-casing belongs to "
            + "ConfigScopeAdapter — baking presentation into a Core model is what this separation "
            + "exists to avoid.");
    }
}
