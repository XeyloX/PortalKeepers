# Tutor Study corrective remediation checklist

Baseline audited HEAD: 4f92c556bc179c7157fa613217346afe851fe04e

Authority: independent audit report/checkpoint in F:\UnityProjects\TutorAudit_4f92c556_778140 supersedes the historical local v1.30.0 acceptance claims. Historical files remain preserved; current original rows are conservatively downgraded because per-ID independent classifications were not in the recovered handoff.

## Current original-142 classification

- Partially implemented: 132
- Implemented, awaiting acceptance: 7
- Blocked by external acceptance: 3
- Total: 142

## Defect register (F01-F22)

| ID | Severity | Defect | Implementation | Verification | Regression |
| --- | --- | --- | --- | --- | --- |
| F01 | P0 | Rollback deletes learner child | implemented | fixed-local-verified | TutorV131RemediationRegression.F01_rollback_refuses_destructive_fixture_delete_when_learner_child_exists |
| F02 | P0 | Stale preview overwrites intervening learner change | implemented | fixed-local-verified | F02_stale_preview_conflicts_when_learner_changed_fixture_between_preview_and_apply |
| F03 | P0 | Gameplay OK with zero assertion evidence | implemented | fixed-local-verified | F03_gameplay_classification_never_passes_zero_check_or_missing_measurement_evidence |
| F04 | P0 | Stale cached performance metric | implemented | fixed-local-verified | F04_performance_metric_reads_fresh_state_not_stale_cached_latest |
| F05 | P1 | Visual sampling drops late event | implemented | fixed-local-verified | F05_visual_trace_samples_late_event_in_first_64_frame_window |
| F06 | P1 | Implicit private lifecycle missed | implemented | fixed-local-verified | F06_F07_implicit_private_and_expression_bodied_lifecycle_attribution |
| F07 | P1 | Expression-body method borrows cold body | implemented | fixed-local-verified | F06_F07_implicit_private_and_expression_bodied_lifecycle_attribution |
| F08 | P1 | Valid prefabInstance scene target rejected | implemented | fixed-local-verified | F08_validate_portable_accepts_prefab_instance_on_scene_target_with_asset_source |
| F09 | P0 | Config rollback overwrites subsequent changes | implemented | fixed-local-verified | test-client-setup.mjs rollback refuses overwriting later config changes |
| F10 | P0 | Interrupted mutation falsely retryable | implemented | fixed-local-verified | TutorRuntimeRegression.InterruptedInputClaimsAreDeletedAndNeverReplayed |
| F11 | P0 | Trust revocation swallows deletion failure | implemented | fixed-local-verified | TutorV131RemediationRegression.F11_revoke_trust_reports_delete_failure_and_invalidates_trust_in_session |
| F12 | P0 | Collaboration guard omits controlled edit mutations | implemented | fixed-local-verified | F12_collaboration_guard_blocks_controlled_edit_mutations |
| F13 | P0 | Incompatible measurement metrics read default values | implemented | fixed-local-verified | F13_incompatible_measurement_metrics_are_rejected_not_default_zero |
| F14 | P1 | Unauthenticated caller identity/profile spoofing | implemented | fixed-local-verified | F14_profile_identity_requires_authenticated_trust_and_ignores_spoofed_client_id |
| F15 | P1 | 32-phase evidence limit vs 64 input phases | implemented | fixed-local-verified | F15_evidence_retains_all_64_input_phases |
| F16 | P1 | Stale phases attributed to unrelated actions | implemented | fixed-local-verified | F16_phase_evidence_is_not_attributed_to_runtime_assert_or_unrelated_actions |
| F17 | P1 | Speed minimum/average and rotation average statistics wrong | implemented | fixed-local-verified | F17_speed_min_average_and_rotation_average_use_measurement_samples |
| F18 | P1 | Capped adapter counts silent and terrain false unavailable | implemented | fixed-local-verified | F18_adapter_terrain_availability_and_capped_counts_are_truthful |
| F19 | P1 | Acceptance matrix hardcoded counts/version | implemented | fixed-local-verified | TutorV131RemediationRegression.F19_acceptance_matrix_derives_counts_and_overall_from_snapshots_not_constants; acceptance-matrix.mjs |
| F20 | P1 | Distribution internal failures classified as external blockers | implemented | fixed-local-verified | F20_distribution_classifies_internal_failures_separately_from_external_blockers |
| F21 | P1 | Coyote-buffer only asserts forward movement | implemented | fixed-local-verified | F21_F22_coyote_buffer_and_camera_relative_plans_assert_real_behavior |
| F22 | P1 | Camera-relative assertion uses fixed world direction | implemented | fixed-local-verified | F21_F22_coyote_buffer_and_camera_relative_plans_assert_real_behavior |

## Mandatory missing/partial scope (M01-M10)

| ID | Section | Scope gap | Status | Evidence/limitation | Next action |
| --- | --- | --- | --- | --- | --- |
| M01 | 15 | Gamepad, touch and physical input simulation/observation for gameplay verification | partial | v1.34 virtual gamepad/touch and approved focused observation; v1.35 standalone PlayMode 19/19; v1.37 dedicated-MCP PlayMode live harness 16/16 in a disposable fixture (keyboard/mouse, gamepad, touch, runtime assert, cancellation, full cleanup/restoration), standalone 2/2 no-input + 17/17 input + lifecycle/autonomy OK; v1.37.1 corrective rerun 16/16 and standalone 2/2+17/17 on archive 18763534506a; physical hardware acceptance remains pending. | Real physical hardware/manual observation acceptance and independent re-audit; sandbox legacy trust migration/live tests require explicit user approval. |
| M02 | 14 | Semantic C# type/symbol analysis and continuous change tracking | partial | v1.33.0 source-only bounded index (types, members, inferred cross-file references, dependencies, change tracking); EditMode 175/175 and live MCP 54/54, source index checked. Not compiler-grade semantic resolution; no Roslyn. | Extend compiler-validated symbol accuracy and external project acceptance before marking complete. |
| M03 | 9 | Installation repair, migration and uninstall automation | partial | v1.33.0 local maintenance CLI supports inspect, dry-run repair/migrate/uninstall, approved journaled changes and rollback; 161/161 offline tests, packaged live help, sandbox migration verified. | Additional cross-platform/client recovery and independent destructive-edge acceptance needed. |
| M04 | 11 | Durable attempt history and finer context revision semantics | partial | v1.32+ bounded per-learner attempt ledger, v1.33 identity isolation/recovery and count safeguards; 175 EditMode, 4/4 attempt protections and live MCP 54/54. | Finer per-attribute context revision/invalidation and read-only attempt context remain incomplete. |
| M05 | 13 | Full accessibility, themes, keyboard navigation and RTL coverage | partial | v1.36.0 adds persisted textScale 100/125/150/175% (legacy largeText alias), WCAG light/dark/high-contrast palettes with contrast checks, bidi-safe RTL layout with path/code isolation, wrapped narrow controls and keyboard focus navigation/visible focus rings across lesson/review/learning windows; confirmation cancel/Escape preserves progress and hints. Local model/UI regressions and EditMode pass; independent accessibility acceptance and live UI audit remain pending. | Independent accessibility audit, platform screen-reader/high-contrast and manual keyboard/RTL acceptance. |
| M06 | 17 | Authorized visual screenshot/recording/replay evidence | partial | v1.36.0 adds explicit approved focused unpaused Play Mode Game view PNG capture via visual.capture.*/MCP tutor_visual_capture with visual scope, 1-8 frames/10s/1024px/1.5MB per-frame/6MB session/12MB local store bounds, replay/compare, focus/pause/cancel/collab stops, cleanup and base64-excluded frame image results; retains read-only FrameTrace/SVG evidence. Local codec/store/EditMode/MCP tests pass; live focused Play Mode capture pixels/upright orientation and independent acceptance remain pending explicit approval. | Live approved focused PlayMode capture smoke within sandbox after explicit user approval; independent re-audit. |
| M07 | 19 | Lesson import/template breadth and project generation | partial | v1.37 versioned tutor-lesson-pack-1 preview/apply, four functional templates and bounded project-aware in-memory drafts integrated through LocalBridge, MCP tutor_lesson_package and accessible Lesson Packs UI; v1.37.1 corrective hardening fixes the four reproduced defects (managed path traversal/reparse and bounded reads, rollback backup/intervening-edit safety, mandatory preview stateFingerprint/replacement authorization from raw payload through UI/bridge/MCP with stale rejection/no auto-retry, objective-ID progress identity preserved) verified in EditMode 220/220 and offline MCP suites; independent breadth/re-audit pending. | Independent acceptance/re-audit and broader template/real-project breadth; keep conservative partial status. |
| M08 | 18 | Live Scene Fusion two-developer collaboration acceptance | external-blocked | Local consent metadata and guard exist (F12 fixed); live remote sync/two-developer testing not available. | Independent external collaborative acceptance. |
| M09 | 10,22,24,25,26 | Non-Windows/older Unity, live AI clients, independent human and public licensing acceptance | external-blocked | Windows Unity 6000.3.28f1 verified; no LICENSE; no live external clients or public publication. | External acceptance and owner licensing/security review. |
| M10 | 24 | Per-client trust tokens and least-privilege enforcement beyond single local trust config | partial | F11/F14 fixed local trust/identity binding; single trust config and fixed local-assistant identity remain. | Consider per-client credential records with independent scope/revocation if required. |

## X01-X18 reconciliation

| ID | Release | Title | Historical ledger | Current corrective status |
| --- | --- | --- | --- | --- |
| X01 | v1.12.0 | Installation and dependency self-service | verified-local | Partially implemented |
| X02 | v1.13.0 | Universal AI connectivity and client setup | verified-local | Partially implemented |
| X03 | v1.14.0 | AI onboarding and bounded project context | verified-local | Partially implemented |
| X04 | v1.15.0 | Adaptive teaching intelligence | verified-local | Partially implemented |
| X05 | v1.16.0 | Interactive learning UI and highlighting | verified-local | Partially implemented |
| X06 | v1.17.0 | C# structural and semantic analysis | verified-local | Partially implemented |
| X07 | v1.18.0 | Advanced gameplay verification primitives | verified-local | Partially implemented |
| X08 | v1.19.0 | Comprehensive Unity-wide adapters | verified-local | Partially implemented |
| X09 | v1.20.0 | Visual debugging evidence | verified-local | Partially implemented |
| X10 | v1.21.0 | Collaborative learning and profiles | verified-local | Partially implemented |
| X11 | v1.22.0 | Visual lesson authoring and sharing | verified-local | Partially implemented |
| X12 | v1.23.0 | Knowledge and mastery assessment | verified-local | Partially implemented |
| X13 | v1.24.0 | Permission-controlled Editor implementation | verified-local | Partially implemented |
| X14 | v1.25.0 | Compatibility architecture | verified-local | Partially implemented |
| X15 | v1.26.0 | Performance and context efficiency | verified-local | Partially implemented |
| X16 | v1.27.0 | Security, privacy and recovery | verified-local | Partially implemented |
| X17 | v1.28.0 | Distribution and maintenance | verified-local | Partially implemented |
| X18 | v1.29.0 | Benchmark fixtures and acceptance matrix | verified-local | Partially implemented |

## 33-section overnight specification reconciliation

| Section | Topic | Corrective status |
| --- | --- | --- |
| 0 | Autonomous work boundaries and private workflow | locally-maintained |
| 1 | Scope and deliverable boundaries | partial |
| 2 | Standalone/UPM/MCP constraints | local-verified-scoped |
| 3 | External acceptance boundaries | external-pending |
| 4 | Private release policy | local-verified-scoped |
| 5 | Preservation and history | local-verified-scoped |
| 6 | Evidence and requirement integrity | local-verified-scoped |
| 7 | Test-quality and behavior gates | partial |
| 8 | Safety and correctness defects | remediated-local |
| 9 | Installation, compatibility and maintenance | partial |
| 10 | AI connectivity across clients | partial |
| 11 | Onboarding context and continuity | partial |
| 12 | Adaptive teaching | partial |
| 13 | Learning UI and accessibility | partial |
| 14 | Project source intelligence | partial |
| 15 | Gameplay verification and input | partial |
| 16 | Unity-wide inspection adapters | partial |
| 17 | Visual debugging evidence | partial |
| 18 | Collaboration and remote safety | partial-external |
| 19 | Lesson authoring/import/export | partial |
| 20 | Knowledge and mastery assessment | partial |
| 21 | Permission-controlled implementation | remediated-local-scoped |
| 22 | Compatibility architecture | partial |
| 23 | Performance and context efficiency | partial-local-measured |
| 24 | Security, privacy and recovery | partial-remediated-local |
| 25 | Distribution and licensing | partial-external |
| 26 | Acceptance matrix and benchmarks | partial-local-remediated |
| 27 | Conditional additional features | partial |
| 28 | Repository discipline | local-verified-scoped |
| 29 | Archive integrity | local-verified-scoped |
| 30 | Evidence preservation | local-verified-scoped |
| 31 | Final reporting and durable handoff | local-maintained |
| 32 | Release authorization boundaries | external-pending |

## Durable workflow rules

- Continue successive private corrective releases (proposed v1.31 safety corrections onward).
- Never mark complete from schema/fixtures/docs alone; record behavior evidence and external boundaries separately.
- Preserve .serena, trust/progress/config, all prior archives and unrelated projects. Never print trust keys.
- Run focused regressions during implementation; comprehensive suites at release milestones.


## v1.31.0 corrective release evidence

- Archive com.tutorstudy.editor-1.31.0.tgz 285,629 bytes SHA-256 cec1ba73fb2499e57d2ca17bbab00a9f0e371d66d8b24634e36290b268ad1aef.
- EditMode 164/164 (F01-F22 regressions plus updated V114/V115/V118/V124/V128/V129/V153 suites); analyzer 18 baseline UNT/0 new; release audit 33 private archives.
- Offline MCP 15/15; client setup 8/8; fresh offline 8/8; fixtures 5/5; distribution offline 5/5; acceptance matrix evidence-derived original=142/0/142 expansion=0/18 (historical snapshot superseded).
- Packaged live sandbox MCP 48/48; fresh live 11/11 (34,456 chars/~8,614 tokens; minimal onboarding 3,200 chars/~800 tokens); compatibility live 5/5; distribution live 6/6; client setup 8/8; UserSettings/trust hashes preserved 5/5.
- Standalone v1.31.0 archive: no-input 2/2, input 12/12, lifecycle PlayExit/Reload and autonomy OK.


## v1.32.0 M04/M11 update

- Implemented durable bounded per-learner attempt history and mistake grouping via TutorAttemptLedger.cs, bridge attempt.list/attempt.record and MCP tutor_attempts/tutor_attempt_record (36 tools/29 docs resources). Attempts are candidate evidence only; writes require approved=true; no progress/mastery/scene/network mutation.
- M04 remains partial for finer per-attribute context revision granularity; M11 durable attempt ledger marked fixed-local-verified pending independent re-audit and integration into context continuity.


## v1.32.0 durable attempt history release evidence

- M11/M04 durable bounded per-learner attempt history implemented via TutorAttemptLedger.cs, bridge attempt.list/attempt.record, MCP tutor_attempts/tutor_attempt_record (36 tools/29 docs resources). Candidate evidence only; writes require approved=true; no progress/mastery/scene/network mutation.
- Archive com.tutorstudy.editor-1.32.0.tgz 289,430 bytes SHA-256 e11bff4fea59fb2aead5c1b0ebe14165967a55a5934b65d2711bdeb654d51fbc; EditMode 166/166; analyzer 18 baseline/0 new; release audit 34 private archives.
- MCP offline 17/17; client setup 8/8; fresh offline 8/8; fixtures 5/5; distribution offline 5/5; live sandbox v1.32.0 PackageCache com.tutorstudy.editor@132e500b707c PID29364: MCP 51/51, fresh 11/11 (34,965 chars/~8,742 tokens; minimal 3,388 chars/~847 tokens), compatibility 5/5, distribution 6/6, UserSettings hashes 5/5 preserved; standalone 2/2+12/12/lifecycle/autonomy OK.

## v1.33.0 integration and private candidate evidence

- Bounded source-only index M02 and explicit-approval/journaled maintenance M03 integrated; both remain partial under strict full scope. M04 finer context revision remains partial. M01/M05-M10 and all X01-X18 keep prior conservative status.
- Unity 6000.3.28f1 EditMode 175/175; sandbox package compilation 0 errors; live packaged MCP 54/54 including source index revision=1, 2 files, 3 types, 2 changes; offline MCP 17/17; attempt protections 4/4; maintenance 161/161; client setup 10/10; fixtures 5/5.
- Private package 115 entries, 343,963 bytes, SHA-256 b9e5da5c0b169a85dd739c4addac37d5b91135cbaf8f614ea22cec2e4d2e255f. No claim of independent external acceptance, full semantic proof, public readiness, licensing approval or live two-developer Scene Fusion testing.
- Integration report: F:\UnityProjects\TutorCoordination-v132\integration.md. Historical audit and release records preserved.


## v1.35.0 context, compiler provenance and per-client trust integration evidence

- Integrated worker commits 8636d9a (context/attempts), bc897d4 (semantic compiler provenance/fallback) and b7c1b3c (per-client trust) with bridge/MCP expectation forwarding, bounded compiler provenance projection, explicit legacy migration and security hardening.
- Local verification: Unity 6000.3.28f1 EditMode 194/194; analyzer 18 baseline UNT/0 new; offline MCP 19/19, trust 8/8, attempt protections 4/4, client setup 10/10, compatibility 2/2, fresh onboarding 8/8, fixtures 5/5, maintenance 161/161; packaged standalone 19/19 (2 no-input +17 input) with PlayExit/Reload lifecycle and autonomy OK; archive 123 entries, 395,295 bytes, SHA-256 ca124441cc8f09a57ad367ce5587f24a94bd00127a94e338cd152f15d4d17760, deterministic rebuild.
- Conservative status kept: M01 partial (live hardware/PlayMode pending); M02 partial (local compiler validation added; representative external projects/independent semantic re-audit pending); M03 partial; M04 partial (per-attribute context/expectations/attempt continuity added; independent re-audit and live acceptance pending); M05-M09 unchanged partial/external; M10 partial (per-client trust added; per-client UI management and independent security/live multi-client acceptance pending); M11 fixed-local-verified pending independent re-audit with context/teaching integration.
- Sandbox live acceptance remains blocked at this checkpoint: Unity PID 31108 showed a visible "Missing Signature" modal after package resolve; no interactive approval or dismissal was performed on the user's behalf. Local implementation (8c83370) and archive registration (242c825) are committed and pushed on tutor/v1.5.0. After dismissal, resolve the final ca1244 archive again, perform explicit legacy trust migration, then run trusted live MCP/onboarding/distribution live checks; these remain pending. See F:\UnityProjects\TutorCoordination-v132\v135-integration.md.

## v1.36.0 accessibility, explicit visual capture and response hardening integration evidence

- Integrated worker commits 77ddbcf (accessibility model/UI/tests/preferences) and 84650e2 (bounded visual capture codec/store/runner/tests/docs) with LocalBridge, TutorAutomation, TutorCollaboration, TutorSecurityPrivacy, MCP, bridge response-read bounds and package allowlist/metadata.
- Local accessibility: persisted textScale 100/125/150/175% with legacy largeText alias, WCAG contrast palettes, RTL/bidi isolation, wrapped narrow layouts, keyboard focus rings/navigation, confirmation cancel/Escape preserving progress/hints; read-only learning view forwards additive textScale.
- Local visual capture: explicit approved focused unpaused Play Mode Game view PNG capture via visual.capture.start/status/cancel/list/replay/frame/compare and MCP tutor_visual_capture; visual task capability scope; start approval both trusted/untrusted; no scope invention; cancel safe/owned; Scene Fusion blocks start and cancels active capture on transition; bounded frame/session/store limits, atomic staging, recovery/cleanup and independent restoration; frame returns verified bounded MCP image block plus compact metadata with base64 excluded from text/logs; response files capped at 4,000,000 chars with bounded bridge reads and cleanup.
- Local verification evidence: Unity 6000.3.28f1 EditMode 204/204 passed (includes TutorV136AccessibilityRegression, TutorV136VisualCaptureRegression, TutorV136IntegrationRegression and all prior tests); analyzer gate 18 baseline UNT/0 new; offline MCP 21/21, trust 8/8, attempt protections 4/4, client setup 10/10, compatibility 2/2, fresh onboarding 8/8, fixtures 5/5, install maintenance 161/161, distribution 5/5 offline, requirements audit 142/142 unchanged snapshot; private archive 135 files, 438,845 bytes, SHA-256 32e57417bd251372dc7c0f0de27197e6fb4020e82c771ef49fff278789504f60, deterministic rebuild. Packaged standalone verification on the final archive passed under headless Unity `-batchmode -nographics`: no-input 2/2, input 17/17, lifecycle PlayExit/Reload OK, autonomy OK (2/2+17/17, 0 failed, 0 skipped). Headless mode cannot exercise a focused Game view, so live capture pixels/orientation remain deferred and are not claimed as verified; details in F:\UnityProjects\TutorCoordination-v132\v136-integration.md.
- Conservative status: M05 and M06 remain partial (local implementation and automated tests verified; independent accessibility/visual evidence re-audit and live focused Play Mode capture pixel/upright-orientation acceptance remain pending). M01-M04, M07-M10 remain at their prior conservative partial/external-blocked dispositions; no public release or independent certification claimed.
- Deferred interactive/live boundary: sandbox PID 31108 is running Unity 6000.3.28f1 and was reachable at final check, but legacy trust migration and re-resolve/live v1.35 or v1.36 package tests were NOT performed because explicit user approval is required; legacy trust remains unchanged and backup preserved. Headless standalone verification cannot exercise focused Game view pixels; actual approved live capture pixels remain deferred rather than claimed passed. See F:\UnityProjects\TutorCoordination-v132\v136-integration.md.

## v1.37.0 versioned lesson packs and dedicated-MCP Play Mode acceptance integration evidence

- Worker commits integrated via cherry-pick: de8b7b2 (versioned lesson pack preview/apply + templates/drafts + service fixtures/tests) and b7b03c5 (dedicated-MCP Play Mode acceptance harness + physical observation procedure). Integration owner added LocalBridge/MCP/UI wiring, per-client `lessons` task scope, source-list/package docs, integration tests and harness fixes exposed by the live run.
- Lesson packs: read-only `lesson.package.templates/preview/draft` and gated `lesson.package.apply`; deterministic 24,000-character bridge/MCP package cap under the existing 131,072-byte request bound with 240,000-character UI/service validation; redacted previews/drafts; no progress/selection/Assets overwrite; sequential scoped replacement confirmation and backups; explicit post-apply reload via `tutor_lesson_action operation=reload` or UI; bridge/UI regression coverage.
- Local verification: Unity 6000.3.28f1 EditMode 212/212 passed (service + integration regressions, 0 failed/skipped); analyzer gate 18 baseline UNT/0 new; offline MCP 21/21 test-mcp + 4/4 lesson-packs + 26/26 mcp-playmode + trust 8/8 + attempt protections 4/4 + client setup 10/10 + compatibility 2/2 + fresh onboarding 8/8 + fixtures 5/5 + maintenance 161/161; requirements audit 142/142 unchanged; deterministic package 141 files, 465,225 bytes, SHA-256 517a9272bda5499c71f7253dbd519043d2a9a7a7ab8a7ab096409ef44629813c; packaged standalone verification (headless Unity) no-input 2/2, input 17/17, lifecycle PlayExit/Reload OK, autonomy OK; dedicated-MCP Play Mode live harness 16/16 cases passed in a disposable fixture (keyboard/mouse, gamepad, touch, runtime assert, cancellation, full cleanup/restoration, no key leak) with `tutor-mcp-playmode-acceptance-1` evidence.
- Conservative status: M01 and M07 remain partial (live virtual/simulated fixture and local lesson-package implementation verified; physical hardware/manual observation acceptance, sandbox legacy trust migration/live tests, independent acceptance and broader template/real-project breadth remain pending). M02-M06, M08-M10 remain at their prior conservative partial/external-blocked dispositions. No physical-hardware acceptance, sandbox trust change, public release, LICENSE or independent security certification is claimed. Integration report: F:\UnityProjects\TutorCoordination-v132\v137-integration.md.

## v1.37.1 lesson-package corrective integration evidence

- Integrated worker hardening commit `029a5dbb7008570d16e9a3765c209b99c84865b4` with conflict review in `docs/tutor-lesson-packs.md`; implementation commit `893863222f1d2834372a55e05f880de3eb828b8b` adds the private corrective archive and wiring/evidence. Sole integration owner; no additional workers or model changes.
- Four reproduced defects verified by focused `TutorV137HardeningRegression` (8 tests) plus `TutorV137IntegrationRegression` (2 tests) on actual packaged `TutorialPacks` paths and trusted bridge authentication: (1) managed path traversal/reparse acceptance and unbounded reads are rejected fail-closed with segment containment, reparse/device checks and bounded regular-file reads; (2) rollback restores/deletes only bytes written by that apply, preserves backups and reports aggregate errors when rollback fails, leaves intervening local edits untouched; (3) stale preview/replacement authorization is bound to a deterministic `stateFingerprint` covering raw package payload (including whitespace), effective replacement flag and managed state; missing/invalid/uppercase/short/non-hex/stale/changed-payload requests reject without writes or backups, stale UI previews are discarded requiring fresh preview plus fresh explicit confirmation with no auto-retry or flag flip; (4) objective IDs remain metadata identity and package operations never mutate progress, selection or reload implicitly.
- Local verification: Unity 6000.3.28f1 EditMode 220/220 passed (14 `TutorV137*` tests + all prior 206, 0 failed/skipped); analyzer gate 18 baseline UNT/0 new; offline suites test-mcp 21/21, test-lesson-packs 4/4 (19 pre-bridge rejections), test-mcp-playmode 26/26, test-trust 8/8, test-mcp-attempt-protections 4/4, test-client-setup 10/10, test-compatibility 2/2, test-fresh-onboarding 8/8, test-fixtures 5/5, test-install-maintenance 161/161, test-distribution 5/5 offline; requirements audit 142/142 unchanged.
- Deterministic rebuild/distribution: `com.tutorstudy.editor-1.37.1.tgz`, 141 files, 471,566 bytes, SHA-256 `18763534506a32cae702ba55be2a104b47347c4117347f1f58d6d741dc651bbf`; byte-identical double rebuild matches release manifest; v1.37.0 archive preserved byte-identical (465,225 bytes, SHA-256 `517a9272bda5499c71f7253dbd519043d2a9a7a7ab8a7ab096409ef44629813c`). Packaged standalone verification on the final archive under headless Unity `-batchmode -nographics`: no-input 2/2, input 17/17, lifecycle PlayExit/Reload OK, autonomy OK. Dedicated-MCP disposable-fixture regression on the final archive: 16/16 cases passed (`tutor-mcp-playmode-acceptance-1`, archive SHA matches, no shared/sandbox project touched, no key leak).
- Conservative status/deferred scope: M01 and M07 remain partial (local corrective hardening verified; physical hardware/manual observation acceptance, independent breadth/re-audit, non-Windows/older Unity and independent fresh-human/live-AI-client acceptance remain pending). Shared sandbox PID 31108 and legacy trust store were not touched; sandbox migration/live testing remains deferred pending explicit user approval. File-symlink OS policy was not exercised (reparse checks covered by junction/attribute paths), and independent security review/public release/LICENSE remain deferred. Release audit verified 40 private development archives; no public release. Integration report: F:\UnityProjects\TutorCoordination-v132\v1371-integration.md.
