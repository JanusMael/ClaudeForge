using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Platform;

/// <summary>
/// Claude Desktop's paths under the <c>--windows</c> / <c>--macos</c> / <c>--linux</c> emulation,
/// and their distance from the app's own log directory.
/// </summary>
/// <remarks>
/// ⓘ Moved from <c>AgentForge.Core.Tests</c>' <c>PlatformInfoTests</c> and
/// <c>AppLogsDirectoryTests</c> in plans/00008 step 11, with the paths they assert.
/// </remarks>
// PlatformInfo.Current is a PROCESS-WIDE static, so this class runs with the others that set it.
[Collection("DoNotParallelize")]
public sealed class ClaudePathsPlatformTests : IDisposable
{
    private readonly string _sandbox;

    public ClaudePathsPlatformTests()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sandbox);
        PlatformPaths.TestAppBaseDirOverride = _sandbox;
    }

    public void Dispose()
    {
        PlatformInfo.ResetForTesting();
        PlatformPaths.TestAppBaseDirOverride = null;
        if (Directory.Exists(_sandbox))
        {
            Directory.Delete(_sandbox, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void PlatformPaths_DesktopConfigPath_RespectsEmulatedMacOS()
    {
        PlatformInfo.OverrideForDebug(EmulatedPlatformInfo.ForId("macos"));

        // macOS layout: ~/Library/Application Support/Claude/claude_desktop_config.json.
        // The host's UserProfile resolution (Windows %USERPROFILE% in CI / Unix $HOME)
        // is intentionally NOT overridden — we are testing the BRANCH selection, which
        // is what the debug flag controls.
        string path = ClaudePaths.DesktopConfigPath;
        MessageAssert.Contains(Path.Combine("Library", "Application Support", "Claude", "claude_desktop_config.json"),
            path,
            $"Expected emulated-macOS path layout, got '{path}'.");
    }

    [Fact]
    public void PlatformPaths_DesktopLogsPath_RespectsEmulatedLinux()
    {
        // Linux: Claude Desktop has no persistent log dir → DesktopLogsPath returns null.
        PlatformInfo.OverrideForDebug(EmulatedPlatformInfo.ForId("linux"));
        Assert.Null(ClaudePaths.DesktopLogsPath);
    }

    [Fact]
    public void AppLogsDirectory_IsDistinctFromDesktopLogsPath()
    {
        // Safety rail: we must never alias Anthropic's Claude Desktop log directory.
        string app = PlatformPaths.AppLogsDirectory;
        string? desktop = ClaudePaths.DesktopLogsPath;

        if (desktop is not null)
        {
            MessageAssert.NotEqual(desktop, app,
                $"AppLogsDirectory must not equal DesktopLogsPath. Both were '{app}'.");
        }
    }
}
