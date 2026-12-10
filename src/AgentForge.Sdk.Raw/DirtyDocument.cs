using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core.Settings;
using Bennewitz.Ninja.AgentForge.Sdk.Diagnostics;

namespace Bennewitz.Ninja.AgentForge.Sdk.Raw;

/// <summary>
/// One document a save would write: where it goes, which scope it is, and its content before and
/// after the pending edits.
/// </summary>
/// <param name="FilePath">The document's absolute path on disk.</param>
/// <param name="Scope">The scope the document writes to.</param>
/// <param name="BaselineRoot">The content as last saved; a deep clone the caller owns.</param>
/// <param name="CurrentRoot">The content with the pending edits; a deep clone the caller owns.</param>
/// <remarks>
/// Taken from <c>RawClientExtensions.GetDirtyDocuments</c>. Both roots are copies made under the
/// client's lock, so the pair is consistent and later edits do not move it.
/// </remarks>
public sealed record DirtyDocument(
    string FilePath,
    ConfigScope Scope,
    JsonObject BaselineRoot,
    JsonObject CurrentRoot)
{
    /// <summary>
    /// The property-level changes from <see cref="BaselineRoot"/> to <see cref="CurrentRoot"/>,
    /// modified first, then added, then removed, each group by path.
    /// </summary>
    /// <returns>The same diff the SDK's own save dialog shows.</returns>
    public IReadOnlyList<PropertyDiff> ComputeDiff() => JsonDiff.Compute(BaselineRoot, CurrentRoot);
}
