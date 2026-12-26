# Tutor Study adaptive teaching intelligence (v1.15.0, M04 v1.35.0)

`tutor-teaching-plan-1` is a bounded, read-only teaching planner exposed by the
Unity read-only bridge action `teaching.plan` and the MCP tool
`tutor_teaching_plan`. It never advances lesson progress, changes the selected
lesson, edits the scene or reveals raw unrevealed hint text.

## Request

Optional lesson id (defaults to the current lesson), optional step index
(defaults to the current progress index), mode (`teaching`, `practice`,
`diagnostic`, `review`, `implement`), `assistanceLevel` 0-5 (default 2),
optional `independent` boolean and up to 8 learner-reported prior attempt notes
(max 120 characters each). Invalid modes and levels fail explicitly. The module
also accepts an optional learner override for tests; the bridge continues to
use the active developer profile bound by `Lessons.UseDeveloper`.

## Assistance levels

0. Socratic objective-only question; no hint disclosure.
1. Concept cue / prerequisite reminder.
2. Targeted nudge toward the failing condition.
3. Scaffold with checkpoint and verification guidance.
4. Guided comparison of expected vs observed evidence.
5. Verbal walkthrough / decomposition plan.

The planner enforces the requested level. `hint.rawHintDisclosed` is always
false and `hint.redacted` true in the structured plan; `hint.available` and
`hint.revealed` reflect learner-facing hint state only. A learner can still
choose the existing UI hint control. The planner never emits hidden hint text,
trust keys, absolute project paths, raw client identifiers, attempt notes,
secrets or unbounded history.

## Teaching output

- `oneNextStep` plus up to three `alternatives` and `progressiveSupport` up to
  the requested level.
- `partialObjective`, learner-controlled advancement (`learnerControlledAdvancement`
  true; `automaticAdvance` and `automaticProgressMutation` false).
- prerequisite-aware `adaptiveDifficulty` and a safe project-aware practice
  exercise generic to the lesson kind. Failed or blocked durable attempts also
  lower the recommendation to guided support without mutating progress.
- `priorAttempts`, `recurringMistakes` (case-insensitive duplicate grouping of
  caller-reported history), `observedFailures` from bounded runtime evidence,
  and reported limitations. Caller-reported values remain separate from durable
  history so existing clients keep their semantics.
- Durable attempt continuity added in v1.35: `attemptHistoryAvailable`,
  `attemptRevision`, `attemptContinuity` (read-only per-lesson counts, last
  outcome/kind/step, bounded failure groups, resume mode and guidance),
  `durableAttempts` (at most 8 recent outcome summaries without notes),
  `durableMistakes` (kind:count summaries) and `resumeGuidance`. Attempts are
  candidate evidence only, never a mastery claim.
- `assessmentBoundary` separating implementation evidence from learner
  knowledge; `classification` distinguishes prerequisite gaps, diagnostic-only
  observation, knowledge-evidence needs, implementation practice and complete
  independent review. `explanationBoundary` separates independent practice from
  AI-assisted practice.
- deterministic structured items and limitations, no mastery claims from a
  single check pass. Durable continuity is read through `TutorAttemptLedger`;
  unavailable/corrupt ledgers degrade to an unavailable note without breaking
  the plan or disclosing store details.

## MCP and privacy

MCP v1.15.0 exposes `tutor_teaching_plan` (readOnlyHint true), progressive topic
`tutor://docs/adaptive-teaching` and prompt `guide_next_teaching_step`.
Inputs are validated before contacting the Unity bridge; output is bounded by
the MCP result cap (24,000 characters). Combine with `tutor_context` and
`tutor_lesson_info` assessment. Ask the learner before any approved=true action.

## Integration status (v1.35.0 M04)

`TutorAdaptiveTeaching.Create` keeps its original six-argument signature (the
learner override is optional and not required by `LocalBridge`), so the shared
bridge action continues to compile and operate. No bridge or MCP edit was made
in this scoped change. Future MCP integration may surface `attemptContinuity`,
`durableAttempts` and `resumeGuidance` in compact/full teaching output while
omitting notes; until then they are present in the bridge response and JSON
plan. Learning evidence remains read-only and does not change mastery or
progress.
