using System.Globalization;
using Bennewitz.Ninja.AgentForge.Core.Platform;
using Bennewitz.Ninja.ClaudeForge.ViewModels;
using Serilog;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Navigation;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Platform;

namespace Bennewitz.Ninja.ClaudeForge.Services;

/// <summary>
/// Command-line debug flags that force specific UI states for manual testing.
/// <para>
/// Parsed once at startup from <c>Program.Main</c> args via
/// <see cref="Initialize"/>; read at runtime by view-models that gate
/// conditional UI on environment detection (e.g. install-banner visibility,
/// no-editor-selected welcome view). Each flag is a simple <c>bool</c>
/// property so call sites can OR the flag with their existing condition:
/// </para>
/// <code>
/// ShowInstallBanner = DebugFlags.ShowInstallBanner
///                  || (!ClaudePaths.IsClaudeCodeInstalled
///                      &amp;&amp; !ClaudePaths.IsDesktopInstalled);
/// </code>
/// <para>
/// <strong>Why static:</strong> Avalonia construction order makes injecting
/// a flags object into every consuming view-model awkward; the flags are
/// process-global and never change after Initialize, so a static class with
/// private setters is the lightest fit. Tests can call <c>Reset()</c> in
/// TestCleanup to restore default values between runs.
/// </para>
/// <para>
/// <strong>Adding a new flag:</strong>
/// </para>
/// <list type="number">
///   <item>Add a <c>public static bool</c> property with private setter.</item>
///   <item>Add a <c>case "--myFlag":</c> branch to <see cref="Initialize"/>.</item>
///   <item>Add the flag name to <see cref="ListActive"/> for log visibility.</item>
///   <item>Read it at the relevant call site, ORed with the production condition.</item>
/// </list>
/// </summary>
public static class DebugFlags
{
    /// <summary>
    /// Force the install-guidance banner to appear at the top of MainWindow,
    /// even when Claude Code or Claude Desktop is detected on this machine.
    /// </summary>
    public static bool ShowInstallBanner { get; private set; }

    /// <summary>
    /// Active platform-emulation override (lowercase: <c>"windows"</c>,
    /// <c>"macos"</c>, <c>"linux"</c>), or <c>null</c> when running with the
    /// real host platform. Set by the <c>--windows</c> / <c>--macos</c> /
    /// <c>--linux</c> command-line flags; also installs an
    /// <see cref="EmulatedPlatformInfo"/> in <see cref="PlatformInfo.Current"/>.
    /// <para>
    /// <strong>What emulation covers:</strong> UI surfaces and path strings
    /// that branch on platform identity for display purposes (Desktop config
    /// path, backup-manifest platform tag, About-page platform name).
    /// </para>
    /// <para>
    /// <strong>What emulation does NOT cover:</strong> platform-intrinsic
    /// APIs (Windows registry access, MSIX virtualization, env-var Machine /
    /// User scope) continue to use real <see cref="System.OperatingSystem"/>
    /// checks because the underlying calls genuinely cannot run on the wrong
    /// host OS. See <see cref="IPlatformInfo"/> docs for the full contract.
    /// </para>
    /// </summary>
    public static string? EmulatedPlatform { get; private set; }

    /// <summary>
    /// Force every property in every editor's nav tree to render with the
    /// "✨ NEW" badge as if it were freshly added by a schema bump.  Useful
    /// for QA / screenshots / smoke-testing the badge styling without having
    /// to actually mutate the bundled schema files or hand-edit the
    /// snapshot cache.
    /// <para>
    /// Set via <c>--showAllNew</c> on the command line.  When active, the
    /// app ALSO suppresses the at-exit <c>SaveSnapshot</c> call so the
    /// production snapshot at <c>~/.claude/cache/schema-snapshot-*.json</c>
    /// is not polluted; the next launch without the flag resumes correctly.
    /// </para>
    /// <para>
    /// Wired via <see cref="Bennewitz.Ninja.AgentForge.Core.Schema.SchemaTreeBuilder.BuildTopLevel(JsonSchemaNode, ISet{string}?, bool)"/>
    /// — passing <c>flagAllAsNew: true</c> bypasses the normal "diff against
    /// snapshot" logic and stamps every node with <c>IsNew = true</c>.
    /// </para>
    /// </summary>
    public static bool ShowAllNewBadges { get; private set; }

    /// <summary>
    /// Specific-culture name (e.g. <c>"en-US"</c>, <c>"zh-CN"</c>,
    /// <c>"fr-FR"</c>) supplied via <c>--culture &lt;code&gt;</c> on the
    /// command line.  <see langword="null"/> means "no override; inherit
    /// the OS default".
    /// <para>
    /// Validation: only <see cref="CultureTypes.SpecificCultures"/> values
    /// recognised by <see cref="CultureInfo.GetCultureInfo(string, bool)"/>
    /// in <c>predefinedOnly: true</c> mode are accepted.  Neutral cultures
    /// (e.g. <c>"en"</c>) and gibberish (e.g. <c>"xx-XX"</c>) are rejected
    /// — the flag is then ignored and the OS default is used, with a warning
    /// emitted to the Serilog rolling file.
    /// </para>
    /// <para>
    /// Designed for QA / translator / screenshot workflows: users can
    /// confirm that a specific .resx satellite is loading correctly,
    /// preview placeholder strings while a translation is in flight, or
    /// switch to a culture that has NO satellite at all (the
    /// <see cref="System.Resources.ResourceManager"/> falls back to the
    /// neutral resources automatically — verifying the fallback path is
    /// itself a useful test).
    /// </para>
    /// </summary>
    public static string? CultureOverride { get; private set; }

    /// <summary>
    /// When <see langword="true"/> (set by passing <c>--simulate-update</c>
    /// on the command line), the auto-update check skips the GitHub HTTP
    /// call and synthesises a "newer release found" result by taking the
    /// running app's <see cref="System.Reflection.AssemblyName.Version"/>
    /// and incrementing its rightmost segment by one.  For an app version
    /// of <c>2026.2.523</c>, the synthesised tag becomes
    /// <c>v2026.2.524</c>.
    /// <para>
    /// 2026-05-29 — was previously <c>SimulatedUpdateVersion: string?</c>
    /// requiring a tag argument
    /// (<c>--simulate-update v99.0.0</c>).  Switching to a zero-argument
    /// boolean removes the QA pain of picking a tag that is actually
    /// newer than the running build — the synth path now always produces
    /// a tag that compares greater than the current
    /// <see cref="System.Version"/>, so a simulated update is always
    /// visible regardless of what version the auto-versioning source
    /// generator emitted into the assembly.
    /// </para>
    /// <para>
    /// <see langword="false"/> means "no simulation; check GitHub for
    /// real."
    /// </para>
    /// </summary>
    public static bool SimulateUpdate { get; private set; }

    /// <summary>
    /// Navigation deep path supplied via <c>--deep-link &lt;path&gt;</c>, launching
    /// the app straight into a page, tab, or item — e.g.
    /// <c>--deep-link agents-skills/skills/pdf</c> or
    /// <c>--deep-link claude-code/permissions</c>. <see langword="null"/> means
    /// "no deep link; restore the persisted position as usual".
    /// <para>
    /// Unlike the CLI-bypass tools (<c>--cleanup-restore-sidecars</c>), this one
    /// LAUNCHES the GUI rather than running a task and exiting, so it belongs with
    /// the debug flags. Grammar and resolution live in
    /// <see cref="ViewModels.NavDeepPath"/>; segments address
    /// <c>NavigationNodeViewModel.NodeId</c>, never a display title, so a path
    /// keeps working when the nav tree is localized.
    /// </para>
    /// <para>
    /// Validation here is SHAPE-ONLY. Whether the path names a page this install
    /// actually has is decided later against the built navigation tree
    /// (<c>MainWindowViewModel.RestoreSelectedNode</c>), and an unresolvable path
    /// is logged and ignored — a stale shortcut must never block startup.
    /// </para>
    /// </summary>
    public static string? DeepLinkPath { get; private set; }

    /// <summary>
    /// Config writer selected via <c>--writer legacy|jsonc</c>.
    /// <see langword="null"/> means the default, comment-preserving writer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A one-release escape hatch, not a supported mode. The comment-preserving writer is
    /// the highest-consequence code path in the product — a bug corrupts config for every
    /// user — so <c>--writer legacy</c> restores the pre-Phase-2 whole-document
    /// re-serializer without needing a new build. <c>--writer jsonc</c> is accepted too so
    /// the flag reads symmetrically and a script can pin the default explicitly.
    /// </para>
    /// <para>
    /// <b>The value is a name, not the writer itself.</b> <c>DebugFlags</c> lives in the app
    /// assembly and the save path lives in <c>AgentForge.Core</c>, which must never
    /// reference the app; resolving the name into an <c>IConfigWriter</c> happens where the
    /// SDK client is constructed. See <c>docs/JSONC-WRITER.md</c>.
    /// </para>
    /// <para>
    /// <b>Remove this flag, both writers' selection logic, and
    /// <c>LegacySerializingWriter</c> after one clean release.</b> Two writers means every
    /// future save-path change has to be correct twice, and the lossy one is the one nobody
    /// will remember to test.
    /// </para>
    /// </remarks>
    public static string? ConfigWriterName { get; private set; }

    /// <summary>
    /// Forced schema source: <c>"bundled"</c>, <c>"fetched"</c>, or <see langword="null"/> for
    /// the normal chain.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ⭐ Exists because network-first made the bundled path unreachable on a healthy machine.
    /// Every offline, throttled or firewalled user gets that path and a developer never sees it;
    /// the alternative to this flag is unplugging the network, which disables everything else too.
    /// </para>
    /// <para>
    /// ⚠ A <see langword="string"/>, not <c>SchemaSourceOverride?</c>, so this class keeps its
    /// shape: every flag here is a primitive, and <c>Program.cs</c> maps this one onto the enum at
    /// the point it configures the registry. Same treatment as <see cref="ConfigWriterName"/>.
    /// </para>
    /// </remarks>
    public static string? SchemaSourceName { get; private set; }

    /// <summary>
    /// Why a supplied <c>--deep-link</c> value was rejected, or
    /// <see langword="null"/> when none was supplied or it parsed cleanly.
    /// <para>
    /// Exposed separately from <see cref="_deferredWarnings"/> because this one has
    /// to reach the USER's terminal, not just the rolling log. The app is a
    /// <c>WinExe</c>, so stdout is detached at startup: <c>Program.Main</c> pairs
    /// this with <c>TryAttachParentConsole()</c> so a mistyped path says so
    /// instead of silently opening the wrong page.
    /// </para>
    /// </summary>
    public static string? DeepLinkPathError { get; private set; }

    /// <summary>
    /// Parse-time validation messages accumulated during <see cref="Initialize"/>
    /// — emitted by <see cref="LogActiveFlags"/> after the Serilog pipeline
    /// is configured.  We can't log directly during <see cref="Initialize"/>
    /// because culture parsing has to run BEFORE
    /// <see cref="LocalizationService.ApplyCulture"/> (Step 1 of
    /// <c>Program.Main</c>), which is BEFORE
    /// <see cref="Bennewitz.Ninja.AppServices.AvaloniaUI.AvaloniaDiagnostics.ConfigureLogging"/>
    /// (Step 3).  Logging at parse time would silently drop into the
    /// no-op default Serilog sink.
    /// </summary>
    private static readonly List<string> _deferredWarnings = new();

    /// <summary>
    /// Parse args once at startup. Unknown args are ignored — Avalonia's own
    /// args (<c>StartWithClassicDesktopLifetime(args)</c> reuses them) and
    /// debugger-injected args should pass through untouched. Comparison is
    /// case-insensitive so <c>--showInstallBanner</c> and
    /// <c>--showinstallbanner</c> both match.
    /// <para>
    /// Two-token flags (currently <c>--culture &lt;code&gt;</c>) consume the
    /// NEXT positional arg as the value.  Index advances past the consumed
    /// value to avoid mis-parsing it as a separate flag.
    /// </para>
    /// </summary>
    /// <remarks>
    /// Does NOT emit Serilog logs during the parse — call
    /// <see cref="LogActiveFlags"/> after the Serilog pipeline is configured
    /// to flush deferred warnings (e.g. invalid <c>--culture</c> values) and
    /// the active-flags summary line.  The split is required because the
    /// culture flag must be parsed BEFORE
    /// <see cref="LocalizationService.ApplyCulture"/> runs in
    /// <c>Program.Main</c>, which is BEFORE Serilog is configured.
    /// </remarks>
    public static void Initialize(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string raw = args[i];
            string lower = raw.ToLowerInvariant();
            switch (lower)
            {
                case "--showinstallbanner":
                    ShowInstallBanner = true;
                    break;

                // Platform-emulation flags: install an EmulatedPlatformInfo so
                // PlatformInfo.Current reports the requested OS for the rest of
                // the process. Only the LAST platform flag wins if multiple are
                // passed (the switch falls through to the assignment each time).
                case "--windows":
                    EmulatedPlatform = "windows";
                    PlatformInfo.OverrideForDebug(EmulatedPlatformInfo.ForId("windows"));
                    break;

                case "--macos":
                    EmulatedPlatform = "macos";
                    PlatformInfo.OverrideForDebug(EmulatedPlatformInfo.ForId("macos"));
                    break;

                case "--linux":
                    EmulatedPlatform = "linux";
                    PlatformInfo.OverrideForDebug(EmulatedPlatformInfo.ForId("linux"));
                    break;

                case "--showallnew":
                    ShowAllNewBadges = true;
                    break;

                // Two-token flag — consume the next arg as the value.
                case "--culture":
                    if (i + 1 >= args.Length)
                    {
                        _deferredWarnings.Add(
                            "[DebugFlags] --culture flag requires a value (e.g. --culture en-US); ignoring.");
                        break;
                    }

                    string requested = args[++i]; // advance past the value so the outer loop doesn't re-scan it.
                    if (TryValidateCulture(requested, out string valid))
                    {
                        CultureOverride = valid;
                    }
                    else
                    {
                        _deferredWarnings.Add(
                            $"[DebugFlags] --culture '{requested}' rejected: not a recognised specific culture " +
                            "(must be a real BCP-47 specific-culture code like 'en-US' or 'zh-CN'). Using OS default.");
                    }

                    break;

                // Zero-argument boolean — the synthesised tag is computed
                // at check time by incrementing the running app's
                // assembly-version's rightmost segment.  See the
                // SimulateUpdate docstring + AppUpdateService's
                // SynthesiseSimulatedNextVersion for the synth logic.
                case "--simulate-update":
                    SimulateUpdate = true;
                    break;

                // Two-token flag — consume the next arg as the value, same shape
                // as --culture above.
                case "--deep-link":
                    if (i + 1 >= args.Length)
                    {
                        _deferredWarnings.Add(
                            "[DebugFlags] --deep-link flag requires a value "
                            + "(e.g. --deep-link agents-skills/skills/pdf); ignoring.");
                        break;
                    }

                    string requestedPath = args[++i]; // advance past the value.
                    if (NavDeepPath.TryParse(requestedPath, out _, out string? pathError))
                    {
                        DeepLinkPath = requestedPath;
                    }
                    else
                    {
                        _deferredWarnings.Add(
                            $"[DebugFlags] --deep-link '{requestedPath}' rejected: {pathError}. "
                            + "Expected <page>[/<tab>[/<item>]], e.g. agents-skills/skills/pdf.");
                    }

                    break;

                // Two-token flag. Validated against the known names here rather than
                // deferred, so a typo falls back to the safe (preserving) writer with a
                // warning instead of silently selecting the lossy one.
                case "--writer":
                    if (i + 1 >= args.Length)
                    {
                        _deferredWarnings.Add(
                            "[DebugFlags] --writer flag requires a value "
                            + "(--writer legacy or --writer jsonc); ignoring.");
                        break;
                    }

                    // PEEK, don't consume. Because the value is validated against a closed
                    // set, a rejected token can still be a valid flag in its own right —
                    // `--writer --linux` should reject the writer AND honour --linux, rather
                    // than swallowing it. Contrast --deep-link, which consumes positionally
                    // by design because any string is a syntactically plausible path.
                    string requestedWriter = args[i + 1];
                    if (string.Equals(requestedWriter, "legacy", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(requestedWriter, "jsonc", StringComparison.OrdinalIgnoreCase))
                    {
                        ConfigWriterName = requestedWriter.ToLowerInvariant();
                        i++; // consume the value only now that it is known to be one
                    }
                    else
                    {
                        _deferredWarnings.Add(
                            $"[DebugFlags] --writer '{requestedWriter}' rejected: expected "
                            + "'legacy' or 'jsonc'. Using the default comment-preserving writer.");
                    }

                    break;

                case "--schema-source":
                    if (i + 1 >= args.Length)
                    {
                        _deferredWarnings.Add(
                            "[DebugFlags] --schema-source flag requires a value "
                            + "(--schema-source bundled or --schema-source fetched); ignoring.");
                        break;
                    }

                    // PEEK, don't consume -- same reasoning as --writer: the value set is
                    // closed, so a rejected token may itself be a valid flag and must not be
                    // swallowed.
                    string requestedSource = args[i + 1];
                    if (string.Equals(requestedSource, "bundled", StringComparison.OrdinalIgnoreCase))
                    {
                        SchemaSourceName = "bundled";
                        i++;
                    }
                    else if (string.Equals(requestedSource, "fetched", StringComparison.OrdinalIgnoreCase))
                    {
                        SchemaSourceName = "fetched";
                        i++;
                    }
                    else
                    {
                        _deferredWarnings.Add(
                            $"[DebugFlags] --schema-source '{requestedSource}' rejected: expected "
                            + "'bundled' or 'fetched'. Using the normal loading chain.");
                    }

                    break;

                // Help / discovery: defer the help message so it surfaces in the log
                // after Serilog is configured (Initialize runs before logging).
                case "--debug-help":
                case "--help-debug":
                    // ⚠ Two messages, because these are two different KINDS of argument and
                    // AGENTS.md is explicit that they must not be conflated. A debug flag
                    // configures the app and then it starts; a CLI-bypass tool does its work
                    // and exits without ever building Avalonia, and is dispatched in
                    // Program.cs above BuildAvaloniaApp(). Listing the tool among the flags
                    // told a user it was a flag and sent the next maintainer looking for a
                    // `case` here that does not exist.
                    //
                    // ⛔ DebugHelpAdvertisesNothingItCannotParse asserts the first message
                    // names only things this switch parses, so the two cannot re-merge.
                    _deferredWarnings.Add(
                        "[DebugFlags] available flags: --showInstallBanner, " +
                        "--windows, --macos, --linux, --showAllNew, --culture <code>, " +
                        "--simulate-update, --deep-link <path>, --writer <legacy|jsonc>, " +
                        "--schema-source <bundled|fetched>, " +
                        "--debug-help");
                    _deferredWarnings.Add(
                        "[DebugFlags] CLI-bypass tools (run and exit, no window): " +
                        "--cleanup-restore-sidecars");
                    break;
            }
        }
    }

    /// <summary>
    /// Emit Serilog log lines for any deferred warnings recorded during
    /// <see cref="Initialize"/> + the standard "active flags" summary.
    /// Call this AFTER
    /// <see cref="Bennewitz.Ninja.AppServices.AvaloniaUI.AvaloniaDiagnostics.ConfigureLogging"/>
    /// has run; calling it before is safe but the log lines route to the
    /// no-op default sink and are dropped.
    /// </summary>
    public static void LogActiveFlags()
    {
        foreach (string warning in _deferredWarnings)
        {
            Log.Information("[DebugFlags.Init] message=\"{Warning}\"", warning);
        }

        string[] active = ListActive().ToArray();
        if (active.Length > 0)
        {
            Log.Information("[DebugFlags.Init] active=\"{Flags}\"", string.Join(", ", active));
        }
    }

    /// <summary>
    /// Validate <paramref name="raw"/> against the OS / .NET predefined
    /// culture list.  Returns <see langword="true"/> + the canonical name
    /// in <paramref name="canonical"/> when the input names a real
    /// SPECIFIC culture (a culture with a region — e.g. <c>en-US</c>,
    /// <c>zh-CN</c>); rejects neutral cultures (<c>en</c> alone) and
    /// arbitrary gibberish (<c>xx-XX</c>, <c>not-a-real-code</c>).
    /// </summary>
    /// <remarks>
    /// <see cref="CultureInfo.GetCultureInfo(string, bool)"/> with
    /// <c>predefinedOnly: true</c> is the gatekeeper — without that flag,
    /// .NET's "any culture is valid" BCP-47 fallback would happily
    /// accept anything that LOOKS like a culture code, defeating the
    /// validation.  The neutral-culture check eliminates the few
    /// remaining false-accepts (the user explicitly asked for the
    /// <c>2-dash-2</c> "specific" form).
    /// </remarks>
    internal static bool TryValidateCulture(string raw, out string canonical)
    {
        canonical = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            CultureInfo ci = CultureInfo.GetCultureInfo(raw, predefinedOnly: true);
            if (ci.IsNeutralCulture)
            {
                return false;
            }

            canonical = ci.Name; // canonicalises case + separators
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Test-only reset hook so tests can isolate their flag setup.</summary>
    internal static void ResetForTesting()
    {
        ShowInstallBanner = false;
        EmulatedPlatform = null;
        ShowAllNewBadges = false;
        CultureOverride = null;
        SimulateUpdate = false;
        DeepLinkPath = null;
        DeepLinkPathError = null;
        ConfigWriterName = null;
        SchemaSourceName = null;
        _deferredWarnings.Clear();
        PlatformInfo.ResetForTesting();
    }

    private static IEnumerable<string> ListActive()
    {
        if (ShowInstallBanner)
        {
            yield return "--showInstallBanner";
        }

        if (EmulatedPlatform != null)
        {
            yield return "--" + EmulatedPlatform;
        }

        if (ShowAllNewBadges)
        {
            yield return "--showAllNew";
        }

        if (CultureOverride != null)
        {
            yield return "--culture " + CultureOverride;
        }

        if (SimulateUpdate)
        {
            yield return "--simulate-update";
        }

        if (DeepLinkPath != null)
        {
            yield return "--deep-link " + DeepLinkPath;
        }

        if (SchemaSourceName != null)
        {
            yield return "--schema-source " + SchemaSourceName;
        }

        if (ConfigWriterName != null)
        {
            // Worth being in the active-flags log line: the two writers produce different
            // bytes for identical input, so a bug report that does not say which one ran is
            // much harder to act on.
            yield return "--writer " + ConfigWriterName;
        }
    }
}