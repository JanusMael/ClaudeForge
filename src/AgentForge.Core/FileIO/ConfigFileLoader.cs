using System.Text.Json;
using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Abstractions.Configuration;
using Bennewitz.Ninja.AgentForge.Core.Settings;
using Serilog;

namespace Bennewitz.Ninja.AgentForge.Core.FileIO;

/// <summary>
/// Loads and saves SettingsDocument instances from/to disk.
/// </summary>
public static class ConfigFileLoader
{
    /// <summary>
    /// The writer used when a caller does not supply one: comment- and
    /// formatting-preserving.
    /// </summary>
    /// <remarks>
    /// Stateless and thread-safe, so one shared instance is fine. A caller wanting the
    /// old whole-document re-serializer passes a <see cref="LegacySerializingWriter"/>
    /// explicitly — see <c>--writer legacy</c>.
    /// </remarks>
    public static IConfigWriter DefaultWriter { get; } = new JsoncEditWriter();

    /// <summary>
    /// Comments are skipped and trailing commas allowed on read.
    /// </summary>
    /// <remarks>
    /// <b>This is a bug fix, not a nicety.</b> The previous reader used the default
    /// options, which <i>throw</i> on a comment. That exception was caught below and
    /// turned into an empty root — so a single comment (or one stray character) made the
    /// file look like empty settings, and the next save wrote that emptiness over it.
    /// Skipping comments here means such a file loads correctly; preserving them on the
    /// way back out is the writer's job.
    /// </remarks>
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Reads a config file without locking out anyone who writes it: the agent itself, the user's
    /// editor, or a sync tool.
    /// </summary>
    /// <remarks>
    /// ⛔ <c>File.ReadAllTextAsync</c> opens with <c>FileShare.Read</c>, so for the whole read a
    /// concurrent writer fails with "being used by another process" — the agent's own save of its
    /// settings included. Measured on Windows, one writer and one reader looping on one file for
    /// 5 s: 28,987 writer failures with that read, 0 with this one. A read that catches a write
    /// half-way parses as a load failure, which <see cref="SettingsDocument.LoadFailure"/> already
    /// reports and every reload path handles, so sharing costs nothing a torn file did not already
    /// cost. Same sharing as <c>EditableMemoryService</c>, <c>UserMemoryService</c> and
    /// <c>ZipArchiveWriter</c>.
    /// </remarks>
    internal static async Task<string> ReadSharedAsync(string path, CancellationToken ct)
    {
        FileStreamOptions options = new()
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
        };
        await using FileStream stream = new(path, options);
        // UTF-8 with BOM detection, as File.ReadAllTextAsync decodes.
        using StreamReader reader = new(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Load a SettingsDocument from a DiscoveredFile.
    /// Returns a document with an empty root if the file does not exist.
    /// </summary>
    public static async Task<SettingsDocument> LoadAsync(DiscoveredFile file, CancellationToken ct)
    {
        JsonObject root;
        string? originalText = null;
        string? loadFailure = null;

        if (!file.Exists)
        {
            root = new JsonObject();
        }
        else
        {
            try
            {
                originalText = await ReadSharedAsync(file.FilePath, ct).ConfigureAwait(false);
                JsonNode? node = JsonNode.Parse(originalText, documentOptions: ReadOptions);
                root = node as JsonObject ?? new JsonObject();
                // Strip the tool-written metadata stamp so it is invisible to the editor
                // and gets replaced fresh each save with an up-to-date timestamp.
                root.Remove(LegacySerializingWriter.MetadataKey);
            }
            catch (UnauthorizedAccessException)
            {
                // File exists but the current user lacks read permission — treat as empty
                // rather than crashing; the UI will show the file as missing settings.
                root = new JsonObject();
                originalText = null;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Still resilient to a genuinely corrupt file, and no longer silent — but the
                // log line alone was not enough. A caller reloading the whole app cannot tell
                // this empty root from a genuinely empty file, so it used to swap the
                // placeholder into memory and the next save overwrote the user's real
                // settings. SetLoadFailure below is what makes the difference observable
                // without making this method throw (see SettingsDocument.LoadFailure).
                Log.Warning(ex, "[Config.Parse] path=\"{Path}\" outcome=Unparseable action=LoadAsEmpty "
                                + "detail=\"a subsequent save will overwrite the file's current contents\"",
                            file.FilePath);
                root = new JsonObject();
                originalText = null;
                loadFailure = ex.Message;
            }
        }

        SettingsDocument document = new(file.Scope, file.FilePath, root, file.IsReadOnly);
        document.SetOriginalText(originalText);
        if (loadFailure is not null)
        {
            document.SetLoadFailure(loadFailure);
        }

        return document;
    }

    /// <summary>
    /// Save a dirty SettingsDocument back to disk.
    /// Creates parent directories if they don't exist.
    /// </summary>
    /// <param name="document">Document to persist.</param>
    /// <param name="headerComment">
    /// Optional string written as a <c>"//"</c> top-level key so it appears
    /// visually as a comment when the file is opened in a text editor.
    /// The key is valid JSON (both schemas allow unknown root properties) and
    /// is stripped on the next <see cref="LoadAsync"/> call so it stays
    /// invisible inside this tool.  Pass <c>null</c> to omit the stamp.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="writer">
    /// Writer to render with. Defaults to <see cref="DefaultWriter"/> (comment-preserving);
    /// pass a <see cref="LegacySerializingWriter"/> to restore the pre-Phase-2 behaviour.
    /// </param>
    public static async Task SaveAsync(SettingsDocument document, string? headerComment,
                                       CancellationToken ct, IConfigWriter? writer = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.IsReadOnly)
        {
            throw new InvalidOperationException($"Cannot save read-only document: {document.FilePath}");
        }

        string? dir = Path.GetDirectoryName(document.FilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // DeepClone so a snapshot is rendered rather than the live object: a mutation on
        // another thread between here and the write could otherwise emit malformed JSON.
        JsonObject snapshot = document.Root.DeepClone() as JsonObject ?? new JsonObject();

        // The stamp is written only when something else changed, so a save with no pending
        // edits reproduces the file byte for byte. Writing it unconditionally — as this
        // did before — embeds DateTime.Now to the second and therefore guarantees a
        // one-line diff on every save, which makes "no edits, identical bytes" impossible
        // to state honestly. Maintainer decision, recorded in docs/JSONC-WRITER.md.
        string? effectiveHeader = document.HasActualChanges() ? headerComment : null;

        string json = (writer ?? DefaultWriter)
            .Render(document.OriginalText, document.BaselineRoot, snapshot, effectiveHeader);

        if (string.Equals(json, document.OriginalText, StringComparison.Ordinal))
        {
            // Byte-identical: skip the write entirely rather than rewriting the same
            // content. Keeps the file's mtime stable, which matters because a file-watcher
            // reload triggered by our own no-op write would be pure churn.
            document.MarkClean();
            return;
        }

        // Atomic write: write to a temp file first, then rename into place so a
        // crash or cancellation mid-write never leaves a corrupt or truncated file.
        string tmp = $"{document.FilePath}.tmp-{Guid.NewGuid():N}";
        try
        {
            await File.WriteAllTextAsync(tmp, json, ct).ConfigureAwait(false);
            await MoveIntoPlaceAsync(tmp, document.FilePath, ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Catch *everything* (including OperationCanceledException) so the temp
            // file is removed before propagating the original failure. We re-throw
            // immediately afterwards, satisfying the project rule "log or re-throw".
            try
            {
                if (File.Exists(tmp))
                {
                    File.Delete(tmp);
                }
            }
            catch (Exception cleanupEx) when (cleanupEx is IOException or UnauthorizedAccessException)
            {
                _ = cleanupEx;
            }

            throw;
        }

        // The text just written becomes the baseline the next save preserves against.
        // Forgetting this would make every save after the first fall back to
        // re-serializing, since the writer would be diffing against stale text.
        document.SetOriginalText(json);
        document.MarkClean();
    }

    /// <summary>
    /// How long to wait before each retry of the final move when another handle briefly holds
    /// the target open. About three-quarters of a second in total.
    /// </summary>
    internal static readonly TimeSpan[] MoveRetryDelays =
    [
        TimeSpan.FromMilliseconds(25),
        TimeSpan.FromMilliseconds(50),
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(400),
    ];

    /// <summary>
    /// Renames the finished temp file over <paramref name="target"/>, retrying while another
    /// process briefly holds the target open.
    /// </summary>
    /// <remarks>
    /// ⛔ <b>On Windows a replacing rename fails while ANY handle on the target lacks
    /// <c>FILE_SHARE_DELETE</c></b>: an antivirus scan, the search indexer, an editor, or a
    /// reader in this process. .NET reports it as <see cref="UnauthorizedAccessException"/>
    /// ("Access to the path is denied") or as an <see cref="IOException"/> sharing violation.
    /// These handles live for milliseconds. Without the retry, the user's save failed and
    /// their edit never reached disk (measured 2026-11-16: <c>SavePreservationTests</c> read the
    /// old value back 3 times in about 76 local runs, with this stack in the app log). The last
    /// failure is rethrown unchanged, so a lock that outlasts the budget surfaces exactly as
    /// before.
    /// </remarks>
    private static async Task MoveIntoPlaceAsync(string tmp, string target, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(tmp, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < MoveRetryDelays.Length && IsTransientReplaceFailure(ex, target))
            {
                Log.Warning("[Save.Retry] target=\"{Target}\" error=\"{Error}\" attempt={Attempt} max={Max} delayMs={DelayMs}",
                    target, ex.Message, attempt + 1, MoveRetryDelays.Length,
                    MoveRetryDelays[attempt].TotalMilliseconds);
                await Task.Delay(MoveRetryDelays[attempt], ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Whether a failed replace of <paramref name="target"/> can clear on its own: a sharing or
    /// lock violation, or "access denied" on a target that is an ordinary, writable FILE.
    /// </summary>
    /// <remarks>
    /// "Access denied" is also what a directory at the target path or a read-only file
    /// produces. Neither clears by waiting, so both are excluded and fail at once, as before.
    /// A genuine ACL denial on a writable file cannot be told apart from a transient lock. It
    /// costs one retry budget, then surfaces unchanged.
    /// </remarks>
    internal static bool IsTransientReplaceFailure(Exception ex, string target)
    {
        const int ErrorSharingViolation = 32;
        const int ErrorLockViolation = 33;

        switch (ex)
        {
            case UnauthorizedAccessException:
                return File.Exists(target)
                       && (File.GetAttributes(target) & FileAttributes.ReadOnly) == 0;
            case IOException io:
                int win32 = io.HResult & 0xFFFF;
                return win32 is ErrorSharingViolation or ErrorLockViolation;
            default:
                return false;
        }
    }

    /// <summary>
    /// Load all files in the given workspace definition, returning a populated workspace.
    /// </summary>
    public static async Task<SettingsWorkspace> LoadWorkspaceAsync(
        IReadOnlyList<DiscoveredFile> files,
        IMergePolicy mergePolicy,
        CancellationToken ct)
    {
        List<SettingsDocument> documents = new(files.Count);
        foreach (DiscoveredFile file in files)
        {
            SettingsDocument doc = await LoadAsync(file, ct);
            documents.Add(doc);
        }

        return new SettingsWorkspace(documents, mergePolicy);
    }

    /// <summary>
    /// Save all dirty documents in a workspace.
    /// </summary>
    /// <param name="workspace">Workspace whose dirty documents should be persisted.</param>
    /// <param name="headerComment">Forwarded to each <see cref="SaveAsync"/> call.  See that
    /// method for details.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="writer">Forwarded to each <see cref="SaveAsync"/> call.</param>
    public static async Task SaveDirtyAsync(SettingsWorkspace workspace, string? headerComment,
                                            CancellationToken ct, IConfigWriter? writer = null)
    {
        foreach (SettingsDocument doc in workspace.DirtyDocuments())
        {
            await SaveAsync(doc, headerComment, ct, writer);
        }
    }
}