# AGENTS.md — `src/`

The shipped code. The rules for changing it are in the root [`AGENTS.md`](../AGENTS.md); this file is
what to read first.

| Path | What it is |
|---|---|
| `ClaudeForge/` | The app. Guides: [`ViewModels/`](ClaudeForge/ViewModels/AGENTS.md) and [`ViewModels/Editors/`](ClaudeForge/ViewModels/Editors/AGENTS.md) |
| `ClaudeForge.Sdk.Claude/` | The Claude half of the SDK. [Guide](ClaudeForge.Sdk.Claude/AGENTS.md) |
| `ClaudeForge.AvaloniaUI/` | Claude's own views and controls |
| `AgentForge.*` | The product-neutral libraries. ⛔ Frozen: they change only in the AgentForge repository (`plans/00011`) |
| `publish/` | The publish and smoke scripts |

## Before you change code here

List the entries of the list that covers the change, then read the ones that bear on it. Much of what
they hold builds, passes its tests and fails without a word.

- **Before changing a view or a binding,** the
  [Avalonia gotchas](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/avalonia-gotchas.md):
  `curl -fsSL https://raw.githubusercontent.com/JanusMael/Bennewitz.Ninja.Inspections/main/docs/avalonia-gotchas.md | grep -n '^### '`
- **Before changing code that handles events, timers, tasks, files or Rx,** the
  [resilience list](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/exception-resilience.md):
  `curl -fsSL https://raw.githubusercontent.com/JanusMael/Bennewitz.Ninja.Inspections/main/docs/exception-resilience.md | grep -n '^### '`

Run in Bash, each command prints from GitHub and saves nothing. With `sed -n '<first>,<last>p'` in
place of the `grep`, it prints an entry. Where the `grep` prints nothing, the file is a table of files:
list the entries of those it names for what you are changing. A checkout of
[Inspections](https://github.com/JanusMael/Bennewitz.Ninja.Inspections) serves as well. A tool that
reads web pages does not: it answers with a summary, and cuts a long file short.
