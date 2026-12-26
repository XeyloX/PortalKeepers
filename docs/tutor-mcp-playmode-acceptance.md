# Dedicated-MCP Play Mode acceptance harness (v1.37)

This document describes the independent, reproducible, fixture-only acceptance
harness added for v1.37. It drives real virtual keyboard/mouse, gamepad and
touch input plus runtime assertions through the **dedicated `tutor-mcp.mjs`
stdio/JSON-RPC server** and evaluates the returned structured evidence. It runs
in a disposable Unity project and never touches the primary checkout, a shared
sandbox, another worker's project, the OS desktop/clipboard or physical
hardware.

## Files

- `TutorTools/mcp-playmode-core.mjs` — dependency-free pure functions for
  request/response classification, bounded timeout helpers, approval/scope/payload
  control validation, result/evidence verification, secret redaction and
  physical-observation verification.
- `TutorTools/verify-mcp-playmode.mjs` — live harness CLI. Creates a disposable
  fixture project from the package archive, launches the fixture Editor, drives
  it through `tutor-mcp.mjs`, and writes sanitized summary/transcript evidence.
- `TutorTools/Verification/McpPlay/Editor/TutorMcpPlayFixture.cs` —
  fixture-only Editor bootstrap (`-executeMethod TutorMcpPlayFixture.Begin`). It
  enables per-client trust for one dedicated fixture client, enters Play Mode,
  sets up a `PlayerInput` fixture with Keyboard&Mouse/Gamepad/Touch schemes and
  a movement probe, writes `Library/TutorAcceptance/ready.json`, waits for
  `stop.flag`, restores state, revokes trust and exits.
- `TutorTools/Verification/McpPlay/Runtime/TutorMcpPlayDriver.cs` and
  `TutorMcpPlayFixtureRuntime.asmdef` — fixture-only runtime probe that moves
  its transform only when real Input System actions (`Move`, `GamepadMove`,
  `TouchPress`) are actuated, so assertions measure input effects instead of a
  hard-coded pass.
- `TutorTools/verify-physical-observation.mjs` — separate manual, interactive,
  bounded opt-in physical observation harness (see
  `tutor-physical-observation-procedure.md`).
- `TutorTools/test-mcp-playmode.mjs` — offline test suite (no Unity launch).

## Live usage (requires explicit approval)

```powershell
node TutorTools/verify-mcp-playmode.mjs --help
node TutorTools/verify-mcp-playmode.mjs --approved `
  --unity "C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" `
  --archive "TutorTools\Releases\com.tutorstudy.editor-<version>.tgz" `
  --work "C:\Users\<you>\AppData\Local\Temp" `
  --evidence "Library\UnityTutor\Verification\mcp-playmode-<stamp>"
```

Without `--approved` the CLI refuses with exit code 2 before creating a
project or launching Unity. The live run:

1. Creates a fresh disposable project under a unique temp directory with
   `com.tutorstudy.editor` as a `file:` package from the archive and
   `com.unity.inputsystem 1.20.1`.
2. Launches Unity in batch mode with `-executeMethod TutorMcpPlayFixture.Begin`
   and `-tutorAcceptanceClient tutor-v137-acceptance` (fixture-only path, never
   the primary checkout or shared Editor).
3. Waits for the fixture ready marker proving `playing=true`, Input System
   virtual input available and `Keyboard&Mouse` ready.
4. Spawns `tutor-mcp.mjs --project <disposable> --trust-client tutor-v137-acceptance`
   over stdio and performs:
   - `initialize` + `tools/list` handshake (tools `tutor_status`, `tutor_task`,
     `tutor_input`, `tutor_runtime_assert`).
   - `tutor_status` and `tutor_input status detail=full`: healthy bridge,
     `state=playing`, `playing=true`, `supported=true`, `busy=false`,
     `trusted=true`, matching `trustedClientHash` and input capabilities.
   - Control negative: an approved sequence **before** `tutor_task begin` is
     rejected with `SCOPE_REQUIRED`; an unapproved sequence is rejected by MCP
     with `isError=true` / `control-rejected`.
   - `tutor_task begin approved=true capabilities=["playmode","input"] ttlSeconds=300`.
   - Approved `tutor_input sequence` calls through MCP for:
     - virtual keyboard + mouse (`W` key assertion + mouse delta/scroll/button),
     - virtual gamepad (left stick/south button/trigger with movement assertion),
     - virtual touch (Began/Moved/Release lifecycle with movement assertion).
   - `tutor_runtime_assert` with two live checks (`exists Player`, `active Player=true`).
   - Cancellation: a second dedicated MCP server/client process sends
     `tutor_input cancel` while a 3-second sequence is running; the final
     response must be `CANCELLED` with full cleanup and the cancel call `OK`.
   - Post-cancel `tutor_input status` idle + cleanup check, then
     `tutor_task end approved=true` verifying scopes cleared.
5. Writes `stop.flag`; the fixture cleans up, exits Play Mode, revokes trust and
   writes `OK cleanup=full busy=false leakedVirtualDevices=0 stopReason=requested`
   (or `FAIL ...`). The harness verifies that result and scans logs, result,
   transcript and summary for the disposable fixture trust key without printing
   the key.
6. Writes sanitized `summary.json`, `summary.txt`, `mcp-transcript.json` and the
   fixture Unity log to the evidence directory. On success the disposable
   project is deleted unless `--keep`.

## Offline tests (no Unity Editor launch)

```powershell
node --check TutorTools/mcp-playmode-core.mjs
node --check TutorTools/verify-mcp-playmode.mjs
node --check TutorTools/verify-physical-observation.mjs
node --check TutorTools/test-mcp-playmode.mjs
node TutorTools/test-mcp-playmode.mjs
```

The offline suite (26 checks in the v1.37 branch) covers:

- **Classification:** OK/FAIL/ERROR/blocked (`SCOPE_REQUIRED`,
  `APPROVAL_REQUIRED`, `AUTH_FAILED`, `COLLABORATION_BLOCKED`, `Play mode
  required`), UNSUPPORTED, CANCELLED, RUNNING/in-progress, timeout/pending,
  no-response, conflict, protocol mismatch, malformed and unclassified
  responses; MCP `isError` control rejection, invalid request, malformed JSON
  and structured bridge errors.
- **Timeouts:** `withTimeout` fast/slow behavior and `ETIMEDOUT` classification;
  a real `bridge.mjs send --timeout 1` with no responder returns nonterminal
  `state=no-response` exit code 2 and is classified non-passing.
- **Controls:** input phase bounds (1–64 phases, 0.05–5s each, total ≤25s,
  approval, keys, mouse buttons, canonical gamepad buttons, stick/trigger ranges,
  touch ids/coordinates, assertions/until arrays); task capabilities/TTL bounds;
  CLI refusal without `--approved`; physical opt-in guards.
- **Result verification / negative cases:** valid evidence passes; EditMode
  (`playing=false` or missing), missing/empty evidence, zero checks, failed or
  mismatched checks, unclosed phases, wrong phase count/action/schema, unbounded
  evidence, unsatisfied required prerequisites/blocked dependents, partial/
  missing cleanup, busy/untrusted/wrong hash/wrong protocol responses, and
  `CANCELLED`/`ERROR` responses all fail verification. Runtime assertions require
  Play Mode, non-empty passing checks and matching detail/evidence; EditMode
  returns blocked and never passes. Cancellation requires `CANCELLED` + `OK`
  cancel + closed phases + full cleanup + Play Mode. Status/task verification
  requires trust/hash/Play Mode/capabilities/bounded scopes and cleared scopes
  on task end.
- **Real MCP/bridge offline transport:** spawns the actual `tutor-mcp.mjs`
  stdio server and `bridge.mjs` against a fake bridge responder project with a
  per-client `tutor-trust-2` store. Verifies status, scope denial, approved task
  scope, good sequence, runtime assertion, task end, EditMode spoof rejection,
  empty evidence rejection, partial/missing cleanup and untrusted rejection, and
  that the request carried `approved=true` and the per-client credential without
  leaking the key into logs/output.
- **Physical observation:** bounded focused report verification, 18 negative
  physical cases (background capture, `hardwareIdentityVerified=true`, virtual
  device inclusion, >64 samples, >8 devices, focus loss, missing limitations,
  partial cleanup, EditMode, etc.), 14 opt-in guard negatives, and evidence
  records that always keep `hardwareAcceptance=false` and
  `hardwareIdentityVerified=false` and redact keys.
- **Secret handling:** redaction of explicit secrets and `trustKey` fields,
  fixture result failure detection and leak detection.

### No false-pass rules enforced by the harness

An input sequence/start result passes only when **all** of these hold:
terminal `status=OK`, `playing=true`, `busy=false`, `supported=true`, trusted
per-client request with matching `trustedClientHash`, `tutor-evidence-1`
schema/action/status/bounded, satisfied required prerequisites (including
Play mode), no blocked dependents, expected phase count and closed phases with
sanitized input summaries, non-empty passing response and evidence checks of
the same count, and cleanup `overall=full` with all items restored including
`virtualDevices` and `independentRestoration`. EditMode responses, empty
evidence, zero checks and incomplete cleanup can never pass.

## Limitations

- **Corrective rerun (v1.37.1):** the explicitly approved harness was rerun on
  the final private archive `com.tutorstudy.editor-1.37.1.tgz` (SHA-256
  `18763534506a32cae702ba55be2a104b47347c4117347f1f58d6d741dc651bbf`) under
  Unity `6000.3.28f1` in a fresh disposable fixture project; all 16 cases
  passed with matching archive SHA, no shared-sandbox project or trust-store
  touch and no key leak. Standalone headless verification on the same archive
  passed 2/2 no-input, 17/17 input, lifecycle and autonomy checks.
- **Live harness integration evidence (v1.37.0):** after integration, the
  explicitly approved harness was executed locally on Windows with Unity
  `6000.3.28f1` and the packaged archive `com.tutorstudy.editor-1.37.0.tgz`
  (SHA-256 `517a9272bda5499c71f7253dbd519043d2a9a7a7ab8a7ab096409ef44629813c`):
  all 16 cases passed (fixture-ready, MCP handshake, bridge status, input status,
  scope/unapproved controls, task scope, virtual keyboard/mouse, gamepad and
  touch sequences, runtime assert, cancellation cleanup, post-cancel idle status,
  task end and fixture cleanup/no-leak scan). It ran in a disposable fixture
  project under the temp work directory and did not touch the shared sandbox or
  its trust store. `tutor-mcp-playmode-acceptance-1` evidence is recorded under
  `Library/UnityTutor/Verification/v137-mcp-playmode2` (not packaged).
- The harness itself fixes two integration-only edge cases exposed by the headless
  run: async bridge final responses preserve authenticated trusted-client identity
  for verification, and the fixture computes its post-cleanup device-count
  baseline after removing only devices it added.
- The dedicated MCP server exposes no `play.enter`/`play.exit`/`verify.run`
  tools. Fixture Play Mode entry/exit is therefore handled by the fixture-only
  Editor bootstrap reading a stop marker; input, task scopes, runtime assertions
  and cancellation are fully MCP-driven.
- Virtual keyboard/mouse/gamepad/touch input is Input System simulation, not
  physical hardware or real learner presence. MCP bridge calls are synchronous
  in `bridge.mjs`/`tutor-mcp.mjs`, so live cancellation uses a second dedicated
  MCP process to publish `input.cancel`.
- The harness runs the disposable Editor with `-batchmode -nographics`; no OS
  capture, screenshots, clipboard, real user data or credentials are used. The
  generated fixture trust key is in-memory-only for scanning and redacted from
  all outputs; the disposable project is deleted on success.
- The live run still depends on a local Unity Editor installation, package
  archive and Input System package resolution; project creation follows the
  existing `verify-standalone.mjs` manifest pattern.

## Integration status (completed in v1.37.0)

The shared aggregation scripts and records were integrated and verified:

- `TutorTools/verify-acceptance.mjs` includes the offline `test-mcp-playmode.mjs`
  suite and an explicitly approved live stage requiring both
  `--run-mcp-playmode` and `--approve-mcp-playmode`, passing the release archive
  and recording/validating `summary.json` (`tutor-mcp-playmode-acceptance-1`).
- `TutorTools/acceptance-matrix.mjs` and the C# acceptance matrix report
  reference the acceptance schema, offline suite, live harness and new docs;
  `TutorTools/remediation-ledger.json` / `docs/tutor-remediation-checklist.md`
  record M01 live harness evidence separately from pending physical-hardware
  acceptance.
- `TutorTools/Verification/README.md`, `CHANGELOG.md`, package/MCP version
  1.37.0, release manifest/archive and MCP/input docs link the harness and
  physical observation procedure. Sandbox trust migration and external
  acceptance remain deferred by instruction; no physical-hardware acceptance is
  claimed.
