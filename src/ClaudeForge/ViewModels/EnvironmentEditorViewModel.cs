using System.Collections;
using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Navigation;
using System.Collections.ObjectModel;
using System.Security;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using Bennewitz.Ninja.ClaudeForge.Converters;
using Bennewitz.Ninja.AgentForge.Core.JsonHelpers;
using Bennewitz.Ninja.AgentForge.Core.Settings;
using Bennewitz.Ninja.AgentForge.Core.Text;
using Bennewitz.Ninja.ClaudeForge.Localization;
using Bennewitz.Ninja.AgentForge.Sdk;
using Bennewitz.Ninja.AgentForge.Sdk.Diagnostics;
using Bennewitz.Ninja.AgentForge.Sdk.Raw;
using Bennewitz.Ninja.AppServices.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude;

// Alias the SDK so the SDK client type and Changed event args don't clash
// with anything else in this file. Mirrors the editor migrations from 4.3.6.

namespace Bennewitz.Ninja.ClaudeForge.ViewModels;

/// <summary>Which persistent store the user wants to write an env var to.</summary>
public enum EnvEditScope
{
    /// <summary>Claude Code's <c>env</c> object (written to the User-scope settings file).</summary>
    Claude,

    /// <summary>Windows HKCU user environment (Windows only).</summary>
    User,

    /// <summary>Windows HKLM machine environment (Windows only, requires elevation).</summary>
    Machine,
}

/// <summary>Display info for a single env-edit scope — display name + short description.</summary>
public sealed record EnvScopeInfo(EnvEditScope Value, string DisplayName, string Description)
{
    public string AccessibleName => $"{DisplayName}: {Description}";
}

/// <summary>
/// Unified environment-variable editor.
/// Merges System.Environment (Machine → User → Process) with the Claude <c>env</c> dict
/// into a single read/write view.
/// </summary>
public partial class EnvironmentEditorViewModel : ObservableObject, IDisposable, INavigablePage
{
    private bool _disposed;

    // Guards against rebuilding in response to workspace writes that this VM itself initiates,
    // which would cause a double-rebuild (one from the Changed event, one from Refresh()).
    private bool _selfWriting;

    private readonly IEnvironmentProvider _envProvider;
    private readonly AgentConfigClientCore? _client;
    private readonly IReadOnlyList<string> _suggestedEnvVarNames;

    // Variables whose names match the allowlist are shown when ShowAll is false.
    // Built at startup so the platform check runs once.
    private static readonly Regex AllowlistPattern = BuildAllowlistPattern();

    // POSIX env var name constraint: [A-Za-z_][A-Za-z0-9_]*
    // Prevents saving a key with spaces or '=' which creates a broken/unreadable variable.
    //
    // ⛔ No match timeout. This had 50 ms and returned "invalid" when it fired, so on a
    // loaded machine a valid name typed into the Add row was refused, depending on how busy
    // the machine was. The engine is linear in the input length, so there is nothing to bound.
    internal static readonly Regex EnvKeyRegex = LinearRegex.Get(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="key"/> is a valid POSIX
    /// environment variable name (<c>[A-Za-z_][A-Za-z0-9_]*</c>).
    /// </summary>
    public static bool IsValidEnvKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        return EnvKeyRegex.IsMatch(key);
    }

    private static Regex BuildAllowlistPattern()
    {
        // Core variables shown on every platform
        const string core =
            @"PATH|HOME|HOMEPATH|USERPROFILE|NODE_.*|CLAUDE_.*|npm_.*|ANTHROPIC_.*|TEMP|TMP|SHELL|DISABLE_.*|ENABLE_CLAUDEAI_.*|BASH_.*|HTTP_PROXY|HTTPS_PROXY|NO_PROXY|MAX_THINKING_TOKENS|API_TIMEOUT_MS|CLAUDECODE";
        // Platform-specific additions
        string extra = OperatingSystem.IsWindows() ? @"|COMSPEC|WSLENV" : @"|TMPDIR";
        return new Regex($@"^({core}{extra})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }

    // Pattern matching variables belonging to the "Claude / Anthropic / Node" section.
    // Everything else goes in the "General" section.
    private static readonly Regex ClaudeSectionPattern = MyRegex();

    public EnvironmentEditorViewModel(
        IEnvironmentProvider envProvider,
        AgentConfigClientCore? client,
        IReadOnlyList<string>? suggestedEnvVarNames = null)
    {
        _envProvider = envProvider;
        _client = client;
        _suggestedEnvVarNames = suggestedEnvVarNames ?? [];
        AllEntries = [];
        RebuildEntries();

        // Auto-refresh when the Claude Code workspace changes (e.g. another
        // editor wrote the env key, or the file watcher detected an external
        // modification). subscribe to the SDK's
        // Changed event, which forwards workspace.Changed (step 8) so editor
        // direct writes still trigger refresh.
        if (_client != null)
        {
            _client.Changed += OnSdkChanged;
        }
    }

    // -----------------------------------------------------------------------
    // Collections
    // -----------------------------------------------------------------------

    /// <summary>All env var rows (unfiltered), rebuilt by <see cref="RefreshCommand"/>.</summary>
    public ObservableCollection<EnvVarEntry> AllEntries { get; }

    public IEnumerable<EnvVarEntry> FilteredEntries
    {
        get
        {
            // Suggested-only vars are always shown even when ShowAll is false —
            // they are specifically discovered from the schema and represent
            // configurable options the user may not know about.
            IEnumerable<EnvVarEntry> entries = ShowAll
                ? AllEntries
                : AllEntries.Where(e => AllowlistPattern.IsMatch(e.Name) || e.IsFromSuggestion);

            if (!string.IsNullOrWhiteSpace(FilterText))
            {
                entries = entries.Where(e =>
                    e.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase) ||
                    (e.EffectiveValue ?? "").Contains(FilterText, StringComparison.OrdinalIgnoreCase));
            }

            return entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Filtered entries for the "Claude / Anthropic / Node" section:
    /// variables whose names start with ANTHROPIC_, CLAUDE_, NODE_, etc.
    /// </summary>
    public IEnumerable<EnvVarEntry> ClaudeSectionEntries =>
        FilteredEntries.Where(e => ClaudeSectionPattern.IsMatch(e.Name));

    /// <summary>
    /// Filtered entries for the "General" section:
    /// PATH, SHELL, HOME and other OS-level variables not specific to Claude.
    /// </summary>
    public IEnumerable<EnvVarEntry> GeneralSectionEntries =>
        FilteredEntries.Where(e => !ClaudeSectionPattern.IsMatch(e.Name));

    // -----------------------------------------------------------------------
    // Filter / selection / editing state
    // -----------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilteredEntries))]
    [NotifyPropertyChangedFor(nameof(ClaudeSectionEntries))]
    [NotifyPropertyChangedFor(nameof(GeneralSectionEntries))]
    private string _filterText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilteredEntries))]
    [NotifyPropertyChangedFor(nameof(ClaudeSectionEntries))]
    [NotifyPropertyChangedFor(nameof(GeneralSectionEntries))]
    private bool _showAll;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveEditCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveFromScopeCommand))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryDescription))]
    // Flattened helpers below — notified here so the view binds to a single
    // non-chained property and Avalonia never tries to traverse a null
    // intermediate (which logs a binding-traversal warning on every deselect).
    [NotifyPropertyChangedFor(nameof(SelectedEntryName))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryHasProcessValue))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryProcessValue))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryClaudeValue))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryUserValue))]
    [NotifyPropertyChangedFor(nameof(SelectedEntryMachineValue))]
    private EnvVarEntry? _selectedEntry;

    /// <summary>
    /// Human-readable description for the selected variable, pulled from the known-vars
    /// dictionary. <c>null</c> when the variable name is not in the known set.
    /// Shown as a label beneath the variable name in the right detail pane.
    /// </summary>
    public string? SelectedEntryDescription =>
        EnvVarTooltipConverter.GetDescription(SelectedEntry?.Name);

    // ── Flattened SelectedEntry helpers ──────────────────────────────────────
    // Binding to SelectedEntry.X when SelectedEntry is null logs an Avalonia
    // "null intermediate" warning on every deselect even with FallbackValue.
    // These computed properties null-guard internally so the AXAML path is never
    // a chained navigation through a nullable.

    /// <summary>Null-safe name for the detail-pane header.</summary>
    public string? SelectedEntryName => SelectedEntry?.Name;

    /// <summary><see langword="true"/> when the selected entry has a process-level value; drives the "process" row's visibility.</summary>
    public bool SelectedEntryHasProcessValue => SelectedEntry?.ProcessValue is not null;

    /// <summary>Null-safe process value for the detail-pane layer table.</summary>
    public string? SelectedEntryProcessValue => SelectedEntry?.ProcessValue;

    /// <summary>Null-safe Claude (workspace) value for the detail-pane layer table.</summary>
    public string? SelectedEntryClaudeValue => SelectedEntry?.ClaudeValue;

    /// <summary>Null-safe user-env value for the detail-pane layer table.</summary>
    public string? SelectedEntryUserValue => SelectedEntry?.UserValue;

    /// <summary>Null-safe machine-env value for the detail-pane layer table.</summary>
    public string? SelectedEntryMachineValue => SelectedEntry?.MachineValue;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveEditCommand))]
    private string? _editValue;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddNewCommand))]
    private string? _newVarName;

    /// <summary>
    /// False when <see cref="NewVarName"/> contains characters that are illegal in a
    /// POSIX environment variable name — shown as a red inline error in the Add-new row.
    /// True when the field is empty (not-yet-typed) so no error flickers on startup.
    /// </summary>
    [ObservableProperty] private bool _newVarNameIsValid = true;

    [ObservableProperty] private string? _statusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeNote))]
    [NotifyPropertyChangedFor(nameof(SelectedScopeInfo))]
    private EnvEditScope _editingScope = EnvEditScope.Claude;

    // -----------------------------------------------------------------------
    // Platform / scope availability
    // -----------------------------------------------------------------------

    private static readonly IReadOnlyDictionary<EnvEditScope, EnvScopeInfo> ScopeInfoMap =
        new Dictionary<EnvEditScope, EnvScopeInfo>
        {
            [EnvEditScope.Claude] = new(EnvEditScope.Claude, "Claude",
                "Claude env dict — saved with the main Save button"),
            [EnvEditScope.User] = new(EnvEditScope.User, "User",
                "Windows user registry (HKCU) — takes effect immediately"),
            [EnvEditScope.Machine] = new(EnvEditScope.Machine, "Machine",
                "Windows system registry (HKLM) — requires admin"),
        };

    public IReadOnlyList<EnvEditScope> AvailableScopes =>
        OperatingSystem.IsWindows()
            ? _client != null
                ? [EnvEditScope.Claude, EnvEditScope.User, EnvEditScope.Machine]
                : [EnvEditScope.User, EnvEditScope.Machine]
            : _client != null
                ? [EnvEditScope.Claude]
                : [];

    /// <summary>Typed list for the scope ComboBox ItemsSource — mapped from <see cref="AvailableScopes"/>.</summary>
    public IReadOnlyList<EnvScopeInfo> AvailableScopeInfos =>
        AvailableScopes.Select(s => ScopeInfoMap[s]).ToList();

    /// <summary>Typed ComboBox binding — keeps <see cref="EditingScope"/> as the source of truth.</summary>
    public EnvScopeInfo? SelectedScopeInfo
    {
        get => ScopeInfoMap.GetValueOrDefault(EditingScope);
        set
        {
            if (value == null || value.Value == EditingScope)
            {
                return;
            }

            EditingScope = value.Value;
            OnPropertyChanged();
        }
    }

    /// <summary>True when the Claude Code SDK client is wired (workspace loaded).</summary>
    public bool HasWorkspace => _client != null;

    public bool IsPersistentEnvAvailable => OperatingSystem.IsWindows();

    /// <summary>Contextual note shown below the scope selector.</summary>
    public string ScopeNote => EditingScope switch
    {
        EnvEditScope.Claude => Strings.ScopeNoteClaude,
        EnvEditScope.User => Strings.ScopeNoteUser,
        EnvEditScope.Machine => Strings.ScopeNoteMachine,
        var _ => string.Empty,
    };

    // -----------------------------------------------------------------------
    // Handlers
    // -----------------------------------------------------------------------

    partial void OnSelectedEntryChanged(EnvVarEntry? value)
    {
        SyncEditValue();
    }

    partial void OnEditingScopeChanged(EnvEditScope value)
    {
        SyncEditValue();
    }

    partial void OnNewVarNameChanged(string? value)
    {
        // Blank input means the user hasn't typed yet — show no error (true = valid).
        NewVarNameIsValid = string.IsNullOrWhiteSpace(value) || IsValidEnvKey(value);
    }

    private void SyncEditValue()
    {
        if (SelectedEntry == null)
        {
            EditValue = null;
            return;
        }

        EditValue = EditingScope switch
        {
            EnvEditScope.Machine => SelectedEntry.MachineValue,
            EnvEditScope.User => SelectedEntry.UserValue,
            EnvEditScope.Claude => SelectedEntry.ClaudeValue,
            var _ => null,
        };
    }

    // -----------------------------------------------------------------------
    // Commands
    // -----------------------------------------------------------------------

    [RelayCommand]
    private void Refresh()
    {
        string? prevName = SelectedEntry?.Name;
        RebuildEntries();

        // Re-select the previously selected entry if it still exists
        if (prevName != null)
        {
            SelectedEntry = AllEntries.FirstOrDefault(e =>
                string.Equals(e.Name, prevName, StringComparison.OrdinalIgnoreCase));
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void SaveEdit()
    {
        if (SelectedEntry == null)
        {
            return;
        }

        // A variable's name does not say whether its value is a secret, so the value never reaches
        // the rolling log, which travels with bug reports. Its length says whether it was cleared.
        Log.Information("[Environment.UserEdit] action=SaveEdit name=\"{Name}\" scope={Scope} newValue={Value} length={Length}",
            SelectedEntry.Name, EditingScope.ToString(), SensitiveKeys.RedactedMarker, EditValue?.Length ?? 0);
        if (!ApplyValue(SelectedEntry.Name, EditValue ?? string.Empty))
        {
            return;
        }

        string name = SelectedEntry.Name;
        Refresh();
        SelectedEntry = AllEntries.FirstOrDefault(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        StatusMessage = string.Format(Strings.StatusEnvSavedFmt, name, EditingScope);
    }

    private bool CanSave()
    {
        return SelectedEntry != null && EditValue != null;
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void RemoveFromScope()
    {
        if (SelectedEntry == null)
        {
            return;
        }

        Log.Information("[Environment.UserEdit] action=Remove name=\"{Name}\" scope={Scope}",
            SelectedEntry.Name, EditingScope.ToString());
        if (!ApplyValue(SelectedEntry.Name, null))
        {
            return;
        }

        string name = SelectedEntry.Name;
        Refresh();
        SelectedEntry = AllEntries.FirstOrDefault(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        StatusMessage = string.Format(Strings.StatusEnvRemovedFmt, name, EditingScope);
    }

    private bool CanRemove()
    {
        return SelectedEntry != null;
    }

    [RelayCommand(CanExecute = nameof(CanAddNew))]
    private void AddNew()
    {
        string? name = NewVarName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        if (!IsValidEnvKey(name))
        {
            // Should not reach here (CanAddNew guards this), but log defensively.
            Log.Warning("[Environment.UserEdit] action=Add key=\"{Key}\" result=Blocked reason=InvalidKey", name);
            StatusMessage = string.Format(Strings.StatusEnvKeyInvalidFmt, name);
            return;
        }

        Log.Information("[Environment.UserEdit] action=Add name=\"{Name}\" scope={Scope}",
            name, EditingScope.ToString());
        if (!ApplyValue(name, string.Empty))
        {
            return;
        }

        NewVarName = string.Empty;
        // Ensure the new entry is visible regardless of the allowlist filter
        ShowAll = true;
        Refresh();
        SelectedEntry = AllEntries.FirstOrDefault(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        StatusMessage = string.Format(Strings.StatusEnvAddedFmt, name, EditingScope);
    }

    private bool CanAddNew()
    {
        return !string.IsNullOrWhiteSpace(NewVarName) && NewVarNameIsValid;
    }

    // -----------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------

    /// <summary>
    /// Navigates to a specific environment variable.  The Environment section
    /// opens with its default, unfiltered view — no text filter is applied.
    /// If the named entry is already visible in <see cref="FilteredEntries"/>
    /// it is pre-selected so the detail pane populates immediately; otherwise
    /// the selection is left unchanged.
    /// </summary>
    public void NavigateTo(string varName)
    {
        EnvVarEntry? entry = FilteredEntries.FirstOrDefault(e =>
            string.Equals(e.Name, varName, StringComparison.OrdinalIgnoreCase));
        if (entry != null)
        {
            SelectedEntry = entry;
        }
    }

    // -----------------------------------------------------------------------
    // Workspace change tracking
    // -----------------------------------------------------------------------

    /// <summary>
    /// Called whenever the Claude Code workspace document is mutated (in-memory or by the
    /// file watcher).  Rebuilds the env-var list on the UI thread, restoring the selection.
    /// Skipped when the mutation originated from this VM to avoid a redundant double-rebuild
    /// (the Refresh() call in SaveEdit/RemoveFromScope already handles that case).
    /// </summary>
    private void OnSdkChanged(object? sender, ClientChangedEventArgs e)
    {
        if (_selfWriting)
        {
            return;
        }

        // Early-exit if already disposed — avoids queuing a no-op dispatcher post.
        // Rebuild() also guards internally because a Post can slip through
        // the queue after Dispose() has run.
        if (_disposed)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            RebuildPreservingSelection();
        }
        else
        {
            Dispatcher.UIThread.Post(RebuildPreservingSelection);
        }
    }

    /// <summary>
    /// Re-read every scope (OS Machine / User / Process environment + the workspace's claude
    /// env) and rebuild the entry list, preserving the current selection by name. Guarded
    /// against a post-Dispose call: a queued dispatcher Post can fire after <see cref="Dispose"/>
    /// has unsubscribed the event and set <c>_disposed = true</c>, and calling
    /// <see cref="RebuildEntries"/> → GetLayeredValueSnapshot() on a disposed client would
    /// throw. Shared by the SDK-changed handler and the on-navigation <see cref="Reload"/>.
    /// </summary>
    private void RebuildPreservingSelection()
    {
        if (_disposed)
        {
            return;
        }

        string? prevName = SelectedEntry?.Name;
        RebuildEntries();
        if (prevName != null)
        {
            SelectedEntry = AllEntries.FirstOrDefault(e =>
                string.Equals(e.Name, prevName, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Re-read from disk when the page is navigated to. Environment already rebuilds on
    /// <c>_client.Changed</c> for settings edits, but a pure OS-environment-variable change
    /// (set outside the app, with no settings change) has no such signal — so without this a
    /// User / Machine variable created outside the app wouldn't appear until a settings
    /// reload or restart. Called by <c>MainWindowViewModel</c> when the page becomes active;
    /// runs on the UI thread (the caller already is).
    /// </summary>
    public void Reload()
    {
        RebuildPreservingSelection();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_client != null)
        {
            _client.Changed -= OnSdkChanged;
        }
    }

    // -----------------------------------------------------------------------
    // Internal helpers
    // -----------------------------------------------------------------------

    private void RebuildEntries()
    {
        AllEntries.Clear();

        Dictionary<string, EntryBuilder> builders = new(StringComparer.OrdinalIgnoreCase);

        // Machine env (lowest priority) — Windows only
        if (OperatingSystem.IsWindows())
        {
            IDictionary machine = _envProvider.GetVariables(EnvironmentVariableTarget.Machine);
            foreach (DictionaryEntry kv in machine)
            {
                if (kv.Key is string k && kv.Value is string v)
                {
                    GetOrAdd(k).MachineValue = v;
                }
            }
        }

        // User env — Windows only
        if (OperatingSystem.IsWindows())
        {
            IDictionary user = _envProvider.GetVariables(EnvironmentVariableTarget.User);
            foreach (DictionaryEntry kv in user)
            {
                if (kv.Key is string k && kv.Value is string v)
                {
                    GetOrAdd(k).UserValue = v;
                }
            }
        }

        // Claude env (from workspace — all scopes merged effective)
        if (_client != null)
        {
            LayeredValue layered = _client.GetLayeredValueSnapshot("env");
            if (layered.EffectiveValue is JsonObject envObj)
            {
                foreach (KeyValuePair<string, JsonNode?> kv in envObj)
                {
                    // AsStringOrNull tolerates type-mismatched JSON (e.g. {"PORT": 8080})
                    // by skipping the entry rather than throwing — non-string env values
                    // are not displayable in the textbox-based UI anyway.
                    string? v = kv.Value.AsStringOrNull();
                    if (v != null)
                    {
                        GetOrAdd(kv.Key).ClaudeValue = v;
                    }
                }
            }
        }

        // Process env (highest priority, always read-only)
        IDictionary process = _envProvider.GetVariables(EnvironmentVariableTarget.Process);
        foreach (DictionaryEntry kv in process)
        {
            if (kv.Key is string k && kv.Value is string v)
            {
                GetOrAdd(k).ProcessValue = v;
            }
        }

        // Merge schema-discovered suggestions: variables found in description hints
        // that aren't already present from any real environment layer.
        foreach (string varName in _suggestedEnvVarNames)
        {
            if (!builders.ContainsKey(varName))
            {
                GetOrAdd(varName).IsFromSuggestion = true;
            }
        }

        foreach (EntryBuilder b in builders.Values)
        {
            AllEntries.Add(b.Build());
        }

        OnPropertyChanged(nameof(FilteredEntries));
        OnPropertyChanged(nameof(ClaudeSectionEntries));
        OnPropertyChanged(nameof(GeneralSectionEntries));
        SyncEditValue();
        return;

        EntryBuilder GetOrAdd(string name)
        {
            if (!builders.TryGetValue(name, out EntryBuilder? b))
            {
                builders[name] = b = new EntryBuilder(name);
            }

            return b;
        }
    }

    /// <returns>
    /// <see langword="true"/> when the write succeeded; <see langword="false"/> when it
    /// was rejected (e.g. access denied) — callers must not set a success
    /// <see cref="StatusMessage"/> when this returns <see langword="false"/>.
    /// </returns>
    private bool ApplyValue(string name, string? value)
    {
        switch (EditingScope)
        {
            case EnvEditScope.Claude:
                if (_client != null)
                {
                    WriteToClaudeEnv(name, value);
                }
                else
                {
                    StatusMessage = Strings.StatusCannotSaveClaude;
                }

                break;
            case EnvEditScope.User:
                try
                {
                    _envProvider.SetVariable(name, value, EnvironmentVariableTarget.User);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
                {
                    Log.Error(ex, "[Environment.Fail] action=Write name=\"{Name}\" target=User reason=AccessDenied", name);
                    StatusMessage = string.Format(Strings.StatusEnvAccessDeniedFmt, name, ex.Message);
                    return false;
                }

                break;
            case EnvEditScope.Machine:
                try
                {
                    _envProvider.SetVariable(name, value, EnvironmentVariableTarget.Machine);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
                {
                    Log.Error(ex, "[Environment.Fail] action=Write name=\"{Name}\" target=Machine reason=AccessDenied", name);
                    StatusMessage = string.Format(Strings.StatusEnvAccessDeniedFmt, name, ex.Message);
                    return false;
                }

                break;
        }

        return true;
    }

    /// <summary>
    /// Reads the current Claude Code <c>env</c> object at User scope, applies the change,
    /// and writes it back (marking the workspace document dirty).
    /// Sets <see cref="_selfWriting"/> while mutating the workspace so the resulting
    /// <see cref="SettingsWorkspace.Changed"/> event does not trigger a redundant rebuild
    /// (the caller's Refresh() already handles that).
    /// </summary>
    private void WriteToClaudeEnv(string name, string? value)
    {
        try
        {
            AgentConfigClientCore client = _client!;
            LayeredValue layered = client.GetLayeredValueSnapshot("env");
            JsonObject? existing = layered.GetValueAt(ClaudeConfigScopes.User) as JsonObject;

            JsonObject updated = new();
            if (existing != null)
            {
                foreach (KeyValuePair<string, JsonNode?> kv in existing)
                {
                    updated[kv.Key] = kv.Value?.DeepClone();
                }
            }

            if (value != null)
            {
                updated[name] = JsonValue.Create(value);
            }
            else
            {
                updated.Remove(name);
            }

            _selfWriting = true;
            try
            {
                if (updated.Count == 0)
                {
                    client.RemoveValue("env", ClaudeConfigScopes.User);
                }
                else
                {
                    client.SetValue("env", updated, ClaudeConfigScopes.User);
                }
            }
            finally
            {
                _selfWriting = false;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[Environment.Fail] action=Write name=\"{Name}\"", name);
            StatusMessage = string.Format(Strings.StatusCannotWriteEnvFmt, ex.Message);
        }
    }

    // -----------------------------------------------------------------------

    private sealed class EntryBuilder(string name)
    {
        public string Name { get; } = name;
        public string? MachineValue { get; set; }
        public string? UserValue { get; set; }
        public string? ClaudeValue { get; set; }
        public string? ProcessValue { get; set; }
        public bool IsFromSuggestion { get; set; }

        public EnvVarEntry Build()
        {
            return new EnvVarEntry
            {
                Name = Name,
                MachineValue = MachineValue,
                UserValue = UserValue,
                ClaudeValue = ClaudeValue,
                ProcessValue = ProcessValue,
                IsFromSuggestion = IsFromSuggestion,
            };
        }
    }

    [GeneratedRegex(
        @"^(ANTHROPIC_|CLAUDE_|DISABLE_AUTOUPDATER|DISABLE_ERROR_REPORTING|DISABLE_FEEDBACK|DISABLE_TELEMETRY|ENABLE_CLAUDEAI_|NODE_|NPM_|npm_|MAX_THINKING_TOKENS|API_TIMEOUT_MS|BASH_|HTTP_PROXY|HTTPS_PROXY|NO_PROXY|GOOGLE_|GCLOUD_|AWS_|CLAUDECODE).*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, "en-US")]
    private static partial Regex MyRegex();

    /// <inheritdoc />
    /// <remarks>
    /// Environment rebuilds on <c>_client.Changed</c> for SETTINGS edits, but a pure OS
    /// environment-variable change (a User / Machine var set outside the app, with no
    /// settings change) has no such signal. Re-read on nav so it is caught.
    /// <c>Reload</c> preserves the current selection and is a cheap registry / env read.
    /// </remarks>
    public void OnNavigatedTo()
    {
        Reload();
    }

    /// <inheritdoc />
    /// <remarks>A user-typed filter is cleared on the way out so the next visit starts
    /// with the full list.</remarks>
    public void OnNavigatedFrom(bool replaced)
    {
        FilterText = string.Empty;
    }
}