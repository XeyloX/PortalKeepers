# Tutor Study knowledge and mastery assessment (v1.23.0)

Tutor Study 1.23.0 adds a bounded local mastery ledger and assessment engine
(`tutor-mastery-assessment-1`) that separates implementation checks from
evidence of understanding and retention. It never infers mastery from test
passes, completion, elapsed time or AI-assisted practice alone.

## Evidence model

Each record carries a portable id, student, concept, evidence kind, lesson,
source, short note, timestamp, independent/aiAssisted flags, score (0-100) and
weight (1-5). Evidence kinds are implementation-check, diagnostic-test,
explanation, reconstruction, debugging, transfer, independent-application,
ai-assisted-practice, completion, elapsed-time and review.

Independent understanding kinds are explanation, reconstruction, debugging,
transfer and independent-application. Contradictory independent + aiAssisted
flags are rejected, and AI-assisted practice, completion and elapsed time can
never be marked independent. Notes/sources reject credential-like and control
text. The local ledger lives in `UserSettings/TutorMastery-v1.json` with atomic
ProgressStore backup/recovery and separate student isolation.

## Assessment levels

- `unproven`: no evidence for the concept.
- `implemented-unverified`: an implementation/diagnostic check passed, but no
  independent understanding or application evidence exists.
- `emerging`: some evidence exists without both required independent dimensions.
- `practicing`: independent understanding or application is present, but not
  both at the required score/retention threshold.
- `needs-review`: evidence is due for spaced review.
- `retained`: independent understanding **and** independent application,
  average score >= 70, deterministic retention >= 65, and not due for review.

Retention uses weighted deterministic decay from record age and weight, with
review intervals of 1, 3, 7, 14 and 30 days. Prerequisite relationships include
gameobjects -> object-basics -> input-actions -> camera-control,
physics-basics -> movement -> jump, and colliders-triggers -> level-design.
Reports include prerequisites, evidence counts, independent/AI-assisted counts,
due flags, recommendations and explicit limitations. These are advisory
observations, not proof of ability; ask the learner to explain, reconstruct,
debug and apply concepts independently.

## Export and import

Export produces a bounded `tutor-mastery-evidence-1` JSON bundle. Import
validates schema, owner, flags, ids, scores, credential-like text and bounds;
cross-student overwrite is rejected. Merge preserves existing records and adds
new unique evidence. Direct local APIs accept bundles up to 524,288 characters;
the MCP tool caps `evidenceJson` at 64,000 characters and bridge requests are
bounded to 128 KiB so payloads fit the local file protocol.

## Bridge and MCP surface

- Read-only bridge actions `mastery.assessment` and `mastery.export`.
- Approved local-ledger actions `mastery.evidence.add` and
  `mastery.evidence.import` (routine permission policy applies).
- MCP read-only tool `tutor_mastery_assessment` (assessment/export).
- MCP approved tool `tutor_mastery_record` (add/import, requires
  `approved=true` after explicit learner consent).
- Progressive resource `tutor://docs/mastery-assessment`.

## Current integration notes (v1.32.0/v1.33.0)

- Bridge `mastery.assessment`, `mastery.export`, `mastery.evidence.add` and
  `mastery.evidence.import` bind the effective student to the authenticated
  bridge profile: the trusted client `clientId`, or `default` for
  untrusted/anonymous callers. A supplied `student` (or imported bundle
  `student`) that does not match that profile is rejected with an authorization
  error and no ledger mutation occurs.
- All bridge `RoutineActions`, including `mastery.evidence.add` and
  `mastery.evidence.import`, require explicit `approved=true` for trusted and
  untrusted callers.
- MCP `tutor_mastery_assessment` accepts an omitted `student` (selecting the
  authenticated profile) or a supplied `student` that must match that profile;
  MCP `tutor_mastery_record` requires `approved=true` and matching student
  identity.
- Regression coverage: `TutorV132SecurityRegression` verifies identity binding,
  approval enforcement, foreign-student import rejection and profile isolation;
  live MCP checks verify mismatched-student rejection without mutation and
  evidence-based assessment/export for the bound profile.

## Per-lesson evidence summary (v1.40.0)

`GetLessonEvidence(student, lesson)` returns a read-only, bounded
`tutor-lesson-evidence-1` summary used by adaptive teaching. It counts entries
filtered to the exact student and lesson: total, independent, AI-assisted,
independent learning-kind evidence, independent understanding
(non-application), independent application, below-threshold independent
evidence, implementation checks, diagnostics, completion/elapsed-time,
assisted practice and review. Notes, student identifiers and sources are
excluded from the summary JSON/items, and the store is never mutated. The
counts are candidate evidence only; checks, completion, elapsed time and
assisted practice remain separate from independent learning evidence and never
prove mastery.

No network calls, no project/scene/progress mutation, no trust keys or absolute
paths are returned. Live learner acceptance of long-term mastery remains an
external human/learning-outcome validation item.
