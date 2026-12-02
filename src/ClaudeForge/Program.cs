using Bennewitz.Ninja.AgentForge.Core.Schema;
using System.Runtime.InteropServices;
using Avalonia;
using Bennewitz.Ninja.AgentForge.Core.Backup;
using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.ClaudeForge.Diagnostics;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.ClaudeForge.Services;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Bennewitz.Ninja.AppServices.AvaloniaUI;
using Bennewitz.Ninja.AppServices.AvaloniaUI.Localization;
using Bennewitz.Ninja.AppServices.EntryPoint;
using Bennewitz.Ninja.ScopedEditors.AvaloniaUI.Localization;
using Serilog;
using Tmds.DBus.Protocol;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge;

internal sealed class Program
{
    /// <summary>
    /// The entry point: <see cref="AppMain.RunDesktop"/> around <see cref="Run"/> (plans/00010 step E).
    /// </summary>
    /// <remarks>
    /// <para>
    /// ⭐ <b>What the entry point adds over the hand-written <c>Main</c> it replaced.</b> A failure that
    /// escapes <see cref="Run"/> now exits <b>1</b>, where <c>void Main</c> exited 0 whatever happened, so
    /// a script or installer can tell a crash from a quit. The failure is reported on stderr before any
    /// callback runs, so it survives a broken logger. The log is flushed exactly once on every exit,
    /// SIGTERM included. <c>--version</c>, as the only argument, prints the release version.
    /// </para>
    /// <para>
    /// ⚠ <b>The library's options are used as they are</b> (AppServices 2026.4.1130 writes the
    /// closing <c>[App.Exit]</c> line itself). <see cref="Run"/> also keeps the in-process <c>FatalErrorDialog</c> attempt on a bootstrap
    /// failure, which the library's options do not make.
    /// </para>
    /// <para>
    /// ⭐ <b>The app has no exception handler of its own</b> (AppServices 2026.4.1113). The package's
    /// handles a UI-thread failure and an unobserved task exception the same way: logged at Error and
    /// shown in the <c>FatalErrorDialog</c>, one dialog at a time, with repeats counted. What it calls
    /// benign comes from <see cref="IsBenignLinuxInfrastructureException"/>, passed as
    /// <c>IsBenignException</c> in <see cref="Run"/>, for both paths and for the stderr report; an
    /// unobserved exception that is nothing but cancellations is benign in the package itself.
    /// </para>
    /// </remarks>
    [STAThread]
    public static int Main(string[] args)
    {
        // ⚠ A WinExe starts detached from its console, so --version would print to nowhere on
        // Windows. Attach first, for that one argument only: attaching on every launch would tie a
        // GUI started from a terminal to that terminal.
        if (args is ["--version"])
        {
            TryAttachParentConsole();
        }

        // The library's options, unchanged. Since AppServices 2026.4.1130 its WriteLogLine opens the
        // log with [App.Start] and closes it with one [App.Exit] line, after the repeat counts and
        // before the flush, which is what this app's own FlushLog wrapper used to add as "Exiting
        // ClaudeForge". With [App.Shutdown], which MainWindow.OnClosed writes on a normal quit, a
        // post-mortem still tells a crash from a clean quit.
        return AppMain.RunDesktop(typeof(Program).Assembly, args, Run, AvaloniaDiagnostics.EntryPointOptions());
    }

    /// <summary>The app itself: everything <see cref="Main"/> did before step E, returning an exit code.</summary>
    private static int Run(string[] args)
    {
        // 1. Debug flags — parse the command-line FIRST so the --culture
        //    flag is available to LocalizationService.ApplyCulture() in
        //    Step 2.  Initialize() does NOT emit Serilog logs (the pipeline
        //    isn't configured yet); deferred warnings + the active-flags
        //    summary are flushed by LogActiveFlags() in Step 4 below.
        DebugFlags.Initialize(args);

        // Map the parsed flag onto the registry's enum. Process-wide because a launch builds
        // SEVERAL registries -- the window's and one per client -- and a flag reaching only the
        // first would leave the pages on one source while save-validation used another.
        // DebugFlags cannot do this itself: SchemaRegistry is upstream of this app, and the
        // dependency only runs in this direction.
        SchemaRegistry.ProcessSourceOverride = DebugFlags.SchemaSourceName switch
        {
            "bundled" => SchemaSourceOverride.Bundled,
            "fetched" => SchemaSourceOverride.Fetched,
            _ => null,
        };

        // 1b. A rejected --deep-link is the one parse failure the USER needs to see
        //     on their terminal, not just in the rolling log.  This binary is a
        //     WinExe, so stdout is detached at startup — without the console attach
        //     a typo'd path is completely silent and the app just opens somewhere
        //     unexpected, with no clue anywhere the user would look.  Printed here
        //     (rather than via the deferred-warning path) because it must land
        //     while the invoking shell is still waiting on us.
        if (DebugFlags.DeepLinkPathError is { } deepLinkError)
        {
            TryAttachParentConsole();
            Console.Error.WriteLine("[ClaudeForge] " + deepLinkError);
            Console.Error.WriteLine(
                "  Expected: --deep-link <page>[/<tab>[/<item>]]   e.g. agents-skills/skills/pdf");
            Console.Error.WriteLine("  Pages: " + string.Join(", ", MainWindowViewModel.KnownTopLevelNodeIds));
            Console.Error.WriteLine(
                "  Tip: open an item in the app and use \"Copy deep link\" rather than composing one by hand.");
            Console.Error.WriteLine("  Continuing with a normal launch.");
        }

        // 2. Culture — must run before any UI is constructed: Semi.Avalonia
        //    reads CultureInfo.CurrentUICulture to pick its locale bundle.
        //    DefaultThreadCurrent* propagates to future thread-pool threads
        //    automatically.  CultureOverride is the validated --culture value
        //    (null if no flag, or if the flag value failed validation —
        //    falls back to OS default in either case).
        LocalizationService.ApplyCulture(DebugFlags.CultureOverride);

        // 2b. Wire the library-side PropertyEditorWrapper's chrome strings
        //     (Reset button label / tooltip, lock-icon tooltip, etc.) to the
        //     App's localised resx.  The library wrapper is never rendered by
        //     ClaudeForge: every PropertyEditorWrapper instantiated in this app
        //     resolves to Controls/PropertyEditorWrapper.axaml, including the
        //     recursive ones inside it.  The wiring matters anyway, because
        //     ScopedEditors.AvaloniaUI ships as a package and its wrapper is the
        //     default surface an external consumer gets — and because the
        //     deferred LEAF-EDITORS-4.2 consolidation would make it render here.
        //     Must run before any wrapper XAML is parsed (the {x:Static} markup
        //     extension dereferences at parse time and caches the value).
        WrapperStrings.Resolver = key => key switch
        {
            nameof(WrapperStrings.TipResetToInherited) => Strings.TipResetToInherited,
            nameof(WrapperStrings.TipReadOnly) => Strings.TipManagedLocked,
            nameof(WrapperStrings.TipUndocumented) => Strings.TipUndocumented,
            nameof(WrapperStrings.TipShowSuggestions) => Strings.TipShowSuggestions,
            nameof(WrapperStrings.TipNewSetting) => Strings.TipNewSetting,
            nameof(WrapperStrings.LabelOverridden) => Strings.TextOverridden,
            nameof(WrapperStrings.LabelReset) => Strings.ButtonReset,
            // Unlike the seven above, these two DO render here: they name the
            // NumericUpDown spinner's up/down buttons, which the theme bundle in
            // Themes/AccessibilityNames.axaml styles for every host.
            nameof(WrapperStrings.LabelSpinnerIncrease) => Strings.AutoNameSpinnerIncrease,
            nameof(WrapperStrings.LabelSpinnerDecrease) => Strings.AutoNameSpinnerDecrease,
            // Same shape again: the navigation tree's expand/collapse chevrons are TreeViewItem
            // template parts, named for every host by that same theme file.
            nameof(WrapperStrings.LabelExpandCollapse) => Strings.AutoNameExpandCollapse,
            nameof(WrapperStrings.LabelBrowse) => Strings.ButtonBrowse,
            nameof(WrapperStrings.LabelAdd) => Strings.ButtonAdd,
            nameof(WrapperStrings.LabelRemove) => Strings.AutoNameRemoveEntry,
            var _ => key,
        };

        // 2c. The same for every word AppServices' dialogs show that no caller passes: the
        //     alerts', confirmations' and pickers' defaults, and the fatal-error and notice
        //     dialogs' labels, tooltips and message. Since AppServices 2026.4.1130 the package
        //     asks DialogStrings.Resolver for each, by the name of a DialogStrings property, and
        //     shows its English default for a key the resolver hands back. Assigned here, after
        //     the culture and before logging, because the native fatal dialog can read its title
        //     on whichever thread failed, as early as ConfigureLogging. Each arm reads a resx
        //     string, which answers at once on any thread, as the package requires.
        DialogStrings.Resolver = key => key switch
        {
            nameof(DialogStrings.LabelOk) => Strings.AppDialogLabelOk,
            nameof(DialogStrings.LabelCancel) => Strings.AppDialogLabelCancel,
            nameof(DialogStrings.LabelConfirm) => Strings.AppDialogLabelConfirm,
            nameof(DialogStrings.LabelSave) => Strings.AppDialogLabelSave,
            nameof(DialogStrings.LabelDontSave) => Strings.AppDialogLabelDontSave,
            nameof(DialogStrings.LabelClose) => Strings.AppDialogLabelClose,
            nameof(DialogStrings.LabelCopyToClipboard) => Strings.AppDialogLabelCopyToClipboard,
            nameof(DialogStrings.TitleSelectFolder) => Strings.AppDialogTitleSelectFolder,
            nameof(DialogStrings.TitleSelectFile) => Strings.AppDialogTitleSelectFile,
            nameof(DialogStrings.TitleSaveAs) => Strings.AppDialogTitleSaveAs,
            nameof(DialogStrings.TitleFatalError) => Strings.AppDialogTitleFatalError,
            nameof(DialogStrings.TitleFatalErrorNoApp) => Strings.AppDialogTitleFatalErrorNoApp,
            nameof(DialogStrings.TitleNativeFatalError) => Strings.AppDialogTitleNativeFatalError,
            nameof(DialogStrings.TextFatalError) => Strings.AppDialogTextFatalError,
            nameof(DialogStrings.TipOk) => Strings.AppDialogTipOk,
            nameof(DialogStrings.TipAccept) => Strings.AppDialogTipAccept,
            nameof(DialogStrings.TipConfirm) => Strings.AppDialogTipConfirm,
            nameof(DialogStrings.TipCancel) => Strings.AppDialogTipCancel,
            nameof(DialogStrings.TipSave) => Strings.AppDialogTipSave,
            nameof(DialogStrings.TipDontSave) => Strings.AppDialogTipDontSave,
            nameof(DialogStrings.TipKeepOpen) => Strings.AppDialogTipKeepOpen,
            nameof(DialogStrings.TipInput) => Strings.AppDialogTipInput,
            nameof(DialogStrings.TipSelectText) => Strings.AppDialogTipSelectText,
            nameof(DialogStrings.TipSelectCode) => Strings.AppDialogTipSelectCode,
            nameof(DialogStrings.TipCopyPath) => Strings.AppDialogTipCopyPath,
            nameof(DialogStrings.TipCopied) => Strings.AppDialogTipCopied,
            nameof(DialogStrings.TipOpenLink) => Strings.AppDialogTipOpenLink,
            nameof(DialogStrings.TipCloseWindow) => Strings.AppDialogTipCloseWindow,
            nameof(DialogStrings.NameErrorDetails) => Strings.AppDialogNameErrorDetails,
            nameof(DialogStrings.HelpErrorDetails) => Strings.AppDialogHelpErrorDetails,
            nameof(DialogStrings.HelpCopyErrorDetails) => Strings.AppDialogHelpCopyErrorDetails,
            nameof(DialogStrings.NameNoticeDetails) => Strings.AppDialogNameNoticeDetails,
            nameof(DialogStrings.HelpNoticeDetails) => Strings.AppDialogHelpNoticeDetails,
            nameof(DialogStrings.HelpCopyNotice) => Strings.AppDialogHelpCopyNotice,
            var _ => key,
        };
        // 3. (Was the AppDomain crash handler.) AppMain.RunDesktop owns a failure on another thread
        //    now: it reports it on stderr, then OnFatal logs it as fatal and shows the native-OS
        //    dialog, which is what this handler did. A second handler would report it twice.

        // 4. One-line logging pipeline: rolling file sink (8h buckets, 3d retention) +
        //    Trace + F12 live-log window + Avalonia logger bridge. All toggles left at
        //    their safe defaults; only AppName + LogsDirectory are mandatory.
        AvaloniaDiagnostics.ConfigureLogging(new AvaloniaDiagnosticsOptions
        {
            AppName = "ClaudeForge",
            LogsDirectory = PlatformPaths.AppLogsDirectory,
            // The F12 and Shift+F12 windows stayed in ClaudeForge when the library moved
            // (plans/00005). The package ships no viewer; these two hooks feed ours: the
            // live-log sink joins the pipeline, and every EnqueueEvent line reaches the
            // event window as well as the event file.
            ConfigureLogger = ClaudeForgeDiagnostics.ConfigureLogger,
            EventListener = ClaudeForgeDiagnostics.OnEventLine,
            // ⭐ The same stream, persisted. The tail window above is live-only, so "did the
            // watcher fire while I was editing?" was unanswerable once the window closed — and
            // impossible to hand to anyone else. This writes events-*.txt beside app-*.txt in the
            // same directory (next to the executable), same bucketing and retention.
            EnableEventLogFile = true,
            // NOTE: no hyphen. BucketedRollingFileSink rejects a prefix containing '-' because
            // the file name is {prefix}-{yyyyMMdd}-{HH}.txt and the hyphen is the field
            // separator it parses back when pruning. "config-events" throws, and it throws
            // from ConfigureLogging - before any logging exists - so the app dies silently.
            EventLogFileNamePrefix = "events",
            // One filter for the UI thread, unobserved task exceptions and their stderr report.
            // ⚠ Cancellations stay OUT of it: the package already calls an unobserved one benign,
            // and one that escapes on the UI thread is a bug that should still be shown.
            IsBenignException = IsBenignLinuxInfrastructureException,
        });

        // 5. Flush any deferred debug-flag warnings (e.g. invalid --culture
        //    value, unknown flag list) + the active-flags summary line.
        //    Couldn't log these inside DebugFlags.Initialize because that
        //    runs before ConfigureLogging.
        DebugFlags.LogActiveFlags();

        // 6. CLI tools that bypass the GUI bootstrap.  When the user passes
        // a maintenance flag like --cleanup-restore-sidecars, we run the
        // tool, print + log a summary, and return without ever calling
        // BuildAvaloniaApp().  Detected case-insensitively to match the
        // rest of the CLI surface (DebugFlags is also case-insensitive).
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--cleanup-restore-sidecars", StringComparison.OrdinalIgnoreCase))
            {
                RunRestoreSidecarCleanup();
                return 0;
            }
        }

        // 7. Boot.
        Log.Information("[Program.Start] app=ClaudeForge version={Version}",
            typeof(Program).Assembly.GetName().Version);
        // emit the resolved log directory once on startup
        // so users (especially on Linux) can find the rolling .txt files
        // without spelunking the deploy tree.  Stderr because stdout may
        // be closed in some launch contexts (e.g. detached desktop launch).
        Console.Error.WriteLine($"[ClaudeForge] log directory: {PlatformPaths.AppLogsDirectory}");
        Log.Information("[Program.Init] logDirectory=\"{LogDir}\"", PlatformPaths.AppLogsDirectory);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            // Try the Avalonia FatalErrorDialog first (works when the runtime is partially alive).
            // Then rethrow: the entry point reports it on stderr, OnFatal logs it as fatal and shows
            // the native-OS dialog (which covers an Avalonia too broken for this one), and the
            // process exits 1. ⚠ Not logged here, or the log would carry it twice.
            AvaloniaDiagnostics.ShowFatalErrorDialog(
                "ClaudeForge encountered a fatal error during startup.", ex);
            throw;
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="ex"/> is a known benign
    /// Linux infrastructure miss — the XDG portal or DBus session service is absent
    /// or not running on this desktop environment.  These are capability-detection
    /// failures (the app tried to use a portal that is not installed), not bugs.
    /// </summary>
    /// <remarks>
    /// Passed to the package as <c>IsBenignException</c>, which hands it each inner exception of an
    /// aggregate in turn, so it never sees an <see cref="AggregateException"/> itself.
    /// Detection strategy:
    /// <list type="bullet">
    ///   <item><see cref="DBusExceptionBase"/> — the base of every exception Tmds.DBus.Protocol
    ///         throws, which Avalonia's Linux backend uses for the portals and the session bus. A
    ///         type test, not a name: this was a comparison of <c>GetType().FullName</c> with
    ///         <c>"Tmds.DBus.Protocol.DBusException"</c>, a type that does not exist in the
    ///         0.95 line Avalonia 12 ships, so it never matched and only the message checks below
    ///         ever applied. The package is Avalonia.FreeDesktop's dependency, not a new one.</item>
    ///   <item>Message prefix <c>org.freedesktop.DBus.Error.*</c> — well-known DBus error
    ///         namespace (ServiceUnknown, NoReply, AccessDenied, …).</item>
    ///   <item>Message prefix <c>org.freedesktop.portal.*</c> — XDG portal error namespace
    ///         (e.g. org.freedesktop.portal.Error.NotAllowed on sandboxed desktops).</item>
    /// </list>
    /// The <see cref="OperatingSystem.IsLinux"/> guard on the message-prefix clauses is
    /// intentional: the type-name check is inherently Linux-specific, but the prefix
    /// checks are purely textual — the guard prevents a coincidentally named exception
    /// on Windows or macOS from being silently downgraded.
    /// </remarks>
    internal static bool IsBenignLinuxInfrastructureException(Exception ex)
    {
        if (ex is DBusExceptionBase)
        {
            return true;
        }

        // Message-prefix checks are textual → Linux-only guard.
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        return ex.Message.StartsWith("org.freedesktop.DBus.Error.", StringComparison.Ordinal) ||
               ex.Message.StartsWith("org.freedesktop.portal.", StringComparison.Ordinal);
    }

    // LogToTrace() deliberately not called: Avalonia log events reach Trace through the
    // Serilog pipeline (SerilogAvaloniaSink → WriteTo.Trace()), so adding LogToTrace()
    // here would double-emit them. The debugger Output window keeps working as before.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
                         .UsePlatformDetect()
                         .WithInterFont();
    }

    /// <summary>
    /// Dispatch for the <c>--cleanup-restore-sidecars</c> command-line
    /// flag.  Walks <c>~/.claude/</c>, deletes every <c>*.bak</c> file
    /// left behind by <see cref="Bennewitz.Ninja.AgentForge.Core.Backup.RestoreEngine"/>'s
    /// pre-restore sidecar pattern, and prints a human-readable summary
    /// to stderr (visible regardless of how the binary was launched) plus
    /// a Serilog entry for post-mortem grepping.
    /// <para>
    /// CLI-only by design: the operation is unconditionally destructive
    /// and best performed as an explicit maintenance step the user has
    /// consciously chosen.  GUI does not expose this — see the comment
    /// on <see cref="Bennewitz.Ninja.AgentForge.Core.Backup.RestoreSidecarCleanup"/>
    /// for the full rationale.
    /// </para>
    /// </summary>
    /// <summary>
    /// Attach to the parent process's console so <see cref="Console.Out"/>
    /// and <see cref="Console.Error"/> writes flow back to the terminal
    /// the binary was launched from.  Required because
    /// <c>&lt;OutputType&gt;WinExe&lt;/OutputType&gt;</c> in the csproj
    /// makes the linker mark the binary GUI-subsystem on Windows, which
    /// detaches it from the parent console at startup — any
    /// <c>Console.WriteLine</c> would otherwise vanish silently.
    /// <para>
    /// No-op on non-Windows: the WinExe subsystem flag has no effect
    /// outside Windows, and Linux / macOS launches keep stdout / stderr
    /// connected to the parent terminal by default.
    /// </para>
    /// <para>
    /// Best-effort: an unsuccessful attach (e.g. the binary was launched
    /// from an environment with no console — Explorer double-click,
    /// Task Scheduler) is silently ignored.  The cleanup result still
    /// lands in the Serilog rolling log either way.
    /// </para>
    /// </summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int dwProcessId);

    private const int ATTACH_PARENT_PROCESS = -1;

    private static void TryAttachParentConsole()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            AttachConsole(ATTACH_PARENT_PROCESS);
        }
        catch
        {
            // Best-effort: any failure (P/Invoke unavailable on a future
            // trimmed config, parent has no console, etc.) leaves
            // Console.Out / Console.Error unattached.  The Serilog log
            // line still records the run, so the user can verify via
            // the rolling log if they don't see terminal output.
        }
    }

    private static void RunRestoreSidecarCleanup()
    {
        // Reattach to the parent terminal so the user sees progress.
        // Without this the WinExe-detached console swallows everything.
        TryAttachParentConsole();

        // Named once, then both reported and walked. The cleanup used to resolve its own home
        // from a null default, so the directory in this message and the directory it deleted
        // from were two independent lookups that happened to agree.
        // ⓘ This CLI-bypass tool never starts Avalonia, so it never reaches App's composition
        // root and has to resolve the environment itself. That is correct rather than a
        // duplicate: it is its own one-shot composition root, and it still reads the process
        // exactly once.
        string claudeHome = ClaudePaths.ClaudeHome(ClaudeEnvironment.FromProcess());

        Console.Error.WriteLine($"[ClaudeForge] Cleaning up *.bak restore sidecars under {claudeHome}…");
        Log.Information("[Cleanup.Start] tool=--cleanup-restore-sidecars");

        RestoreSidecarCleanup.Result result = RestoreSidecarCleanup.Run(claudeHome, onProgress: count =>
        {
            // Heartbeat every 1000 deletions so the user knows the run is
            // making progress on a large directory (the user's reported
            // baseline was ~99 000 sidecars; without progress the binary
            // looks hung).
            Console.Error.WriteLine($"  ...{count:N0} deleted");
        });

        double mb = result.BytesReclaimed / (1024.0 * 1024.0);
        string summary =
            $"Scanned {result.FilesScanned:N0} *.bak file(s); " +
            $"deleted {result.FilesDeleted:N0} ({mb:N1} MB reclaimed); " +
            $"{result.Failures} failure(s).";

        Console.Error.WriteLine($"[ClaudeForge] {summary}");
        Log.Information(
            "[Cleanup.Result] scanned={Scanned} deleted={Deleted} reclaimedMb={ReclaimedMb:F1} failures={Failures}",
            result.FilesScanned, result.FilesDeleted, mb, result.Failures);

        if (result.Failures > 0)
        {
            Console.Error.WriteLine("[ClaudeForge] First failures (capped at 20):");
            foreach (string msg in result.FailureMessages)
            {
                Console.Error.WriteLine($"  {msg}");
                Log.Warning("[Cleanup.Fail] detail=\"{Msg}\"", msg);
            }
        }

        Log.CloseAndFlush();
    }
}