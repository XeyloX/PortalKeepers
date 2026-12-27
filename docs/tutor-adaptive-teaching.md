# Tutor Study adaptive teaching intelligence (v1.15.0, M04 v1.35.0, v1.40.0)

`tutor-teaching-plan-1` is a bounded, read-only teaching planner exposed by the
Unity read-only bridge action `teaching.plan` and the MCP tool
`tutor_teaching_plan`. It never advances lesson progress, changes the selected
lesson, edits the scene or reveals raw unrevealed hint text.

## Request

Optional lesson id (defaults to the current lesson), optional step index
(defaults to the current progress index), mode (`teaching`, `practice`,
`diagnostic`, `review`, `implement`), `assistanceLevel` 0-5 (default 2),
optional `independent` boolean, up to 8 learner-reported prior attempt notes
(max 120 characters each), optional learner override for tests and optional
`assistancePreference` (`fixed`, `less` or `more`; default `fixed`). Invalid
modes, levels and preferences fail explicitly, including when no lesson is
active. The bridge binds the learner to the active developer profile by
default.

## Assistance levels and bounded learner preference

0. Socratic objective-only question; no hint disclosure.
1. Concept cue / prerequisite reminder.
2. Targeted nudge toward the failing condition.
3. Scaffold with checkpoint and verification guidance.
4. Guided comparison of expected vs observed evidence.
5. Verbal walkthrough / decomposition plan.

The planner always enforces the requested `assistanceLevel`; `hint.progressiveSteps`
and `progressiveSupport` are derived from that level only. `hint.rawHintDisclosed`
is always false and `hint.redacted` true; `hint.available` and `hint.revealed`
reflect learner-facing hint state only. A learner can still reveal a hidden hint
only through the existing UI Hint control.

`assistancePreference` controls an additive recommendation, not an automatic
change. `assistanceAdaptation` reports `requestedLevel` and `recommendedLevel`:

- `fixed` keeps the requested level.
- `more` recommends the requested level + 1 (capped at 5) only when struggle
  evidence exists: prerequisite blocked, repeated mistakes, durable failure,
  observed runtime failure or unverified implementation. Otherwise it keeps the
  requested level.
- `less` recommends the requested level - 1 (floored at 0) only after verified
  implementation with no blocked prerequisite and no observed/durable/repeated
  failure evidence. Otherwise it keeps the requested level.

The recommendation is at most ±1, sets `automaticChange=false` and
`learnerControlled=true`, and never changes the plan's requested
`assistanceLevel`, revealed hint state or lesson progress. The learner decides
whether to request the suggested level.

## Teaching output

Existing v1.15/v1.35 fields keep their semantics: `oneNextStep`, `alternatives`
(now concrete accepted solutions first, still at most 3), `progressiveSupport`,
`partialObjective`, learner-controlled advancement flags, prerequisite-aware
`adaptiveDifficulty`, `practiceExercise`, `priorAttempts`, `recurringMistakes`
(caller-reported duplicate grouping), `observedFailures`, `assessmentBoundary`,
`explanationBoundary`, durable `attemptContinuity`/`durableAttempts`/
`durableMistakes`/`resumeGuidance` and limitations.

v1.40 adds read-only fields derived from supplied and durable evidence:

- `repeatedMistakes`, `repeatedMistakeSummary` and `mistakePlan`: durable
  failure groups with failed/blocked counts split into independent versus
  assisted/unmarked counts, plus repeated reported patterns. Caller-reported
  history remains separate from durable groups and the legacy
  `recurringMistakes` list stays caller-history-only.
- `prerequisiteTitle`, `prerequisiteRecommendation`, `prerequisiteAction` and
  `prerequisitePlan`: concrete recommendation to complete or revisit the
  lesson's declared prerequisite (`requires`) or a foundational sub-skill when
  repeated/durable failures occur without a named prerequisite. A blocked
  prerequisite is reported exactly; a recommendation is advisory and never
  mutates progress.
- `assistancePreference`, `recommendedAssistanceLevel`,
  `assistanceRecommendation`, `assistanceBoundary` and `assistanceAdaptation`:
  bounded learner-controlled advice as described above.
- `evidence`: separate counts for independent versus assisted/unmarked attempts
  and mastery-kind evidence, activity counts (implementation checks,
  diagnostics, completion/elapsed time, assisted practice, review), summaries,
  a recommendation and a boundary. It never infers a mastery verdict, and
  checks, completion, elapsed time and assisted work are never counted as
  independent mastery. `masteryEvidence` carries the read-only per-lesson
  evidence summary (`tutor-lesson-evidence-1`) when available, without notes,
  student ids or sources.
- `validSolutions` and `failure`/`failureExplanation`/`failureHypothesis`/
  `failureNextCheck`/`failurePossibilities`: concrete valid solutions derived
  from the lesson step's component and accepted alternatives (or input/property
  bindings), and a failure explanation that separates observed check detail
  from the expected rule and clearly labeled unproven hypotheses. Runtime
  observations are included when present. Passing or missing steps report no
  failure explanation.
- `learningContract` (`tutor-learning-contract-1`): explicit read-only,
  learner-controlled contract flags (no automatic progress/advance, hidden
  hints protected, independent evidence separated, checks never prove mastery,
  learner may decline recommendations), bounds and principles.

Unavailable or corrupt attempt/mastery stores degrade safely without breaking
the plan or disclosing store details. Hidden hints, attempt notes, mastery
notes, sources, learner identifiers, secrets and absolute paths are excluded
from plan output. No plan field mutates lesson progress, scene state, attempt
history or mastery evidence.

## MCP and privacy

MCP exposes `tutor_teaching_plan` (`readOnlyHint` true), progressive topic
`tutor://docs/adaptive-teaching`, the deeper `tutor://docs/teaching-guide`
resource and prompt `guide_next_teaching_step`. `assistancePreference` is
validated before contacting the Unity bridge; output is bounded by the MCP
result cap (24,000 characters). Combine with `tutor_context` and
`tutor_lesson_info` assessment. Ask the learner before any approved=true
action.

### Advisory presentation style (v1.41 teaching layer)

`tutor_teaching_plan` and `tutor_guide` also accept an optional advisory
`style` object (`format`, `tone`, `persona`, `language`, `depth`, `pacing`;
each 1-64 safe characters) so presentation is user-customizable. It is
validated locally and is never sent to the bridge or C# runtime; the
`teaching.plan` payload and the C# adaptive policy above are unchanged.
Responses add `advisoryPresentation` metadata (`advisory: true`,
`enforced: false`, `userCustomizable: true`, hard boundaries
`authorization/approval`, `privacy`, `evidence honesty`, `security`, and a
note that Tutor Study does not enforce pedagogy). Only those authorization,
privacy, evidence honesty and security boundaries are hard; format, tone,
persona, language, depth and pacing are not enforced. See
`docs/tutor-teaching-guide.md` and `tutor_guide topic=teaching-guide`.

## Integration status (v1.40.0)

`TutorAdaptiveTeaching.Create` keeps its original six-argument signature by
appending optional `assistancePreference` after the existing optional learner
override. `LocalBridge.Request` accepts `assistancePreference` and forwards it
for `teaching.plan`; `tutor_teaching_plan` accepts and validates the same
field. `TutorAdaptivePolicy` is a Unity-free deterministic policy engine tested
offline with `node TutorTools/test-adaptive-teaching-offline.mjs`; integration
regressions live in `Assets/Editor/Tests/TutorV140TeachingRegression.cs` and
require the primary integrator's Unity EditMode run. Local offline evidence and
pending Unity/manual acceptance are tracked in the coordination progress/report.
Learning evidence remains read-only and does not change mastery or progress.

## Integration status (v1.41.0)

`TutorAdaptiveTeaching.Create` adds an additive `lessonEvidence` field and
evidence-pending classifications (`implementation-evidence-required`,
`runtime-evidence-required`) before completion. Setup checks, attached-script
implementation inspection, Play Mode runtime evidence and learner review
attestations remain distinct; review confirmation is not gameplay proof.
Existing plan fields, the six-argument signature and read-only behavior are
preserved. Evidence regression coverage lives in
`Assets/Editor/Tests/TutorV141TeachingEvidenceRegression.cs` and the offline
contract suite `TutorTools/test-evidence-integrity-offline.mjs`.
