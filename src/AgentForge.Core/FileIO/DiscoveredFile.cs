using Bennewitz.Ninja.AgentForge.Core.Settings;

namespace Bennewitz.Ninja.AgentForge.Core.FileIO;

/// <summary>
/// Describes a config file discovered on disk (whether or not it currently exists).
/// </summary>
/// <param name="Scope">The scope the file's values apply at.</param>
/// <param name="FileType">
/// The product's own label for the kind of file, for logs and diagnostics. A product names its
/// labels; nothing neutral branches on one.
/// </param>
/// <param name="FilePath">The file's absolute path.</param>
/// <param name="Exists">Whether the file existed when it was discovered.</param>
/// <param name="IsReadOnly">Whether the editor may write the file.</param>
/// <param name="ProfileName">The named profile the file belongs to, if any.</param>
public sealed record DiscoveredFile(
    ConfigScope Scope,
    string FileType,
    string FilePath,
    bool Exists,
    bool IsReadOnly,
    string? ProfileName = null);
