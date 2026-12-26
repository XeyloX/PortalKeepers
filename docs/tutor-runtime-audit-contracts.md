# Runtime audit contracts: measurement metrics, visual events and grounding observations

This note records the scoped v1.32 audit corrections for F13, F05 and F21
without changing shared release evidence or the remediation ledger.

## F13: measurement metrics are kind-scoped

`RuntimeChecks.TryMetric` resolves a measurement metric only when the selected
measurement kind's adapter populates and supports that field. Unsupported
metrics fail with `Unsupported measurement metric <metric> for <kind>.` and
never read a default zero or an unrelated result field.

| Kind | Generic aliases (`minimum`, `maximum`/`peak`, `average`/`avg`, `first`, `last`/`final`) | Kind-specific metrics |
| --- | --- | --- |
| `displacement` | All | None |
| `speed`, `velocity` | All | `speedHorizontalMaximum`/`horizontal`, `speedVerticalMaximum`/`vertical`, `speedTotalMaximum`/`total` |
| `rotation` | All | `cumulativeRotation`/`cumulative`, `netRotation`/`net` |
| `peakHeight`, `jumpHeight` | All | `landingTime`, `airTime`, `takeoffTime` |
| `landingTime` | `maximum`/`peak` only | `landingTime`, `airTime`, `takeoffTime` |
| `grounding`, `groundedTransitions` | `maximum`/`peak` only | `transitions`/`transitionCount` |
| Session-decorated fields | N/A | `sampleCount`, `frameCount`, `actualDuration`, `simulatedDuration`, `realDuration`, `minimumInterval`, `maximumInterval`, `averageInterval` for every kind |

Session-decorated fields are populated for every result by
`RuntimeMeasurements.Session`; unknown/custom kinds do not automatically expose
generic sample aliases. `landingTime` exposes `maximum`/`peak` because
`SampleGround` populates it from landing time, while `minimum`/`average`/`first`/
`last` are rejected. Grounding exposes only transition counts (`transitions`,
`transitionCount`, and their `maximum`/`peak` mirror).

## F05: visual evidence event counts cover source frames

`TutorVisualEvidence.Build` keeps at most 64 uniformly spaced samples including
the first and last frame for the bounded payload, graphs and sampled
time-series metrics (path length, displacement, speed, height, yaw span,
allocation, frame-time statistics and per-sample rows).

Contact event, grounded transition and slow-frame counts are computed across
every source `FrameTrace.Frame`, including interior frames that uniform
thinning skips. For traces of 64 frames or fewer all source frames are included
without sampling. Every non-empty report states this guarantee in
`limitations` and `items`: sampled metrics can miss short interior extrema,
while source-event counters do not miss interior contact, grounding or slow
frame events.

## F21: deterministic grounding observations for assertions

`RuntimeChecks.Context` has an optional `Func<GameObject, bool?> Grounded`
observation hook. When supplied and non-null for the resolved target, `grounded`
assertions evaluate that observed boolean without requiring a live
`CharacterController`; null or no hook falls back to the existing live
`CharacterController.isGrounded` behavior and validation. The target must still
resolve and be active. This supports deterministic regression evaluation of
generated plans such as `coyote-buffer` against simulated grounded/airborne
transitions; it does not claim real gameplay execution.

## Dedicated regression coverage

`Assets/Editor/Tests/TutorV132RuntimeAuditRegression.cs` adds focused tests:

- `F13_generic_metric_aliases_require_adapter_support_for_the_selected_kind`
  covers compatible aliases and rejects generic aliases on `landingTime`,
  grounding and unknown kinds plus semantic/cross-kind metrics.
- `F05_interior_contact_and_grounding_events_between_samples_are_counted_from_source_frames`
  and `F05_interior_slow_frame_is_counted_and_sampled_metrics_limitation_is_explicit`
  place events on an interior frame excluded by 64-of-130 sampling and verify
  source-frame counts plus explicit limitation text.
- `F21_coyote_buffer_grounded_and_airborne_assertions_evaluate_against_simulated_observations`
  evaluates every declared coyote-buffer phase assertion, checks negative
  grounded/airborne/transition observations fail, and classifies a complete
  simulated evidence response as passed.

Unity EditMode execution and external acceptance remain pending an authorized
Unity run; local developer harness checks use stubbed Unity types and are not a
substitute for the Unity test runner.
