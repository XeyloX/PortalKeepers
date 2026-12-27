# Project intelligence: retrieval, relationships and change impact (v1.40.0)

`tutor_project_intelligence` is a bounded, read-only companion to the source
index, inspection adapters and context snapshot. It maps project-aware
retrieval queries to evidence, summarizes script/component/prefab/scene
relationships, and identifies candidate affected systems after saved source
changes. It does not add UI, scan the whole project, execute code or claim
semantic/gameplay analysis.

- MCP tool: `tutor_project_intelligence`
- Bridge action: `project.intelligence` (read-only capability)
- Schema: `tutor-project-intelligence-1`
- Core: `TutorProjectIntelligenceCore` (System-only, offline-testable)
- Unity wrapper/core file: `Assets/Editor/TutorStudy/TutorProjectIntelligence.cs`

## Request

Optional inputs:

- `query`: up to 128 characters, matched against type/member names,
  source paths, base/attribute/lifecycle text, prefab/scene assets, active
  scene objects and affected reasons. Empty returns a bounded summary.
- `scope`: `all` (default), `scripts`, `components`, `prefabs`, `scenes` or
  `affected`.
- `sinceRevision`: prior non-negative integer source revision. Affected
  candidates then cover changes whose revision is greater than it; a current
  value returns no change claims. Invalid or newer-than-current values fail
  validation.
- `detail` (MCP only): `compact` (default) or `full`.

No input mutates files, scenes, assets, selection, learner progress or
settings. Invalid query/scope/sinceRevision values are rejected before Unity
asset/live collection in the wrapper and before the bridge from MCP.

## Report

Top-level fields: `schema`, `version`, `generatedUtc`, `query`, `scope`,
`sinceRevision`, `affectedBasis` (`latest-change-revision`, `since-revision`,
`initial-index` or `none`), `readOnly=true`, `bounded=true`, `truncated`,
`initialIndex`, `sourceRevision`, `latestChangeRevision`, `typeCount`,
`scriptTypeCount`, `wiringLinkCount`, `liveComponentCount`,
`affectedTypeCount`, `evidenceObserved`, `evidenceInferred`, plus bounded
arrays `evidence`, `relationships`, `affected`, `changes`, `limitations` and
`items`.

### Observed vs inferred evidence

Every evidence item, relationship and affected entry carries `evidence`
(`observed` or `inferred`), `basis` and `confidence`:

| Evidence | Basis examples | Meaning |
| --- | --- | --- |
| `observed` | `saved-source`, `compiler+source`, `compiler-symbol` | Parsed saved source declarations/references (compiler-enhanced when the optional source-index compiler overlay is available). Not compile/runtime proof. |
| `observed` | `saved-asset-guid` | Bounded saved prefab/scene file contains a script GUID token (`m_Script` and other serialized references). Line-level saved-file observation; does not resolve overrides, removed scripts or runtime instantiation. |
| `observed` | `live-editor`, `live-prefab-instance` | Bounded active-scene component walk and prefab-instance mapping through Editor APIs. Other scenes and runtime-spawned objects are not observed. |
| `observed` | `source-change-tracker` | Working-tree source change batch from the source index tracker. |
| `inferred` | `source-symbol-resolution`, `source-name-resolution` | One-hop type dependencies from source-index `dependsOn`/`referencedBy` summaries (unless compiler-verified). Name resolution is not compiler proof; call graphs and transitive/runtime coupling are not analyzed. |
| `inferred` | `component-type-hint` | Low-confidence generic domain hint (`physics-movement`, `rendering`, `animation`, `input`, `cameras`, `ui`, `navigation`, `audio`, `terrain`, `effects`, `networking`) inferred only from affected component type/base names. No gameplay intent, semantics or reachability is claimed. |

### Relationship summaries

Generated from the bounded source index, bounded saved wiring scan and active
scene walk, subject to query/scope filtering:

- `script-component` / `script-type`: saved source file declares a Unity
  component or script type.
- `type-dependency`: direct source type dependency (observed when
  compiler-verified, otherwise inferred). Affected edges and bounded
  query-focused edges for matched types are included.
- `script-prefab` / `script-scene`: saved prefab/scene asset contains a script
  GUID token (observed saved-asset evidence).
- `component-object` / `prefab-object`: component or live prefab instance on
  an active scene object (observed live-editor evidence).

Retrieval ranks exact/prefix/substring matches across evidence, relationships
and affected entries; scope filters tags by domain. No match returns clean
empty evidence/relationships/affected arrays while still reporting the change
window summary.

### Affected systems after changes

The change window is the latest source change revision (both changed and
direct dependents) or changes after `sinceRevision`. On a brand-new revision 1
index all files appear as initial added entries, so the report sets
`initialIndex=true`, `affectedBasis=initial-index` and makes no affected
claims until a later revision or explicit `sinceRevision`.

Candidate entries are deliberately separated:

- `changed-scripts` (observed): types declared in changed saved source files
  (or changed paths when no type is available).
- `dependent-scripts` (observed only if all relevant direct edges are
  compiler-verified, otherwise inferred): direct one-hop dependents. Removed
  files and types no longer present in the index cannot be reverse-resolved;
  this is stated in limitations.
- `prefab-assets` / `scene-assets` (observed): saved assets containing GUID
  references to affected script files.
- `live-components` / `prefab-instances` (observed): active-scene components
  and prefab instances matching affected types/names or source files.
- `domain.*` (inferred, low confidence): generic domain hints from affected
  type/base names only.

Limitations explicitly state no semantic/gameplay analysis, no call graph or
runtime execution, no other scenes/unsaved buffers/runtime objects and bounded
coverage.

## Bounds

- Core report: `MaxEvidence=64`, `MaxRelationships=64`, `MaxAffected=24`
  (16 subjects per entry), `MaxChanges=12`, `MaxLimitations=32`,
  `MaxItems=160`, `MaxDomainHints=8`, `MaxQuery=128`.
- Saved wiring scan: at most `MaxWiringAssets=96` prefab/scene assets, 256 KB
  per asset, 4 MB total, `MaxWiringLinks=256` links.
- Active scene walk: at most `MaxLiveObjects=256` objects and
  `MaxLiveComponents=512` components; `Transform` components are skipped.
- Source index itself retains its own bounds and truncated flag; the report
  propagates `truncated` and limitations.
- MCP compact projection further caps evidence/relationships to 24 each,
  affected to 12, changes to 8, limitations to 16 and items to 24, trimming
  arrays to fit the 24,000-character result cap and reporting exact `omitted`
  counts plus a `recoverHint` when entries are omitted, full detail is
  oversized or the report is truncated.

## Context integration

`TutorContext` still caps each section at 24 facts. The existing
`source.files` family now appends compact change signal:
`source.files=<n>;truncated=...;readErrors=...;changed=...;changes=...`.
Its `project.source.files` attribute revision therefore changes when the
latest refresh observed a change batch, without adding a new fact or a heavy
scan to context. `source.revision` remains the per-content-change revision.
No absolute paths, trust keys, client ids, hidden hints or learner notes are
added.

## Privacy and verification

Reports use project-relative `Assets/...` paths only and reject unsafe
non-relative wiring/live paths. Read-only: no writes, imports, network calls,
paid services or new mandatory dependencies.

Verification coverage:

- Offline core: `node TutorTools/test-project-intelligence-offline.mjs`
  (dotnet SDK disposable harness; observed/inferred distinctions, retrieval,
  scopes, `sinceRevision`, bounds, unsafe paths).
- Offline MCP projection/validation: `node TutorTools/test-mcp-intelligence.mjs`.
- EditMode: `TutorV140ProjectIntelligenceRegression` (core, wrapper, read-only
  bridge action under temporary trust, context source change signal).
- `verify-acceptance.mjs` includes both offline suites; live MCP checks call
  `tutor_project_intelligence` with a non-matching query and verify bounded
  observed/inferred labels and path privacy.
