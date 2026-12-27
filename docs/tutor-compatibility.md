# Tutor Study compatibility matrix

Development releases are private tarballs installed in Unity Package Manager.
This matrix distinguishes verified environments from untested ones and does not
claim public distribution support.

| Area | Verified here | Untested / limitations |
| --- | --- | --- |
| Operating system | Windows (Unity Editor on Windows) | macOS and Linux builds are not tested; bridge paths and file locking are Windows-verified only |
| Unity version | Unity `6000.3.28f1` declared baseline; isolated disposable Windows probe also passed on Unity `7000.0.0b2` (outside declared range, beta only) | Other 6000.3 builds, older Unity 6 versions and pre-6000 versions are untested in an Editor; `7000.0.0b2` remains outside-declared-range despite passing packaged probe runs |
| Package installation | Local `.tgz` via Package Manager manifest in Windows sandbox | Public registry installation is not available |
| Render pipeline | Built-in/Core RP-dependent values inspected read-only where available | No render-pipeline-specific execution tests beyond inspection |
| Input System | Optional `com.unity.inputsystem`; present in WithInput standalone fixture and sandbox | No Input System version matrix; absent-package mode verified in NoInput fixture |
| Cinemachine | Reflection-only optional probe with fixture stubs and package cache detection | No real Cinemachine package execution matrix; fields are optional |
| Optional subsystems | Reflection/API probes for Physics, Animator, NavMesh, UI, Audio, Terrain, Scene Fusion | Presence is reported; gameplay behavior is not validated by inspection alone |
| Node.js tooling | Node `v26.15.1` used for MCP/bridge scripts on Windows | Older Node versions are untested; Editor package does not install Node |

## Support statement

Windows with Unity `6000.3.28f1` is the only fully verified development
environment. macOS, Linux and other Unity versions must be treated as
unverified compatibility targets until tested. The bridge protocol version
(`tutor-study-bridge-2`) and MCP negotiation versions are documented in
`docs/tutor-protocol.md`.

## v1.40.0 private release verification

The registered private archive `TutorTools/Releases/com.tutorstudy.editor-1.40.0.tgz`
(`157` entries, `570352` bytes, SHA-256
`d509a54b155cdd90eddfd29a6fcdf55a273d7defeaf4d165ef935b1fa4b220b1`) was verified
from packaging commit `75c0791` / registration commit `222ddb2` on
2026-12-27 using disposable fixtures only; the v1.39.0 archive and all earlier
archives were preserved unchanged:

- Unity `6000.3.28f1` EditMode batch from a disposable copy of the final source
  tree with `Library` excluded: `291/291` passed, `0` failed/skipped/inconclusive.
  This includes the new v1.40 teaching, gameplay-scenario, project-intelligence
  and primitive-identity regression suites plus existing tests.
- The actual registered archive on Unity `6000.3.28f1` and, as an
  outside-declared-range beta probe, Unity `7000.0.0b2`: no-input PlayMode
  `2/2`, with-input PlayMode `19/19` (including the new reusable scenario
  fixture tests), lifecycle `PlayExit`/`Reload` and autonomy all passed on both
  Editors.
- Uninstall independence on the actual archive with Unity `6000.3.28f1`:
  `52/52` checks passed (`manifestRecorded=true`), installed/removed player
  smoke `30/30` equivalent, `14` game assets unchanged, no Tutor build residue.
- Offline acceptance `15/15` steps passed (release audit over `43` private
  archives, requirements audit `142/142` IDs with `132` verified, `7` awaiting
  acceptance and `3` external-blocked, MCP `22`, lesson packs `4`, MCP PlayMode
  offline `26`, onboarding `9`, client setup `12`, deterministic distribution
  `5`, fixtures `5`, compatibility `5`, project-intelligence offline, MCP
  intelligence `18`, adaptive teaching policy, gameplay scenario contracts `7`
  and uninstall offline `21`). The analyzer gate reported `12` UNT diagnostics
  across the three development projects, `0` new entries and `1` resolved.
- Live MCP on a disposable fixture project with the actual archive:
  `tutor_project_intelligence` (bounded `tutor-project-intelligence-1`
  observed/inferred report), `tutor_teaching_plan` and the full live read-only
  MCP suite passed `65/65`. Dedicated approved MCP Play Mode acceptance on the
  actual archive passed `16` cases (virtual keyboard/mouse, gamepad, touch,
  runtime assertions, cancellation/cleanup and task scope end).

Evidence is stored under `TutorCoordination-v132/v140-evidence/`; detailed
scope, limits and manual/external acceptance distinctions are in
`v140-integration.md`. Unity `7000.0.0b2` remains outside the declared range
and is not a broad Unity 7 support claim.

## v1.39.0 private release verification

The registered private archive `TutorTools/Releases/com.tutorstudy.editor-1.39.0.tgz`
(`149` entries, `525544` bytes, SHA-256
`897d084ed29f7142de4991d3cd3cc980b548b90f0ffc58bb778f9f868e2d2fa2`) was verified
from its hardening commit `bc97f67` / registration commit `edaac6a` on
2026-12-27 using disposable fixtures only:

- Unity `6000.3.28f1` EditMode batch from a disposable copy of the final source
  tree with `Library` excluded (so imported script caches cannot mask results):
  `273/273` passed, `0` failed/skipped/inconclusive.
- The actual registered archive on Unity `6000.3.28f1` and, as an
  outside-declared-range beta probe, Unity `7000.0.0b2`: no-input PlayMode
  `2/2`, with-input PlayMode `17/17`, lifecycle `PlayExit`/`Reload` and
  autonomy all passed on both Editors.
- Uninstall independence on the actual archive with Unity `6000.3.28f1`:
  `52/52` checks passed (`manifestRecorded=true`), installed/removed player
  smoke `30/30` equivalent, `14` game assets unchanged, no Tutor build residue.
- Offline acceptance `11/11` steps passed (release audit over `42` private
  archives, requirements audit `142/142` IDs with `132` verified and `10`
  external/acceptance-gated, MCP, lesson packs, onboarding, client setup
  `12/12`, deterministic rebuild, compatibility, fixtures and negative
  uninstall checks); analyzer gate `18` baseline UNT diagnostics and `0` new.

Unity `7000.0.0b2` remains `outside-declared-range` by package metadata and is
not a broad Unity 7 support claim. Evidence is stored under
`TutorCoordination-v132/v138-release-evidence/` (`v139-*` names).

## v1.38.0 private release verification

The registered private archive `TutorTools/Releases/com.tutorstudy.editor-1.38.0.tgz`
(`149` entries, `519042` bytes, SHA-256
`eafc9d4c26bc3de7676cd6e0817a5881d6a38884a16c48b96643b585fd4d8f80`) was verified
from its packaging commit `48e500b` / registration commit `0ca2148` on
2026-12-27 using disposable fixtures only:

- Unity `6000.3.28f1` EditMode batch from a clean archive extraction of the
  release commit: `269/269` passed, `0` failed/skipped/inconclusive.
- The actual registered archive on Unity `6000.3.28f1` and, as an
  outside-declared-range beta probe, Unity `7000.0.0b2`: no-input PlayMode
  `2/2`, with-input PlayMode `17/17`, lifecycle `PlayExit`/`Reload` and
  autonomy all passed on both Editors.
- Uninstall independence on the actual archive with Unity `6000.3.28f1`:
  `52/52` checks passed, installed/removed player smoke `30/30` equivalent,
  `14` game assets unchanged, no Tutor build residue.
- Offline acceptance `11/11` steps passed (release audit, requirements audit,
  MCP, lesson packs, onboarding, client setup, deterministic rebuild,
  compatibility, fixtures and negative uninstall checks); analyzer gate
  `18` baseline UNT diagnostics and `0` new.

Unity `7000.0.0b2` remains `outside-declared-range` by package metadata and is
not a broad Unity 7 support claim. Evidence is stored under
`TutorCoordination-v132/v138-release-evidence/`.

## v1.37.1 portable compatibility harness checkpoint

`TutorTools/compatibility-matrix.json` records declared dependencies,
optional-package versions, capability statuses and version/OS boundaries.
`TutorTools/compatibility-harness.mjs` adds portable Node 18+ helpers for
explicit installed-editor discovery, archive USTAR/version inspection,
matrix validation, Unicode/space path handling and compilation-error
extraction. `verify-standalone.mjs` adds `--editor-version`, `--fresh-package`,
`--prepare-only`, safe work-root rejection and structured harness evidence;
offline `test-compatibility.mjs` checks these without launching Unity. Local
Unity 7000.0.0b2 beta probing is prepared for the primary worker only. The
primary integration run on 2026-12-27 verified the fresh private package on
Windows Unity `6000.3.28f1` standalone fixtures; the isolated `7000.0.0b2`
beta probe stopped at package compilation with 27 unique obsolete-as-error
diagnostics in the raw log (the initial extraction cap reported 20):
`CS0619` for `Object.GetInstanceID`,
`SerializedProperty.objectReferenceInstanceIDValue`,
`Selection.activeInstanceID` and implicit `SceneHandle` int conversions. A
follow-up corrective pass added the packaged `TutorIdentity` adapter
(`ObjectId`/`ObjectIdText`, `SelectionId`, `SceneId`,
`HasSerializedReferenceId`, `IsMissingObjectReference`) with a
`UNITY_7000_0_OR_NEWER` branch using `GetEntityId`/`EntityId.ToULong`,
`Selection.activeEntityId`, `SceneHandle.GetRawData` and
`objectReferenceEntityIdValue`, while the 6000.3 branch keeps the legacy
int-identity semantics. The extractor cap was raised from 20 to 200 and now
has a 27-line regression check. Offline Roslyn compilation against both
installed editor metadata sets succeeded. The primary sequential fresh-package
standalone runs then passed on both installed Editors with private package
SHA-256 `c66c5a51fb0f35b1cc815758c4e461d03caec90c27b76a99776bcb6bb4c32a2d`
(`149` entries, `518278` bytes): no-input PlayMode `2/2`, with-input PlayMode
`17/17`, lifecycle `PlayExit`/`Reload` and autonomy all passed on
`6000.3.28f1` and on `7000.0.0b2` (evidence under
`TutorCoordination-v132/v1371-practical-evidence/`). `7000.0.0b2` remains
`outside-declared-range` by package metadata and is not a broad Unity 7
support claim; non-blocking `CS0618` warnings remain in unchanged diagnostic
probes. Details and commands are in `docs/tutor-compatibility-harness.md`.

## v1.36.0 compatibility notes

Accessibility layout preferences operate inside the existing IMGUI windows and require no new packages. Visual capture uses the built-in `com.unity.modules.screencapture` and `com.unity.modules.imageconversion` dependencies already declared by the package; the API still degrades with explicit unsupported/error reports if ScreenCapture is unavailable and does not add a package dependency. Capture is verified only for Windows Editor with Unity `6000.3.28f1` when a focused Play Mode Game view is available; other hosts remain unverified. Node tooling remains required only for the optional MCP adapter.

## v1.25.0 compatibility diagnostics

compatibility.report / MCP tutor_compatibility expose the read-only tutor-compatibility-1 matrix described in docs/tutor-compatibility-architecture.md. It classifies Unity versions (verified 6000.3.28f1, compatible-unverified 6000.3.x, outside-declared-range others), platforms (WindowsEditor verified, others unverified), render pipelines, optional capability availability and degradation plans, portable Unicode/space path checks and a 10-code recovery manifest. Diagnostics never create directories or claim unverified hosts.
