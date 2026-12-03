namespace Bennewitz.Ninja.AgentForge.Core.Settings;

/// <summary>
/// The scope level at which a setting is defined.
/// Lower <see cref="Ordinal"/> = higher priority (the top rung overrides everything).
/// On Claude's ladder (<c>ClaudeConfigScopes</c>, in the product's own SDK) that order is:
///   Managed (0) &gt; Local (1) &gt; Project (2) &gt; User (3)
/// More-specific scopes win: a project-local personal override beats a shared
/// project default, which in turn beats the user-global baseline.
/// </summary>
/// <remarks>
/// <para>
/// <b>This was an <c>enum</c> until Phase 3, and gained its name / read-only shape in
/// Phase 4f.</b> The four values, their ordinals, their ordering and their
/// <see cref="ToString"/> text still behave exactly as the enum did. What changed is where the
/// *ladder* comes from: a <see cref="ScopeLadder"/> the product supplies, rather than two arrays
/// hardcoded here.
/// </para>
/// <para>
/// ⛔ <b>A default <see cref="ConfigScope"/> is not a scope.</b> It names no ladder, so
/// <see cref="Ladder"/>, <see cref="Id"/>, <see cref="DisplayName"/> and <see cref="IsReadOnly"/>
/// throw, while <see cref="ToString"/> returns <see cref="NoScopeText"/> because logging and
/// AXAML converters call it. Until plans/00008 step 13b a default meant Claude's
/// <c>Managed</c>, through a <see langword="null"/> ladder field standing for the default ladder
/// this assembly then held, and a dozen uninitialised
/// <c>private ConfigScope _lastScope;</c> fields relied on it. Phase 3 had measured why that
/// was dangerous: <b>2,791 of 2,792 tests still passed</b> while <c>default(ConfigScope)</c>
/// quietly changed meaning. Those fields now say what they start at, and a source guard
/// (<c>NoDefaultScopeOrCategoryTests</c>) bans default-producing expressions in <c>src/</c>.
/// </para>
/// <para>
/// Equality stays field-based (ordinal and ladder instance), so a default instance is still
/// safe as a dictionary key; it is simply equal to no real scope.
/// </para>
/// <para>
/// <b><see cref="Id"/> and <see cref="ToString"/> are load-bearing, not cosmetic.</b>
/// <c>ConfigScopeAdapter</c> takes its <c>Id</c> and <c>DisplayName</c> from them, and those flow
/// into AXAML brush and tooltip lookups keyed by name. They must keep returning exactly the
/// old enum member names for Claude's ladder.
/// </para>
/// <para>
/// ⓘ <b>Core names no scope.</b> The <c>Managed</c>/<c>Local</c>/<c>Project</c>/<c>User</c>
/// statics and the default ladder they came from moved to the product in plans/00008 step 13c;
/// a scope here always comes from a ladder a product supplies.
/// </para>
/// </remarks>
public readonly record struct ConfigScope
{
    /// <summary>
    /// The ordinal. Named to mirror the former enum's underlying value: lower wins.
    /// </summary>
    private readonly int _value;

    /// <summary>
    /// The ladder this scope belongs to; <see langword="null"/> only in a default instance.
    /// </summary>
    private readonly ScopeLadder? _ladder;

    internal ConfigScope(int value, ScopeLadder ladder)
    {
        _value = value;
        _ladder = ladder;
    }

    /// <summary>
    /// What <see cref="ToString"/> returns for a default instance: visible in a log line or a
    /// rendered chiclet, and equal to no rung name.
    /// </summary>
    public const string NoScopeText = "(no scope)";

    /// <summary>The ladder this scope came from.</summary>
    /// <exception cref="InvalidOperationException">This is a default instance, which names no ladder.</exception>
    public ScopeLadder Ladder => _ladder ?? throw new InvalidOperationException(
        "A default ConfigScope names no ladder. Take a scope from a ladder (ScopeLadder.ScopeAt, " +
        "a client's scopes) rather than leaving one at its default value.");

    /// <summary>
    /// The ordinal, exposed so ordering code need not cast. Lower wins, as before.
    /// </summary>
    public int Ordinal => _value;

    /// <summary>
    /// Stable lower-case machine key — <c>"managed"</c>, <c>"user"</c>. What AXAML brush and
    /// tooltip lookups are keyed by, so it is data rather than presentation.
    /// </summary>
    public string Id => Ladder.RungAt(_value).Name.ToLowerInvariant();

    /// <summary>
    /// Human-readable name — <c>"Managed"</c>, <c>"User"</c>. Identical to
    /// <see cref="ToString"/>; a separate member because callers reading a *name* should not
    /// have to rely on a <c>ToString</c> override staying meaningful.
    /// </summary>
    /// <remarks>
    /// Deliberately <i>not</i> upper-cased. The scope chiclets render in caps, but that is a
    /// presentation choice and it stays in the view adapter (<c>ConfigScopeAdapter</c>) rather than
    /// being baked into a Core model.
    /// </remarks>
    public string DisplayName => Ladder.RungAt(_value).Name;

    /// <summary>
    /// <see langword="true"/> when this scope is set by policy and cannot be edited —
    /// <c>Managed</c>, on Claude's ladder.
    /// </summary>
    /// <remarks>
    /// Exists so product-neutral code can express "locked by policy" without naming a
    /// specific scope. <c>LayeredValue.IsManagedLocked</c> and
    /// <c>AgentConfigClientCore.EditableScopes</c> both used to compare against
    /// <c>ConfigScope.Managed</c> directly, which silently assumed a ladder with exactly one
    /// read-only rung at the top. OpenCode has two.
    /// </remarks>
    public bool IsReadOnly => Ladder.RungAt(_value).IsReadOnly;

    /// <summary>
    /// Preserves <c>(int)scope</c> at the handful of sites that sort by scope
    /// (<c>LayeredValue</c>, <c>SettingsWorkspace</c>, <c>PermissionResolver</c>) and in
    /// <c>ConfigScopeAdapter.ToLibraryPriority</c>'s inversion. Explicit rather than implicit so a
    /// scope cannot silently participate in arithmetic.
    /// </summary>
    public static explicit operator int(ConfigScope scope)
    {
        return scope._value;
    }

    /// <summary>
    /// The former enum member name — <c>"Managed"</c>, <c>"Local"</c>, <c>"Project"</c>,
    /// <c>"User"</c> on Claude's ladder. See the class remarks: this is consumed as data,
    /// not just shown.
    /// </summary>
    /// <remarks>
    /// The one member a default instance answers: <see cref="NoScopeText"/>, not a throw, because
    /// logging and AXAML converters (some in hidden views) call it.
    /// </remarks>
    public override string ToString()
    {
        return _ladder is null ? NoScopeText : DisplayName;
    }
}
