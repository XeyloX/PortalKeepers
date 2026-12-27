# Advanced gameplay verification primitives

Tutor Study provides a bounded, read-only verification catalog and plan engine
in `Assets/Editor/TutorStudy/TutorGameplayVerification.cs`, exposed through the
local bridge actions `verification.catalog` and `verification.plan` and the
read-only MCP tool `tutor_verification`.

## Catalog

The catalog uses schema `tutor-verification-catalog-1` and describes suites
`locomotion`, `jump`, `camera`, `input` and `all`; twelve reusable patterns:
`walk-forward`, `run-sprint`, `strafe-right`, `movement-stop`, `jump-arc`,
`coyote-buffer`, `camera-orbit`, `camera-relative`, `mouse-drag-scroll`,
`gamepad-move`, `gamepad-jump` and `touch-drag-look`. Input primitives cover
keyboard hold/combo/release, mouse delta/button/scroll, gamepad button/stick and
trigger phases, touch contact/move/release, sustained input, impulses and
recovery; the nine builtin measurement kinds remain displacement, speed,
velocity, peak height, jump height, grounding, grounded transitions, landing
time and rotation. Patterns are generic capability probes and do not hardcode
gameplay classes.

## Deterministic bounded plans

`verification.plan` accepts `suite`, `pattern`, `target`, `seed` (0-999999),
`retries` (clamped to 0-2), `expectedFailure` and `baseline` (a bounded prior
case id) and returns schema `tutor-verification-plan-1`. Case ids are derived
from pattern, target, seed, retries, expected-failure policy and baseline;
inputs/phase timings jitter deterministically from the seed so plans can be
replayed. Plans are read-only (`progressMutation` is not performed for planning),
bounded to 16 cases, contain at most 20 seconds estimated per case, and validate
phases, measurements and assertions through `VirtualInput`,
`RuntimeMeasurements` and `RuntimeChecks`.

Gamepad and touch cases use the same `InputPhase` transport as keyboard/mouse:
gamepad button names, left/right stick axes, left/right trigger values and
normalized touch points are validated by the portable `VirtualInput.Validate`
path even when the optional Input System package is absent. Prerequisites report
input-system, Play Mode, target resolution, actor-motion component, grounding,
gamepad/touch transport and cleanup-contract status. Unsatisfied infrastructure
prerequisites produce explicit warnings, not fabricated passes. Plans contain no
raw mutation or execution request: running a plan requires a separate explicitly
approved `input.sequence`/`input.start` bridge request or `tutor_input` MCP
operation with a matching PlayerInput control scheme. A device combination with
no single matching scheme is refused rather than silently dropping devices.
Physical device observation is a separate explicitly approved, focused
`input.observe` session; it is not background capture and is not triggered by
planning or classification.

## Outcomes and comparison

`TutorGameplayVerification.Classify` maps a plan case and bounded bridge
response into `passed`, `expected-failure-observed`, `regression`,
`cleanup-incomplete`, `inconclusive`, `blocked`, `no-response`, `cancelled` or
`unclassified` (schema `tutor-verification-outcome-1`). History keeps the last
16 outcomes. `CompareOutcome` reports compatible/regression/improved deltas
against a baseline case. No real save files are written or overwritten by
planning or classification.

## Safety and limits

Plans and reports are read-only and deterministic. The MCP `tutor_verification`
tool defaults to a compact bounded JSON summary; `detail=full` is clipped to
24,000 characters. Reports never return trust keys, raw client identifiers or
absolute project paths. Plan execution evidence comes from the approved virtual
input runner: structured phase before/after snapshots, sanitized per-phase input
summaries, assertions, cleanup items and `independentRestoration` live-state
checks. Actual gamepad/touch execution requires the optional Input System
package, an active single PlayerInput with a compatible control scheme, and
Play Mode tests or a live session; plans themselves are not execution evidence
and do not prove mastery.

## v1.31.0 evidence and plan corrections (F03/F21/F22)

Classification requires declared checks and measurement evidence; zero
checks/missing measurements cannot pass. Coyote-buffer plans assert grounded
approach, airborne jump and grounding transition. Camera-relative plans use
cameraMovement forwardRight relative to the reference camera instead of a fixed
world diagonal.

## v1.34.0 gamepad, touch and physical observation (M01)

The optional Input System virtual transport now supports gamepad buttons,
sticks/triggers and touchscreen phases alongside preserved keyboard/mouse
behavior. `gamepad-move`, `gamepad-jump` and `touch-drag-look` generate
validated plans in the `input` suite; all three appear in the bounded `all`
suite. When no Input System package is installed, the portable schemas and
validators still compile and run, `VirtualInput.Available`/device capabilities
report unavailable, and execution returns an explicit unsupported error. See
`docs/tutor-input-verification.md` for phase fields, device ownership, scheme
matching, evidence, cleanup and physical-observation authorization details.

## v1.40.0 reusable gameplay scenarios, state/event evidence and regression comparison

`TutorGameplayScenarios` is an additive layer separate from the unchanged
twelve-pattern catalog. Its catalog schema is `tutor-gameplay-scenarios-1` and
its read-only plans use `tutor-gameplay-scenario-plan-1`. Four bounded generic
scenarios exercise an isolated serialized component contract
(`TutorScenarioFixture`) without hardcoding project gameplay classes:
`interaction-inventory` (Interact), `health-damage-heal` (Damage/Heal),
`ui-toggle` (ToggleUi) and the multi-stage `gameplay-loop` (walk, interact,
damage, heal, toggle UI and sequence totals). Plans record
`requiresApproval=true`, `automaticReplay=false`, `progressMutation=false`,
fixture and cleanup prerequisites, phase-local assertions, deterministic case
ids/parameters and at most 20 seconds estimated duration. Planning never starts
input; fixture prerequisites report unsatisfied environment gaps rather than
fabricated passes.

Runtime assertions add the generic `propertyChange` kind reusing serialized
property snapshots. `GameplayTakes` captures `propertyBaseline` at phase start
and sequence start (`phasePropertyBaseline` per phase) for every
`propertyChange` assertion and passes them into `RuntimeChecks.Context`.
Assertions support `changed`/`unchanged` tokens plus numeric delta comparisons
(`gt`, `ge`, `lt`, `le`, `eq`, `ne`, `between`) with tolerance, and report
missing baselines, missing components/properties and unsupported property types
explicitly. Generic interaction, inventory, UI or health fixtures can therefore
verify event counters, toggles and bounded health changes without learner-data
access or hardcoded gameplay views.

`Classify` now stores bounded outcome evidence: `checkEvidence` (up to
`MaxEvidenceChecks=32` labeled check summaries) and `measurementEvidence` (up
to `MaxEvidenceMeasurements=16` summaries), the plan's `baselineId`, expected
labels and `missingAssertions`. When a response contains labeled checks, every
planned phase/assertion label must be present for a `passed` outcome; missing
labels produce `inconclusive` and remain visible in `missingAssertions`.
Unlabeled legacy synthetic evidence keeps count-based compatibility. Retryable
items reflect the final computed retryable flag rather than unexpected-failure
status.

`CompareOutcome` requires matching case id and pattern plus compatible
`baselineId` values. It reports `baselineCompatible`, `checkRegressions`,
`checkImprovements`, `measurementRegressions`, `measurementImprovements`,
`missingAssertions` and bounded `details` in addition to the existing status
and count deltas. Named check failures and valid-to-invalid measurement drift
count as regressions even when aggregate statuses alone would look similar;
baseline-id mismatches are incompatible and explicitly "cannot be compared".
Outcome evidence is bounded summary data only; it never replays input and never
writes saves, progress or learner data. The isolated generic fixture and its
PlayMode tests live in `TutorTools/Verification/WithInput/TutorScenarioPlayTests.cs`
and are copied into the disposable WithInput verification project by
`TutorTools/verify-standalone.mjs`. Offline contract checks live in
`TutorTools/test-gameplay-scenarios.mjs` (included by `verify-acceptance.mjs`).
The fixture proves replayable verification mechanics, not project gameplay
correctness or physical hardware; actual Unity EditMode, PlayMode and standalone
execution requires the primary verification owner to run them and retain the
logs as evidence.

## Lesson evidence integration (v1.41.0)

Play Mode `runtime.assert` and `verify.run` outcomes now append a bounded
read-only runtime record for the active lesson in the per-developer
`TutorRuntimeEvidence-*.json` store (bounded to 64 lesson records and 16 check
summaries, no hidden hints or learner identifiers). Assessment verifies runtime
evidence only when the latest record has status OK and all relevant checks
passed; failed, unrelated or absent records remain unverified. Setup structure
checks and review confirmation are separate evidence and never count as
gameplay proof. Manual/non-script lessons require neither implementation nor
runtime evidence. Runtime records are local check evidence, not proof of durable
understanding or independent mastery.
