using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core.Settings;
using Bennewitz.Ninja.AgentForge.Sdk.McpServers;
using SdkDirtyDocumentSnapshot = Bennewitz.Ninja.AgentForge.Sdk.Internal.DirtyDocumentSnapshot;

namespace Bennewitz.Ninja.AgentForge.Sdk.Raw;

/// <summary>
/// The raw-JSON reads of <see cref="AgentConfigClientCore"/>, for product-SDK authors and hosts.
/// </summary>
/// <remarks>
/// <para>
/// Each member delegates to an <c>internal</c> member of the same client, under the client's own
/// state lock, so the semantics are exactly the client's. Every <see cref="JsonNode"/> returned is
/// a deep clone the caller owns; writing to it changes nothing.
/// </para>
/// <para>
/// ⚠ <b>These are not part of <c>AgentForge.Sdk</c>'s typed surface, by design</b> (plans/00010
/// decision 6). Prefer the typed accessors where one exists. Typed replacements for these members
/// are planned (plans/00011 decision 16).
/// </para>
/// </remarks>
public static class RawClientExtensions
{
    extension(AgentConfigClientCore client)
    {
        /// <summary>
        /// The JSON value at <paramref name="path"/> as stored at exactly <paramref name="scope"/>,
        /// not merged across scopes, or <see langword="null"/> when the path is unset there.
        /// </summary>
        /// <param name="path">A dotted settings path, such as <c>permissions.allow</c>.</param>
        /// <param name="scope">The one scope to read.</param>
        /// <returns>A deep clone of the stored value, or <see langword="null"/>.</returns>
        /// <remarks>
        /// A typed accessor that adds to or removes from one scope's array reads that scope's
        /// current value with this, changes it, and writes the whole value back.
        /// </remarks>
        public JsonNode? GetScopeValue(string path, ConfigScope scope) =>
            client.GetScopeValue(path, scope);

        /// <summary>
        /// The effective value at <paramref name="path"/>, merged across every loaded scope, as raw
        /// JSON, or <see langword="null"/> when no scope sets it.
        /// </summary>
        /// <param name="path">A dotted settings path.</param>
        /// <returns>A deep clone of the merged value, or <see langword="null"/>.</returns>
        public JsonNode? GetEffectiveNode(string path) => client.GetEffectiveNode(path);

        /// <summary>
        /// The whole effective document, merged across every loaded scope. Empty when no workspace
        /// is loaded.
        /// </summary>
        /// <returns>A fresh deep clone the caller owns.</returns>
        public JsonObject ComputeEffectiveSnapshot() => client.ComputeEffectiveSnapshot();

        /// <summary>
        /// The per-scope view of one top-level key: its value at every loaded scope and which one
        /// wins. Empty when no workspace is loaded.
        /// </summary>
        /// <param name="key">A top-level settings key.</param>
        /// <returns>A snapshot taken under the client's lock.</returns>
        public LayeredValue GetLayeredValueSnapshot(string key) => client.GetLayeredValueSnapshot(key);

        /// <summary>
        /// Every document a save would write, each with its last-saved and current content. Empty
        /// when no workspace is loaded or nothing has changed.
        /// </summary>
        /// <returns>Snapshots taken under the client's lock; later edits do not affect them.</returns>
        public IReadOnlyList<DirtyDocument> GetDirtyDocuments()
        {
            IReadOnlyList<SdkDirtyDocumentSnapshot> snapshots = client.SnapshotDirtyDocuments();
            DirtyDocument[] documents = new DirtyDocument[snapshots.Count];
            for (int i = 0; i < snapshots.Count; i++)
            {
                SdkDirtyDocumentSnapshot s = snapshots[i];
                documents[i] = new DirtyDocument(s.FilePath, s.Scope, s.BaselineRoot, s.CurrentRoot);
            }

            return documents;
        }

        /// <summary>
        /// The live settings workspace, or <see langword="null"/> until the client is opened.
        /// </summary>
        /// <remarks>
        /// ⚠ <b>A migration artifact, not an API to build on.</b> It hands out the client's own
        /// mutable workspace so a host whose editors still read the workspace directly can keep
        /// doing so while they move to <see cref="AgentConfigClientCore.GetEffective{T}"/> and
        /// the typed accessors. Never keep it in a long-lived field: the client replaces its
        /// workspace on reload.
        /// </remarks>
        public SettingsWorkspace? WorkspaceForGui => client.WorkspaceForGui;
    }

    extension(McpServer server)
    {
        /// <summary>
        /// The fields of this server's stored entry that <see cref="McpServer"/> does not model,
        /// kept so a save writes them back unchanged; <see langword="null"/> when there are none.
        /// </summary>
        /// <remarks>
        /// A host that rebuilds an entry from its own editor state must carry these across, or a
        /// field written by a newer agent, or by hand, is lost on save.
        /// </remarks>
        public JsonObject? PreservedFields => server.PreservedFields;
    }
}
