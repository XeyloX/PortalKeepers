# Tutor Study visual debugging evidence (v1.20.0)

`tutor-visual-evidence-1` is bounded read-only visual debugging evidence,
exposed through the `visual.evidence` bridge action and the dedicated MCP
`tutor_visual_evidence` tool. It converts the bounded existing FrameTrace
sample ring into deterministic textual metrics, lightweight SVG graph markup
and console/state correlation without generating screenshots or image files.

Opt-in Game view frame evidence is a separate, explicitly approved component
documented in `docs/tutor-visual-capture.md`; `visual.evidence` remains
read-only text/SVG and never triggers image capture.

## Contents

- Up to 64 uniformly sampled frames from FrameTrace (frame, time, ms, position,
  velocity/speed, height range, grounded state, yaw, change/contact events,
  peer coordinates, GC allocation sample).
- Two SVG graphs capped at 16,384 characters each: top-down x/z path and
  frame-time/speed versus sample. SVG is markup evidence, not an image file.
- Metrics: duration, path length, displacement, max/average speed, min/max
  height, p95/average/max frame time, slow frames, grounded transitions,
  contact events, yaw span, max allocation and history count.
- Console/state signals: bounded editor console warning/error/exception counts,
  recent console lines, missing scripts, broken references and dirty state.
- Comparison/history: bounded 8-view history, baseline-vs-current deltas with
  improved/regressed/similar classification, and `Bundle(view)` JSON export.

## Safety and limitations

- Read-only and local: `readOnly=true`, `bounded=true`, `progressMutation=false`.
  It never starts a trace, captures screenshots, sends input or changes
  selection/settings/progress/save files.
- Empty traces return `empty=true`, `verdict=no-samples`, placeholder graphs and
  an explanatory limitation; they are not evidence of correctness.
- Signals and graph metrics are point-in-time observations, not proof of
  learner mastery or gameplay correctness. Pair with runtime assertions,
  Adaptive Teaching, Inspect scopes and learner explanation.
- No absolute project paths, trust keys, raw client ids or image files are
  emitted. MCP default summary omits SVG bodies and item strings; `detail=full`
  includes bounded samples/items/SVG under the 24,000-character cap.
## v1.31.0 sampling correction (F05)

Frame sampling is uniform across the whole trace including first and final frame so late contact/events are not dropped by truncation.

## v1.32 runtime audit sampling guarantee (F05)

- Up to 64 uniformly spaced source frames are retained including first and last; every source frame is represented when the trace has 64 frames or fewer.
- Contact event, grounded transition and slow-frame counts scan every source `FrameTrace.Frame`, including interior frames skipped by uniform sample thinning.
- Path, displacement, speed, height, yaw span, allocation, frame-time statistics, graphs and per-sample rows still use the sampled subset and can miss short interior extrema. Use the source-frame counters or targeted runtime assertions for sparse events.
- Every non-empty report includes a limitation line stating whether sampling was applied and which metrics count all source frames versus the sampled subset.