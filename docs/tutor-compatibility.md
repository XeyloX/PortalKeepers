# Tutor Study compatibility matrix

Development releases are private tarballs installed in Unity Package Manager.
This matrix distinguishes verified environments from untested ones and does not
claim public distribution support.

| Area | Verified here | Untested / limitations |
| --- | --- | --- |
| Operating system | Windows (Unity Editor on Windows) | macOS and Linux builds are not tested; bridge paths and file locking are Windows-verified only |
| Unity version | Unity `6000.3.28f1` | Other 6000.3 builds, older Unity 6 versions, pre-6000 versions and Unity `7000.0.0b2` are untested in an Editor (7000 has source/offline compile preparation only) |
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
installed editor metadata sets succeeded; this is not an Editor compile or
PlayMode result. `7000.0.0b2` remains `outside-declared-range`, and packaged
7000 compile/PlayMode remains pending primary verification. Details and
sequential commands are in `docs/tutor-compatibility-harness.md`.

## v1.36.0 compatibility notes

Accessibility layout preferences operate inside the existing IMGUI windows and require no new packages. Visual capture uses the built-in `com.unity.modules.screencapture` and `com.unity.modules.imageconversion` dependencies already declared by the package; the API still degrades with explicit unsupported/error reports if ScreenCapture is unavailable and does not add a package dependency. Capture is verified only for Windows Editor with Unity `6000.3.28f1` when a focused Play Mode Game view is available; other hosts remain unverified. Node tooling remains required only for the optional MCP adapter.

## v1.25.0 compatibility diagnostics

compatibility.report / MCP tutor_compatibility expose the read-only tutor-compatibility-1 matrix described in docs/tutor-compatibility-architecture.md. It classifies Unity versions (verified 6000.3.28f1, compatible-unverified 6000.3.x, outside-declared-range others), platforms (WindowsEditor verified, others unverified), render pipelines, optional capability availability and degradation plans, portable Unicode/space path checks and a 10-code recovery manifest. Diagnostics never create directories or claim unverified hosts.
