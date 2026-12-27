# Standalone verification

`TutorTools/verify-standalone.mjs` repeats the release verification without
relying on earlier temporary folders:

```sh
node TutorTools/verify-standalone.mjs --archive TutorTools/Releases/com.tutorstudy.editor-1.5.4.tgz --unity "<Unity Editor executable>"
```

The runner reads the Unity version from `ProjectSettings/ProjectVersion.txt`
and the package version from `TutorTools/package.mjs`. `UNITY_PATH` or
`--unity` supplies the editor; on the standard Unity Hub location the script
also locates the matching editor automatically.

It creates disposable projects and tests:

- `NoInput/`: Play Mode tests with no Input System package installed. Verifies
  portable runtime assertions, read-only bridge authorization, package
  version/discovery, `lesson.current`, `UNSUPPORTED` virtual input behavior and
  rejected mutating requests.
- `WithInput/`: Play Mode tests with Input System 1.20.1 installed. Verifies
  approved virtual movement sequences, `until` early completion, cancellation,
  accelerated timeout, invalid/unauthorized requests, status discovery and
  input settings/device restoration.
- `WithInput/Editor/TutorLifecycleVerify.cs`: live Play Mode exit and assembly
  reload checks. Each starts a running virtual sequence and verifies cleanup
  of runner state, paired devices and control scheme, Input System settings,
  hide flags, background setting, auto-switch setting and virtual devices.

Results, logs and `summary.txt` are written under
`Library/UnityTutor/Verification/<timestamp>/` by default. The temporary
projects live under the OS temp directory and are removed after a successful
run unless `--keep` is passed; failed runs keep them for inspection. Archived
results and logs are not package content and must not be added to the release
tarball.

No fixture contains project-specific gameplay code. The same fixtures work
against any project that installs the release archive.


## v1.5.4 verification coverage

The repository verifier installs the deterministic com.tutorstudy.editor-1.5.4 archive into disposable Unity 6000.3 projects and checks:
- no-input Play Mode: portable assertions, authorization gates, task scopes, trust enable/revoke, bridge discovery/registry, diagnostics, temporary lessons, unsupported Input System behavior.
- Input System 1.20.1 Play Mode: approved sequences, cancellation, timeout, virtual mouse buttons/scroll, per-phase movement and rotation baselines, continuous measurements, structured evidence, cleanup reports, trusted task-scoped verify.run in an existing Play session, and restoration.
- Lifecycle: Tutor-started Play entry, verification and automatic exit via TutorAutonomyVerify.Begin; Play Mode exit and assembly-reload cleanup via TutorLifecycleVerify.
Run node TutorTools/verify-standalone.mjs --archive TutorTools/Releases/com.tutorstudy.editor-1.5.4.tgz after building the archive. Evidence is written under Library/UnityTutor/Verification. Live Scene Fusion collaboration and a live two-developer CoS/ChatGPT session remain external acceptance checks documented in UnityTutor.md.

## v1.5.4 coverage

Stage A adds measurement validation/aggregation tests (time domains, duplicate timestamps, per-phase baselines, operators and invalid measurement failures), protocol compatibility/hash/idempotency/conflict tests, durable abandoned-request responses, auth-dependent cancellation and heartbeat/diagnostics checks. Use a clean installation in UnityTutorSandbox (Unity 6000.3.28f1, Unity MCP connected) for independent API/MCP comparison and disposable fixtures; keep Tutor150Work as the source repository, never add project dependencies to the package, and note that the sandbox is the preferred current version rather than the whole compatibility matrix.

## Portable compatibility matrix and harness (v1.37.1 checkpoint)

`TutorTools/test-compatibility.mjs` (5 offline checks) validates
`TutorTools/compatibility-matrix.json` against `package.mjs`,
`TutorCompatibility.VerifiedUnity`, `ProjectVersion.txt` and project optional
packages; inspects the untouched registered archive; checks portable editor/
Node resolution, Unicode/space paths and compilation-error extraction; and
runs `verify-standalone.mjs --fresh-package --prepare-only` against a new
Unicode/space work directory. `TutorEnvironment` now resolves relative
`file:` manifest archive specs against the project root, probes common
macOS/Linux Node locations, and keeps searching Node candidates after an
unsupported older version instead of stopping at it. `verify-standalone.mjs`
supports `--editor-version`, `--fresh-package`, `--prepare-only` and
`--help`, writes `harness-runtime.json`/compiler-error logs, and refuses
repository paths as disposable work roots. See
`docs/tutor-compatibility-harness.md` for offline checks and the explicit
sequential primary-worker commands for installed Unity `6000.3.28f1` and
`7000.0.0b2`. The extractor now keeps up to 200 bounded unique compiler errors
(a 27-line regression covers the previous 20-line cap), and the packaged
`TutorIdentity` helper centralizes 6000.3/7000 identity APIs. The primary
sequential fresh-package runs passed on both `6000.3.28f1` and `7000.0.0b2`
(no-input 2/2, with-input 17/17, lifecycle and autonomy); evidence is in
`TutorCoordination-v132/v1371-practical-evidence/`. The offline tests here do
not launch Unity and make no broader host or public acceptance claim.

## Development analyzer gate

Before running source-based verification after C# changes, run the development-only analyzer check from the repository root:

    node TutorTools/check-analyzers.mjs

This requires the tracked Microsoft.Unity.Analyzers restore project (TutorTools/DevAnalyzers) to be restored once into the developer NuGet cache. It rebuilds the three source-controlled development projects deterministically with analyzers enabled, compares Unity-specific UNT diagnostics with TutorTools/analyzers-baseline.json, and fails only on new diagnostics. It is not part of the distributed Unity package and does not add end-user dependencies. Pass --update-baseline only for an intentional, reviewed baseline change.

## v1.6.0 Stage B coverage

Stage B 1.6.0 verification adds EditMode coverage for yaw, pitch and roll
assertions, camera-relative movement assertions, bounded inspection evidence,
mouse and motion snapshots and optional Cinemachine diagnostics. The standalone
WithInput fixture asserts runtime action instance selection, mouse state
presence, bounded motion history, observation bounds and the inspect.camera
report. Run node TutorTools/check-analyzers.mjs as the development analyzer
gate, then verify the release archive with verify-standalone.mjs; its summary
now derives the tested package version from the selected archive.

## v1.6.1 structured evidence coverage

v1.6.1 verification covers tutor-evidence-1 reports: component/property values,
phase timestamps and before/after transforms, separated measured explanations
and inferred hypotheses, categories, prerequisites, blocked dependents,
bounded follow-up checks and logs. The standalone WithInput sequence asserts
completed phase evidence in its final response.

## v1.6.2 collaboration safety coverage

EditMode tests cover collaboration policy decisions, blocked request handling, safe read-only inspection, and independent developer credential/scope isolation. The WithInput PlayMode fixture simulates a connected collaboration probe and verifies that play.enter, play.exit, verify.run and input.sequence are rejected with COLLABORATION_BLOCKED while learner Play Mode is preserved and inspect.collaboration, runtime.assert and input.status remain available. Virtual-input cleanup now includes an independentRestoration live-state item.

## v1.6.3 Unity-wide settings coverage

EditMode coverage verifies the bounded unified project settings report,
platform override summary, physics/physics2d/time/quality/graphics/player/editor
entries, tags/layers and package listing, projectSetting equality and numeric
at-least/at-most assertions, missing-key causes, and inspect.settings evidence.
The report and assertions remain read-only and optional APIs degrade safely.

## v1.6.4 performance coverage

EditMode coverage verifies inspect.performance schema, read-only bounded
metrics, rolling sample-ring cap, baseline comparison, structured evidence,
performance threshold assertions and unsupported-metric failures. Standalone
verification continues to cover no-input, input/lifecycle/autonomy behavior on
the packaged archive.


## v1.6.5 Editor diagnostics coverage

v1.6.5 adds EditMode coverage for tutor-editor-inspection-1: bounded console,
compilation state, Game/Scene views, selection, bounded hierarchy, missing
scripts/references, property snapshots, undo/dirty state, asset metadata and
dependencies, prefab overrides/status, and structured EditorDiagnostics
evidence. The verifier header continues to derive the package version from the
tested archive.


## v1.6.6 subsystem adapters coverage

v1.6.6 adds EditMode coverage for tutor-subsystems-1 and all ten adapters,
bounded details/objects, safe optional-package handling, process-local
extension adapter registration and read-only fixture inventory. Standalone
and live inspect.subsystems checks verify the packaged adapters.

## v1.7.0 teaching coverage

EditMode TutorV17Regression covers portable audits, redacted hints,
diagnostic lessons without progress mutation, implementation-versus-knowledge
assessment, measured explanations, per-developer isolation, deferred issue
tracking and Study window control state. Live sandbox checks exercise the
new bridge inspection/routine actions.

## v1.8.0 dedicated MCP coverage

Verify the dedicated MCP stdio server with node TutorTools/test-mcp.mjs
(protocol initialize/negotiation, tool annotations, resources, prompts,
progressive guide bounds, approval enforcement, client configuration templates
and safe errors). With a live project add --project <Unity project> to test
live status, inspect.input evidence, lesson current, hidden-hint filtering in
window.state and structured runtime assertion handling. Run
node TutorTools/check-analyzers.mjs for C# analyzer baselines and
verify-standalone.mjs for standalone package/lifecycle regressions. This
harness verifies standard MCP behavior and the live local bridge; independent
AI client and fresh-conversation acceptance are tracked separately.


## v1.9.0 cross-cutting release integrity coverage

Run `node TutorTools/release-audit.mjs` to verify the private release manifest,
archive exact sizes/hashes, reachable commits, archive path safety, versions,
layered packaged files and documentation presence. Use
`node TutorTools/verify-acceptance.mjs --project <Sandbox> --evidence <dir> --work <dir>`
as a reusable milestone orchestrator (audit, MCP offline/live, analyzer gate and
standalone verification; add `--run-editmode` for the full EditMode suite).
Documentation: `docs/tutor-protocol.md`, `docs/tutor-units-semantics.md`,
`docs/tutor-compatibility.md`, `docs/tutor-known-limitations.md`,
`docs/tutor-release-checklist.md`, `docs/tutor-installation.md`.


## v1.10.0 interface consolidation coverage

EditMode regression `TutorV110Regression` checks consolidated primary menu paths, Advanced Tools compatibility, connection/settings/onboarding snapshots and that trust keys are never exposed. Headless tests validate data boundaries; live sandbox checks open bounds-safe windows and verify key redaction. Existing standalone, analyzer and MCP suites remain milestone gates.

## v1.12.0 environment self-service coverage

EditMode 124/124 includes TutorV112Regression: environment.status report schema/version/checks/dependencies/parsers and no trust-key leakage. MCP offline 12/12 includes the 12th readOnly tool tutor_environment, environment docs topic and resource; fresh onboarding offline 7/7. Release audit validates the additional layered TutorEnvironment.cs file and docs/tutor-environment.md. Standalone and live sandbox checks verify packaged environment diagnostics and credential redaction. Final v1.12.0 verification also covered live packaged MCP 19/19, fresh onboarding offline 7/7 and live 8/8 (15,631-char bounded transcript), standalone no-input 2/2 + input 12/12 + lifecycle/autonomy, and the acceptance orchestrator (9 steps passed). The asset-import worker guard prevents stale source-version bridge manifests.

## v1.13.0 connectivity coverage

v1.13.0 verification adds `TutorTools/test-client-setup.mjs` (7 isolated checks) for nine client mappings, backup/rollback, managed Codex TOML, validation and path/invalid-input rejections without touching real client configs. MCP offline expands to 13 checks and live connectivity is covered through tutor_connectivity/tutor_client_setup discovery. Run verify-acceptance.mjs for the complete milestone suite.

## v1.14.0 onboarding context coverage

EditMode verifies tutor-context-1 schema, six bounded sections, deterministic
section revisions, bounded facts, redaction, unchanged sinceRevision behavior
and project-change invalidation. MCP offline/live harness checks the 15th tool
tutor_context, 14 docs resources, resume_tutor_session prompt, hidden hints and
trust-key redaction, unchanged refresh and expected-revision conflicts in the
fresh-session onboarding harness. Original requirement audits remain 142/142.

## v1.15.0 adaptive teaching coverage

EditMode TutorV115Regression verifies five modes across assistance levels 0-5,
strict invalid mode/level rejection, read-only progress invariants, redacted
hint planning with no hidden text, alternatives, progressive support, adaptive
difficulty, prior attempt/recurring mistake handling, prerequisite gaps,
independent vs AI-assisted explanation boundary, LocalBridge teaching.plan and
structured evidence. MCP tests verify 16 tools, 15 resources, 5 prompts and
offline/live tutor_teaching_plan behavior; fresh onboarding exercises a
read-only diagnostic plan.

## v1.16.0 integrated learning view coverage

v1.16.0 adds EditMode coverage for the read-only tutor-learning-view-1 snapshot (objective, expected/actual, assessment boundaries, hidden-hint redaction and trust-key non-disclosure, safe highlight status, review summary, accessibility preferences, and no progress mutation). The dedicated MCP harness checks 17 tools, 16 resources including learning-ui, and live tutor_learning_view behavior; standalone verification continues to exercise packaged input/lifecycle/autonomy behavior.


## v1.17.0 code analysis coverage

EditMode TutorV117Regression covers portable parser structural/heuristic classifications, literal/comment isolation, syntax imbalance, hot-path patterns, alternatives, bounded code.analyze bridge report/filter/redaction/no progress mutation. MCP test-mcp.mjs verifies 18 tools/17 resources including read-only tutor_code_analysis and live compact JSON/filter/secret non-disclosure; fresh onboarding and standalone/lifecycle suites run against the v1.17.0 archive.


## v1.18.0 advanced gameplay verification coverage

EditMode TutorV118Regression verifies verification catalog schemas/bounds, deterministic seeded plans, expected-failure/retry/prerequisite handling, validators, read-only bridge inspection and outcome classification/comparison/history bounds. MCP test-mcp.mjs verifies 19 tools/18 resources including read-only tutor_verification catalog/plan/invalid-args/live bounded JSON; fresh onboarding and standalone/lifecycle suites run against the v1.18.0 archive.

## v1.19.0 Unity-wide adapters coverage

EditMode TutorV119Regression covers all 15 adapter domains, bounded facts/samples/items, summary/full detail, filter/category, pagination and invalid-query rejection, live scene component observations without mutations, and LocalBridge adapters.query structured evidence without trust-key/project-path leaks. MCP tests verify 20 tools and 19 resources including read-only tutor_adapters summary/full/paginated live responses; standalone verification exercises the packaged v1.19.0 archive.

## v1.20.0 visual debugging evidence coverage

EditMode TutorV120Regression covers synthetic FrameTrace metrics, two bounded SVG graphs, signals, empty-trace guidance, comparison/history bounds and LocalBridge visual.evidence structured read-only/redacted output. MCP tests verify 21 tools and 20 resources including read-only tutor_visual_evidence and live bounded summary; standalone verification exercises the v1.20.0 archive.

## v1.21.0 collaborative learning coverage

EditMode TutorV121Regression covers consenting participant profiles, owner-only shared objective publication/completion, peer consent/unknown-peer rejection, viewer filtering/isolation, duplicate-title/withdrawn-consent conflicts, credential-like text/path bounds, atomic backup and LocalBridge collab.learning redaction. MCP tests verify 23 tools/21 resources including read-only tutor_collab_learning, approval-gated tutor_collab_action and live bounded report; standalone verification exercises the v1.21.0 archive.

## v1.22.0 portable lesson sharing coverage

EditMode TutorV122Regression verifies portable bundle export/checksum/integrity, tamper detection, redacted preview without hint text, unsafe author rejection, atomic local Library export path and read-only progress preservation. MCP tests verify 25 tools/22 resources including tutor_lesson_share_preview validation and approval-gated tutor_lesson_share_export; standalone verification exercises the v1.22.0 archive.

## v1.23.0 mastery assessment coverage

EditMode TutorV123Regression covers evidence kinds and flag validation, implementation-vs-understanding separation, AI-assisted/completion exclusion from mastery, deterministic retention/review due states, prerequisite gating, student isolation, bounded export/import/merge, credential/path rejection, and LocalBridge mastery.assessment/export structured evidence. MCP harnesses cover the 27 tools/23 resources, approval boundary, read-only live assessment/export, and redaction.

## v1.24.0 permission-controlled Editor implementation coverage

EditMode TutorV124Regression verifies preview schemas/determinism/readOnly
dry-run restrictions, marker-owned TutorStudyPractice_ target scope,
allowlisted components and Transform/serialized property edits, denied
untrusted capability and approval paths, stale planId conflict, bounded
attribution journal, rollback of created fixture/component/property and
LocalBridge edit.preview/history/apply/rollback authorization/structured
redacted evidence. MCP tests verify 29 tools and 24 resources including
tutor_editor_plan and approval-gated tutor_editor_action; standalone
verification exercises the v1.24.0 archive.

## v1.25.0 compatibility coverage

EditMode TutorV125Regression covers tutor-compatibility-1 capture, classifications, optional degradation, Unicode/space paths, invalid path rejection, error manifest and read-only bridge inspect. node TutorTools/test-compatibility.mjs verifies Unicode/space client config generation offline and live compatibility compact/path-override reports. verify-acceptance includes this harness at MCP milestones.

## v1.26.0 performance and context efficiency coverage

v1.26.0 adds offline/live checks for tutor_onboarding schema and bounds, compact/full tutor_status, minimal onboarding token target (<2000), full acceptance transcript bound (<=40000), 31 tools/25 resources/5 prompts, approval boundaries and zero network usage. Run node TutorTools/test-mcp.mjs, node TutorTools/test-fresh-onboarding.mjs [--project <path>], node TutorTools/benchmark.mjs [--project <path> --server <packaged tutor-mcp.mjs> --out docs/tutor-benchmark-results.json], release-audit, requirements-audit, check-analyzers and verify-standalone. C# is unchanged from v1.25.0, so EditMode 140/140 remains the latest suite evidence.

## v1.27.0 security, privacy and recovery coverage

v1.27.0 EditMode coverage (TutorV127Regression, 143/143 total) verifies tutor-security-audit-1 schema/flags/bounds, metadata-only store inventory and advisory recovery actions, redaction of credentials and absolute paths, untrusted lesson validation and read-only bridge inspection. MCP test-mcp.mjs checks 32 tools/26 docs resources/5 prompts including tutor_security_audit compact/full summary and invalid-argument rejection. Run test-mcp, test-fresh-onboarding, test-client-setup, test-compatibility, benchmark, release-audit, requirements-audit, check-analyzers and verify-standalone; upgrade sandbox privately while preserving UserSettings/trust hashes.

## v1.28.0 distribution and maintenance coverage

v1.28.0 adds TutorV128Regression (EditMode 144/144 total) for tutor-distribution-1 read-only/bounded/package-only/private-release safety, license and external blocker checks, source-checkout handling, and deterministic distribution readiness. TutorTools/test-distribution.mjs verifies reproducible rebuild hash, package-only tar layout/private-file exclusion, manifest integrity/checksum, dependency/license inventory, guidance sections/changelog and live installed layout. MCP test-mcp.mjs checks 33 tools/27 docs resources including tutor_distribution; run test-distribution, test-mcp, test-fresh-onboarding, test-client-setup, test-compatibility, benchmark, release-audit, requirements-audit, check-analyzers and verify-standalone.

## v1.29.0 benchmark fixtures and acceptance matrix coverage

v1.29.0 EditMode coverage (TutorV129Regression, 145/145 total) verifies read-only tutor-acceptance-matrix-1 schema/flags/counts/rows/harnesses/blockers and bridge inspection. TutorTools/test-fixtures.mjs verifies deterministic 9-category/69-file fixture generation across Unicode/space temp roots plus config preservation. TutorTools/acceptance-matrix.mjs validates original 142 counts/set, X01-X18 verification, manifest latest bytes/hash and benchmark checks and generates docs/tutor-acceptance-matrix.json/.md. MCP test-mcp.mjs checks 34 tools/28 docs resources including compact/full tutor_acceptance_matrix and invalid details.

## v1.30.0 code-analysis teaching guidance and full audit

TutorV130Regression verifies deterministic concept/explanation/verification mapping, generic fallback and every structural finding carrying non-empty teaching fields; EditMode total 146/146. docs/tutor-full-prompt-audit.md reconciles original 142 requirements and X01-X18. MCP counts unchanged (34 tools/28 resources/5 prompts).
\n## v1.31.0 corrective audit regression coverage\n\nTutorV131RemediationRegression adds negative/reproduction regressions for F01-F22 plus updated V114/V115 identity auth, V118 evidence-aware classification, V128 internal readiness, V129 evidence-derived matrix, V124 rollback compatibility, V153 metrics, and client-setup config rollback conflicts. Current authoritative classifications are docs/tutor-remediation-checklist.md and TutorTools/remediation-ledger.json; no prior optimistic completion counts remain authoritative.\n
## v1.37.1 lesson-package authorization, path and rollback hardening coverage

- EditMode regression `TutorV137HardeningRegression` covers the four reproduced v1.37.0 defects: managed reparse/ancestor/target/backup paths and bounded reads; rollback failures preserving backups with aggregate failure, intervening local edits preserved, clean rollback; stale fingerprint across state, replacement flag, raw whitespace and progress; objective IDs exact without progress mutation. `TutorV137IntegrationRegression` covers mandatory preview `stateFingerprint`/`replaceExisting` through UI, LocalBridge and MCP with actual packaged `TutorialPacks` paths and trusted authentication, missing/invalid/stale/changed-payload rejection without writes or backups, fresh preview/confirmation, no auto-retry/flag flip/reload/selection/progress mutation. Offline `test-lesson-packs.mjs` covers MCP schema, validation before bridge, forwarding and bounded stale guidance; package/README/MCP version 1.37.1. Run the complete EditMode suite, analyzer gate, offline MCP/security suites, deterministic package rebuild, standalone archive verification, dedicated-MCP fixture regression and release audit before sharing.

## v1.37.0 lesson packages and dedicated-MCP Play Mode acceptance coverage

- EditMode regression `TutorV137LessonsRegression` (service) and `TutorV137IntegrationRegression`
  (LocalBridge/UI gates, redaction, scope/approval, replacement/backup and progress preservation)
  cover versioned lesson packages and drafts; MCP offline `test-lesson-packs.mjs` covers tool
  mapping, approval, redaction and separate reload/lessons scope.
- Dedicated-MCP Play Mode harness: offline `node TutorTools/test-mcp-playmode.mjs` (26 checks)
  and explicitly approved live `node TutorTools/verify-mcp-playmode.mjs --approved` in a disposable
  fixture project from the release archive. It drives real virtual keyboard/mouse, gamepad and
  touch sequences, runtime assertions, cancellation and full cleanup through `tutor-mcp.mjs` and
  writes sanitized `summary.json`/`tutor-mcp-playmode-acceptance-1` evidence. Manual physical
  observation remains separate (`verify-physical-observation.mjs` / `docs/tutor-physical-observation-procedure.md`);
  no physical-hardware acceptance is claimed. `verify-acceptance.mjs` includes the offline suite
  and requires both `--run-mcp-playmode` and `--approve-mcp-playmode` for the live stage.
- Lesson-pack docs: `docs/tutor-lesson-packs.md`, `docs/tutor-mcp-playmode-acceptance.md`,
  `docs/tutor-physical-observation-procedure.md`; package/README/MCP version 1.37.0 and packaged
  `TutorLessonPacks.cs`/`TutorLessonDrafts.cs`/`TutorLessonPackUI.cs`. Run the complete EditMode
  suite, analyzer gate, targeted offline MCP/lesson/acceptance suites, deterministic package,
  standalone archive checks and release audit before sharing.

## v1.32.0 durable attempt history coverage

TutorV132Regression verifies atomic per-learner attempt record/read, outcome totals, grouped mistakes, isolated learners, bounded validation, credential/control rejection, bridge read-only list/routine record classification and redacted evidence. MCP offline/live suites verify 36 tools/29 resources including tutor_attempts and approval-gated tutor_attempt_record. Corrective status M04 remains partial for finer context invalidation; durable attempts gap closed.

## v1.37.1 disposable uninstall independence release gate

Development-only harness `TutorTools/verify-uninstall-independence.mjs` uses the actual private archive in a fresh disposable project and one headless Unity 6000.3.28f1 batch process at a time. Fixture sources under `TutorTools/Verification/UninstallIndependence/Assets` create ordinary gameplay scripts (`PlayerMotor`, `Pickup`, `ScoreKeeper`, `FixtureLevel`, `FixtureSmokeRunner`), serialized references, `Assets/Scenes/Gameplay.unity`, and the `Assets/Prefabs/CrystalPickup.prefab` instance. The fixture-owned `TutorGateProbe` compiles only before uninstall, exercises `TutorProjectInspection.Build`, `TutorInspection.Run("inspect.editor"/"inspect.assets"/"inspect.settings")`, and `RuntimeChecks.Evaluate` on the gameplay scene, then is removed as transient fixture data. The gate builds and runs a real local StandaloneWindows64 player smoke before uninstall, applies `install-maintenance.mjs uninstall` dry-run then `--approved` with isolated project/config/backup roots, clears fixture-owned Tutor/package/compile caches, reimports/recompiles/rebuilds, and reruns the same smoke. It verifies deterministic `tutor-uninstall-smoke-1` equivalence (30/30 checks), 14 unchanged game asset hashes, zero missing scripts/broken references (`tutor-uninstall-reference-1`, 36 checks), manifest-only Tutor dependency removal, equal managed assembly sets (104 entries), zero Tutor content findings in both 140-file builds, and synthetic canary absence. Structured evidence schema `tutor-uninstall-independence-evidence-1` is written by the live gate; missing Unity editor or `windowsstandalonesupport` reports `blocked` exit code 2. Negative offline regression coverage is `TutorTools/test-uninstall-independence.mjs` (21 tests) and is integrated into `verify-acceptance.mjs`; live execution is explicit `--run-uninstall-independence`. Scope is local Windows x64 Mono fixture verification only—no public release, licensing, cross-platform, host-client/real-data, or unrelated feature claim. Required retained passing evidence before v2.0.

## v1.40.0 reusable gameplay scenario fixture

- `TutorGameplayScenarios` defines the additive `tutor-gameplay-scenarios-1`
  catalog and deterministic `tutor-gameplay-scenario-plan-1` cases for
  `interaction-inventory`, `health-damage-heal`, `ui-toggle` and the multi-stage
  `gameplay-loop`; it does not alter the legacy 12-pattern catalog.
- `TutorScenarioFixture` and `TutorScenarioPlayTests` live in
  `TutorTools/Verification/WithInput/TutorScenarioPlayTests.cs`. The fixture is
  isolated generic gameplay (interaction/inventory counters, toggle state,
  clamped health/event counters, UI toggle state) driven by PlayerInput actions
  Interact/Damage/Heal/ToggleUi plus the existing TutorMoveDriver. It uses no
  progress/save/file/network writes. The PlayMode tests verify plan
  determinism/read-only prerequisites, approved gameplay-loop execution,
  propertyChange phase/sequence assertions, evidence classification, cleanup
  restoration and no automatic replay after completion.
- `verify-standalone.mjs` copies both `TutorInputPlayTests.cs` and
  `TutorScenarioPlayTests.cs` into the disposable WithInput fixture project.
  Offline contract coverage is `TutorTools/test-gameplay-scenarios.mjs`,
  included in `verify-acceptance.mjs`. These offline checks validate source and
  harness contracts only; they do not claim Unity EditMode/PlayMode/standalone
  execution. The primary verification owner must run the Unity suites and
  retain returned evidence and logs.
