namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.FileIO;

/// <summary>
/// The labels <see cref="ConfigFileDiscoverer"/> stamps on each Claude file it discovers, as
/// <see cref="Bennewitz.Ninja.AgentForge.Core.FileIO.DiscoveredFile.FileType"/>.
/// </summary>
/// <remarks>
/// <para>
/// ⚠ <b>This is a descriptive label, not a behavioural switch.</b> Nothing in <c>src/</c>
/// branches on <c>DiscoveredFile.FileType</c> — it is assigned by discovery, carried on the
/// record, and read only by a log line and by tests asserting what discovery labelled. Worth
/// knowing before treating a member here as load-bearing, and worth re-checking before making one
/// so.
/// </para>
/// <para>
/// ⓘ <b>An enum in <c>AgentForge.Core</c> until plans/00008 step 11.</b> It moved here with
/// <see cref="ConfigFileDiscoverer"/>, its only real user, and became strings because the neutral
/// <c>DiscoveredFile</c> that carries the label cannot name a Claude type. Each value is the old
/// member's name, so a log line reads as it did.
/// </para>
/// </remarks>
public static class ConfigFileType
{
    /// <summary>Claude Code settings.json — supports the full 4-scope hierarchy.</summary>
    public const string ClaudeCodeSettings = nameof(ClaudeCodeSettings);

    /// <summary>Claude Code mcp.json — user-level MCP server overrides.</summary>
    public const string McpJson = nameof(McpJson);

    /// <summary>Claude Desktop claude_desktop_config.json — preferences + MCP servers.</summary>
    public const string ClaudeDesktopConfig = nameof(ClaudeDesktopConfig);

    /// <summary>A named profile's settings.json under ~/.claude/profiles/{name}/.</summary>
    public const string ProfileSettings = nameof(ProfileSettings);

    /// <summary>A named profile's mcp.json under ~/.claude/profiles/{name}/.</summary>
    public const string ProfileMcp = nameof(ProfileMcp);
}
