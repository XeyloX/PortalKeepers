# Advanced gameplay verification primitives (v1.18.0)

Tutor Study v1.18.0 adds a bounded, read-only verification catalog and plan
engine in `Assets/Editor/TutorStudy/TutorGameplayVerification.cs`, exposed via
the local bridge actions `verification.catalog` and `verification.plan` and the
dedicated read-only MCP tool `tutor_verification`.

## Catalog

The catalog uses schema `tutor-verification-catalog-1` and describes suites
`locomotion`, `jump`, `camera`, `input` and `all`; nine reusable patterns
(`walk-forward`, `run-sprint`, `strafe-right`, `movement-stop`, `jump-arc`,
`coyote-buffer`, `camera-orbit`, `camera-relative`, `mouse-drag-scroll`); input
primitives for keyboard hold/combo/release, mouse delta/button/scroll,
sustained input, impulse and recovery; and nine builtin measurement kinds.
Patterns are generic capability probes and do not hardcode gameplay classes.

## Deterministic bounded plans

`verification.plan` accepts `suite`, `pattern`, `target`, `seed` (0-999999),
`retries` (clamped to 0-2), `expectedFailure` and `baseline` (a bounded prior
case id) and returns schema `tutor-verification-plan-1`. Case ids are derived
from pattern, target, seed, retries, expected-failure policy and baseline;
inputs/phase timings jitter deterministically from the seed so plans can be
replayed. Plans are read-only (`progressMutation` is not performed), bounded to
16 cases, contain at most 20 seconds estimated per case, and validate phases,
measurements and assertions through the existing `VirtualInput`,
`RuntimeMeasurements` and `RuntimeChecks` validators.

Prerequisites report input-system, Play Mode, target resolution, actor-motion
component, grounded state and cleanup-contract status. Unsatisfied
infrastructure prerequisites produce explicit warnings, not fabricated passes.
Plans contain no raw mutation or execution request: running a plan requires a
separate explicitly approved `input.sequence` or other authorized automation.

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
24,000 characters. It never returns trust keys, raw client identifiers or
absolute project paths. Gamepad, touch and physical-device timing are not
represented in this first primitive catalog and are reported as limitations;
actual execution, cleanup and measurement evidence require Play Mode tests and
the existing virtual/physical input pipelines.
\n## v1.31.0 evidence and plan corrections (F03/F21/F22)\n\nClassification requires declared checks and measurement evidence; zero checks/missing measurements cannot pass. Coyote-buffer plans assert grounded approach, airborne jump and grounding transition. Camera-relative plans use cameraMovement forwardRight relative to the reference camera instead of a fixed world diagonal.\n