using Bennewitz.Ninja.AgentForge.Sdk.Memory;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude;

/// <summary>
/// Claude Code's footprint catalog and its seven Tier-2 categories.
/// </summary>
/// <remarks>
/// <para>
/// These were <c>FootprintCatalog.Default</c> and the <c>FootprintCategory</c> statics in
/// <c>AgentForge.Sdk</c> until plans/00008 step 13c. The catalog is Claude's data, so it lives
/// with Claude; a second product supplies its own catalog through its artifact layout.
/// </para>
/// <para>
/// ⛔ <b>The ids and the order are a compatibility surface, not a style choice.</b> The ids key
/// the app's localised labels and tooltips; the order is what the footprint table renders in.
/// <c>FootprintCatalogTests</c> pins both against the former enum's member names.
/// </para>
/// <para>
/// ⛔ <b>There is ONE catalog instance, and every category here comes from it.</b> Category
/// equality is by catalog instance and ordinal, so a rebuilt copy of these seven would hand out
/// categories unequal to these.
/// </para>
/// </remarks>
public static class ClaudeFootprint
{
    /// <summary>
    /// Claude Code's seven Tier-2 categories, in the order the former enum declared them.
    /// </summary>
    public static FootprintCatalog Catalog { get; } = new(
    [
        new FootprintCategoryDefinition(
            Id: "session-transcripts",
            Sources: [FootprintSource.Directory(FootprintRoots.Home, "projects", "*.jsonl")],
            Anchor: FootprintSource.Directory(FootprintRoots.Home, "projects"),
            // ~/.claude/projects is the one subdirectory Standard mode skips; Full includes it.
            IsInStandardBackup: false),

        new FootprintCategoryDefinition(
            Id: "session-metadata",
            Sources:
            [
                FootprintSource.Directory(FootprintRoots.Home, "sessions"),
                FootprintSource.Directory(FootprintRoots.Home, "session-data"),
                FootprintSource.Directory(FootprintRoots.Home, "session-env"),
            ],
            // The parent, so a reveal shows all three siblings at once.
            Anchor: FootprintSource.Directory(FootprintRoots.Home, string.Empty),
            IsInStandardBackup: true),

        new FootprintCategoryDefinition(
            Id: "prompt-history",
            Sources: [FootprintSource.File(FootprintRoots.Home, "history.jsonl")],
            Anchor: FootprintSource.File(FootprintRoots.Home, "history.jsonl"),
            IsInStandardBackup: true),

        new FootprintCategoryDefinition(
            Id: "bash-command-log",
            Sources: [FootprintSource.File(FootprintRoots.Home, "bash-commands.log")],
            Anchor: FootprintSource.File(FootprintRoots.Home, "bash-commands.log"),
            IsInStandardBackup: true),

        new FootprintCategoryDefinition(
            Id: "cost-tracker-log",
            Sources: [FootprintSource.File(FootprintRoots.Home, "cost-tracker.log")],
            Anchor: FootprintSource.File(FootprintRoots.Home, "cost-tracker.log"),
            IsInStandardBackup: true),

        new FootprintCategoryDefinition(
            Id: "todos",
            Sources: [FootprintSource.Directory(FootprintRoots.Home, "todos")],
            Anchor: FootprintSource.Directory(FootprintRoots.Home, "todos"),
            IsInStandardBackup: true),

        new FootprintCategoryDefinition(
            Id: "file-edit-history",
            Sources: [FootprintSource.Directory(FootprintRoots.Home, "file-history")],
            Anchor: FootprintSource.Directory(FootprintRoots.Home, "file-history"),
            IsInStandardBackup: true),
    ]);

    /// <summary><c>~/.claude/projects/&lt;mangled&gt;/*.jsonl</c> — every session transcript.</summary>
    public static FootprintCategory SessionTranscripts => Catalog.CategoryAt(0);

    /// <summary><c>~/.claude/sessions/</c>, <c>session-data/</c>, <c>session-env/</c> — session metadata.</summary>
    public static FootprintCategory SessionMetadata => Catalog.CategoryAt(1);

    /// <summary><c>~/.claude/history.jsonl</c> — interactive prompt history.</summary>
    public static FootprintCategory PromptHistory => Catalog.CategoryAt(2);

    /// <summary><c>~/.claude/bash-commands.log</c> — log of bash invocations.</summary>
    public static FootprintCategory BashCommandLog => Catalog.CategoryAt(3);

    /// <summary><c>~/.claude/cost-tracker.log</c> — token-cost telemetry.</summary>
    public static FootprintCategory CostTrackerLog => Catalog.CategoryAt(4);

    /// <summary><c>~/.claude/todos/</c> — todo-list snapshots.</summary>
    public static FootprintCategory Todos => Catalog.CategoryAt(5);

    /// <summary><c>~/.claude/file-history/</c> — file-edit before/after snapshots.</summary>
    public static FootprintCategory FileEditHistory => Catalog.CategoryAt(6);

    /// <summary>
    /// Every category on Claude's catalog, in declaration order — the replacement for
    /// <c>Enum.GetValues&lt;FootprintCategory&gt;()</c>.
    /// </summary>
    public static IReadOnlyList<FootprintCategory> All => Catalog.All;
}
