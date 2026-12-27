# Tutor Study changelog (private development)

## v1.41.0 - private evidence integrity, implementation/runtime separation and reload-safe pacing

- Separates setup/structure checks, attached-script implementation inspection, Play Mode runtime evidence and learner review attestations. Static script inspection detects empty lifecycle stubs; gameplay lessons with stub or missing implementation and unverified runtime evidence stay steps-finished/evidence-pending instead of reporting complete. Review confirmation is explicitly an attestation, never gameplay or mastery proof.
- Adds bounded read-only runtime evidence ledger records from runtime.assert/verify.run per active lesson and developer profile, manual/non-script lessons require no runtime evidence, and adaptive teaching/learning views expose separated evidence fields and labels.
- Adds non-blocking authoring audit advisories (implementation guidance missing, runtime verification missing, explanation checkpoint missing) while preserving flexible authored formats and redacting hints, plus concrete intermediate implementation guidance in the representative PlayerMovement lesson.
- Fixes auto-advance reload pacing: full capture exception boundary, transient capture retries without stopping active view ticks, honest inactive state during context reload, and regression coverage; integrates UI task panel and teaching MCP guide/advisory style work.
- Focused disposable Unity EditMode run passed 30/30 (v141 evidence, UI, overnight flow and primitive identity tests); full acceptance, packaged live/standalone runs and manual visual acceptance remain pending and are tracked in the coordination report. Private development release only; no public release or external acceptance claim.

## v1.40.0 - private project intelligence, primitive identity, adaptive teaching and gameplay scenarios

- Adds bounded read-only project intelligence (`tutor-project-intelligence-1`): bridge `project.intelligence`, MCP `tutor_project_intelligence`, project-aware retrieval, observed versus inferred script/component/prefab/scene relationship summaries, saved GUID/active-scene evidence and change-affected candidate systems with explicit limits. Context `source.files` appends `changed`/`changes` within the existing fact cap; no semantic/gameplay/runtime overclaim and no new UI buttons.
- Adds primitive identity validation (`tutor-primitive-identity-1`) for modern lessons and legacy Unity Tutor packs/queues: geometry is identified from mesh bounds/vertices plus collider/controller dimensions, not object/mesh names; Sphere named Player fails Capsule requirements; custom capsule-equivalent geometry and explicit compatible alternatives require verified dimensions; missing/ambiguous/unknown evidence fails closed. Modern flow and legacy queue revalidate earlier observable prerequisites before DONE/advance/completion with precise actionable guidance and no automatic edits.
- Integrates adaptive teaching/learning continuity: durable repeated-mistake and prerequisite guidance, bounded learner-controlled assistance preference, independent versus assisted/unmarked evidence separation, concrete valid solutions and observed-versus-hypothesized failure explanations plus read-only learning contract.
- Integrates reusable gameplay scenario verification: additive scenario catalog/plan schemas, serialized-property change/state baselines (`propertyChange`), bounded outcome evidence, named regression comparison and an isolated generic fixture/PlayMode contract; existing verification catalog counts remain unchanged.
- Preserves all prior private archives (including v1.39.0), learner progress, `.serena`, live sandbox/owner lesson and unrelated projects. Verification evidence and remaining manual acceptance are recorded in the integration report; private development release only, no public release or external acceptance claim.

## v1.39.0 - private defensive integration hardening

- Fixes defensive review findings while preserving the registered v1.38.0 and earlier private archives: trusted automation replies always bind the owning client hash; bridge recovery fails closed (`TRUST_CLIENT_UNBOUND`) for trusted replies missing that binding and still rejects selected-client mismatches. Absolute-path redaction/validation now covers UNC, Unix root and home paths without rejecting ordinary prose, and export names reject Windows reserved device names and trailing spaces.
- Hardens stores and sharing: bounded reparse-aware reads for progress, mastery and collaboration data; corrupt/oversized/tampered stores fail closed and retain originals instead of silently resetting or trusting stored metadata; collaboration fields are validated strictly and MCP redacts unsafe legacy values; atomic replace helpers fsync temp files and never delete the existing target before moving the replacement; shared bundles reject reparse directories/targets.
- Hardens MCP client setup: symlinked/junction parent components are refused, configs/markers/backups are read with byte bounds, and atomic config writes fsync temp files before replacement.
- Aligns documentation/tool descriptions for the trusted bounded task-scope exception to per-request approval (`play.enter`, `play.exit`, `input.sequence`/`input.start`, `verify.run`; `input.observe` and visual capture start always require `approved=true`) and clarifies that security-audit reports omit local paths while operator diagnostics (connectivity/environment/client setup/onboarding) may include them.
- Private development release only; no public release, owner acceptance or external acceptance claim.

## v1.38.0 - private integration release (practical flow, teaching, context recovery and Unity 7 identity)

- Collects the verified post-1.37.1 integration work into a private development archive while preserving the registered v1.37.1 archive and all earlier private archives.
- Lesson auto-advance is repaint-independent and driven by an explicit view lifecycle; transient Editor environment pauses report the specific reason and restart automatically when ready; stale callbacks from disabled or destroyed windows are ignored. Feedback includes actionable expected/actual details, component alternatives and project-aware gameplay prerequisites, and distinguishes project failures from learner gameplay failures.
- Source index bounds/failure retention, disk-only source truth, context invalidation/expectations and MCP recovery after baseline loss, compact input failure explanations with prerequisite distinction, and bridge queued/interrupted recovery improvements are included from the intelligence worker.
- Adds the packaged `TutorIdentity` adapter centralizing legacy and Unity 7 64-bit object, selection, scene and serialized-reference identity. Unity 6000.3.28f1 remains the declared baseline; Unity 7000.0.0b2 is an outside-declared-range beta probe only.
- Expired abandoned read claims older than ten minutes become durable `INTERRUPTED_NOT_REPLAYED` evidence; fresh claims still resume. Private development release only; no public release or external acceptance claim.

## v1.37.1 - private corrective integration (preview authorization, path and rollback hardening)

- Integrates worker hardening commit 029a5db fixing the four reproduced v1.37.0 defects: managed path traversal/reparse and unbounded reads are rejected fail-closed with segment validation and bounded regular-file reads; rollback restores/deletes only bytes written by that apply, preserves backups and reports aggregate failures when rollback errors occur, and leaves intervening learner edits untouched; stale preview/replacement authorization is bound by a deterministic `stateFingerprint` that includes the raw package payload, effective replacement flag and managed state; objective IDs remain metadata identity and package operations never mutate progress.
- Wires mandatory approved-preview authorization through UI (`TutorLessonPackUI`), LocalBridge (`lesson.package.preview/apply`) and MCP (`tutor_lesson_package`): previews expose `stateFingerprint` and effective `replaceExisting`; apply requires `expectedStateFingerprint` (64 lowercase hex) and the same replacement flag; missing/invalid/stale/changed-payload requests are rejected without writes or backups; stale previews are discarded and require a fresh preview plus fresh explicit confirmation with no auto-retry or flag flip.
- Adds focused hardening and integration regressions covering the four defects, actual packaged tutorial pack paths and trusted authentication. Private development candidate only; no public release, sandbox trust change or external acceptance claim.
- Usability corrective follow-up (same frozen v1.37.1, registered archive preserved): temporary lessons now resolve consistently for Current/Draw/state/context/learning view, persist in bounded profile-specific storage across reload/domain reload, reject invalid/conflicting definitions, clear stale confirmations/profile leakage and return to prior selection; fresh profiles show a friendly no-lesson state with selectable starter prompt and optional library; primary view is streamlined and human-readable; RTL auto-detects lesson language with manual override; settings are grouped and AI Connection/Guided Setup share one truthful client-setup/health flow using the existing APIs. Added focused regressions (225 EditMode total); live sandbox checks use a private dev build outside the unchanged registered archive.

## v1.37.0 - private development candidate (versioned lesson packages and dedicated-MCP Play Mode acceptance)

- Adds versioned `tutor-lesson-pack-1` preview/apply service and templates with bounded project facts, redacted preview, stable lesson/objective IDs, missing-prerequisite detection, ownership manifests, backups and staged rollback. Integrated into LocalBridge (`lesson.package.templates/preview/draft` read-only; `lesson.package.apply` gated by explicit `approved=true` and trusted task scope `lessons`), MCP `tutor_lesson_package`, explicit `tutor_lesson_action reload`, and an accessible Lesson Packs window with preview-first/confirm-replacement flow; no progress overwrite, auto-reload, auto-selection or untrusted instruction execution.
- Adds the explicit-approval disposable dedicated-MCP Play Mode acceptance harness (`TutorTools/verify-mcp-playmode.mjs --approved`, offline `test-mcp-playmode.mjs`) and manual physical observation procedure; exercises virtual keyboard/mouse, gamepad and touch reports, runtime assertions, cancellation, cleanup/restoration, and explicitly reports no physical-hardware acceptance.
- Private development candidate only; external acceptance and sandbox legacy trust migration remain deferred, no public release or independent security certification is claimed.

## v1.36.0 - private development candidate (accessibility and explicitly approved visual capture)

- Adds persisted text-scale preferences (100/125/150/175%, legacy Large text maps to 125%), WCAG contrast palettes, RTL/bidi layout with isolated LTR identifiers, narrow-width wrapping, keyboard focus rings/navigation and non-mutating cancel/confirmation controls across lesson, review and learning panels; the read-only learning view exposes additive `textScale`.
- Adds explicitly approved, focused, unpaused Play Mode Game view PNG capture through `VisualCapture`, bridge `visual.capture.*` actions, MCP `tutor_visual_capture` and the trusted `visual` task capability. Sessions are bounded, local-only under `Library/TutorStudy/VisualCaptures`, stop on focus loss/pause/cancel/reload and report independent cleanup. No automatic, background, desktop, OS-window or clipboard capture exists, and capture is blocked while Scene Fusion is connected.
- `frame` returns a verified bounded MCP image content block plus compact metadata; base64 frame data is excluded from text summaries/errors/logs. Response files are bounded by `MaxResponseFileChars` (4,000,000) and bounded reads in bridge/MCP. Legacy single-client trust still requires explicit migration.
- Private development candidate only; no public release, external acceptance or independent security certification is claimed.

## v1.35.0 - private development candidate (context expectations, attempt continuity, compiler provenance, per-client trust)

- Adds bounded per-attribute context revisions, incremental diff baselines, forwarded revision/attribute/attempt/TTL expectations, stale conflict reporting and safe-resume guidance in TutorContextRevision/TutorContext/LocalBridge/MCP tutor_context; attempt continuity is read-only for the authenticated developer and surfaced in context and teaching plans without notes or hidden hints.
- Adds optional reflection-only local Roslyn compiler validation for source indexing with bounded provenance/status/counters/diagnostics and deterministic explicit source-only fallback; MCP tutor_source_index surfaces the bounded projection and does not expose compilerLocation paths.
- Adds strict per-client tutor-trust-2 local trust with isolated scopes, rotation/revocation, explicit fail-closed legacy migration, bridge/MCP --trust-client selection and secret-free diagnostics. Invalid credentials fail closed, untrusted callers cannot cancel another client's active operation, and cached trusted replies require valid trust selection to recover.
- Private development candidate only; no public release, external acceptance or independent security certification is claimed.

## v1.34.0 - private development candidate (M01 gamepad, touch and physical input)

- Adds optional Input System gamepad/touch virtual input to the existing keyboard/mouse pipeline: validated phase schema (gamepad buttons/sticks/triggers, normalized touches), bounded per-sequence device ownership, matching control-scheme selection, cancellation, cleanup with independent device-count restoration, sanitized per-phase evidence and bridge/MCP `tutor_input` support. Keyboard/mouse compatibility and no-Input-System portability are preserved.
- Adds explicitly authorized, focused, bounded physical input observation (`input.observe` / MCP `tutor_input observe`) that excludes Tutor virtual devices, stops on focus loss and never performs background capture, screenshots or progress mutation; reports distinguish observed device state from hardware identity, gameplay consumption and mastery.
- `tutor_verification` catalog/plans include `gamepad-move`, `gamepad-jump` and `touch-drag-look`; MCP adds `tutor://docs/input-verification`. Verification evidence and limitations are recorded in the scoped M01 report; no public release, external acceptance or release-manifest registration is claimed.

## v1.33.0 - private development candidate

- Integrates bounded source indexing, installation maintenance, attempt identity and recovery hardening, and runtime evidence corrections. Unity acceptance and release verification pending.

All releases are private local tarballs; no public registry publication.

- v1.5.4 Stage A reliability baseline (published local archive preserved).
- v1.6.0 Stage B input and camera diagnostics.
- v1.6.1 Structured diagnostic evidence.
- v1.6.2 Collaboration safety and independent input verification.
- v1.6.3 Unity-wide project settings inspection.
- v1.6.4 Performance inspection capabilities.
- v1.6.5 Unity-wide Editor diagnostics inspection.
- v1.6.6 Unity-wide subsystem adapters.
- v1.7.0 Teaching workflow and authoring quality.
- v1.8.0 Dedicated Tutor MCP interoperability.
- v1.9.0 Cross-cutting requirements and distribution guidance.
- v1.10.0 AI-first interface consolidation and onboarding.
- v1.11.0 Benchmarks, auto-highlight, onboarding path fixes.
- v1.12.0 Environment diagnostics and self-service setup.
- v1.13.0 Universal AI connectivity and guided client setup.
- v1.14.0 AI onboarding and bounded project context.
- v1.15.0 Adaptive teaching intelligence.
- v1.16.0 Integrated interactive learning view and accessibility.
- v1.17.0 Portable C# code analysis.
- v1.18.0 Advanced gameplay verification primitives.
- v1.19.0 Comprehensive Unity-wide adapters.
- v1.20.0 Visual debugging evidence.
- v1.21.0 Collaborative learning and profiles.
- v1.22.0 Portable lesson sharing.
- v1.23.0 Evidence-backed knowledge and mastery assessment.
- v1.24.0 Permission-controlled Editor implementation.
- v1.25.0 Compatibility architecture.
- v1.27.0 Security, privacy and recovery.
- v1.28.0 Distribution, reproducibility, maintenance and readiness reporting.
- v1.29.0 Benchmark fixtures and acceptance matrix.
- v1.30.0 Code-analysis teaching guidance and full-prompt reconciliation audit.
- v1.29.0 Benchmark fixture corpus, acceptance matrix snapshot and validation harness.

- v1.31.0 Corrective audit cycle: all F01-F22 safety/evidence defects fixed with regressions; evidence-derived acceptance/distribution readiness; remediation ledger and honest re-audit status.\n\nCompatibility/known limitations: WindowsEditor + Unity 6000.3.28f1 verified;
other OS/Unity versions untested; no LICENSE file; external acceptance pending.
- v1.32.0 Durable bounded local attempt history ledger and MCP attempt tools; corrective reconciliation retained.

