# AGENTS.md — `tests/`

The test projects, xUnit v3 on Microsoft.Testing.Platform. The rules for changing them are in the root
[`AGENTS.md`](../AGENTS.md); this file is what to read first.

| Path | What it covers |
|---|---|
| `ClaudeForge.Tests/` | The app without a headless session, and the architecture and markup guards |
| `ClaudeForge.Headless.Tests/` | Everything that dispatches on the Avalonia headless session |
| `ClaudeForge.AvaloniaUI.Tests/`, `ClaudeForge.Sdk.Claude.Tests/` | The Claude-specific libraries |
| `AgentForge.*`, `Shared/` | ⛔ Frozen: they change only in the AgentForge repository (`plans/00011`) |

## Before you change a test here

**Before changing a test that drives the UI,** list the sections of the
[drivable-UI guide](https://github.com/JanusMael/Bennewitz.Ninja.Inspections/blob/main/docs/ai-drivable-ui.md),
then read the ones that bear on it:
`curl -fsSL https://raw.githubusercontent.com/JanusMael/Bennewitz.Ninja.Inspections/main/docs/ai-drivable-ui.md | grep -n '^## '`

Run in Bash, the command prints from GitHub and saves nothing. With `sed -n '<first>,<last>p'` in
place of the `grep`, it prints a section. A checkout of
[Inspections](https://github.com/JanusMael/Bennewitz.Ninja.Inspections) serves as well. A tool that
reads web pages does not: it answers with a summary, and cuts a long file short.
