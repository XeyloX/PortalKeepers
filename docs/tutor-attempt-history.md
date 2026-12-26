# Durable local attempt history (v1.32.0)

Tutor Study 1.32.0 implements corrective scope M04/M11: a bounded durable local candidate-attempt log (`tutor-attempt-history-1`) exposed through bridge actions `attempt.list` (read-only) and `attempt.record` (routine, requires explicit `approved=true`), and MCP tools `tutor_attempts` and `tutor_attempt_record`. v1.33.0 integrates the bridge enforcement, MCP reconciliation and regression coverage described below.

## Model and bounds

- Per-learner attempt fields: id (32 lowercase hex characters, unique in the store), learner (1-64 portable characters), lesson (1-64 portable characters: letters, digits, `.`, `_` or `-`), stepIndex 0-100000, kind (practice, diagnostic, explanation, debugging, review), outcome (passed, failed, blocked, cancelled), note <=160, independent flag, canonical round-trip UTC timestamp (`O` format with `Z`).
- Store `UserSettings/TutorAttempts-v1.json` through atomic ProgressStore save/backup recovery; max 512 entries globally, oldest evicted deterministically by parsed UTC timestamp then id. Record/Capture operations are serialized in-process so concurrent writes do not lose entries.
- Reports return totals, recent entries (<=64) and grouped failure patterns by lesson/kind. `mistakeCount` and `returnedMistakeCount` report the at most 16 returned failure groups (kept capped for wire compatibility); `totalMistakeCount` reports all failed groups separately. Attempts are candidate evidence only and never imply mastery or independent work.
- Lesson ids and notes reject control characters, credentials, absolute paths and prompt-injection text via TutorSecurityPrivacy validation. Lesson ids additionally reject delimiters and non-portable characters so they cannot forge semicolon/JSON item fields. No trust keys or absolute paths are emitted.
- Records with malformed schema, duplicate/unsafe ids, unsafe lesson/note text, invalid kinds/outcomes, or non-canonical/non-UTC timestamps are rejected as invalid stores. Missing files load as an empty store; a corrupt primary/tmp/previous with no valid fallback surfaces `InvalidDataException` instead of silently resetting. Valid `.tmp`/`.previous` backups recover through ProgressStore; before a recovery write replaces a corrupt primary, the corrupt file is copied to `TutorAttempts-v1.json.corrupt` for retention.


## Identity and approval boundaries

- Bridge `attempt.list`, `attempt.record`, `mastery.assessment`, `mastery.export`, `mastery.evidence.add` and `mastery.evidence.import` bind the learner/student to the bridge authenticated profile: a trusted caller's configured `clientId`, or the local `default` profile for untrusted/anonymous callers. A supplied learner/student (or mastery bundle student) that does not match that profile is rejected with an authorization error and does not mutate the ledger; default callers can no longer enumerate all learners.
- All `RoutineActions` (including `attempt.record`, `mastery.evidence.add`, `mastery.evidence.import`, task/lesson/window/collab/share actions) require explicit `approved=true` for both trusted and untrusted callers. Untrusted callers also require session reads/actions toggles; trusted gated actions (input/play/edit) keep their task-scope checks. MCP callers must pass `approved=true` for routine actions.
- Reading/writing attempt history never changes lesson progress, mastery, scene objects or network state. MCP record rejects missing `approved=true` before contacting the bridge. This closes the durable-attempt gap while finer per-attribute context invalidation remains tracked under M04.

## Note exposure

- Direct authenticated bridge reports retain bounded, validated `note` text in report JSON `recent[].note`; bridge summary `items` (including `attempts.recent=...`) omit notes.
- MCP `tutor_attempts`/`tutor_attempt_record` compact and `detail=full` views both omit notes (`notesIncluded=false`) and sanitize legacy bridge output with a bounded whitelist, redacting unsafe lesson/item content (`unsafeLegacyContentRedacted=true`). Raw notes are never returned through MCP.
- Automated coverage lives in `Assets/Editor/Tests/TutorV132SecurityRegression.cs` (identity/approval/mastery binding, lesson/store validation, corrupt-store retention/recovery, eviction ordering, concurrency, mistake-count semantics, and note exposure). The existing `TutorV132Regression.cs` and `TutorV152Regression.cs` suites were updated in the v1.33.0 integration working tree to use the authenticated `default` learner and explicit `approved=true` for trusted routine actions; Unity EditMode results are recorded in `TutorCoordination-v132/integration.md`.
