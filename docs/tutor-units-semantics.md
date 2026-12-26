# Tutor Study units, time and sampling semantics

## Units

- Positions, distances and velocities use Unity world/local units (meters for
  the built-in physics convention), reported as `m`, `m/s`, or `m/s^2`.
- Rotations and tolerances use degrees. Yaw is rotation about Y, pitch about X
  and roll about Z unless a project rig documents another convention. Delta-yaw/
  pitch/roll comparisons use wrapped angle differences.
- Frame time, intervals, durations and timestamps are milliseconds when an
  explicit time unit is reported; realtime clock fields use seconds as named.
- Memory is reported in bytes (`managedBytes`, `nativeBytes`, total/used/reserved
  fields). Ratios and normalized values are unitless.
- Input values are control-specific: Button values are 0 or 1; keys may be
  reported as axis values; `Vector2`/`Vector3` controls retain axis order;
  mouse delta and scroll are per-frame device delta vectors and position is the
  pointer position in screen pixels.

## Time domains

- **Scaled** time follows `Time.timeScale`; **unscaled** time ignores timeScale;
  **fixed** time advances on FixedUpdate; **real** time is wall time.
- Delta measurements distinguish scaled, unscaled, fixed, maximum and smoothed
  delta. Frame/intervals may come from the Editor test runner or standalone
  player and are not a promise of frame pacing.
- Phase evidence records started/ended frame, scaled and real clock values and
  timestamps. A phase is closed when its duration/condition ends or the sequence
  closes.

## Sampling and evidence

- Performance captures use a rolling bounded history (8 snapshots) and report a
  session-local comparison baseline only after a prior capture exists. FPS and
  frame time are instantaneous/sampled values, not sustained benchmarks.
- Input pointer motion stores at most eight recent snapshots and reports
  `active`, `idle` or `unobserved`; this is a bounded snapshot, not a continuous
  event log. Delivered input is not proof that gameplay consumed it.
- Diagnostic evidence separates **measured** values (actual/expected/unit and
  tolerance), **observed** snapshots (components, serialized properties,
  inspection items) and **inferred** hypotheses (likely cause on failure).
  Inferred causes are hypotheses, not measurements. Structured reports have
  explicit schemas and `readOnly`/`progressMutation=false` markers where
  applicable.
