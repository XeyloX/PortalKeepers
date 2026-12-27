# Gamepad, touch and physical input verification (v1.34.0 / M01)

This document covers the optional Input System virtual gamepad/touch transport
and the explicitly authorized physical input observation session. It is private
development scope; no public release, external acceptance or hardware
certification is claimed.

## Optional Input System boundary

- Portable schema, validation, facade and bridge code live in
  `Assets/Editor/TutorStudy/VirtualInput.cs` and `LocalBridge.cs`; they never
  reference `UnityEngine.InputSystem` and remain compilable without the
  optional package.
- The Input System implementation lives in `Actions/GameplayTakes.cs`
  (virtual input) and `Actions/PhysicalInputObserver.cs` (physical
  observation). Those files compile only when the optional package provides
  `TUTOR_INPUT` through the existing editor assembly definition.
- Without the package: `VirtualInput.Available`, `VirtualInput.GamepadSupported`
  and `VirtualInput.TouchSupported` are false, `input.status` reports
  `UNSUPPORTED` with `supported=false`, capabilities expose `input.unsupported`
  (not `input.gamepad`, `input.touch` or `input.observe`), and sequence/start/
  observe/cancel requests return explicit ERROR responses. Keyboard/mouse-free
  portable runtime assertions and lesson flows continue to work.
- With the package: `input.sequence`, `input.status`, `input.cancel`,
  `input.gamepad`, `input.touch`, and (when registered) `input.observe` appear
  in capabilities. Execution still requires an unpaused Play session, dynamic
  input updates and one active enabled `PlayerInput`.

## InputPhase schema

`InputPhase` keeps the existing keyboard/mouse fields (`keys`, `duration`,
`dx`, `dy`, `scroll`, `buttons`, `label`, `assertions`, `until`) and adds:

| Field | Bounds / meaning |
| --- | --- |
| `gamepadButtons` | Optional array of at most 14 unique canonical names: `dpadup`, `dpaddown`, `dpadleft`, `dpadright`, `north`, `east`, `south`, `west`, `leftstick`, `rightstick`, `leftshoulder`, `rightshoulder`, `start`, `select`. Names are trimmed, case-insensitive and duplicate-checked. Triggers are axis values below, not button names. |
| `leftStickX`, `leftStickY`, `rightStickX`, `rightStickY` | Finite numbers from -1 to 1; omitted values are neutral zero. |
| `leftTrigger`, `rightTrigger` | Finite numbers from 0 to 1; omitted values are neutral zero. |
| `touches` | Optional array of up to 10 `TouchPoint` objects `{id, x, y}`. `id` is an integer 1-64 unique within the phase; `x` and `y` are finite normalized 0-1 positions. An empty array releases active touches. |

Every phase still requires duration 0.05-5 seconds, total sequence duration at
most 25 seconds, at most 64 phases and label at most 80 characters. Existing
keyboard/mouse validation (max 64 keys, mouse button uniqueness, finite deltas/
scroll) is unchanged. `VirtualInput.UsesGamepad`, `UsesTouch`,
`UsesKeyboardMouse` and `DescribePhase` are portable helpers used by the runner
and evidence.

Touch lifecycle is automatic across consecutive phases: a new touch id emits
`TouchPhase.Began`, a changed position on a held id emits `Moved`, an unchanged
held id emits `Stationary`, and a missing id (or empty `touches` array) emits
`Ended` for the previous touch. Normalized positions are projected to the
current `Screen.width`/`Screen.height` (minimum 1 pixel each) when queued.

## Virtual execution, bounded device ownership and scheme matching

- Keyboard/mouse-only phases preserve the original contract exactly: the
  PlayerInput must be paired with one keyboard and one mouse; the runner creates
  one `TutorStudyVirtualKeyboard` and one `TutorStudyVirtualMouse`, switches to
  the current control scheme using those virtual devices, and restores the
  original paired devices and scheme on cleanup.
- When gamepad and/or touch phases are present, the runner creates only the
  device types requested by the sequence (at most one keyboard, one mouse, one
  gamepad, one touchscreen; all named `TutorStudyVirtual*`) and never creates
  extra devices. A keyboard/mouse pair is created only when phases also contain
  keyboard or mouse input.
- The requested virtual device set must be covered by one control scheme from
  the PlayerInput action asset. The runner finds a matching scheme, verifies
  every requested virtual device is included in the match, and otherwise fails
  with an explicit error (`No control scheme matches requested virtual devices`
  or `are not all covered by one control scheme; use separate device
  sequences`). Mixed combinations such as gamepad + touchscreen therefore
  require a project scheme that includes both, or separate sequences. It never
  silently drops devices or switches to a mismatched scheme.
- Phases are sent as full snapshots per device type at phase start: keyboard
  state, mouse state, gamepad state and touch transitions. Optional assertions
  run at phase end; optional `until` conditions end a phase early after all pass.
  `TutorEvidence` phase entries include a sanitized `input` summary built by
  `VirtualInput.DescribePhase` in addition to before/after object snapshots.
- `input.sequence`/`input.start` require explicit `approved=true` (or a trusted
  input capability) and are blocked while collaboration/Scene Fusion is
  connected. `input.cancel` cancels a running virtual sequence or observation.
- Cleanup runs on completion, assertion failure, timeout, error, cancellation,
  Play Mode exit and assembly reload. Cleanup items retain their names
  (`devices`, `controlScheme`, `virtualDevices`, `heldInput`,
  `inputSettings`, `inputSettingsHideFlags`, `backgroundBehavior`,
  `autoSwitch`, `independentRestoration`) and now verify all owned devices are
  absent plus keyboard/mouse/gamepad/touchscreen device counts return to the
  captured baseline. Original paired devices, control scheme, temporary settings
  clone/hide flags, background behavior and auto-switch setting are restored.
- No scene, progress, mastery, save or network state is modified by the runner.

## Bridge actions and MCP tool

- Bridge read-only `input.status`: reports `supported`, combined `busy`,
  runner status and latest checks. It remains available when only local reads
  or local actions are enabled, as before.
- Bridge mutating/gated actions: `input.sequence` (alias `input.start`),
  `input.cancel` and `input.observe`. They are rejected while local actions is
  disabled; virtual start requires explicit approval (or trusted `input` task
  scope), and `input.observe` always requires both `approved=true` and the
  appropriate bridge authorization capability. Collaboration mode blocks
  virtual input and observation while connected.
- MCP tool `tutor_input` operations: `status` (read-only), `cancel`, and
  explicitly approved `sequence`/`start`/`observe`. It validates phase shapes
  and bounds locally before any bridge send, requires strict boolean
  `approved=true` for sequence/start/observe, rejects unknown operations/detail
  values, bounds the request payload (120,000 characters), and defaults to a
  compact bounded summary with `detail=full` for the bridge payload. The bridge
  itself still accepts a local trusted client's bounded `input` task scope for
  `sequence`/`start` without per-request approval; `observe` never bypasses
  `approved=true`.
  `tutor_input` is annotated `readOnlyHint=false` because its approved operations
  mutate runtime input state; its status operation performs no input.
- MCP progressive docs add `tutor://docs/input-verification`; the existing
  `gameplay-verification` topic and `tutor_verification` catalog include the new
  gamepad/touch patterns and primitives.

## Evidence and cleanup contract

- Virtual sequence evidence uses `tutor-evidence-1` with phase entries that
  include `input` summaries (for example `keys=W|gamepad=buttons:south,ls:0.00,1.00,...|touches=1@0.50,0.50`),
  before/after snapshots for the target and assertion targets, check details,
  measurements and bounded logs. Evidence entries are capped at 240 characters
  per phase input summary and never include trust keys or absolute paths.
- Response cleanup (`CleanupReport`) is included on final sequence responses.
  `independentRestoration` verifies virtual devices are absent, device counts
  match baseline, settings clone/hide flags are restored, background behavior is
  restored and PlayerInput devices are restored. `CleanupReport.overall` is
  `full`, `partial` or `failed`; incomplete cleanup changes the final status to
  ERROR.
- `input.observe` returns schema `tutor-physical-input-1` in
  `Response.physical`, plus compatibility cleanup items
  (`observationSession`, `backgroundCapture`, `virtualDevices`,
  `independentRestoration`). It includes at most 8 device summaries and 64
  sanitized samples (sampled at most every 0.2 seconds), requested/observed
  durations, `focusedOnly=true`, `backgroundCapture=false`,
  `activeOnlyWhileFocused=true`, `virtualDevicesExcluded=true`,
  `hardwareIdentityVerified=false`, and explicit limitations.

## Physical input observation authorization and privacy

- Observation is allowed only in unpaused Play Mode, with explicit
  `approved=true` at the bridge/API, and with the Game view focused. The default
  focus check requires the focused Editor window type `GameView` and an active
  Editor application; there is no background capture.
- While a session is active it registers a bounded `InputSystem.onAfterUpdate`
  sampler (Dynamic update only) and an `EditorApplication.update` focus/timeout
  guard; both hooks are removed on finish. It stops immediately on focus loss,
  pause, Play Mode exit, assembly reload, cancellation or the bounded duration
  (0.1-10 seconds), removes both hooks and reports
  `focus-lost`/`interrupted`/`cancelled`/`completed` in `stopReason`. It never
  leaves a persistent Input System subscription and never captures screenshots,
  clipboard, text input buffers, network data, telemetry or
  project/progress/scene content.
- It observes live Input System keyboard/mouse/gamepad/touch devices excluding
  Tutor-owned `TutorStudyVirtual*` devices, sampling bounded pressed control
  names and axis/touch values. Device provenance/identity is not verified:
  synthetic devices added by tests can appear as Input System devices, so
  observation reports `hardwareIdentityVerified=false` and does not claim
  physical-hardware acceptance. A session with no eligible devices reports
  `deviceCount=0` and no samples rather than a fabricated pass.
- Observation creates and owns zero Input System devices and does not change
  Input System settings, PlayerInput pairing or application background
  behavior. It cannot run concurrently with virtual input; the combined busy
  status and `input.cancel` cover both. `TutorCollaboration` blocks
  `input.observe` while Scene Fusion is connected.

## Verification coverage

- EditMode `TutorV134InputRegression` (4/4 in focused and full runs) validates
  gamepad/touch fields and negative bounds, transport classification, JSON
  roundtrip, catalog/plan patterns and prerequisites, bridge
  capability/approval classification, physical facade duration/approval/
  unsupported behavior, and report defaults.
- Full project EditMode: 179/179 passed (includes updated
  `TutorV118Regression` catalog/plan checks for the three new patterns and
  twelve-case `all` suite plus all existing regressions).
- Offline `TutorTools/test-mcp.mjs`: 18/18 passed including `tutor_input`
  schema, `input-verification` resource and pre-bridge rejection of missing
  approval, malformed phases, out-of-range gamepad/touch values and observation
  durations. Live `--project F:\UnityProjects\UnityTutorSandbox` run against
  packaged 1.34.0: 57/57 passed, including `tutor_input status`
  (`input.sequence,input.status,input.cancel,input.gamepad,input.touch,input.observe`)
  and rejection of an approved virtual sequence in EditMode without false
  success.
- Standalone packaged verification with archive SHA-256
  `a4867bf94e87b7df8ecdff21425328c9e0f51d0f502c0069bb7a5bc17041d5fd`:
  NoInput PlayMode 2/2, WithInput PlayMode 17/17 (including gamepad/touch
  sequence execution, scheme matching, evidence, cleanup/restoration,
  cancellation, negative validation/scheme refusal, and physical observation
  with a synthetic Input System gamepad); lifecycle PlayExit OK, Reload OK,
  autonomy OK. Synthetic device tests verify observer mechanics, not physical
  hardware acceptance.
- Development analyzer gate: 18 baseline UNT diagnostics, 0 new/resolved.
- Distribution offline: 4/5 (only the intentionally unregistered 1.34.0
  release-manifest check fails); live against sandbox: 5/6 with the same single
  expected manifest registration failure. Archive build: 117 files, SHA-256
  above; sandbox package cache `com.tutorstudy.editor@78677b7fa3c7` (PID 27784)
  was closed gracefully after verification. Detailed commands, logs and
  remaining limitations are recorded in
  `F:\UnityProjects\TutorCoordination-v132\m01-v134.md`.

## v1.37.0 dedicated-MCP Play Mode acceptance

- `docs/tutor-mcp-playmode-acceptance.md` describes the explicit-approval
  fixture-only harness (`TutorTools/verify-mcp-playmode.mjs --approved`) that
  drives virtual keyboard/mouse, gamepad and touch sequences, runtime assertions,
  cancellation and cleanup/restoration through the real dedicated
  `tutor-mcp.mjs` stdio server in a disposable Unity project. Its evidence
  schema is `tutor-mcp-playmode-acceptance-1`; offline protocol/negative checks
  live in `TutorTools/test-mcp-playmode.mjs`.
- `docs/tutor-physical-observation-procedure.md` remains the separate manual
  TTY-only, bounded opt-in observation procedure. Neither the virtual harness
  nor synthetic devices establish physical hardware identity, OS input routing
  or actual-hardware acceptance.
- v1.37.1 corrective rerun on the final private archive
  `com.tutorstudy.editor-1.37.1.tgz` (SHA-256 `18763534506a32cae702ba55be2a104b47347c4117347f1f58d6d741dc651bbf`)
  passed the dedicated-MCP disposable fixture 16/16 and headless standalone
  no-input 2/2, input 17/17, lifecycle and autonomy checks; the shared sandbox
  was not touched.

## Remaining scope / honest limitations

- Physical observation was verified with a synthetic Input System gamepad while
  focused gating was supplied through the internal test seam; no physical
  gamepad/touch hardware or external non-synthetic hardware acceptance was
  performed. Reports therefore keep `hardwareIdentityVerified=false` and
  limitations explicit.
- Live dedicated-MCP Play Mode acceptance is performed only in explicitly
  approved disposable fixture projects via `verify-mcp-playmode.mjs`; ordinary
  live MCP tests remain EditMode unless that approved harness is run. Virtual
  sequences are simulation and not proof of physical hardware or gameplay
  correctness.
- Mixed device combinations require a combined PlayerInput scheme; separate
  sequences are required otherwise. Touch pressure/radius is not represented.
- No public release, push, release-manifest registration, LICENSE, external
  AI-client/fresh-human acceptance, two-developer Scene Fusion acceptance or
  non-Windows/older-Unity verification is claimed. Prime owns remediation
  ledger/checklist status updates; sandbox trust migration remains deferred
  without explicit user authorisation.

## v1.40.0 phase and sequence property baselines

`GameplayTakes` captures serialized-property baselines for `propertyChange`
runtime assertions before queuing approved virtual input. The sequence-start
snapshot is `propertyBaseline`; each phase start captures `phasePropertyBaseline`
and uses it for `baseline=phase` assertions, while `baseline=sequence` resolves
the sequence-start value. Baselines are keyed by resolved target instance,
component type and serialized property name; capture and evaluation never read
or write learner progress, saves or network state. Cleanup resets both baseline
maps along with the existing devices, scheme, settings and held-input cleanup.
Completed, timed-out or cancelled sequences remain single-consumption and are
not replayed automatically, including scenarios that assert phase or net
property/event changes.
