# Tutor Study bounded project context (v1.14.0)

`tutor_context` returns a private, read-only `tutor-context-1` snapshot for
starting or resuming an AI tutoring conversation without prior chat history.
The MCP server uses the local bridge action `context.snapshot`.

## Snapshot sections

- `environment`: package version/resolution, Node support, MCP script presence,
  bridge version/freshness, Editor state, protocol, trust/read/action booleans,
  collaboration mode. No trust key values.
- `project`: project name and hashed fingerprint (no absolute path), active
  scene name/relative path/dirty state, bounded hierarchy and assembly counts,
  script/scene asset counts and bounded project-relative references, dependency
  status and a few non-secret preferences.
- `lesson`: catalog count/sample, current lesson id/title/step/kind/target,
  index/total/complete, prerequisite, hint availability/revealed flags only,
  implementation versus knowledge assessment, resume mode and hashed developer
  profile scope. Hidden hint text is never present.
- `issues`: open/resolved counts and open issue ids/category/lesson/step only;
  free-text summaries are deliberately excluded from the compact context.
- `verification`: last sequence checks in this Editor session (if any), active
  automation/owned-Play state, Play focus/owner, and an explicit observed-facts
  reminder.
- `preferences`: non-secret UI settings and progressive docs metadata.

Every section is capped at 24 facts. The full snapshot is bounded, private and
read-only. It never includes absolute user paths, raw client identifiers,
trust keys, hidden hints or issue summaries.

## Revisions, incremental updates and conflicts

Each section has a deterministic 64-hex revision; the overall snapshot revision
is a 24-hex digest of section names/revisions. `generatedUtc` and `ttlSeconds=30`
describe freshness; they do not guarantee the project cannot change sooner.

Pass `sinceRevision` from a previous `tutor_context` call:

- same revision: `unchanged=true`, no repeated facts;
- cached previous revision with changed sections: only changed sections are
  returned and `unchangedSections` names the omitted ones;
- unknown revision (for example after MCP server restart): full snapshot with
  `cacheMiss=true` (continuity still works from persisted project state).

Pass `expectedLessonRevision` or `expectedProjectRevision` to detect stale or
concurrent changes. A mismatch returns `conflicts` and
`requiresFreshVerification=true`; re-read facts and re-verify rather than
replaying a previous mutating request.

## Start or resume

A fresh model should call `tutor_context`, then `tutor_lesson_info current` and
`assessment`, and only then suggest one small next step. Facts are observations
at `generatedUtc`; learner knowledge is not inferred from check passes. Cross-
client continuity comes from persisted lesson progress, issues and editor state,
not from prior chat memory. Hints stay redacted. Never ask the learner to paste
trust keys or other secrets.

## Verification boundaries

The local harness verifies schema, bounded facts, revision stability/change,
incremental and conflict responses, hint/PII/secret redaction, and fresh-session
onboarding. Independent human/AI fresh-conversation acceptance remains an
external acceptance item (A10/UX10/D09). Staleness beyond 30 seconds and project
changes made outside Tutor Study are detected only when the next snapshot is
requested.
