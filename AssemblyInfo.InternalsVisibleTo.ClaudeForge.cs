// AssemblyInfo.InternalsVisibleTo.ClaudeForge.cs — ClaudeForge's friend grants.
//
// ══ WHY THIS FILE EXISTS ══
//
// Every ClaudeForge project, src and tests, links this ONE file, so ClaudeForge's whole grant set
// is read and edited in one place. It is LINKED, never copied: see the
// <Compile Include="../../AssemblyInfo.InternalsVisibleTo.ClaudeForge.cs" /> item in each project,
// a RELATIVE path with forward slashes so the Linux and macOS builds resolve it as Windows does.
// The AgentForge family links AssemblyInfo.InternalsVisibleTo.AgentForge.cs instead (plans/00011
// decision 7).
//
// ⚠ IT IS COMPILED INTO EVERY CLAUDEFORGE ASSEMBLY, so each of them grants internals to every name
// below. `internal` means PRODUCT-internal here: if a member must not cross an assembly boundary,
// make it private.
//
// ⛔ ONLY CLAUDEFORGE NAMES. AgentForge never references ClaudeForge (AssemblyLayeringTests), so a
// grant to an AgentForge assembly would reach nothing; SharedFriendGrantsTests rejects one.
//
// ⚠ A NAME HERE IS AN ASSEMBLY NAME (`ClaudeForge.Sdk.Claude`), NOT A ROOT NAMESPACE
// (`Bennewitz.Ninja.ClaudeForge.Sdk.Claude`). The namespace form compiles, ships, and grants
// NOTHING.

using System.Runtime.CompilerServices;

// ── The product halves and the app ───────────────────────────────────────────────────────────
[assembly: InternalsVisibleTo("ClaudeForge")]
[assembly: InternalsVisibleTo("ClaudeForge.AvaloniaUI")]
[assembly: InternalsVisibleTo("ClaudeForge.Sdk.Claude")]

// ── Test projects ────────────────────────────────────────────────────────────────────────────
[assembly: InternalsVisibleTo("ClaudeForge.AvaloniaUI.Tests")]
[assembly: InternalsVisibleTo("ClaudeForge.Headless.Tests")]
[assembly: InternalsVisibleTo("ClaudeForge.Sdk.Claude.Tests")]
[assembly: InternalsVisibleTo("ClaudeForge.Tests")]

// ══ WHAT THE GRANTS ARE FOR ══════════════════════════════════════════════════════════════════
//
//   ⏳ ClaudeCodeClient / ClaudeDesktopClient.FromExistingWorkspace — RETIRE WITH THE 4.3.7 WRAP
//       PATH. The GUI wraps a pre-loaded SettingsWorkspace to share state with the SDK, and
//       ClaudeForge.Tests uses the same overload to wrap an in-memory workspace without disk I/O.
