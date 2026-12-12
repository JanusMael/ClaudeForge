// AssemblyInfo.InternalsVisibleTo.AgentForge.cs — the AgentForge family's friend grants.
//
// ══ WHY THIS FILE EXISTS ══
//
// Every AgentForge.* project, src and tests, links this ONE file, so the family's whole grant set
// is read and edited in one place. It is LINKED, never copied: see the
// <Compile Include="../../AssemblyInfo.InternalsVisibleTo.AgentForge.cs" /> item in each project,
// a RELATIVE path with forward slashes so the Linux and macOS builds resolve it as Windows does.
// ClaudeForge's projects link AssemblyInfo.InternalsVisibleTo.ClaudeForge.cs instead (plans/00011
// decision 7).
//
// ⚠ IT IS COMPILED INTO EVERY AGENTFORGE ASSEMBLY, so each of them grants internals to every name
// below. `internal` means FAMILY-internal here: if a member must not cross an assembly boundary,
// make it private.
//
// ⛔ AGENTFORGE GRANTS TO AGENTFORGE, AND OUTSIDE IT ONLY TO THE NAMED CLAUDEFORGE TEST ASSEMBLIES.
// No ClaudeForge product assembly is ever named here: a product reaching AgentForge internals is
// the coupling plans/00011 removes before the family moves to its own repository.
// SharedFriendGrantsTests fails on any other outside name; widen its allow-list only for a seam
// the plan's decision 6 table names.
//
// ⚠ A NAME HERE IS AN ASSEMBLY NAME (`AgentForge.Core`), NOT A ROOT NAMESPACE
// (`Bennewitz.Ninja.AgentForge.Core`). The namespace form compiles, ships, and grants NOTHING.
//
// ⚠ NOT STRONG-NAMED, and these assemblies ship as NuGet packages. An unsigned InternalsVisibleTo
// is satisfied by any assembly that calls itself by the right name, so the grants travel with the
// packages.

using System.Runtime.CompilerServices;

// ── The family: shipping libraries ───────────────────────────────────────────────────────────
[assembly: InternalsVisibleTo("AgentForge.Abstractions")]
[assembly: InternalsVisibleTo("AgentForge.Artifacts")]
[assembly: InternalsVisibleTo("AgentForge.AvaloniaUI.Shell")]
[assembly: InternalsVisibleTo("AgentForge.Core")]
[assembly: InternalsVisibleTo("AgentForge.Sdk")]
[assembly: InternalsVisibleTo("AgentForge.Sdk.Raw")]

// ── The family: test projects ────────────────────────────────────────────────────────────────
[assembly: InternalsVisibleTo("AgentForge.Artifacts.Tests")]
[assembly: InternalsVisibleTo("AgentForge.AvaloniaUI.Shell.Tests")]
[assembly: InternalsVisibleTo("AgentForge.Core.Tests")]
[assembly: InternalsVisibleTo("AgentForge.Sdk.Tests")]

// ── Outside the family: ClaudeForge test assemblies, for Claude-data seams only ───────────────
// ⓘ Each exists because a test drives an AgentForge seam with Claude's own data, which AgentForge's
// tests cannot hold (plans/00011 decision 6, step 2).
//
//   ClaudeForge.Sdk.Claude.Tests — AgentForge.Core's SchemaRegistry: TryReadBundledBytesMerged,
//       OverlayFileNameFor and TestAppBaseDirOverride, over Claude's bundled schemas and overlay.
//   ClaudeForge.Tests — AgentForge.AvaloniaUI.Shell's SearchViewModel.ExecuteSearch, over Claude's
//       pinned search rows. It is internal because the public surface is the DEBOUNCED SearchQuery
//       property, which a unit test cannot drive through the UI dispatcher.
[assembly: InternalsVisibleTo("ClaudeForge.Sdk.Claude.Tests")]
[assembly: InternalsVisibleTo("ClaudeForge.Tests")]

// ══ WHAT THE FAMILY'S GRANTS ARE FOR ═════════════════════════════════════════════════════════
//
// Read this as "which internals are load-bearing across AgentForge assemblies, and why".
//
//   AgentConfigClientCore.GetEffectiveNode / GetScopeValue / ComputeEffectiveSnapshot /
//   GetLayeredValueSnapshot / SnapshotDirtyDocuments / WorkspaceForGui, McpServer.PreservedFields
//       Internal because they expose JsonNode or a mutable SettingsWorkspace, which the public
//       SDK surface keeps out. AgentForge.Sdk.Raw re-exposes them as extension members for
//       consumers that need them; the Shell reads the dirty-document snapshot for its save dialog.
//   BackupJsonContext — the tests exercise the exact serialisation path production uses under
//       trimming, which means reaching the internal context rather than a stand-in.
