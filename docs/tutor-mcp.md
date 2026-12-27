# Tutor Study MCP (v1.40.0)

The optional dedicated Tutor Study MCP stdio server (`TutorTools/tutor-mcp.mjs`,
packaged as `Tools/tutor-mcp.mjs` with `Tools/bridge.mjs`) lets AI clients use a
standard MCP interface without Chat on Steroids, OpenCode or another Unity MCP
package. Node.js is required for this adapter; the Unity Editor package does
not install Node or open network connections.

## Client setup

Print a configuration template without editing any client config:

```powershell
node Tools/tutor-mcp.mjs --print-config --client claude-desktop --project C:\path\to\UnityProject
```

Clients: `claude-desktop`, `claude-code`, `cursor`, `vscode`, `windsurf`,
`opencode`, `codex`, `gemini-cli`, `generic-stdio`. Use `tutor_connectivity` for
multi-editor/client discovery and `tutor_client_setup` for plan/validate and
opted-in (`--allow-config-write` + `approved=true`) backup/apply/rollback; see
`docs/tutor-connectivity.md`. Rollback markers include integrity metadata; legacy,
corrupt, unsupported or later-changed configs are refused without modifying files.
Copy the printed JSON/command into the client configuration and
restart that client. Local Trust in Tutor Study remains a separate permission.
Never place trust keys in prompts, config templates, logs or shared documents.

## Interface

- Initialize returns onboarding instructions and negotiates MCP protocol
  versions `2025-06-18`, `2025-03-26` or `2024-11-05` (falling back to the
  latest supported version for unknown requests).
- Tools (40). Read-only:
  `tutor_status`, `tutor_guide`, `tutor_environment`, `tutor_context`,
  `tutor_learning_view`, `tutor_teaching_plan`, `tutor_connectivity`,
  `tutor_code_analysis`, `tutor_source_index`, `tutor_verification`, `tutor_adapters`, `tutor_compatibility`,
  `tutor_visual_evidence`, `tutor_collab_learning`,
  `tutor_lesson_share_preview`, `tutor_mastery_assessment`, `tutor_attempts`,
  `tutor_editor_plan`, `tutor_inspect`, `tutor_lesson_info`,
  `tutor_window_state`, `tutor_runtime_assert`, `tutor_security_audit`, `tutor_distribution`, `tutor_acceptance_matrix`;
  approved state-changing tools: `tutor_input` (sequence/start/observe require
  `approved=true`; status/cancel do not grant approval), `tutor_attempt_record`, `tutor_collab_action`,
  `tutor_lesson_share_export`, `tutor_mastery_record`,
  `tutor_editor_action`, `tutor_window_control`, `tutor_lesson_action`,
  `tutor_temp_lesson`, `tutor_deferred_issue`, `tutor_task`,
  `tutor_client_setup` (apply/rollback additionally requires
  `--allow-config-write`), `tutor_visual_capture` (status/list/replay/frame/compare
  are read-only; start requires explicit `approved=true`, focused unpaused Play Mode
  and trusted capability `visual`; cancel is always safe without approval),
  and `tutor_lesson_package` (templates/preview/draft are read-only; apply
  requires explicit `approved=true`, trusted capability `lessons` for trusted
  clients, and preview-first/replacement confirmation; call
  `tutor_lesson_action operation=reload approved=true` separately when
  `reloadRequired=true`).
  The frame result returns a verified bounded MCP image content block plus compact
  metadata and never base64 in text/errors/logs.
- `tutor_lesson_package` validates bounded `packageJson` (24,000-character
  bridge transport cap), redacts hints/raw package/credential-like text and
  returns bounded preview/draft/apply projections. Packages are `tutor-lesson-pack-1`
  up to 240,000 characters in the Editor UI/service; apply writes only
  TutorialPacks files/manifests/backups and never mutates progress.
- `tutor_editor_plan` dry-runs controlled fixture edits or reads history;
  `tutor_editor_action` applies/rolls back only with approved=true and a local
  trusted task scope of capability `edit`.
- State-changing tools require explicit `approved=true` after learner approval;
  raw project mutation actions are not exposed. Bridge permissions, local trust,
  capability task scopes, expiration, collaboration guard and authorization
  still apply to every request.
- Resources: 34 resources (33 topics plus `tutor://docs/index`): overview,
  quickstart, teaching, teaching-guide, adaptive-teaching, learning-ui, code-analysis, project-intelligence,
  gameplay-verification, input-verification, unity-adapters, visual-evidence, visual-capture, collab-learning,
  lesson-sharing, lesson-packs, mastery-assessment, controlled-editing, compatibility-architecture,
  security-recovery, distribution-maintenance, acceptance-matrix, attempt-history, context, inspection,
  evidence, collaboration, troubleshooting, environment, fallback, client-config, handoff, bridge-protocol.
  Each topic is summarized first and capped.
- Prompts (6 prompts): `start_tutor_lesson`, `diagnose_unity_issue`,
  `review_unity_work`, `guide_next_teaching_step`, `resume_tutor_session`,
  `author_tutor_guidance`.

## v1.41 advisory teaching guidance (private; server version remains 1.40.0)

This branch adds an MCP-only advisory teaching/authoring layer without changing
StudyWindow, the runtime validator, the bridge/C# teaching policy or the
reported package version.

- Fresh clients, including tools-only clients, discover compact start/resume
  guidance from `initialize` instructions, `tutor_onboarding` (still four steps,
  at most eight tools and at most 2,400 characters) and compact `tutor_status`.
  Both expose `tutor://docs/teaching-guide` plus the `resume_tutor_session` and
  `author_tutor_guidance` prompts. `tutor_guide(topic=teaching-guide,
  depth=summary)` returns a concise pointer; `depth=full` returns bounded
  original guidance (about 7.3 KB, below the 12,000-character document cap).
- `docs/tutor-teaching-guide.md` mirrors the full resource. It synthesizes
  original guidance from Unity Learn Unity Essentials and Junior Programmer
  Player Control, Jasper Flick's Catlike Coding Basics and Movement, NCCE PRIMM
  and the EEF Metacognition and Self-Regulated Learning report, with explicit
  source limitations. No lesson text is copied, school/classroom evidence is
  not assumed to generalize to every Unity learner, and Catlike Coding version
  or geometry differences are called out.
- Guide content covers inspecting actual Unity version/packages, relevant
  scene/code, preferences and attempt/mastery evidence; observed vs unknown
  facts; asking the goal only when unknown; one concrete achievable task with
  actionable menu/navigation/Inspector paths and purpose; actual intermediate
  implementation steps (not an empty script) written by the learner; observable
  verification; plain corrective feedback; optional progressive hints;
  adapting assistance, valid alternatives versus prerequisites, geometry and
  package-version differences; and separating structural, gameplay and
  understanding evidence (a self-confirmed review or empty script is not
  gameplay proof).
- `tutor_guide` and `tutor_teaching_plan` accept an optional `style` object with
  at most six advisory string fields: `format`, `tone`, `persona`, `language`,
  `depth`, `pacing` (each 1-64 characters). Values are locally validated against
  control characters, credential-like text, absolute local paths and
  instruction-injection phrases. Guide output appends "Advisory presentation
  preferences (user-customizable; not enforced)" plus hard boundaries.
- For `tutor_teaching_plan`, `style` is never sent to the Unity bridge or C#
  runtime; the `teaching.plan` payload is unchanged. Compact and full responses
  add `advisoryPresentation` metadata (`advisory=true`, `enforced=false`,
  `userCustomizable=true`, hard boundaries `authorization/approval`, `privacy`,
  `evidence honesty`, `security`, and a non-enforcement note). Only those
  authorization/approval, privacy, evidence honesty and security boundaries are
  hard; Tutor Study does not enforce pedagogy or presentation style.
- Prompts `start_tutor_lesson`, `diagnose_unity_issue`, `review_unity_work`,
  `guide_next_teaching_step`, `resume_tutor_session` and the new
  `author_tutor_guidance` reinforce observed-vs-unknown evidence,
  learner-authored steps and assessment boundaries. They remain advisory text,
  not runtime enforcement.
- Offline evidence: `node TutorTools/test-teaching-guidance-offline.mjs` checks
  tools-only discovery, compact budgets, guide content/sources, style
  validation and flexibility, prompt terms, advisory bridge isolation and docs;
  `test-fresh-onboarding.mjs` adds fresh discovery/style checks and
  `test-distribution.mjs` checks the packaged MCP bytes/markers. No Unity
  Editor was launched and no live sandbox, progress, scene, settings or archive
  was touched. Local offline tests do not establish independent external
  acceptance.

## v1.37.1 corrective intelligence notes

- `tutor_context` project facts now include bounded saved-source revision/file
  facts; unsaved Editor buffers and compiled state are explicitly not implied.
  MCP incremental context recovers its diff from the bounded MCP cache after a
  bridge baseline loss instead of misreporting all attributes as changed.
- `tutor_source_index` supports `detail=compact|full`, includes its request `id`
  and an `omitted` count summary, and returns a `recoverHint` naming
  `node TutorTools/bridge.mjs recover <id>` when bounded evidence is omitted or
  full detail exceeds the MCP cap. Absolute compiler locations are never
  emitted (`compilerLocationPresent` only; provenance/fallback reasons are
  path-free). Full durable responses remain locally retrievable by request id.
- `bridge.mjs recover <id>` checks existing durable responses even with
  `--timeout 0`, distinguishes queued/in-progress requests (`state=pending`,
  `phase=queued|in-progress`, exit 2) from unknown ids, and leaves RUNNING
  responses pending rather than claiming missing evidence.
- Interrupted read claims under `Library/TutorStudy` remain resumable by the
  Editor for up to 10 minutes across reconnects. An older abandoned read claim
  is converted into a durable path-free `ERROR` response
  (`INTERRUPTED_NOT_REPLAYED`, `retryable=false`) and removed, while fresh read
  claims keep resuming and malformed/mismatched stale claim files are not
  replayed. This prevents `recover` from reporting an abandoned read as pending
  forever.
- Compact `tutor_input` results surface bounded `failedChecks` with category,
  expected/actual and `explanationBasis`/explanation (measured/observed) versus
  hypothesis (inferred, must be re-tested), plus `prerequisites`,
  `blockedDependents`, `followUpChecks` and `failureContext`
  (`blocked-prerequisites`, `check-failures`, `request-or-runtime-status` or
  `none`). Missing environment/approval prerequisites are therefore not
  presented as gameplay assertion failures, and follow-up checks come from
  recorded evidence rather than fabricated runtime facts; hidden hints are
  never included.

## Fallback clients

Clients with tool-only MCP support can use the tools; clients without MCP can
use `node Tools/bridge.mjs discover --json`, `status --json`, `send --json ...`
and `recover <id>` with the handoff prompt from `tutor://docs/handoff` or
`tutor_guide(topic=fallback)`.

## Verification and limitations

Run `node TutorTools/test-mcp.mjs` for standard stdio protocol checks and add
`--project F:\path\to\UnityProject` for live bridge inspections. Run
`node TutorTools/test-lesson-packs.mjs` for the bounded lesson-package MCP
mapping/approval/redaction checks. This verifies the protocol harness and live
bridge; independent live AI-client acceptance (A09) and fresh-conversation
acceptance (A10) are tracked separately.

## v1.37.1 lesson-package preview authorization corrective integration

`tutor_lesson_package` preview/draft results expose the 64-character lowercase
`stateFingerprint` and effective `replaceExisting` setting. `apply` requires
`approved=true`, the preview's `expectedStateFingerprint` and the same
`replaceExisting` flag; missing, invalid, stale or changed-payload requests are
rejected before any write or backup. On `preview-stale` the tool returns a
bounded error instructing the caller to discard the old preview and approval,
run preview again and require fresh explicit learner confirmation; it never
auto-retries or changes the replacement flag, and it does not leak raw package
JSON or paths. See `docs/tutor-lesson-packs.md`.

## v1.37.0 versioned lesson packages and dedicated-MCP Play Mode acceptance

Adds `tutor_lesson_package` (`templates`, `preview`, `draft`, and
approval-gated `apply`) plus `tutor://docs/lesson-packs` (40 tools/32 resources)
and the `lessons` task capability; see `docs/tutor-lesson-packs.md`. The
accessible Study window also exposes a Lesson Packs window with preview-first,
replacement confirmation and explicit reload semantics, never mutating progress
or selecting lessons automatically.

Adds the explicit-approval disposable dedicated-MCP Play Mode harness
(`TutorTools/verify-mcp-playmode.mjs --approved`, offline suite
`TutorTools/test-mcp-playmode.mjs`) and manual physical observation procedure
(`docs/tutor-physical-observation-procedure.md`). The harness drives real
virtual keyboard/mouse, gamepad and touch sequences, runtime assertions,
cancellation and cleanup/restoration through the actual `tutor-mcp.mjs` stdio
server in a disposable fixture project; it is simulation, not physical hardware
acceptance. See `docs/tutor-mcp-playmode-acceptance.md`.


## v1.14.0 onboarding context

Adds the read-only `tutor_context` tool (15 tools total), `tutor://docs/context`
(14 resources total) and `resume_tutor_session` prompt (4 prompts total). Pass
`sinceRevision` for incremental context and `expectedLessonRevision` or
`expectedProjectRevision` for stale-state conflict detection. Hidden hints,
trust keys, raw client ids, absolute paths and issue summaries are excluded.


## v1.15.0 adaptive teaching plan

Adds the read-only `tutor_teaching_plan` tool (16 tools total),
`tutor://docs/adaptive-teaching` (15 resources total) and
`guide_next_teaching_step` prompt (5 prompts total). Accepts optional lesson,
index, mode (teaching/practice/diagnostic/review/implement), assistanceLevel
0-5, independent and bounded history; rejected levels/modes fail before bridge.
The compact response omits duplicate item strings by default; pass
`detail=full` for the complete bounded payload. It never reveals raw hidden
hints, advances progress or changes lessons. See `docs/tutor-adaptive-teaching.md`.


## v1.18.0 advanced gameplay verification

Adds the read-only `tutor_verification` tool (19 tools total) and
`tutor://docs/gameplay-verification` (18 resources total). Use operation
`catalog` to list suites, generic patterns, input primitives and measurement
kinds; use operation `plan` with suite, pattern, target, seed, retries,
expectedFailure and baseline to receive a deterministic bounded read-only plan.
The tool never executes input or mutates progress/saves; execution needs an
explicitly approved input sequence, and results are bounded compact/full
reports with prerequisite, cleanup and limitation fields.


## v1.19.0 comprehensive Unity-wide adapters

Adds the read-only `tutor_adapters` tool (20 tools total) and
`tutor://docs/unity-adapters` (19 resources total). Query optional adapter or
category filters with offset/limit pagination (default 12, max 24) and
detail=summary/full. The tool maps to adapters.query and returns bounded
valid-JSON summaries covering 15 domains without exposing trust keys or
absolute project paths; optional packages report unavailable. See
`docs/tutor-adapters.md`.


## v1.20.0 visual debugging evidence

Adds read-only `tutor_visual_evidence` (21 tools total) and
`tutor://docs/visual-evidence` (20 resources total). Computes bounded FrameTrace
metrics, windowed path/frame-time SVG graphs, console/state signals,
comparison/history and explicit empty-trace guidance without screenshots,
image files, input or progress mutation. See `docs/tutor-visual-evidence.md`.


## v1.21.0 collaborative learning and profiles

Adds read-only `tutor_collab_learning` and approval-gated `tutor_collab_action`
(23 tools total), plus `tutor://docs/collab-learning` (21 resources total).
Local consenting profiles/shared objectives, owner-controlled completion,
conflict detection, isolated progress and a two-developer procedure are
bounded and never mutate scenes/progress or expose credentials. See
`docs/tutor-collab-learning.md`.


## v1.22.0 portable lesson sharing

Adds read-only `tutor_lesson_share_preview` and approved `tutor_lesson_share_export` (25 tools total) plus `tutor://docs/lesson-sharing` (22 resources total). Bundles use SHA-256 integrity and portable validation; previews redact pack/hints and export writes only Library/TutorStudy/Shared atomically without auto-import or progress mutation. See `docs/tutor-lesson-sharing.md`.

## v1.23.0 knowledge and mastery assessment

Adds read-only `tutor_mastery_assessment` (assessment or export) and approved `tutor_mastery_record` (add/import, requires approved=true) as 27 tools total, plus `tutor://docs/mastery-assessment` (23 resources total). The separate local mastery ledger distinguishes implementation checks, AI-assisted practice, completion and elapsed time from independent understanding and application, tracks retention, review due dates and prerequisite gaps, and provides bounded export/import. See `docs/tutor-mastery-assessment.md`.


## v1.25.0 compatibility architecture

Adds read-only tutor_compatibility (30 tools total) and tutor://docs/compatibility-architecture (25 resources total), plus TutorTools/test-compatibility.mjs for Unicode/space config paths and live runtimePath validation. Reports verified WindowsEditor/Unity 6000.3.28f1 boundaries, unverified other targets, optional isolation/degradation and bounded error recovery guidance without writes or trust-key access.

## v1.26.0 performance and context efficiency

Adds read-only tutor_onboarding (schema tutor-onboarding-1; 31 tools total) with a compact four-step onboarding payload (1358 chars at verification) and detail=full counts/guidance. tutor_status defaults to detail=compact (1994 chars/~499 tokens at verification) and supports detail=full for complete bridge/server memory/cpu and tool/resource inventories. Minimal onboarding transcript (initialize + tutor_onboarding) measured 3133 chars/~784 tokens, well under the 2000-token target; full acceptance transcript remains bounded <=40000 chars. Run TutorTools/benchmark.mjs and TutorTools/test-fresh-onboarding.mjs to measure host-specific startup, latency, context sizes and Editor overhead.

## v1.27.0 security, privacy and recovery

Adds read-only tutor_security_audit (schema tutor-security-audit-1; 32 tools total) and tutor://docs/security-recovery (26 resources total). The report is metadata-only and bounded: trust/connection flags, project-binding hash, store backup/temp metadata, advisory recovery actions, dependency/license inventory and privacy policies. It never reads store/trust contents, prints trust keys or absolute project paths, enables telemetry/network, deletes or repairs automatically. Defensive helpers redact credentials/paths and validate untrusted lesson JSON against injection/escaping. See docs/tutor-security-recovery.md and docs/tutor-security-audit.md.

## v1.28.0 distribution and maintenance

Adds read-only tutor_distribution (schema tutor-distribution-1; 33 tools total) and tutor://docs/distribution-maintenance (27 resources total). Reports private local tarball mode, package-only layout/private-file exclusion, README/tools/node adapter presence, bounded checks, license and external-acceptance blockers, maintenance guidance; never publishes publicly, writes/deletes files or exposes secrets. Adds deterministic/package-only/maintenance harness TutorTools/test-distribution.mjs and docs/tutor-distribution.md + CHANGELOG.md (quickstart, upgrade/migration, troubleshooting, AI/instructor guides, bug template, diagnostics, offline/uninstall, dependency/license inventory and readiness report).


## v1.29.0 benchmark fixtures and acceptance matrix

Adds read-only `tutor_acceptance_matrix` (schema `tutor-acceptance-matrix-1`; 34 tools total) and `tutor://docs/acceptance-matrix` (28 resources total). The snapshot reports original 142 requirement counts (132 verified, 7 awaiting acceptance, 0 partial/not-started, 3 external-blocked), X01-X18 verified-local expansion, fixture/benchmark targets, harness inventory and explicit external blockers; publicReady=false. `TutorTools/test-fixtures.mjs` generates deterministic 9-category/69-file fixtures (clean/error/large C#, Unicode/space paths, valid/injected/credential/corrupt lessons, optional package stubs). `TutorTools/acceptance-matrix.mjs` validates snapshots and generates `docs/tutor-acceptance-matrix.json/.md`. Never launches tests, writes project data or claims public readiness.

## v1.30.0 code-analysis teaching guidance

No tool/resource/prompt count change (34 tools/28 docs resources/5 prompts). Findings now include deterministic concept/explanation/verification teaching fields in full analysis output and compact/full MCP code analysis summaries. See docs/tutor-code-analysis.md and docs/tutor-full-prompt-audit.md (full original prompt/X01-X18 reconciliation).
\n## v1.31.0 corrective safety and evidence integrity\n\nCorrective private release after independent audit. Fixes F01-F22 across controlled editing, gameplay classification/plans, performance metrics, visual sampling, code analysis lifecycle parsing, prefab portability, client config rollback, interruption recoverability, trust revocation visibility, collaboration edit guard, measurement metric compatibility, authenticated profile selection, phase bounds/attribution, statistics, adapter counts/availability, evidence-derived acceptance matrix and internal-vs-external distribution readiness. Tool/resource/prompt counts remain 34/28/5. Current statuses are maintained in docs/tutor-remediation-checklist.md; previous completion claims are historical and superseded.\n

## v1.32.0 durable attempt history

Adds read-only `tutor_attempts` and approved `tutor_attempt_record` (36 tools, 29 docs resources including `tutor://docs/attempt-history`) with bounded per-learner attempt/mistake history. Candidate evidence only; no progress/mastery/scene/network mutation. See docs/tutor-attempt-history.md.

Client-side corrective protections in this checkpoint (see the scoped report for bridge contract gaps):

- `tutor_client_setup` writes `markerVersion: 2` rollback markers with `appliedSha256`. Rollback validates marker integrity/version/target/backup path and refuses legacy, malformed, unsupported or later-changed markers without touching the config, backup or marker. `test-client-setup.mjs` now has 10 isolated checks, including legacy marker conflict/refusal.
- `tutor_attempts`/`tutor_attempt_record` validate portable learner/lesson ids and untrusted notes before the bridge; record requires strict boolean `approved=true` before any bridge send. Compact and full reports both omit notes (`notesIncluded:false`); unsafe legacy bridge lesson/item content is redacted (`unsafeLegacyContentRedacted:true`). Reports expose `returnedMistakeCount` (capped <=16) and uncapped `totalMistakeCount`. Optional `--attempt-learner <id>` pins MCP selectors only (operator guard, not authentication).
- `node TutorTools/test-mcp-attempt-protections.mjs` runs 4 isolated fake-bridge checks for approval/input refusal, note omission, legacy-output redaction and pin mismatch.

## v1.33.0 source index, security integration and maintenance

- Adds read-only `tutor_source_index` (37 tools total; `tutor://docs/code-analysis` topic extended, 29 resources total) calling bridge `code.index` with an optional <=128-character filter; returns a bounded compacted `tutor-source-index-1` summary with revision, counts, first 24 items and last 12 changes. See `docs/tutor-source-index.md`.
- Bridge enforcement now matches the MCP contract: `LocalBridge.AuthenticatedLearner` binds attempt/mastery learner and student selectors to the trusted client profile (or `default`), rejects mismatches, and all `RoutineActions` require `approved=true` on trusted and untrusted branches. Attempt ledger validation, corruption quarantine/recovery and bounded note exposure are covered by `TutorV132SecurityRegression`; see `docs/tutor-attempt-history.md`.
- `tutor_mastery_assessment`/`tutor_mastery_record` treat `student` as an authenticated-profile binding (supplied value must match; omitted selects the bound profile) and `tutor_mastery_record` requires `approved=true`. Live checks verify mismatch rejection without mutation.
- `Tools/install-maintenance.mjs` is now included in the private package, and live MCP checks cover source index, security audit, runtime assert, attempt counts and mastery binding. Private release distribution requires 5/5 offline and 6/6 live checks after manifest registration.

## v1.34.0 gamepad, touch and physical input verification

- Adds approved `tutor_input` (`status`, `sequence`, `start`, `cancel`,
  `observe`) as the 38th tool plus `tutor://docs/input-verification` as the 30th
  docs resource. Sequence/start/observe require strict `approved=true`; the
  adapter validates phase schema/bounds and payload size before any bridge send.
  `status` is read-only; `cancel` stops a running sequence or observation.
- `InputPhase` adds validated gamepad buttons/sticks/triggers and normalized
  touch points with automatic Began/Moved/Stationary/Ended lifecycle. The
  optional Input System runner owns at most one virtual keyboard/mouse/gamepad/
  touchscreen per sequence, requires one matching PlayerInput control scheme,
  preserves keyboard/mouse legacy pairing, and cleans up all owned devices plus
  settings/background/auto-switch state with independent count verification.
  `tutor_verification` catalog now exposes 12 patterns including `gamepad-move`,
  `gamepad-jump` and `touch-drag-look` and new input primitives.
- Physical observation (`input.observe`) requires explicit approval, unpaused
  focused Play Mode, 0.1-10 seconds, and stops immediately on focus loss, pause,
  Play Mode exit, cancel or timeout. It creates no devices, never enables
  background capture, excludes `TutorStudyVirtual*` devices, samples up to 64
  sanitized states/8 device summaries and reports `backgroundCapture=false`,
  `hardwareIdentityVerified=false` and explicit limitations. Collaboration mode
  blocks it. See `docs/tutor-input-verification.md`.
- Verification: 179/179 EditMode, 18/18 offline MCP, 57/57 live MCP and 19/19 standalone PlayMode (worker evidence). Physical hardware acceptance and live MCP-driven PlayMode remain pending; no public release.

## v1.36.0 accessibility and approved visual capture

- `tutor_visual_capture` maps status/start/cancel/list/replay/frame/compare to bounded `visual.capture.*` bridge actions and validates operation, label, frame count (1-8), interval (0.1-5s), total span (<=10s), maxDimension (128-1024), session IDs, frame indexes and tolerance (0-255) before bridge send. Start requires strict `approved=true` and never infers approval; trusted clients also need a `visual` task scope and unpaused focused Play Mode. No background, desktop, OS-window or clipboard capture exists; capture is blocked while Scene Fusion is connected, while cancel/read operations remain safe.
- Frame responses are validated (PNG signature, SHA-256, byte bounds <=1,500,000, base64 <=2,000,000 chars) and returned as one MCP image content block plus compact metadata; base64 is omitted from all text summaries, compact responses, errors and logs. `tutor_task` accepts capability `visual`; `tutor://docs/visual-capture` documents bounds, approval, privacy, locality and limitations. `tutor_visual_evidence` remains read-only text/SVG.
- Learning view summaries carry additive `textScale`; UI accessibility docs/resources describe 100/125/150/175% text scale, legacy Large text alias, contrast palettes, RTL/bidi isolation, keyboard focus and non-mutating cancellation.
- Bridge response files are capped at 4,000,000 characters (`RESPONSE_TOO_LARGE`) and bridge/MCP response reads reject oversized/unreadable/symlinked files without reading payloads or logging base64.

## v1.35.0 context expectations, attempt continuity, compiler provenance and per-client trust

- `tutor_context` forwards expectedRevision, expectedLessonRevision, expectedProjectRevision, expectedAttemptRevision, expectedAttributes, observedUtc and maxAgeSeconds (1-86400) to the bridge. Reports surface stale, requiresFreshVerification, resumeMode, resumeInstruction, staleReasons, changedAttributes, conflicts with scope/key (and legacy section for section conflicts), per-section attributes and bounded attemptContinuity. On stale/conflict results do not replay mutating requests: re-read context and re-verify.
- `tutor_teaching_plan` includes read-only durable attempt continuity fields (attemptHistoryAvailable, attemptRevision, attemptContinuity, durableAttempts, durableMistakes, resumeGuidance) for the authenticated developer; notes remain omitted and hidden hint text is never disclosed.
- `tutor_source_index` surfaces bounded semanticBackend, semanticStatus (compiler-validated/compiler-partial/fallback), fallback, fallbackReason, compilerAvailable, compilerVersion, provenance, compilerDiagnostics and compiler counters. compilerLocation is reduced to compilerLocationPresent; no absolute compiler path is returned. Compiler evidence remains bounded point-in-time support and does not replace runtime/scene verification or learner assessment.
- Trust is per-client `tutor-trust-2`. Legacy single-client stores return TRUST_MIGRATION_REQUIRED until explicitly migrated in Unity (Tools > Unity Tutor > Advanced Tools > Assistant Trust > Migrate legacy single-client trust). Multiple clients require `--trust-client <id>` (MCP server, bridge send/status/discover/recover) or an explicit matching request clientId. Invalid/unsupported stores return TRUST_STORE_INVALID without rewriting or printing keys; invalid credentials fail closed instead of using session allowances; untrusted callers cannot cancel another client's operation; trusted response recovery requires an active local trust selection whose client matches the response client binding hash when present. Existing Trust UI buttons target the default local-assistant/all-revoke flows; per-client enable/revoke APIs and migration menu are available, with per-client UI management still a documented limitation.
- Offline verification: test-trust.mjs, test-mcp.mjs (schema/validation/docs), test-mcp-attempt-protections.mjs and related scripts; EditMode coverage includes TutorV135ContextRegression, TutorV135SemanticCompilerRegression, TutorV135TrustRegression and updated V152 expectations. Live sandbox and standalone evidence are recorded in the coordination integration report.

## v1.38 connectivity, response compactness and source freshness (development)

Version metadata remains unchanged in this development branch.

- Supported-client onboarding: initialize instructions name all nine supported
  clients and the read-only `tutor_client_setup` discover/plan/validate flow.
  Compact `tutor_onboarding` adds a bounded `clientSetup` object (supported
  clients, read-only/write operations, `claude-code` command-configured and
  `generic-stdio` portable template) and recommends `tutor_client_setup`
  (7 tools, still <=8); compact `tutor_status` adds a `clientSetup` summary and
  curated capability names with `capabilityCount`/`capabilitiesTruncated`
  while `detail=full` retains the complete list.
- MCP result compactness: oversized JSON tool results are bounded at the
  `tools/call` boundary into valid JSON <=24,000 chars with `compacted:true`,
  `originalChars` and `mcpBudget` (`truncated`, `limitChars`, note and recovery
  hint) rather than a plain-text slice that breaks JSON. Non-JSON documents
  retain plain clipping. `tutor_source_index` compact output exposes source
  bounds/freshness/reuse scalars (`filesSkipped`, `skippedLarge`,
  `skippedBudget`, `totalBytes`, symbol/member/diagnostic counts,
  `filesRehashed`, `filesStatReused`, `fullContentVerification`) and trims
  arrays by measured JSON size.
- Context recovery: MCP `tutor_context` cache is LRU (8 revisions), merges
  partial bridge snapshots with the cached six-section baseline, normalizes
  malformed section arrays without caching them, and returns `recoveryHint` on
  an unknown `sinceRevision` full fallback. Bridge context baselines use LRU
  bounded to 32 revisions.
- Source freshness/performance: `TutorSourceChangeTracker` reuses unchanged
  file metadata (path/length/last-write) after a readability probe instead of
  re-reading/hashing/reparsing every file on each watcher poll; every 10th
  refresh generation forces full content verification, and locked files still
  produce `readErrors` while retaining prior entries.
- Regression coverage: `test-mcp-intelligence.mjs` 14 checks (adds LRU cache,
  partial merge, malformed snapshot, oversized valid-JSON bound and source
  scalars), `test-fresh-onboarding.mjs` 9 checks (adds supported-client setup
  onboarding), `test-client-setup.mjs` 10 checks (adds discover metadata),
  and `test-source-index-offline.mjs` (disposable dotnet synthetic 512-file
  workload). Unity EditMode tests were not run by this worker (no Unity
  launch); the C# tracker assertions are in `TutorV132SourceIndexRegression.cs`
  and the pure-engine tracker was executed by the offline dotnet harness.
