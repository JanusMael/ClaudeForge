using Bennewitz.Ninja.AgentForge.Core.Settings;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude;

/// <summary>
/// Claude's scope ladder, <c>Managed &gt; Local &gt; Project &gt; User</c>, and its four scopes.
/// </summary>
/// <remarks>
/// <para>
/// These were <c>ScopeLadder.Default</c> and the <c>ConfigScope</c> statics in
/// <c>AgentForge.Core</c> until plans/00008 step 13c. A product-neutral assembly cannot name
/// Claude's rungs, so the ladder now lives with the product that owns it, and a second product
/// supplies its own ladder rather than inheriting this one.
/// </para>
/// <para>
/// ⛔ <b>There is ONE ladder instance, and every scope here comes from it.</b> Scope equality is
/// by ladder instance and ordinal, so a second <c>new ScopeLadder("claude", …)</c> with the same
/// four rungs would hand out scopes unequal to these. <c>ClaudeConfigClientBase</c> returns
/// <see cref="Ladder"/> for that reason.
/// </para>
/// <para>
/// ⚠ <b>The rung names are data.</b> <see cref="ConfigScope.Id"/> and
/// <see cref="ConfigScope.ToString"/> derive from them and key the app's AXAML brush and tooltip
/// lookups, so they stay exactly the former enum member names.
/// </para>
/// </remarks>
public static class ClaudeConfigScopes
{
    /// <summary>
    /// Claude's ladder: <c>Managed &gt; Local &gt; Project &gt; User</c>, one read-only rung.
    /// </summary>
    public static ScopeLadder Ladder { get; } = new(
        "claude",
        new ScopeRung("Managed", IsReadOnly: true),
        new ScopeRung("Local", IsReadOnly: false),
        new ScopeRung("Project", IsReadOnly: false),
        new ScopeRung("User", IsReadOnly: false));

    /// <summary>Enterprise/MDM policy. Read-only; cannot be overridden by any other scope.</summary>
    public static ConfigScope Managed => Ladder.ScopeAt(0);

    /// <summary>
    /// Local per-project settings (.claude/settings.local.json).
    /// Gitignored and personal — highest priority among user-editable scopes.
    /// Overrides both Project and User settings for this working tree.
    /// </summary>
    public static ConfigScope Local => Ladder.ScopeAt(1);

    /// <summary>
    /// Project settings (.claude/settings.json).
    /// Committed to git and shared with the team.
    /// Overrides User settings; overridden by Local.
    /// </summary>
    public static ConfigScope Project => Ladder.ScopeAt(2);

    /// <summary>
    /// User-global settings (~/.claude/settings.json).
    /// Applies to all projects; lowest-priority user-editable scope.
    /// Overridden by Project and Local when a project is open.
    /// </summary>
    public static ConfigScope User => Ladder.ScopeAt(3);

    /// <summary>
    /// Every scope on Claude's ladder, in priority order (highest-priority first), matching the
    /// order the former enum's members were declared in.
    /// </summary>
    /// <remarks>
    /// Replaces <c>Enum.GetValues&lt;ConfigScope&gt;()</c>, which returned members in declaration
    /// order. Call sites that enumerated scopes depend on that order — the scope-chiclet legend and
    /// the property editor's per-scope rows both render in it.
    /// </remarks>
    public static IReadOnlyList<ConfigScope> All => Ladder.All;
}
