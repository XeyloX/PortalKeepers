# Tutor Study Game view visual capture (v1.36.0 M06)

This milestone adds a separate, explicitly approved, bounded visual capture
component for Game view debugging evidence. It was integrated into the private
v1.36.0 candidate alongside the existing read-only textual/SVG `visual.evidence`
view, `LocalBridge.cs`, MCP tools, package file allowlist and release metadata.
The shared-surface contract remains documented below as the integration
reference.

## Scope and capabilities

Files added by this component:

- `Assets/Editor/TutorStudy/TutorVisualCaptureCodec.cs` — portable, engine-neutral
  RGBA image container, real PNG encoder/decoder (8-bit RGBA/RGB, zlib +
  Adler-32 + chunk CRC, filters 0–4, strict trailing/unknown-critical-chunk
  rejection), area-average downscale, average luma and pixel diff.
- `Assets/Editor/TutorStudy/TutorVisualCaptureStore.cs` — request/authorization
  policy, bounded manifest JSON serializer/validator, atomic session store,
  retention, stale recovery, frame retrieval, verified replay and comparison.
- `Assets/Editor/TutorStudy/TutorVisualCapture.cs` — Unity Editor component
  `TutorStudy.VisualCapture` using `ScreenCapture.CaptureScreenshotAsTexture()`
  after `WaitForEndOfFrame()` in a coroutine hosted by a hidden runner.
- `Assets/Editor/TutorStudy/TutorVisualCaptureRunner.cs` — hidden
  `HideAndDontSave` MonoBehaviour that owns the capture coroutine.
- `Assets/Editor/Tests/TutorV136VisualCaptureRegression.cs` — EditMode NUnit
  regressions for policy, actual pixels/PNG/codec, store operations, bounds,
  read-only behavior, tamper rejection, retention and recovery.

The core codec/store files have no `UnityEngine` dependency and are compiled
and exercised offline as well as inside the Editor assembly.

### Capture flow

1. `VisualCapture.Start(request, approved)` requires explicit approval,
   unpaused Play Mode, the focused Game view and no active visual capture.
   Other input operations may be checked by the bridge/MCP layer; the capture
   component itself only enforces its own busy flag.
2. On start the store root `Library/TutorStudy/VisualCaptures` is created if
   needed, bounded stale recovery runs, a session id is created
   (`vc-yyyyMMddTHHmmssZ-xxxxxxxx`) and a private
   `<sessionId>.staging/frames/` directory is created.
3. A coroutine waits for each requested interval, then yields
   `WaitForEndOfFrame` and calls `ScreenCapture.CaptureScreenshotAsTexture()`.
   Source dimensions are checked (at most 4096 per side and 9,000,000 pixels),
   RGBA is converted to top-left row order, area-average downscaled to the
   requested maximum dimension (128–1024) and stored as a lossless PNG with
   SHA-256 and metadata (dimensions, bytes, elapsed seconds, average luma).
4. After the last frame, the manifest is written atomically inside staging and
   the directory is published with one `Directory.Move` to
   `<sessionId>/manifest.json` + `frames/NNN.png`. Retention then prunes old
   valid sessions best-effort (4 sessions / 12,000,000 bytes store footprint).
   Any error before publishing discards staging.
5. The session stops on completion, explicit `Cancel()`, focus loss, pause,
   Play Mode exit, assembly reload, watchdog timeout (15 s) or error. The
   hidden runner, Editor update hook, staging directory and every owned
   Texture2D are cleaned up, and a `CleanupReport` (`overall=full|partial|failed`)
   is produced with items `captureSession`, `stagingArtifacts`,
   `backgroundCapture`, `ownedTextures`, `independentRestoration`.
6. `VisualCapture.Finished(status, detail, report)` fires once with
   `status=OK|CANCELLED|ERROR`; failed starts never fire it and never replace
   `LastReport`.

### Explicit privacy and non-goals

- No desktop capture, OS window capture, clipboard access, background capture,
  offscreen capture, network transfer, telemetry, scene/asset/settings writes
  or progress/learning mutation exists in this component.
- The Game view must be focused and application active for every frame; losing
  focus cancels the session and marks background capture disabled.
- Stored images are local project evidence and may contain game content.
  Reports, manifests, replay/compare/frame metadata and cleanup items contain
  no absolute store path, trust key, raw client id or network destination.
  `VisualCaptureFrameResult.base64` is the only image payload; consuming
  surfaces must not dump it into bounded text summaries.
- Capture is not proof of gameplay correctness, visual quality, accessibility
  or learning mastery. Replay re-verifies stored PNG evidence; it is not
  gameplay input replay.

## Bounds

| Limit | Value |
|---|---|
| Frames per session | 1–8 (default 1) |
| Interval | 0.1–5.0 s (default 0.25) |
| Requested span `(frames-1)*interval` | <= 10 s |
| Max source capture | 4096 per side, 9,000,000 pixels |
| Stored max dimension | 128–1024 (default 640) |
| Frame PNG bytes | <= 1,500,000 |
| Session frame bytes | <= 6,000,000 |
| Stored sessions / bytes | <= 4 valid sessions, <= 12,000,000 bytes footprint (pruned best-effort; read-only operations never prune) |
| Manifest JSON | <= 65,536 characters, strict depth <= 16, duplicate keys rejected |
| Base64 frame result | <= 2,000,000 characters |
| Capture watchdog | 15 s |
| Recovery scan | <= 256 top-level entries; list scan <= 64; list results <= 8 |
| Labels | <= 80 chars after whitespace collapse; no control characters or `/` `\`; empty becomes `capture` |
| Text arrays | items <= 160, limitations <= 8, each string <= 320 chars |

## Store safety and schemas

Storage layout is fixed:

```
Library/TutorStudy/VisualCaptures/
  <sessionId>.staging/frames/NNN.png        (in progress only)
  <sessionId>/manifest.json
  <sessionId>/frames/NNN.png
```

- Session ids are strictly `^vc-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{8}$`; only
  validated ids and fixed relative frame names (`frames/NNN.png`) are joined
  under the root with full-path containment checks. Root, directories and files
  with reparse points are refused/never followed, including during recovery.
- Manifest writes use a temp file + move inside staging; publication is a
  single directory rename. Invalid or partial sessions are never listed or
  served by read-only calls.
- `RecoverStale` is bounded, only called by an approved start (or explicit
  maintenance), removes valid-id `*.staging` directories and structurally
  invalid session directories only when they contain exclusively owned file
  shapes, preserves unrelated files/directories and unsafe layouts, skips
  reparse points, then applies retention.
- `List`, `GetSummary`, `GetFrame`, `GetFrameBytes`, `Replay` and `Compare` are
  strictly read-only: they do not recover, prune, create or modify anything.
  `Replay`/`GetFrame`/`Compare` re-read bounded frame bytes, verify exact size
  and SHA-256, decode PNG within manifest dimensions and verify dimensions and
  average luma. Any tamper/mismatch throws a safe `InvalidDataException`.
- `Replay` schema `tutor-visual-replay-1` has `readOnly=true`, `bounded=true`,
  `verified=true`, `verifiedOnly=true`, `inputReplay=false`,
  `progressMutation=false` and per-frame hash/PNG verification plus pixel diffs
  from the previous stored frame. `Compare` schema
  `tutor-visual-capture-compare-1` reports `dimensionsMatch`,
  `changedPixels`, `maxChannelDelta`, `changedRatio`, `meanAbsDelta`, change
  bounding box, `classification` (`identical`, `minor-change` when ratio <=
  0.05, `substantial-change`, `dimensions-differ`) and tolerance (0–255).
- `GetFrame` schema `tutor-visual-capture-frame-1` returns bounded base64 PNG
  plus metadata and `hashVerified=true`, `pngVerified=true`, `readOnly=true`.
- `VisualCaptureReport` schema `tutor-visual-capture-1` carries approved/focus/
  background flags, frame metadata, limits, recovery/prune/retention counts,
  texture create/release counts, items and limitations, without local paths.

## Public component API

`TutorStudy.VisualCapture` (Editor):

```csharp
const string Schema = "tutor-visual-capture-1";
event Action<string, string, VisualCaptureReport> Finished;
bool Busy { get; }
string Status { get; }
VisualCaptureReport LastReport { get; }
VisualCaptureReport CurrentReport { get; } // active ?? last
CleanupReport Cleanup { get; }
string StoreRoot { get; } // <LocalBridge.Root>/VisualCaptures
VisualCaptureRequest Validate(VisualCaptureRequest request);
void Start(VisualCaptureRequest request, bool approved);
void Cancel();
VisualCaptureSessionSummary[] ListSessions();
VisualCaptureReplay Replay(string sessionId);
VisualCaptureFrameResult GetFrame(string sessionId, int frameIndex);
VisualCaptureComparison Compare(string beforeSessionId, int beforeFrame,
    string afterSessionId, int afterFrame, int tolerance = 0);
```

Core store methods use the same names with an explicit `root` first argument,
plus `TutorVisualCaptureStore.BeginStaging`, `AppendFrame`, `Commit`,
`DiscardStaging`, `RecoverStale` and `DefaultRootPath(dataPath)`.

## Integration contract reference (integrated in private v1.36.0)

These shared-surface changes were applied during v1.36.0 integration and are
documented here as the exact request/response, authorization, MCP and audit
contract. The integration status section below records the verification
boundary.

### `Assets/Editor/TutorStudy/LocalBridge.cs`

`Request` additions (all serialized public fields):

```csharp
public string visualLabel, visualSessionId, visualBeforeSessionId, visualAfterSessionId;
public int visualFrameCount = 1, visualMaxDimension = 640, visualFrameIndex;
public int visualBeforeFrameIndex, visualAfterFrameIndex, visualTolerance;
public float visualIntervalSeconds = .25f;
```

Use `visualLabel` (not `target`) for the display label. Existing `approved` and
request id/hash fields are reused. `TutorAutomation` request hash covers every
serialized request field, so the visual fields become part of id-conflict
protection automatically.

`Response` additions:

```csharp
public VisualCaptureReport visualCapture;
public VisualCaptureReplay visualReplay;
public VisualCaptureComparison visualCompare;
public VisualCaptureFrameResult visualFrame;
public VisualCaptureSessionSummary[] visualSessions;
```

Action sets and capability names:

- `ReadOnlyActions` add `visual.capture.status`, `visual.capture.list`,
  `visual.capture.replay`, `visual.capture.frame`, `visual.capture.compare`.
- `GatedActions` add `visual.capture.start`, `visual.capture.cancel`.
- Add `VisualCaptureActions = { "visual.capture.start", "visual.capture.cancel" }`.
- `CapabilityList()` add `visual.capture.start`, `visual.capture.status`,
  `visual.capture.cancel`, `visual.capture.list`, `visual.capture.replay`,
  `visual.capture.frame`, `visual.capture.compare` (capture is always
  available in Editor Play Mode; no optional package is needed).
- `IsKnownAction`, `IsReadOnly`, `IsGated`, `IsMutating` inherit the set
  membership; `visual.capture.start` is mutating for crash/uncertainty policy
  (it only writes bounded evidence and starts capture, but it starts a live
  operation and must not be auto-retried).

Authorization rules in `Poll`/`Authenticate`:

- Trusted gated capability selection: if `VisualCaptureActions.Contains(action)`
  require `TutorAutomation.HasScope(request.clientId, "visual")` (extend
  `TutorAutomation.AddScopes` allowlist beyond `playmode`/`input`/`edit` and
  document the new `visual` task scope).
- Trusted or untrusted `visual.capture.start` always requires
  `request.approved == true` (`APPROVAL_REQUIRED` otherwise); untrusted requests
  additionally require `ActionsEnabled`; `visual.capture.start` must be in the
  untrusted `needsApproval` expression.
- `visual.capture.cancel` follows `input.cancel`: requires `ActionsEnabled` for
  untrusted or scope `visual` for trusted, but does not require approval so a
  running session can always be stopped.
- Read-only auth: `visual.capture.status` is allowed when
  `ReadsEnabled || ActionsEnabled` (like `input.status`); `list`, `replay`,
  `frame`, `compare` require trusted request or `ReadsEnabled` (like other
  read-only actions).
- Collaboration guard: `TutorCollaboration.Guard` must block
  `visual.capture.start` while collaboration/Scene Fusion is connected; allow
  `visual.capture.cancel` so an active capture can still be stopped. Any
  existing collaboration start path that invalidates input operations should
  also cancel an active `VisualCapture` session.

Static wiring and execution:

- Subscribe `VisualCapture.Finished += OnVisualCaptureFinished;` in the static
  constructor and track `activeVisualId`, `activeVisualAction`,
  `activeVisualClientId` (mirroring `activeInputId`). Add
  `ActiveVisualIdValue` (nullable/empty accessor) if the bridge exposes active
  operation ids, and include matching client/global stops in
  `StopDependentOnAuthFailure` and `StopDependentOperations` by calling
  `VisualCapture.Cancel()` when the active visual request is affected.
- `Inspect` switch cases (read-only):
  - `visual.capture.status`: `r.visualCapture = VisualCapture.CurrentReport`;
    `r.items = report?.items ?? empty`; `r.detail = VisualCapture.Status`.
  - `visual.capture.list`: `r.visualSessions = VisualCapture.ListSessions()`;
    detail with count; items one compact line per summary (id, label, frames,
    dimensions, bytes; no paths).
  - `visual.capture.replay`: `r.visualReplay = VisualCapture.Replay(q.visualSessionId)`;
    `r.items = r.visualReplay.items`; compact detail.
  - `visual.capture.frame`: `r.visualFrame = VisualCapture.GetFrame(q.visualSessionId, q.visualFrameIndex)`;
    `r.items = r.visualFrame.items`.
  - `visual.capture.compare`: `r.visualCompare = VisualCapture.Compare(q.visualBeforeSessionId,
    q.visualBeforeFrameIndex, q.visualAfterSessionId, q.visualAfterFrameIndex, q.visualTolerance)`;
    `r.items = r.visualCompare.items`.
- `ExecuteAction`:
  - `visual.capture.start`: require `q.approved`; require not
    `VirtualInput.Busy || PhysicalInput.Busy || VisualCapture.Busy`; validate
    `new VisualCaptureRequest { label = q.visualLabel, frameCount = q.visualFrameCount,
    intervalSeconds = q.visualIntervalSeconds, maxDimension = q.visualMaxDimension }`;
    call `VisualCapture.Start(request, true)`; set active visual id/action/client;
    write a `RUNNING` response via `WriteResponse(q.id, State(q, "RUNNING",
    VisualCapture.Status), false)` with `r.visualCapture = VisualCapture.CurrentReport`.
  - `visual.capture.cancel`: capture `wasBusy = VisualCapture.Busy`, call
    `VisualCapture.Cancel()`, verify not still busy, reply `OK` with detail
    `wasBusy ? "Cancelled" : "Idle"`.
  - `OnVisualCaptureFinished(string status, string detail, VisualCaptureReport report)`:
    clear active visual fields, build `State(new Request { id = id }, status, detail)`,
    set `r.visualCapture = report ?? VisualCapture.LastReport`, `r.cleanup = VisualCapture.Cleanup`,
    `r.items = r.visualCapture?.items ?? empty`, `r.evidence = TutorEvidence.Build("visual.capture.start", r)`,
    and overwrite the response file (`WriteResponse(id, r, true)`). `WriteResponseFile`
    uses `JsonUtility` on the serializable visual result fields, so no extra
    manual JSON append should be needed; `visualFrame` base64 is serialized in
    the response file for the frame action only and never logged.

### MCP (`TutorTools/tutor-mcp.mjs`, docs and `test-mcp.mjs`)

- Add a `tutor_visual_capture` tool (mutating because of approved capture/
  cancel; `readOnlyHint=false`) with `operation` enum:
  `status | start | cancel | list | replay | frame | compare`.
  Pre-bridge validate and mirror bounds: label <= 80 chars (pass as
  `visualLabel`), `frameCount` 1–8, `intervalSeconds` 0.1–5,
  `(frameCount-1)*intervalSeconds <= 10`, `maxDimension` 128–1024, session id
  regex, frame indexes >= 0, tolerance 0–255. `start` requires strict boolean
  `approved=true`; never infer approval. Map session/frame fields and always
  send fresh request ids.
- Map operations to bridge actions: `status -> visual.capture.status`,
  `start -> visual.capture.start` (approved), `cancel -> visual.capture.cancel`,
  `list -> visual.capture.list`, `replay -> visual.capture.replay`,
  `frame -> visual.capture.frame`, `compare -> visual.capture.compare`.
- Keep MCP text output compact and bounded (24,000-character cap): never include
  `visualFrame.base64` or raw base64 anywhere in text/error/console output.
  For `status`/`start` include status, flags, limits, frame metadata, cleanup
  and items within cap; for `list` include summary rows; for `replay` include
  per-frame verified metadata/diffs; for `compare` include classification and
  change metrics. For `frame`, return an MCP image content block
  (`{ type: "image", data: base64, mimeType: "image/png" }`) plus a compact
  text block with session/frame metadata and verification flags, only after
  verifying the returned response file is bounded and base64 <= 2,000,000
  characters. Enforce appropriate response-file read cap (>= response size,
  bounded, no unbounded read), and do not write captured payloads to logs.
- `tutor_task` `capabilities` enum and handler allowlist must add `"visual"`
  (update `TutorAutomation.AddScopes` server-side as above). Existing
  `tutor_visual_evidence` stays separate and read-only; update its topic text
  to point to `tutor_visual_capture` for explicit image capture.
- Add `tutor://docs/visual-capture` (or extend the visual-evidence topic) with
  approval/focus/privacy/bounds guidance, byte/frame limits, base64 non-dump
  rule and explicit statement that capture is Game view only and local.
- Add offline `test-mcp.mjs` coverage for validation/approval rejection before
  bridge send, session-id/name safety, frame base64 omission from text, bounded
  request payload, operation-to-action mapping, and image content construction.
- Update `TutorTools/package.mjs` file allowlist and doc topics for all new
  C#/meta/test/doc files; do not include runtime `Library` capture files.

### Security audit (`TutorSecurityPrivacy.cs`) and docs

- Update the screenshot/visual capture policy item from "no automatic capture"
  wording to: automatic/background/desktop/clipboard/window capture is never
  performed; optional explicitly approved, focused, unpaused Play Mode Game
  view PNG capture is available through `VisualCapture`/bridge/MCP with the
  bounds above, local-only storage under `Library/TutorStudy/VisualCaptures`,
  no network/telemetry/progress mutation, and base64 payloads excluded from
  text summaries.
- Update `docs/tutor-visual-evidence.md` (already linked here) to keep its
  read-only text/SVG statement and reference this document.
- Update `docs/tutor-security-recovery.md`, `docs/tutor-known-limitations.md`,
  `docs/tutor-mcp.md` and task-scope docs for the `visual` scope/actions,
  privacy limits and recovery behavior. Update MCP/tool count expectations as
  needed. Prime handles version/changelog/release metadata.

## Verification evidence and limitations

## Integration status (v1.36.0)

The contract above is integrated in the private v1.36.0 candidate: LocalBridge
fields/actions/capabilities and `OnVisualCaptureFinished`, `TutorAutomation`
`visual` scope and pending `visual:<id>` reporting, collaboration guard
blocking start while allowing reads/cancel, security audit policy/store metadata,
bounded response-file writes/reads, MCP `tutor_visual_capture` with verified
frame image content blocks, `tutor_task` `visual` capability,
`tutor://docs/visual-capture` and package allowlist/metadata. Final local
verification evidence is recorded in `F:\UnityProjects\TutorCoordination-v132\v136-integration.md`.

Offline verification performed in this isolated worktree (no Unity Editor was
opened, no sandbox or other project was touched, and no live screenshot or
Play Mode behavior was verified):

- `dotnet run --project v136-offline.csproj` on the portable codec/store
  sources: 326 checks passed, 0 failed. The harness exercises policy/approval/
  session-id validation, real PNG encode/decode (RGBA and RGB, filters 0–4,
  CRC/Adler/trailing/bounds rejection), downscale/luma/diff, atomic staging/
  publish/discard, byte/frame/session/store caps, retention, stale/corrupt
  recovery with preservation of unrelated/unsafe entries, read-only mutation
  checks, manifest strict JSON/tamper rejection, traversal rejection, frame
  verification, replay, compare and base64 bounds.
- Targeted Roslyn compilation against installed Unity 6000.3.28f1
  `netstandard 2.1` reference and UnityEngine/UnityEditor assemblies with
  temporary stubs for `LocalBridge`/`CleanupReport` succeeded for the new
  editor component. The new EditMode test file also passed targeted Roslyn
  compilation against the Unity assemblies and NUnit framework.
- The new EditMode tests were **not executed** in Unity here because the task
  prohibits opening the Editor. No real `ScreenCapture.CaptureScreenshotAsTexture`
  output, Game view focus/coroutine timing, Play Mode exit cleanup or Unity
  serialization of `VisualCaptureReport` has been runtime-verified. Offline
  stubs prove compilation and portable logic only, not live capture. In
  particular, the vertical row-order conversion from `Texture2D.GetPixels32()`
  to top-left PNG rows follows Unity's texture convention and must be checked
  for upright orientation during the live smoke test.

Integration follow-up performed for private v1.36.0: the LocalBridge/MCP/
package/security-audit changes above were applied, offline MCP tests including
validated frame image-block/base64-omission coverage pass, EditMode regression
coverage runs in Unity 6000.3.28f1, and packaged standalone checks are recorded
in the coordination report. A live approved PlayMode capture smoke test
(actual Game view pixels/upright orientation, focus-loss cancellation and
cleanup) in the sandbox/project still requires explicit user approval; it is
reported as deferred rather than claimed live-verified.
