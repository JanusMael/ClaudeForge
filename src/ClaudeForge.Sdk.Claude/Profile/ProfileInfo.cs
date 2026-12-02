namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Profile;

/// <summary>
/// Metadata snapshot for a single named profile directory discovered under
/// <c>~/.claude/profiles/</c>. Immutable — rebuilt on each <see cref="ProfileEngine.DiscoverProfiles"/> call.
/// </summary>
/// <param name="Name">Profile name (= subdirectory name under ~/.claude/profiles/).</param>
/// <param name="HasSettings">True when ~/.claude/profiles/&lt;name&gt;/settings.json exists.</param>
/// <param name="HasClaudeMd">True when ~/.claude/profiles/&lt;name&gt;/CLAUDE.md exists.</param>
/// <param name="HasMcp">True when ~/.claude/profiles/&lt;name&gt;/mcp.json exists.</param>
/// <param name="IsCliActive">
/// True when this profile is the one written to <c>~/.claude/.claudectx-current</c>
/// — i.e. the profile whose files were last applied to the live Claude Code locations.
/// This is the profile the Claude Code CLI is currently using.
/// </param>
public sealed record ProfileInfo(
    string Name,
    bool HasSettings,
    bool HasClaudeMd,
    bool HasMcp,
    bool IsCliActive
);