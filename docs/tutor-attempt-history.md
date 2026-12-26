# Durable local attempt history (v1.32.0)

Tutor Study 1.32.0 implements corrective scope M04/M11: a bounded durable local candidate-attempt log (`tutor-attempt-history-1`) exposed through bridge actions `attempt.list` (read-only) and `attempt.record` (routine, requires explicit `approved=true`), and MCP tools `tutor_attempts` and `tutor_attempt_record`.

## Model and bounds

- Per-learner attempt fields: id, learner (1-64 portable characters), lesson (<=64), stepIndex 0-100000, kind (practice, diagnostic, explanation, debugging, review), outcome (passed, failed, blocked, cancelled), note <=160, independent flag, UTC timestamp.
- Store `UserSettings/TutorAttempts-v1.json` through atomic ProgressStore save/backup recovery; max 512 entries globally, oldest evicted.
- Reports return totals, recent entries (<=64) and grouped failure patterns by lesson/kind (<=16). Attempts are candidate evidence only and never imply mastery or independent work.
- Notes reject control characters, credentials, absolute paths and prompt-injection text via TutorSecurityPrivacy validation. No trust keys or absolute paths are emitted.

## Safety boundaries

Reading/writing attempt history never changes lesson progress, mastery, scene objects or network state. Writes are routine local bridge actions requiring explicit approval; MCP record rejects missing `approved=true` before contacting the bridge. This closes the durable-attempt gap while finer per-attribute context invalidation remains tracked under M04.
