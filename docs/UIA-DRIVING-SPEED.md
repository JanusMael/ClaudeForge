# Driving ClaudeForge through UI Automation: speed, dialogs, and staying off the screen

What `plans/00008` step 16's end-to-end drive measured about driving the app from PowerShell,
and the techniques that made it faster and kept it out of the way. [`scripts/retest/README.md`](../scripts/retest/README.md)
holds the harnesses and the lessons that came before; this document is the detail behind its
lessons 11 to 14.

⓪ Measured 2026-12-07 on Windows 11 Pro 10.0.26300, pwsh 7.7.0 on .NET 11.0.0, against
ClaudeForge published win-x64 Release from `61268b01` (Avalonia 12.1.3) and `49e7504f`
(Avalonia 12.2.0), with the tester connected over a single-screen Remote Desktop session.

---

## 1 · Where the time went

The existing harnesses run one `pwsh -File` per action, and each action pays three costs before it
does any work:

| Cost | Why it is slow |
|---|---|
| A new pwsh process | Start-up, then `Add-Type` of the UIA assemblies again |
| `Wait-ForgeSettled` | The whole descendant count must hold for three samples 700 ms apart, a full tree walk each time |
| `Get-ForgeElements` | A further whole-tree walk, reading `$e.Current.Name`, `.ControlType` and `.AutomationId` one cross-process COM call at a time, plus a pattern lookup per element for values |

On the Environment page (about 820 elements) the per-element calls dominate everything else.

## 2 · The three fixes

### One process per run

Write the drive as one script whose steps are functions, so pwsh and the UIA assemblies load once.

### Cached walks

One `FindAll` under a `CacheRequest` fetches every requested property of every element in a single
cross-process batch. Afterwards `$e.Cached.*` and `GetCachedPropertyValue` cost nothing:

```powershell
$AE = [System.Windows.Automation.AutomationElement]
$cr = [System.Windows.Automation.CacheRequest]::new()
foreach ($p in @($AE::NameProperty, $AE::ControlTypeProperty, $AE::AutomationIdProperty,
        $AE::IsValuePatternAvailableProperty, $AE::IsTogglePatternAvailableProperty,
        [System.Windows.Automation.ValuePattern]::ValueProperty,
        [System.Windows.Automation.TogglePattern]::ToggleStateProperty)) { $cr.Add($p) }
# Full, not None: the elements stay live, so a pattern can still be invoked on one.
$cr.AutomationElementMode = [System.Windows.Automation.AutomationElementMode]::Full
$h = $cr.Activate()
try {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                           [System.Windows.Automation.Condition]::TrueCondition)
}
finally { $h.Dispose() }
foreach ($e in $all) {
    $name = $e.Cached.Name
    $value = if ($e.GetCachedPropertyValue($AE::IsValuePatternAvailableProperty)) {
        [string] $e.GetCachedPropertyValue([System.Windows.Automation.ValuePattern]::ValueProperty)
    } else { '' }
}
```

Read a pattern's cached property only when its `Is…PatternAvailable` flag is true; that flag is the
only reliable sign the value means anything.

### Waits on effects

Wait for the thing the action is meant to produce: the element that appears, the combo value that
changes, the file that is written. Poll every 200 ms against a deadline that throws. Keep a short
"row count unchanged across three 300 ms samples" only before a dump of content that loads
asynchronously. A file counts as written once its length is non-zero and unchanged across two reads.

### Measured

| Same conditions | Old: one `pwsh -File` per action | New: one process, cached, effect waits |
|---|---|---|
| One 165-row page dump, visible desktop, pwsh start-up included | 9.1 s | 3.1 s, the same 165 rows |
| Page dumps on the hidden desktop (section 4), same running app | 272 s for 7 dumps, ~39 s each | 182 s for 9 dumps, ~20 s each |
| Scope switch, 8 page dumps (largest 840 rows), Memory and Footprint tabs, visible desktop | — | 38 s (pre-Phase-A build), 46 s (`main`) |

## 3 · Windows' file dialogs: use Win32, not UIA

ClaudeForge's profile export and import, and *Open project folder*, open Windows' common file dialog.

- ⛔ **The managed UIA client sees that dialog's controls as bare `Pane`s.** The folder picker's
  *Folder:* field and *Select Folder* button had no `ValuePattern` and no `InvokePattern`, because
  the client-side proxies for Win32 controls are not loaded by default.
- ⛔ **Loading them from pwsh failed both ways.** `ClientSettings.RegisterClientSideProviderAssembly`
  throws *"Cannot find type 'UIAutomationClientSideProviders.UIAutomationClientSideProviders'"*: the
  namespace is spelled `UIAutomationClientsideProviders`, with a lowercase `s`, and the lookup uses
  the assembly's spelling. `RegisterClientSideProviders(UIAutomationClientSideProviders.ClientSideProviderDescriptionTable)`
  throws a `NullReferenceException` from pwsh 7.7.0. ⓘ XamlQuality measured that second call
  succeeding from a C# process on .NET 10 and 11; whether the dialog's patterns then appear was not
  established here.
- ⭐ **What worked, on both builds and on a hidden desktop:** Win32 messages, which need neither focus
  nor a click. Find the process's visible `#32770` window with `EnumWindows`. Walk its descendants
  with `EnumChildWindows` and take the first `Edit` whose parent is a `ComboBox`: in the Vista-style
  dialog the file-name box sits under `DUIViewWndClassName` / `DirectUIHWND` / `FloatNotifySink`, so
  `GetDlgItem(dialog, 0x47C)` finds nothing. Then `WM_SETTEXT` the full path, read it back with
  `WM_GETTEXT`, and `PostMessage(dialog, WM_COMMAND, IDOK, 0)`. Confirm by the file appearing, never
  by the message returning.
- **Or avoid the dialog.** *Open project folder* needs no picker at all: the window-state file
  `cache/ClaudeForge-gui-state.json` in the Claude home carries `projectRoot`, `backupDirectory` and
  `restoreDirectory`, and the app restores them at start-up. Seed it before launch.

## 4 · Staying off the person's screen

⛔ **Over Remote Desktop with one screen, a normally launched harness window lands on the person's
screen and takes the focus.** The harnesses never coordinate-click (README lesson 4), but the
window still interrupts whoever is working.

⭐ **Run the app and the driver on a desktop of their own.** `CreateDesktopW(name, NULL, NULL, 0,
GENERIC_ALL, NULL)` makes a desktop in the session's window station, and `CreateProcessW` with
`STARTUPINFO.lpDesktop = "WinSta0\<name>"` starts a process on it. Nothing on it is ever shown.

- **The UIA driver must run on the same desktop as the app.** The UIA root is per-desktop, so start
  the driver script the same way and have it write its report to a file.
- **Patterns work there without the foreground.** `ExpandCollapse.Expand` on the scope combo,
  `SelectionItem.Select`, `Invoke` and the Win32 dialog messages above all worked.
- ⛔ **Hold the desktop handle until the app has attached.** A desktop is destroyed when its last
  handle closes and no thread is on it. A launcher that exited straight after `CreateProcessW` left
  the app to die in initialisation, with no log line and no event-log entry. Keep the launcher alive
  until the app's own log shows its first `[App.Nav]` line.
- ⚠ **It is slower.** The same eight page dumps took 104 s there against 26 to 30 s on the visible
  desktop, about 3.5 times as long.
- ⚠ **Bound every run.** A native dialog nobody answers blocks invisibly. Wait with a timeout and
  terminate the process at the bound.
- **Pass the app's environment explicitly.** `CreateProcessW` takes a Unicode environment block
  (`CREATE_UNICODE_ENVIRONMENT`), sorted by name ignoring case, which is where `CLAUDE_CONFIG_DIR`
  goes.

## 5 · Smaller traps met on the way

- **Wait for the app before the first walk.** A walk started while the window existed but its
  content did not returned an empty list. Under `Set-StrictMode -Version Latest` the `$null` that
  came back then threw on `.Name`. Wait for the *Settings navigation* tree first.
- **`Get-Command pwsh` can return two paths**, the App Execution Alias and its target. Joined into one
  command line they make `CreateProcessW` fail with error 2. Use `[Environment]::ProcessPath`.
- **`.FullName` on an empty array throws under strict mode** (PowerShell trap 14). Write
  `@($items | ForEach-Object FullName)`.
- **`Select()` can throw "Unrecognized error"** on an element from a walk that has gone stale. This
  is gap G4 again; re-walk and retry.
- **A backup asks "Include API credentials?" in a modal** (README lesson 5). An unattended run must
  answer it with *Omit credentials*, or it waits for ever with no archive written.

## 6 · What `CLAUDE_CONFIG_DIR` does not move

A scratch home isolates `~/.claude` and nothing else. ⛔ `~/.claude.json`
(`ClaudePaths.ClaudeJsonPath`, from `PlatformPaths.UserProfile`) and the Desktop config under
`%APPDATA%\Claude` stay the tester's own. So:

- **every backup archives the tester's live `~/.claude.json` and Desktop config**, so treat such an
  archive as private and delete it after use;
- **a restore of an app-made archive would overwrite them.** Restore from a copy with
  `ClaudeCode/claude.json` and `ClaudeDesktop/*` removed, and `ClaudeDesktop` taken out of the
  manifest's `clients`. `RestoreEngine` restores only the entries an archive holds, and deletes
  nothing but its own `.pre-restore-*` sidecars;
- **applying a profile writes `mcpServers` into the live `~/.claude.json`**
  (`ProfileEngine.ApplyProfileToLiveAsync`). Export and import touch only the profile directory and
  the export file.
