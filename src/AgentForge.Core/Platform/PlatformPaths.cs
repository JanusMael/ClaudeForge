namespace Bennewitz.Ninja.AgentForge.Core.Platform;

/// <summary>
/// The product-neutral paths: the user profile, the application's own log directory, and the
/// platform id written into backup manifests.
/// </summary>
/// <remarks>
/// ⓘ <b>Claude's paths left in plans/00008 steps 10 and 11.</b> Install detection, the config
/// home, the settings, MCP, managed-policy, profile and Desktop paths are <c>ClaudePaths</c>, in
/// <c>ClaudeForge.Sdk.Claude</c>. What stays here names no product.
/// </remarks>
public static class PlatformPaths
{
    // Test-only overrides are backed by AsyncLocal, NOT a plain static, so they
    // isolate per logical async flow. AgentForge.Sdk.Tests runs method-level
    // PARALLEL ([assembly: Parallelize]), and 12+ of its fixtures set this override;
    // AsyncLocal keeps each concurrently-running test's sandbox from leaking into
    // another (a plain static races there — ~48 failures/run). In production the
    // value is never set, so the AsyncLocal default (null) is returned and the real
    // OS path is used.
    private static readonly AsyncLocal<string?> s_testUserProfileOverride = new();
    private static readonly AsyncLocal<string?> s_testAppBaseDirOverride = new();

    /// <summary>
    /// Test-only override for the user-profile root. When non-null, every path derived
    /// from the user profile, including every product's paths that resolve through
    /// <see cref="UserProfile"/>, resolves against this instead of the OS user profile — lets
    /// tests point the engine at a sandboxed scratch dir without touching real user data. Left
    /// <c>null</c> in production. Backed by <see cref="AsyncLocal{T}"/> so concurrent
    /// (parallelized) tests stay isolated.
    /// </summary>
    public static string? TestUserProfileOverride
    {
        get => s_testUserProfileOverride.Value;
        set => s_testUserProfileOverride.Value = value;
    }

    /// <summary>
    /// User-profile root directory (<c>%USERPROFILE%</c> on Windows,
    /// <c>$HOME</c> on macOS / Linux). Honors <see cref="TestUserProfileOverride"/>
    /// when set. Public so callers that need to format display-friendly
    /// <c>~/...</c> paths (e.g. the SaveChangesDialog destination-path
    /// resolver) can detect when an absolute path falls under the home
    /// directory without reaching for raw <see cref="Environment"/> calls
    /// that would bypass the test override.
    /// </summary>
    public static string UserProfile =>
        TestUserProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>
    /// Test-only override for the application base directory used by
    /// <see cref="AppLogsDirectory"/>. When non-null, <c>AppLogsDirectory</c>
    /// resolves to <c>&lt;TestAppBaseDirOverride&gt;/logs</c> instead of the
    /// directory that contains the running executable. Left <c>null</c> in production.
    /// Backed by <see cref="AsyncLocal{T}"/> (see <see cref="TestUserProfileOverride"/>)
    /// so concurrent (parallelized) tests stay isolated.
    /// </summary>
    internal static string? TestAppBaseDirOverride
    {
        get => s_testAppBaseDirOverride.Value;
        set => s_testAppBaseDirOverride.Value = value;
    }

    /// <summary>
    /// Directory for the application's own rolling log files (written by the Serilog
    /// pipeline in <c>Program.Main</c>). Always resolves to a <c>logs/</c> subdirectory
    /// next to the running executable so log files are immediately visible beside the
    /// application without hunting through OS-specific user-data directories.
    /// Distinct from any product's own log directory, such as Claude Desktop's
    /// <c>ClaudePaths.DesktopLogsPath</c>. Directory creation is the caller's responsibility.
    /// </summary>
    public static string AppLogsDirectory
    {
        get
        {
            string baseDir = TestAppBaseDirOverride
                             ?? Path.GetDirectoryName(Environment.ProcessPath)
                             ?? AppContext.BaseDirectory;
            return Path.Combine(baseDir, "logs");
        }
    }

    /// <summary>
    /// Short platform identifier written into backup manifests:
    /// <c>"windows"</c>, <c>"macos"</c>, or <c>"linux"</c>. Delegates to
    /// <see cref="PlatformInfo.Current"/> so the <c>--windows</c> /
    /// <c>--macos</c> / <c>--linux</c> debug flags can produce manifests
    /// tagged with the emulated platform for testing.
    /// </summary>
    public static string PlatformId => PlatformInfo.Current.PlatformId;
}
