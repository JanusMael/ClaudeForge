# 00011 — AgentForge moves to its own repository and nuget.org

> Status: **approved 2026-12-08**. Supersedes nothing. Follows
> [`plans/00008`](00008-agentforge-becomes-product-neutral.md), which named this plan `00009`
> before that number was taken.

Decided 2026-09-28 and made possible by `00008`: the `AgentForge.*` libraries leave this repository
for their own, are published to nuget.org by trusted publishing, and ClaudeForge consumes them from
there as it already consumes ScopedEditors, AppServices and JsonC. The model is
[`plans/00007`](00007-jsonc-moves-to-its-own-repository.md). This takes up what Templates'
`plans/00009` decision 7 left open when it kept AgentForge here: *"Going public is a separate, later
decision."*

## Measured (`00008` step 17 on `main` at `3ec6e73e`, 2026-12-07; internals re-measured 2026-12-08)

| Fact | Evidence |
|---|---|
| AgentForge knows nothing about Claude | `00008` is complete. Its three guards in `ProductNeutralityTests` (words, manifest resources, ladder and catalog constructions) have no allow-list |
| **ClaudeForge reaches 25 AgentForge internals, and needs 14 of them in product code** | The per-consumer `InternalsVisibleTo` probe, in two passes. Pass 1 denied the grants; it said 21 and 7, but a consumer whose *declarations* fail never has its method bodies compiled, so it undercounted. Pass 2 also made every internal AgentForge *type* public (`-p:RunAnalyzers=false`; control builds 0 errors before and after), which reached the bodies. **Product, `ClaudeForge.Sdk.Claude`:** `AgentConfigClientCore.GetScopeValue` and `.GetEffectiveNode`, `LazyReadOnlyList<T>`, `BackupClient`, `LinearRegex`, `SchemaRegistry.ApplyMergePatch`. **Product, `ClaudeForge`:** `DirtyDocumentSnapshot` and `SnapshotDirtyDocuments`, `GetLayeredValueSnapshot`, `ComputeEffectiveSnapshot`, `AllDefinedKeysSnapshot`, `WorkspaceForGui`, `JsonDiff`, `McpServer.PreservedFields`. Of those 14, **six carry `JsonNode`/`JsonObject`** (`GetScopeValue`, `GetEffectiveNode`, `ComputeEffectiveSnapshot`, `DirtyDocumentSnapshot`, `JsonDiff.Compute`, `PreservedFields`), and `WorkspaceForGui` hands out the live mutable `SettingsWorkspace`. **Tests only:** 11, in `ClaudeForge.Tests`, `ClaudeForge.Sdk.Claude.Tests` and `ClaudeForge.Headless.Tests`. `ClaudeForge.AvaloniaUI` and its tests: none |
| `AgentForge.Sdk` keeps JSON types off its public surface on purpose | `plans/00010` decision 6, enforced by CodeQuality `BNCQ1002` (on in `AgentForge.Sdk` only) and `AssemblyQualityTests`' `BNAQ1002` (Sdk only). `DirtyDocumentSnapshot`'s own remarks say promoting it would violate the latter |
| Coordinated releases would be rare | Of the 25 pull requests since 2026-09-29 that touched AgentForge outside `00008` itself, 3 (12%) changed an API that ClaudeForge calls (#108, #143, #144). 13 touched AgentForge alone; 7 were dependency or analyzer sweeps that each repository runs on its own; 2 changed Claude data that has since left |
| Its dependencies are all on nuget.org | Avalonia, CommunityToolkit.Mvvm, JsonSchema.Net, Serilog, ScopedEditors, AppServices, JsonC |
| The ids are free on nuget.org | `api.nuget.org/v3-flatcontainer/bennewitz.ninja.agentforge.{abstractions,artifacts,core,sdk,avaloniaui.shell,sdk.raw}/index.json` → 404, all six |
| Public surface | `PublicSurface/AgentForge.*.txt`: 2,175 lines over five baselines |
| Its tests already stand alone | `AgentForge.Core.Tests`, `.Sdk.Tests`, `.Artifacts.Tests` and `.AvaloniaUI.Shell.Tests` reference no ClaudeForge project (`AssemblyLayeringTests`); Shell's coverage from its own tests reaches what `ClaudeForge.Tests` gave it (`00008` step 15) |
| It has no XAML | No `.axaml` under `src/AgentForge.*`, so the Roslyn trim analyser sees all of it and no ILLink trim job is needed, unlike ScopedEditors' `trimcheck/` |
| What names it here | The reference switch in the root `Directory.Build.targets`, `Directory.Build.props`, `nuget.config`, `ClaudeForge.slnx`, `AssemblyInfo.InternalsVisibleTo.cs`; 8 guards; 3 scripts, `release-packages.yml`, three `ci.yml` jobs and `release.yml`'s feed credentials; about 20 documents. Listed in `PROGRESS.md`, step 17 |

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | Repository **`JanusMael/Bennewitz.Ninja.AgentForge`**, without families, generated with `bbpkg -n AgentForge` from the **current Templates release** (`2026.4.1204` today): six projects under `src/` (the five here plus `AgentForge.Sdk.Raw`, decision 16), the four test projects under `tests/`, and the template's `tests/AgentForge.Tests` kept as the packaging-test project. The generated `src/AgentForge` stem is deleted | The family's way to start a repository, carrying the conventions check, CI and the trusted-publishing workflow. The precedent for one repository without families shipping several ids is AppServices before it joined AppKit (five ids) |
| 2 | **Fresh history**; the first commit names the Templates release it was generated from and the commit of this repository it was taken from | `00007` decision 2, for the same reasons. JsonC's first commit, `c5e3898`, is the form |
| 3 | **Names unchanged:** package ids `Bennewitz.Ninja.AgentForge.*`, assemblies `AgentForge.*`, namespaces as they are, `net10.0` | ClaudeForge changes nothing but the source of the packages |
| 4 | The first nuget.org version is **later than the last one on the GitHub feed** (`2026.4.1206` today) | No version may exist on two feeds with different bytes (`00007` decision 4). `release-target.cs` checks nuget.org by default, and reaching the GitHub feed needs a token, so this is checked by hand at step 9 |
| 5 | **One trusted-publishing policy**, glob pattern **`Bennewitz.Ninja.AgentForge.*`** | nuget.org scopes one key to one matching policy; two policies for one workflow reject the second package after the first has published permanently. The dot before the wildcard keeps the policy from authorising a bare-stem id, ScopedEditors' rule |
| 6 | **ClaudeForge stops reaching AgentForge internals before anything moves.** Of the 14 product members, the 6 that carry no JSON and no live workspace become **public where they are**, each with documentation and a reviewed public-surface diff: `LazyReadOnlyList<T>`, `BackupClient`, `LinearRegex`, `SchemaRegistry.ApplyMergePatch` (in `AgentForge.Core`, where JSON types are allowed), `GetLayeredValueSnapshot` and `AllDefinedKeysSnapshot`. The other 8 — `GetScopeValue`, `GetEffectiveNode`, `ComputeEffectiveSnapshot`, `SnapshotDirtyDocuments`, `DirtyDocumentSnapshot`, `JsonDiff`, `McpServer.PreservedFields` and `WorkspaceForGui` — **stay internal in `AgentForge.Sdk`** and are reached through `AgentForge.Sdk.Raw` (decision 16). The 11 test-only members are not made public. A test that reaches one to test AgentForge **moves into AgentForge's own test projects**, rewritten on the neutral test product, or is **deleted** where Shell's tests already cover the same member. A test that reaches one as a **seam for Claude's own data or paths** (for example `PlatformPaths.TestAppBaseDirOverride`, `SchemaRegistry.TryReadBundledBytesMerged` and `.OverlayFileNameFor` in `ClaudeForge.Sdk.Claude.Tests`) stays here and keeps it through a **test-only grant** (decision 7). Step 2's pull request carries a table of all 11 and each one's fate | A grant across two repositories to product code is a contract nobody can see. What a product SDK needs from AgentForge is the packages' audience; the test-only members are not. Moving a Claude-data test into AgentForge is impossible, since AgentForge holds no Claude data, and deleting it loses Claude coverage. AppKit already grants `ClaudeForge.Tests` this way |
| 7 | **AgentForge grants to AgentForge, and outside it only to ClaudeForge test assemblies.** Here, before the move: the linked grants file splits in two, and `SharedFriendGrantsTests` fails if an `AgentForge.*` assembly grants to anything outside the family other than a named ClaudeForge test assembly (a name ending `.Tests`) that decision 6's table needs. There: the grants file is written by `repo-conventions grants`, and `AssemblyInfo.InternalsVisibleTo.External.cs` holds those test grants and nothing else. `check` stops any grant outside those two files. AssemblyQuality's `BNAQ1005` checks the granted *names* against an allow-list, and the moved `AssemblyQualityTests` builds that list from project names on disk, which the ClaudeForge test assemblies are not. So at step 4 its allow-list becomes the project names plus an explicit list of ClaudeForge test assemblies kept in one file of its own, which a test in `tests/AgentForge.Tests` also reads to fail on any External grant outside that list | A guard that holds while both sides are still in one repository makes the move a change of source only, and the build after the split its proof. The new repository then enforces the same rule with the family's own tooling |
| 8 | **Guards follow what they guard.** `ProductNeutralityTests`, the AgentForge half of `AssemblyQualityTests`, and `PublicSurfaceBaselineTests` with the `PublicSurface/AgentForge.*.txt` baselines (six, once `AgentForge.Sdk.Raw` has one) move into AgentForge's test projects before the move. What stays here is rescoped at step 10, where it would otherwise fail on an empty `src/AgentForge.*`: `AssemblyQualityTests`' discovery stops requiring `AgentForge.Sdk` and two packable projects, and keeps `BNAQ1006` over the AgentForge DLLs the packages put in its output; `SharedFriendGrantsTests` drops its AgentForge-file assertion along with that file. `AssemblyLayeringTests` keeps only its ClaudeForge half: the repository boundary enforces the other. `InjectedPathSeamTests` stops reading AgentForge's source. The AgentForge half of `PackageMetadataTests` does **not** move: it asserts this repository's packaging shape (`PackageId` derived in `src/Directory.Build.props`, `src/PACKAGE-README.md`, the reference switch), which the new repository does not have. The template's packaging tests and `check`'s props rules cover that ground there, and the half retires at step 10. `XamlQualityRuleGuardsTests` stays and keeps working: it loads `AgentForge.*.dll` from its test output, which the packages fill. `GuardRawHexInViewModels` is carried as an **xunit test** in `AgentForge.AvaloniaUI.Shell.Tests/Architecture/`, over Shell's 7 view-models; this repository keeps its target. `GuardUnusedResxKeys` stays here only: no AgentForge project has `Localization/Strings.resx`, so there it would check nothing | A guard left here would scan a directory that no longer exists, and pass. ScopedEditors' markup guards moved to AppKit as xunit tests (`7aa3eed`, `3ad36b9`), which canary like any test and avoid the intermittent RoslynCodeTaskFactory failure this repository records. Inspections decided on 2026-12-08 that CodeQuality takes both guards as rules, in its plan `00018`. Until a CodeQuality release carries them this plan does not wait. The test, the target and the resx guard retire in a later change that adopts that release |
| 9 | **ClaudeForge consumes the packages from nuget.org**, at an `AgentForgeVersion` property in the root `Directory.Build.props` | The pattern of `ScopedEditorsVersion` and `JsonCVersion`. No published package depends on AgentForge, so nothing needs the GitHub route that `00007` decision 7 kept for a while |
| 10 | **The two-mode machinery retires with the last shared project.** That covers:<br>• the `UseSharedPackages` switch, `_PackableSharedProject`, `ValidateSharedPackageVersion` and `GuardShippingPublishUsesPackages`;<br>• `ShippingPublishModeTests` and `PackageVersionLockstepTests`, which guard that machinery and would pass vacuously without it;<br>• `scripts/package-canary.ps1`, `Publish-Packages.ps1` and `verify-feed-restore.ps1`;<br>• `release-packages.yml`, and the canary, Feed Restore and Published Version jobs;<br>• `release.yml`'s `packages: read` permission and its three `NuGetPackageSourceCredentials_github` blocks;<br>• `-p:AllowProjectReferencePublish=true` in `ci.yml`'s trim-check and `Smoke-PublishedBinary.ps1`, which does nothing once its guard is gone;<br>• `Publish-Rid.ps1`'s `-p:UseSharedPackages=true`, `publish.ps1`'s clearing of the local feed, and the `SharedPackageVersion` pin in the root `Directory.Build.props`;<br>• `nuget.config`'s `github` and `localfeed` sources, which then map nothing | Each exists to keep a project reference and a package reference to the same code apart, or to reach the authenticated feed that holds the packages. With no shared project left there is one mode, a credential-free clone restores everything, and a check that cannot fail is noise |
| 11 | The GitHub feed's AgentForge versions are **left as they are** | Immutable history. Released app tags were built from them |
| 12 | **AgentForge's dependency pins are ClaudeForge's floors.** The new repository starts pinned no higher than ClaudeForge at the provenance commit (Avalonia, AppServices, ScopedEditors, JsonC and the rest), and a later raise there means the same raise here | A package's dependency versions are minimums for its consumer; going below one is `NU1605`, an error under warnings-as-errors. ScopedEditors recorded this for Avalonia 12.1.3 |
| 13 | **The new repository builds and tests on ubuntu, windows and macos**, as AppKit does; `requiredChecks` are the per-OS build checks plus `pack` and `conventions` | AgentForge has OS-specific code (`RestoreEngine`, `BackupEngine`, `PlatformInfo`) with Windows- and macOS-only test branches, tested on all three here today. `bbpkg`'s ubuntu-only CI would let an OS-only failure reach a permanent release first |
| 14 | **All six packages ship XML documentation.** `GenerateDocumentationFile` is turned on for `AgentForge.Core`, `.Abstractions` and `.AvaloniaUI.Shell` here, in Phase A, and `AgentForge.Sdk.Raw` is created with it on | Only `Artifacts` and `Sdk` generate it today, and the first nuget.org release, with the newly public members, is permanent |
| 15 | **The new repository follows the family on dependency updates:** Dependabot security updates and vulnerability alerts from the baseline, no `dependabot.yml` version updates and no CodeQL workflow. Raises are done by hand | `bbpkg`, AppKit and JsonC ship neither file. Decision 12 makes every raise there a raise here, so raising on purpose rather than per Dependabot PR keeps the two in step |
| 16 | **A sixth package, `AgentForge.Sdk.Raw`, is the opt-in access below the typed SDK.** It references `AgentForge.Sdk`, nothing in AgentForge references it, and it reaches the 8 members of decision 6 through the family's own grant. It exposes them as public **extension members** on the Sdk types (`GetScopeValue`, `GetEffectiveNode`, `ComputeEffectiveSnapshot`, `SnapshotDirtyDocuments`, `McpServer.PreservedFields`, `WorkspaceForGui`) and declares the public types that carry JSON itself (the dirty-document snapshot and the JSON diff), converting from Sdk's internal ones where Sdk needs them. `WorkspaceForGui` is documented there as a migration artifact. `BNCQ1002` is off in this project, with that reason, and `BNAQ1002` stays scoped to `AgentForge.Sdk` | Keeps `00010` decision 6 whole: `AgentForge.Sdk`'s public surface stays free of JSON types, and a consumer who wants the raw layer asks for it by package. Any second product's SDK needs the same raw reads, so this is real API rather than a ClaudeForge hook. Typed replacements can later be added to `AgentForge.Sdk` and this package deprecated without a breaking change; they are a backlog item, not part of this plan |

**Dismissed:**

- *Join AppKit as a family.* Packable projects in one family may not reference another family's projects (Templates `plans/00009` decision 11, enforced by `check`), so AgentForge would consume ScopedEditors and AppServices as packages anyway, and AppKit would carry a fourth family's release cadence.
- *Keep the cross-repository grants to product assemblies* (`InternalsVisibleTo("ClaudeForge.Sdk.Claude")` in AgentForge); decision 7 keeps only test grants. This hides members of the packages' real API from their documentation and surface baselines, and couples AgentForge's internals to one consumer.
- *Make the JSON-typed members public on `AgentForge.Sdk` as a named exception.* Least work, but it reverses `00010` decision 6 on the packages' permanent first surface.
- *Design typed replacements before the move.* The cleanest surface, but six new APIs, rewrites of the accessors and editors that use them, and a behaviour risk on the unknown-field passthrough that stops user data being lost on save. It would widen this plan's scope and delay the move; it is the backlog item decision 16 leaves room for.
- *Make all 25 members public.* That would turn 11 test hooks into API that nuget.org consumers would see and that AgentForge would then have to keep.
- *Copy `LinearRegex` and `LazyReadOnlyList<T>` into `ClaudeForge.Sdk.Claude`.* `LinearRegex` carries the #108 timeout fix, and a copy forks it.
- *Keep the history with `git filter-repo`.* `00007` dismissed it for the same reasons.
- *Move first, cut the internals edge afterwards.* The first build would fail in both repositories at once.
- *Copy the raw-hex guard as an MSBuild target.* See decision 8.

## Scope

**In:** cutting ClaudeForge's reach into AgentForge internals, including the new `AgentForge.Sdk.Raw`
package; the guards that move with it; the new repository and its first nuget.org release;
ClaudeForge consuming it; removing `src/AgentForge.*`, `tests/AgentForge.*` and the two-mode
machinery from here; the documents that describe it.

**Out:**
- Any change to AgentForge's behaviour. Its source moves byte for byte apart from three things: step 1's visibility changes and the new `AgentForge.Sdk.Raw`; the `.csproj` edits the family's build requires (central package management drops `Version=`, and the grants file is linked by the root targets instead of by each project); and the findings the family's analyzers newly raise, which are `VSTHRD101`/`VSTHRD110` everywhere and CodeQuality on the tests. At the move each new finding is suppressed in the build files, by rule and project, and listed in the new repository's `PROGRESS.md`, so the source stays byte-identical and the provenance check can hold. Fixing them is that repository's first work after the move, not part of it.
- **Typed replacements for `AgentForge.Sdk.Raw`'s members.** Recorded as a backlog item in `PROGRESS.md` when this plan is approved, and carried into the new repository's `PROGRESS.md` at step 5. When they land, the matching `Raw` members are marked obsolete and later removed.
- Deleting GitHub-feed versions.
- The parked `feat/agentforge-opencodeforge` branch. When OpenCodeForge rejoins, it consumes the packages.

## Steps

Steps marked **(maintainer)** need your account: creating a repository, a nuget.org policy, a variable, a release.

A **test name** below means `Class.Method`, not the fully qualified name: moved tests keep their
`Bennewitz.Ninja.ClaudeForge.Tests.*` namespaces byte for byte, and the new repository writes no
`.trx` (its template has no report extension), so names on both sides come from each test
application's `--list-tests` output.

⚠ **ClaudeForge's `Published Version` job is red by design from step 1 until step 11 retires it,
and so is `Feed Restore` wherever it restores `AgentForge.Sdk.Raw` (`NU1101`).**
It runs the suite against the AgentForge DLLs at `SharedPackageVersion` `2026.4.1206`. Once step 1
changes the public surface, `PublicSurfaceBaselineTests` no longer matches those DLLs, and code that
reaches the 8 members through `AgentForge.Sdk.Raw` does not compile against a package set that has
no such id. Each Phase A pull request says so and names the expected failures; any other failure in
that job is real. The local package canary, which packs the working tree, stays green and is the
package-mode check until step 11.

### Phase A — cut the edge, here

1. **Product internals, `AgentForge.Sdk.Raw` and documentation.**
   - Make the 6 product members public where they are (decision 6), with documentation; read the public-surface diff in review.
   - Create `src/AgentForge.Sdk.Raw` (decision 16) with its public-surface baseline, add it to `ClaudeForge.slnx` and the grants file, and point `ClaudeForge.Sdk.Claude` and `ClaudeForge` at it for the 8 members.
   - Turn on `GenerateDocumentationFile` for `AgentForge.Core`, `.Abstractions` and `.AvaloniaUI.Shell` (decision 14), and document what `CS1591` then names. A gap left for later is scoped with a `NoWarn` on that project, with its reason, and never by turning the property off.
   - Add the backlog item for typed replacements to `PROGRESS.md`.

   *Verify:*
   - The probe, re-run by the method `PROGRESS.md` records (both passes), gives 0 errors for `ClaudeForge.Sdk.Claude` and `ClaudeForge`. Step 3's build is the definitive check.
   - `AgentForge.Sdk`'s public-surface diff adds no `JsonNode`, `JsonObject` or `SettingsWorkspace`, and `BNAQ1002` still passes on it.
   - Nothing in `src/AgentForge.*` references `AgentForge.Sdk.Raw` (`AssemblyLayeringTests`, extended to say so).
   - All six AgentForge projects emit an `.xml` beside their DLL.
   - Suite, package canary and a trimmed Release publish are green, with 0 IL warnings.
   - Boot smoke, with the MCP editor's unknown-field passthrough exercised: an MCP server entry carrying a field ClaudeForge does not model survives a save unchanged.
2. **Test internals.** Each test that reaches one of the 11 members has its fate recorded in the
   pull request's table (decision 6). It moves into AgentForge's own test projects on the neutral
   test product, is deleted where Shell's tests already cover the member, is rewritten through the
   public API, or keeps a Claude-data seam through a test-only grant. Tests that reached the 8
   members of decision 6 are repointed at `AgentForge.Sdk.Raw`.
   *Verify:* the probe gives 0 errors for `ClaudeForge.Sdk.Claude`, `ClaudeForge` and
   `ClaudeForge.AvaloniaUI`, and for each test consumer its remaining errors are exactly the table's
   granted seams. Test-name sets: every name that is gone either reappears in an `AgentForge.*`
   test project or has a covering Shell test named in the pull request.
3. **Grants.** Split `AssemblyInfo.InternalsVisibleTo.cs` and extend `SharedFriendGrantsTests`
   (decision 7).
   *Verify:* the solution builds with AgentForge granting nothing outside its family except the
   table's ClaudeForge test assemblies, which proves steps 1 and 2. Canary: add a grant to
   `ClaudeForge.Sdk.Claude`, a product assembly, to the AgentForge file and watch the guard fail.
4. **Guards move** (decision 8), the raw-hex guard included, as a test in Shell's tests.
   *Verify:* the guards' test names are the same before and after, plus the new raw-hex test. Each
   moved guard is canaried once in its new project by reintroducing what it forbids.

### Phase B — the new repository

5. **Install and generate.** Generate with `bbpkg -n AgentForge --RepoOwner JanusMael` from the
   current Templates release; without `--RepoOwner` the URLs say `REPO_OWNER` and `check --offline`
   cannot notice. Delete `src/AgentForge` and its `packages.push` line, and put the six ids there,
   `Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell` **first**: the release pushes in that order, so if
   the policy's glob does not match an id with further dots, the first push fails with `403` before
   anything is permanent. Add `*.zip binary` to `.gitattributes`, which the template lacks and the
   frozen backup fixtures need. Fill it with:
   - `src/AgentForge.*` and `tests/AgentForge.*`;
   - `tests/Shared/NeutralTestProduct.cs` and `NeutralTestArtifactLayout.cs`, which only AgentForge's tests link and which therefore move;
   - a copy of `tests/Shared/MessageAssert.cs`, which `tests/Directory.Build.props` links into every test project on both sides, so each repository keeps one.

   `tests/AgentForge.Tests` references all six `src/` projects, so the template's `TrimmableTests`
   reads all six. `ci.yml`'s build job runs on ubuntu, windows and macos (decision 13). Its
   `AssemblyQualityTests` is replaced by the half step 4 moved: the template's reads
   `typeof(Greeting)`, which goes with the stem, and runs `BNAQ1002` on every assembly, where this
   repository limits it to `AgentForge.Sdk` on purpose. Set `PackageId` in each `.csproj`. Run
   `repo-conventions grants`. Carry the typed-replacements backlog item into the new repository's
   `PROGRESS.md`.

   **Carry the build, not just the source.** List every property, analyzer setting, severity and
   target that this repository's root and `src/` `Directory.Build.props`, root
   `Directory.Build.targets`, `tests/Directory.Build.props` and the `.editorconfig` files apply to an
   AgentForge project. `src/.editorconfig` raises `BNCQ1001` to a warning, which is off by default.
   Each is carried, or recorded in the new repository's `PROGRESS.md` as dropped, with the reason.
   Already known:
   - **Carried:** `IsTrimmable`, `EnableTrimAnalyzer`, the CodeQuality rule settings, AutoVersioning, `MSBuildWarningsAsErrors` `MSB9008`.
   - **Becomes `<PackageVersion>` items in `Directory.Packages.props`:** the dependency versions, both the properties (`ScopedEditorsVersion`, `AppServicesVersion`, `JsonCVersion`) and the inline ones (JsonSchema.Net, Serilog and the rest), pinned no higher than here (decision 12).
   - **Dropped:** `IsContinuousIntegration`, which `check` requires unset; the target that sets `PackageVersion` from `AutoPackageVersion`, because the family's release packs the tag's version and pushes each id by that exact name; `GuardUnusedResxKeys` (decision 8).

   The new repository's `PROGRESS.md` records the Templates release it was generated from, because a
   later template sync moves pins only and never brings in a file the template gained since.

   **From the provenance commit on, `src/AgentForge.*`, `tests/AgentForge.*` and `tests/Shared/`
   are frozen here** until step 10 removes them. A change they need lands in the new repository
   instead. That includes the Dependabot pull requests this repository will keep opening against
   those paths: one that touches only those paths is closed and its bump made there by hand; a
   grouped one that spans both sides is taken for ClaudeForge's side only. The root pins that
   AgentForge also builds against here (`AppServicesVersion`, `ScopedEditorsVersion`,
   `JsonCVersion`, Avalonia) may only move upward during the freeze (decision 12). Step 12's
   empty-diff check is what enforces the freeze.
   *Verify:*
   - 0 warnings.
   - **Every moved file except `*.csproj` is byte-identical** to this repository's at the provenance commit, compared by git blob id (`git ls-files -s`) rather than working-tree hashes, since the two repositories check text out with different line endings. Each `.csproj` diff does only these things: drops `Version=` attributes and the grants link; drops what belongs to this repository's two reference modes, such as `AgentForge.Core.Tests`' `UseSharedPackages` condition and the comments that explain it; adds `PackageId` and the suppressions the Scope names.
   - For each project, the evaluated values of `PackageId`, `AssemblyProduct`, `RootNamespace`, `IsTrimmable`, `EnableTrimAnalyzer`, `GenerateDocumentationFile` and `DebugType` match between the two repositories (`dotnet msbuild -getProperty`).
   - The resolved package versions in each project's `project.assets.json` match.
   - `RepositoryUrl` and `PackageProjectUrl` evaluate to `https://github.com/JanusMael/Bennewitz.Ninja.AgentForge`.
   - The new repository's analyzer set contains this repository's for each project, and the severities carry: canary a defaulted `CancellationToken` in `AgentForge.Core`, and the build fails on `BNCQ1001`.
   - Test names are exactly the four projects' names here plus `tests/AgentForge.Tests`' packaging tests and its External-grants test.
   - `repo-conventions check --offline` passes, which also settles that every `Bennewitz.Ninja.*` package in the restore graph carries the trimmable mark.

6. **(maintainer)** Create `JanusMael/Bennewitz.Ninja.AgentForge` and push `main`.
7. **Conventions.** `.github/repository.json` with a non-empty `description`, topics including
   `csharp`, `dotnet`, `nuget` and `avalonia`, and `requiredChecks` set to the three per-OS build
   checks plus `pack` and `conventions`, matching `ci.yml`'s job names (decision 13). Replace the
   `bbpkg:` markers in the root `README.md`, `AGENTS.md` and `PROGRESS.md`, and in the `src/`,
   `tests/` and `docs/` `AGENTS.md`. `README.md` is all six packages' nuget.org page, so it
   describes AgentForge, says what `AgentForge.Sdk.Raw` is for and when not to use it, and its links
   are absolute.
   **(maintainer)** `apply`, which creates the `main` and `release-tags` rulesets, then
   `check --admin`.
   *Verify:* the `conventions` job is green.
8. **(maintainer)** One trusted-publishing policy, `Bennewitz.Ninja.AgentForge.*`, environment blank,
   allowed to publish new packages (decision 5). Set the repository **variable** `NUGET_USER` to the
   nuget.org profile name of whoever created the policy:
   `gh variable set NUGET_USER --repo JanusMael/Bennewitz.Ninja.AgentForge`.
   *Verify:* a preflight run of `release.yml` with a blank version logs in. That proves the login
   only; the six ids are compared against the glob by eye.
9. **(maintainer)** The first release, on a day after the last GitHub-feed version: the tag's version
   is later than `2026.4.1206`, checked by hand (decision 4). The tagged commit has the three per-OS
   build checks, `pack` and `conventions` green, because the release workflow itself builds and
   tests on ubuntu only and does not look at CI. It is irreversible: the ids, the metadata and the
   newly public members become permanent. So before tagging, pack locally and read each `.nuspec`.
   `RepositoryUrl` and `PackageProjectUrl` must name the new repository; today they say
   `JanusMael/ClaudeForge` here (`src/Directory.Build.props`), and in the new repository they come
   from its root `Directory.Build.props`. Before the policy is relied on, confirm from nuget.org's
   documentation that its `*` matches an id with further dots after the prefix
   (`Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell`), because the preflight cannot tell. The readme,
   licence and description must not describe ClaudeForge. ⚠ `AgentForge.Core` keeps five Claude wire
   strings on purpose — `includesClaudeCode`, `includesClaudeDesktop`, `ClaudeCode` and
   `ClaudeDesktop` in `ExportManifest.cs`, `_claudeforge_sanitization_error` in
   `BackupJsonContext.cs` — so that v1 exports still read; they are not to be "fixed" before the tag.
   *Verify against nuget.org itself:* all six ids list the version, and each `.nupkg`'s DLL carries
   the stamp and `IsTrimmable`. A green workflow does not count.

### Phase C — consume it, here

10. **Consume and remove.** `AgentForgeVersion` and `PackageReference`s; `nuget.config` routes
    `Bennewitz.Ninja.AgentForge.*` to nuget.org only; `src/AgentForge.*`, `tests/AgentForge.*`, the two
    `tests/Shared/Neutral*.cs` files, their `ClaudeForge.slnx` entries and the AgentForge grants
    file go.
11. **Retire the two modes** (decision 10).
12. **Documents.** `CLAUDE.md`'s *package layer* and *assemblies layer* sections, `AGENTS.md`,
    `CONTRIBUTING.md`, `src/PACKAGE-README.md`, `TRIMMING.md` and the rest that step 17 lists.
    Steps 10–12 land as **one pull request**. Removing the shared projects without retiring the
    switch leaves a package canary with nothing to pack, and guards that compare the switch
    against an empty packable set.
    *Verify for 10–12:*
    - Before removing anything, `git diff <provenance>..HEAD -- src/AgentForge.* tests/AgentForge.* tests/Shared` is empty, so nothing landed here after the copy.
    - Build with 0 warnings, and no `NU1605` from the restore (decision 12).
    - The suite is exactly the old total minus the four moved projects' tests, the two retired guards, the AgentForge half of `PackageMetadataTests` and the rescoped tests that decision 8 names, each listed in the pull request, with no other name gone.
    - A trimmed Release publish of every RID has 0 IL warnings.
    - CI is all green.
    - The restore log shows all six AgentForge ids coming from nuget.org.
    - A restore and a one-RID `Publish-Rid.ps1` run with no `NuGetPackageSourceCredentials_github` set both succeed. That is the path `release.yml` takes once its credentials are gone (decision 10), checked before an app release rather than by one.
    - Boot smoke.
    - Canary `BuildFilePathIntegrityTests` with a forward-slash `ProjectReference` to the deleted `src/AgentForge.Core/AgentForge.Core.csproj`. The guard is known to miss backslash paths.
13. **(maintainer)** The next app release is built from the nuget.org packages.
    *Verify:* run the shipped binary, as the release checklist already requires.
