# Model catalog — `model` / `effortLevel` / `permissions.defaultMode`

The allowed values for these three inter-related settings, and the rules tying
them together, live in **one bundled config file** rather than scattered
hardcoded lists. This doc is the canonical reference for the data, the SDK
contract, the editor behavior, and how the file is kept honest.

## Why

`model`, `effortLevel`, and `permissions.defaultMode` are not independent:

- A model determines which effort levels are valid — **Opus 4.6 / Sonnet 4.6
  don't support `xhigh`**; **Haiku exposes no effort at all**; `max` is
  **session-only** (never persisted to `settings.json`); `[1m]` is a *suffix*,
  not a separate model.
- **Ultracode is not an effort level, and the catalog does not carry it.**
  Claude Code's settings schema has no enum containing `ultracode`. It is the
  prompt keyword that starts a dynamic workflow (`workflowKeywordTriggerEnabled`,
  beside `disableWorkflows` and `workflowSizeGuideline`), and while it runs the
  effort *"reports as xhigh"*. Claude Desktop shows it as a toggle beside the
  effort list. The catalog had it as a sixth level above `max` until
  `plans/00010`; its JSON schema now rejects the id.
- `permissions.defaultMode = auto` is **gated**: it needs an auto-capable model
  (Opus 4.6+/Sonnet 4.6+) and is silently ignored outside **User** scope.

Encoding these relationships once, as data, lets every editor stay consistent
and lets the lists evolve without touching view-model code.

## Layers (SDK-first)

```
ClaudeForge.Sdk.Claude/Assets/ModelCatalog/  ← bundled data (embedded resource)
  model-catalog.json            base — the source of truth
  model-catalog.schema.json     Draft 2020-12 schema validating the base
  model-catalog.overlay.json    hand-curated RFC-7396 overrides (ships empty)
ClaudeForge.Sdk.Claude/Catalog/  ModelCatalog domain + ModelCatalogLoader
        ▲
ClaudeForge.Sdk/Models/          IModelCatalogAccessor  →  IClaudeConfigClient.Models
        ▲                        (queries + coercion rule; the public contract)
ClaudeForge (app)                view-models consume client.Models; localized
                                 labels via ViewModels/Catalog/CatalogLocalization
```

The catalog is a structural source of truth; **localized display text is a GUI
concern** kept app-side (Core/Sdk never reference `Strings`). Brand model labels
("Opus 4.8") are product names and live in the data.

The runtime JSON **schema** (`claude-code-settings.json`) stays separate from the
catalog; a parity test (`ModelCatalogSchemaParityTests`) locks the schema's
`effortLevel` / `permissions.defaultMode` enums to the catalog so drift fails CI.

## Data shape

```jsonc
{
  "schemaVersion": 1,
  "models": [
    { "id": "claude-opus-5-5", "alias": "opus", "label": "Opus 5.5",
      "legacy": false, "supports1m": true,
      "supportedEffortLevels": ["low","medium","high","xhigh","max"],
      "defaultEffortLevel": "medium", "supportsAutoMode": true },
    { "id": "claude-haiku-4-5", "alias": "haiku", "label": "Haiku 4.5",
      "legacy": false, "supports1m": false,
      "supportedEffortLevels": [], "defaultEffortLevel": null,
      "supportsAutoMode": false }
    // … sonnet 5, fable, legacy opus-4-8/4-7/4-6 + sonnet-4-6
  ],
  "aliases": { "opus": "claude-opus-5-5", "sonnet": "claude-sonnet-5", … },
  "effortLevels": [ { "id": "low", "order": 0, "persists": true }, …,
                    { "id": "max", "order": 4, "persists": false } ],
  "defaultModes": [ { "id": "default", … },
                    { "id": "auto", "requiresAutoCapableModel": true, "userScopeOnly": true }, … ]
}
```

`[1m]` is a per-model `supports1m` flag (the UI synthesizes `opus[1m]`
suggestions), not a separate row.

## SDK contract — `IClaudeConfigClient.Models`

Mirrors the `IEnvAccessor` / `IPermissionsAccessor` precedent. Key methods:

| Member | Purpose |
|---|---|
| `Resolve(idOrAlias)` | strip `[1m]` → alias → model (or `null`) |
| `SupportedEffortLevels(model)` / `PersistableEffortLevels(model)` | raw / persistable (drops `max`) effort set; unknown model → lenient (all); Haiku → empty |
| `IsEffortSupported(model, effort)` | membership |
| `NearestAnalogEffort(model, effort)` | the **coercion rule** — nearest supported persistable level (tie-break lower); `null` when the model has no effort |
| `SupportsAutoMode(model)` | model gate for `auto` |
| `IsDefaultModeAllowed(mode, model, scope)` | mode eligibility (`auto` needs a *known* auto-capable model AND User scope; unknown/unset model is lenient) |
| `ModelSuggestions(includeLegacy, include1m)` | editable model-picker suggestions |
| `AllModels` / `AllDefaultModes` / `AllEffortLevels` | catalogued entries + metadata |

The relationship queries and coercion rule are SDK domain logic (CLI/MCP-usable,
unit-tested headlessly). The lenient-unknown-model behavior keeps a hand-typed
custom id from blanking a dropdown.

## Editor behavior

- **Essentials (model + effort cards)** — the effort dropdown is filtered to the
  effective model's persistable levels; an invalidated effort **auto-coerces** to
  the nearest analog (e.g. `xhigh`/`max` → `high` on Sonnet 4.6) as an
  editing-scope override, shown in the Save-Changes preview. Haiku disables the
  effort control. A read-only "current model — supports …" indicator sits beside
  it. The model card is an editable AutoCompleteBox (catalog entries are
  suggestions). See `EssentialsViewModel.ApplyModelEffortConstraint`.
- **Permissions (`defaultMode`)** — `auto` is filtered out of the dropdown when
  ineligible (non-auto model or non-User scope) and an ineligible selection is
  coerced to `default` with an advisory. See
  `PermissionsEditorViewModel.ApplyDefaultModeConstraint`. `DefaultModeInfos`
  is projected from `client.Models.AllDefaultModes` (labels via
  `CatalogLocalization`).

Coercion writes always target the **editing scope** so the *effective* value
becomes valid; the Save-Changes preview surfaces every auto-edit.

## Keeping it honest

- `scripts/validate-model-catalog.ps1` — structural + cross-relationship checks
  (read-only; exits non-zero on any inconsistency).
- `.github/workflows/model-catalog-refresh.yml` — runs the validator + the
  `ModelCatalog` tests on every PR/push touching the catalog, plus weekly. The
  curated file is the source of truth (no scraping); edits flow through normal
  PRs. See [WORKFLOWS.md](../.github/WORKFLOWS.md).
- `model-catalog.overlay.json` is the refresh-safe seam for local overrides
  (RFC 7396 merge), exactly like the schema overlay.

## Updating the catalog

1. Edit `model-catalog.json` (verify model capabilities against the current
   Claude Code docs — esp. effort support and auto-capability).
2. `pwsh scripts/validate-model-catalog.ps1` → must pass.
3. `dotnet test ClaudeForge.slnx --filter "FullyQualifiedName~ModelCatalog"`.
4. If you added a model id/alias, mirror it into the schema overlay's
   `model.examples` if you want it in the generic editor's suggestion list.

## New model launch (the recurring release chore)

When a new build ships and takes over a family alias — e.g. **Opus 5.5 becomes
what `opus` resolves to** — the model dropdowns do **not** update themselves.
The bundled JSON-schema refresh (`scripts/refresh-schema.{ps1,sh}`) pulls from
schemastore.org, which **omits model names entirely**; the pickers are driven by
the catalog plus two hand-curated overlays. So a schema refresh is *never* the
mechanism that adds a model — expect it to report "already up to date" (or only
a line-ending diff) while the real work is the files below. Touch them in order:

**Where to verify the facts first.** Never fill a model row from recall — an
assistant's model knowledge is stale by construction (a model cannot know what
shipped after it), and this is the step that gets re-derived every time. The
authoritative source is the models overview:

    https://platform.claude.com/docs/en/about-claude/models/overview.md

(the `.md` suffix returns clean markdown). It carries the current lineup, the
exact **Claude API ID** for each model, context window, max output, and default
effort — and its trailing *"Legacy models (still available)"* line is what tells
you the outgoing build should be demoted to `legacy: true`. A family can also be
superseded within its own generation (Fable 5 → Fable 5.1), so read the lineup
table rather than assuming the next launch is a whole number. With API
credentials, `GET /v1/models` is the programmatic equivalent (`max_input_tokens`,
`max_tokens`, and a `capabilities` object per model).

1. **`ModelCatalog/model-catalog.json`** — add the new model row. Copy the
   outgoing build's `supportedEffortLevels` / `defaultEffortLevel` /
   `supports1m` / `supportsAutoMode` unless the docs say a capability changed.
   Move the family `alias` (`"opus"`) onto the new row and repoint the `aliases`
   map to the new id. **Demote the previous alias holder to `legacy: true`,
   `alias: null`** — keep its row (it stays a valid, pinnable snapshot; it just
   leaves the default picker and gives up the alias). Invariant, enforced by
   `validate-model-catalog.ps1` + the parity tests: **exactly one non-legacy row
   per family alias**.
2. **`Schemas/claude-code-settings.overlay.json`** — in `model.examples`, swap
   the family's pinned snapshot id (`claude-opus-5` → `claude-opus-5-5`) and the
   matching `e.g.` in `model.description`. This array is the AutoCompleteBox
   suggestion list; the refresh never touches the overlay. (Do **not** add model
   values anywhere else in the overlay — see its `$comment` safety note.)
3. **`Descriptions/claude-code-settings.enumdescriptions.json`** — mirror the
   same id swap (the pinned-snapshot tooltip) and update the alias tooltip
   ("today Opus N"). **Coupling:** every value in `model.examples` MUST have a
   key here, or `ModelPropertyPromotionTests` fails (each promoted picker item
   needs a tooltip). A description with no matching example is harmless, so
   *replace in place* — don't accumulate stale snapshot rows.
4. **`tests/…/Catalog/ModelCatalogTests.cs`** — the alias-resolution asserts
   (`Resolve("opus")` / `Resolve("opus[1m]")`) hardcode the resolved id; update
   them to the new snapshot. Tests that use the *demoted* id as a concrete model
   (effort support, auto-mode, brand label, round-trip) keep passing unchanged —
   only its `legacy`/`alias` flags moved, not its capabilities.
5. **`tests/ClaudeForge.Tests/Golden/Fixtures/backup.json`**: re-mint it with the explicit
   `GoldenFixtureTests.WriteGoldens`. A backup carries the overlay, and the fixture records its
   SHA-256. The overlay's hash must be the only line that changes.
6. Verify: `pwsh scripts/validate-model-catalog.ps1`, then
   `dotnet test ClaudeForge.slnx --filter "FullyQualifiedName~ModelCatalog|FullyQualifiedName~ModelPropertyPromotion"`.

The source layer (`ModelSuggestionCatalog`, `ModelSuggestionFilter`,
`ModelCatalog`) is fully catalog-driven — model ids appear only in doc comments,
never in logic, so there is nothing to change there.
