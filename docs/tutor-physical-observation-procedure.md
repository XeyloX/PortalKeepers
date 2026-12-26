# Bounded opt-in physical observation procedure (v1.37)

This is a **separate manual procedure for a consenting human** to observe live
Input System devices during a real, focused, unpaused Play Mode session. It is
not part of the automated dedicated-MCP Play Mode harness and **never claims
actual hardware acceptance or hardware identity verification**.

The automated harness (`verify-mcp-playmode.mjs`) only sends virtual input in a
disposable batch-mode fixture and does not exercise physical devices; it
therefore cannot stand in for this procedure.

## What this procedure does and does not do

- The human must be present, have explicitly opted in, and type the confirmation
  phrase at an interactive terminal.
- The Unity project must already be open, in **unpaused Play Mode**, with the
  **Game view focused** and not paused/backgrounded. Observation runs only while
  that focus is held.
- The harness calls `tutor-mcp.mjs` `tutor_input` with
  `operation=observe`, `approved=true`, and `durationSeconds` in `0.1–10s`.
  The existing `PhysicalInputObserver` reads live Input System device state at
  most every 0.2s up to 64 samples and 8 devices, excludes
  `TutorStudyVirtual*` devices, and stops immediately on focus loss, pause,
  Play Mode exit, cancellation or requested duration. No background capture is
  enabled.
- The harness itself does **not** capture the OS desktop, screenshots, clipboard,
  text input buffers, network telemetry or credentials. It refuses CI,
  non-interactive stdin/stdout, `--non-interactive`, `--batchmode`,
  `--nographics` and `--auto` runs.
- The evidence schema remains `tutor-physical-input-1` with
  `hardwareIdentityVerified=false`, `focusedOnly=true`,
  `backgroundCapture=false`, `activeOnlyWhileFocused=true`,
  `virtualDevicesExcluded=true`, `progressMutation=false`; the saved record uses
  `tutor-physical-observation-record-1` and always sets
  `hardwareAcceptance=false` and `actualHardwareAcceptance=false`.
- Synthetic test devices can appear as Input System devices in the observed
  list; hardware model/provenance is not verified. Observed device state is
  candidate evidence of delivered input, not proof gameplay consumed it, not a
  gameplay pass by itself, not mastery and **not hardware acceptance**.

## Prerequisites for a human operator

1. A disposable/fixture Unity project (or a project you are explicitly
   authorized to use) is open in Unity 6000.3 with the Tutor package and Input
   System installed, in unpaused Play Mode, Game view focused.
2. Per-client local trust is configured for the selected client id and the
   bridge manifest/heartbeat is healthy (`tutor_status` reports
   `bridge.health=healthy`, `bridge.state=playing`).
3. A human is physically present at the keyboard and explicitly consents to
   limited observation of Input System device controls for the requested
   duration.

## Command (user-run only)

```powershell
node TutorTools/verify-physical-observation.mjs `
  --opt-in-human `
  --project "F:\path\to\disposable-fixture-project" `
  --trust-client "tutor-physical-human" `
  --duration 2 `
  --evidence "Library\UnityTutor\Verification\physical-observation-<stamp>.json"
```

The operator is prompted to type exactly:

```
I AM PRESENT AND CONSENT
```

Only then does the script start the bounded observation through MCP. Keep the
Game view focused for the duration. Move/click/press a real gamepad or other
device during the window if you wish to capture candidate input samples. If
focus is lost, the observer stops and reports `CANCELLED` / focus-lost; that is
not a pass for the observation-only classification.

## Result interpretation

- `observation-verified` (record `passed=true`): an explicitly approved,
  focused, bounded observation session completed with valid bounded samples and
  full cleanup. Still **not hardware acceptance**; `hardwareAcceptance=false`
  and `hardwareIdentityVerified=false`.
- `blocked` / `regression` / `unclassified`: observation failed its bounds,
  focus, approval, evidence schema, cleanup or MCP/bridge checks. No acceptance
  is claimed.

The existing M01 ledger note that real hardware and live MCP-driven Play Mode
acceptance remain pending must stay accurate until both an approved live run of
`verify-mcp-playmode.mjs` and a human-run observation with its documented
limitations are recorded. Running this procedure is not proof of physical
hardware identity or of actual hardware acceptance.

## Offline verification of the procedure/harness guards

No hardware is needed to verify the guard logic:

```powershell
node TutorTools/test-mcp-playmode.mjs
```

The offline suite verifies that missing opt-in, non-interactive/CI/batchmode
flags, missing TTY, missing bridge project, out-of-range duration, invalid
client id and missing/wrong typed confirmation are refused; that physical report
negatives (background capture, hardware identity claim, virtual device leak,
oversized samples/devices, focus loss, partial cleanup, EditMode) are rejected;
and that evidence records always keep `hardwareAcceptance=false`,
`hardwareIdentityVerified=false` and redact key material.
