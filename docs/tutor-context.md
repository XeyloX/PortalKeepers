# Tutor Study bounded project context (v1.14.0, M04 v1.35.0)

`tutor_context` returns a private, read-only `tutor-context-1` snapshot for
starting or resuming an AI tutoring conversation without prior chat history.
The MCP server uses the local bridge action `context.snapshot`.

## Snapshot sections

- `environment`: package version/resolution, Node support, MCP script presence,
  bridge version/freshness, Editor state, protocol, trust/read/action booleans,
  collaboration mode. No trust key values.
- `project`: project name and hashed fingerprint (no absolute path), bounded
  working-tree source index facts (`source.revision` and
  `source.files=<n>;truncated=...;readErrors=...;changed=...;changes=...`),
  active scene
  name/relative path/dirty state, bounded hierarchy and assembly counts,
  script/scene asset counts and bounded project-relative references, selection
  name, one/two dependency statuses and context/teaching doc references.
  Source facts track saved `Assets` C# file content directly; unsaved Editor
  buffers and Unity's compiled state are not observed. Editing, adding or
  removing a saved source file changes `project.source.revision` (and therefore
  only that attribute plus its section/snapshot revisions), allowing
  incremental context refresh to flag code changes without claiming compile or
  runtime success.
- `lesson`: catalog count, current lesson id/title/step/kind/target,
  index/total/complete, prerequisite, hint availability/revealed flags only,
  implementation versus knowledge assessment, resume mode, hashed developer
  profile scope, bounded durable lesson attempt continuity, and hashed
  developer isolation flag. Hidden hint text is never present.
- `issues`: open/resolved counts and open issue ids/category/lesson/step only;
  free-text summaries are deliberately excluded from the compact context.
- `verification`: last sequence checks in this Editor session (if any), active
  automation/owned-Play state, Play focus/owner, and an explicit observed-facts
  reminder.
- `preferences`: non-secret UI settings and progressive docs metadata.

Every section is capped at 24 facts. The full snapshot is bounded, private and
read-only. It never includes absolute user paths, raw client identifiers,
trust keys, hidden hints, attempt notes or issue summaries.

## Per-attribute revisions and incremental changes

Each section now includes an `attributes` array. Every fact key (for example
`lesson.current.step` or `project.hierarchy.objects`) receives a deterministic
16-hex revision derived from the section, key and value lines; repeated keys
such as `ref.docs` are grouped under one attribute key. The 64-hex section
revision is derived from the section name and ordered attribute key/revision
pairs, and the overall 24-hex snapshot revision combines section name/revisions.
Changing one fact therefore changes only its attribute revision and the parent
section/overall revisions; unrelated attributes keep their previous revisions.

`changed`, `included` and report-level `changedAttributes` identify fine-grained
invalidation. When `sinceRevision` matches a snapshot remembered in the bounded
in-process baseline cache, unchanged sections and attributes are omitted from
`items` and marked `included=false`; only changed sections/attributes are
included. An unknown revision returns the full snapshot with `cacheMiss=true`
(evaluated by the bridge and propagated by MCP). Same-revision calls still return
`unchanged=true`, empty `changedSections`/`changedAttributes` and all sections
and attributes `!included && !changed`.

## Stale expectations and safe resume

`TutorContext.Capture(sinceRevision, expectation, learner)` accepts an optional
`ContextExpectation` (revision, section revisions, attribute revisions, attempt
continuity revision, prior `generatedUtc` and `maxAgeSeconds`).
`TutorContext.ExpectationFrom(report)` builds a complete expectation from a
previous snapshot. Evaluation returns report fields:

- `stale`, `requiresFreshVerification`, `resumeMode` (`safe-resume` or
  `reverify-required`), `resumeInstruction`, `staleReasons` and bounded
  `conflicts` (`scope` is `revision`, `section`, `attribute`, `attempt` or `ttl`,
  with `key`, `expected` and `current`);
- `attemptContinuity` with the bounded per-lesson summary: schema
  `tutor-attempt-continuity-1`, deterministic 64-hex revision, lesson id,
  counts (passed/failed/blocked/cancelled/total), last outcome/kind/step/time,
  resume mode (`fresh-start`, `revisit-step`, `continue-after-pass`,
  `restart-step` or `reverify-required`), bounded guidance, up to 8 recent
  outcome summaries, up to 8 failure groups by kind and read-only flags. Notes
  and learner identifiers are omitted.

Stale evaluation is advisory and side-effect free. On any conflict, `resumeMode`
is `reverify-required` and the instruction tells the caller not to replay
previous state-changing requests, to re-read changed facts, and to ask before
any approved state change. TTL conflicts treat more than `maxAgeSeconds` since
the supplied `generatedUtc` (including non-canonical timestamps) as stale.
Example resume facts in `lesson`: `attempt.revision` (16-hex prefix of the
continuity revision), `attempt.summary` and `attempt.resume`. The lesson section
revision changes when attempt continuity changes, so existing section-level
MCP incremental detection observes new attempts.

## Start or resume

A fresh model should call `tutor_context`, then `tutor_lesson_info current` and
`assessment`, and only then suggest one small next step. Facts are observations
at `generatedUtc`; learner knowledge is not inferred from check passes. Cross-
client continuity comes from persisted lesson progress, issues, durable attempt
continuity and editor state, not from prior chat memory. Hints stay redacted.
Never ask the learner to paste trust keys or other secrets.

## Integration status (v1.35.0 M04)

The context, attempt-continuity and teaching modules are integrated into the
shared bridge and MCP adapter:

- `LocalBridge.Request` accepts optional expected revision, lesson/project
  section revision, attempt revision, attribute revisions, observedUtc and
  maxAgeSeconds fields. `context.snapshot` builds a `ContextExpectation` and
  calls `TutorContext.Capture(q.sinceRevision, expectation)`; no client learner
  override is passed and the authenticated developer remains the scope.
- `tutor-mcp.mjs` validates and forwards those expectation fields, surfaces
  stale/requiresFreshVerification/conflicts/staleReasons/resumeMode/
  resumeInstruction/changedAttributes/attemptContinuity and per-section
  attributes, and preserves the six-section `tutor-context-1` shape. Bridge
  reports also include a `cacheMiss` flag for an unknown sinceRevision, and the
  MCP returns the full snapshot with `cacheMiss=true`. When the MCP still holds
  the requested prior snapshot in its bounded cache but the bridge baseline was
  lost (for example after a domain reload/reconnect), the MCP recomputes section
  and attribute differences from the cached snapshot: unchanged sections are
  not repeated and `changedAttributes` lists only added/changed/removed
  attribute keys rather than the full snapshot's attribute list.
- MCP context caching is a true LRU bounded to 8 revision entries (the bridge
  keeps up to 32 baseline revisions, also LRU). A cache hit refreshes recency;
  a partial bridge snapshot merges with the cached baseline by section name so
  a later `sinceRevision` still compares against all six sections without a
  cache miss. Malformed/non-array or incomplete section snapshots are
  normalized safely, never poison the cache, and an unknown `sinceRevision`
  full fallback includes a `recoveryHint` that a fresh baseline was started.
- The context path is read-only and does not mutate progress, attempts, scenes
  or trust. Client-supplied learner overrides are rejected for trusted profile
  binding and are never used for context or attempt continuity.

## Verification boundaries

Offline harness coverage verifies attribute revision formats/determinism, diff
isolation, expectation conflicts (revision/section/attribute/attempt/TTL),
safe-resume instructions, attempt continuity counts/isolation/redaction, and
teaching-plan continuity using stubbed Unity dependencies. Unity EditMode
coverage lives in `Assets/Editor/Tests/TutorV135ContextRegression.cs` and passed
194/194 in the full v1.35 local EditMode suite (including the bridge expectation
and no-raw-learner checks). Independent human/AI fresh-conversation and live
sandbox acceptance remain external/coordination-report items (A10/UX10/D09).
Staleness beyond the TTL and project changes made outside Tutor Study are
detected only when a snapshot/expectation is evaluated.
