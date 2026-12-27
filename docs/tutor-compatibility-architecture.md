# Tutor Study compatibility architecture (v1.25.0)

`TutorCompatibility.Capture()` / bridge `compatibility.report` / MCP
`tutor_compatibility` expose a read-only `tutor-compatibility-1` report. The
report is a platform capability matrix and error manifest, not a promise of
support for untested Unity versions or operating systems.

## Verified boundary

- Locally verified Editor: Unity `6000.3.28f1`, `WindowsEditor`, Node
  `v26.15.1` for the optional stdio MCP adapter.
- Package manifest declares Unity `6000.3`.
- Other Unity `6000.3.x` builds report `compatible-unverified`; outside
  `6000.3` reports `outside-declared-range`.
- macOS and Linux report platform status `unverified` until native tests run.
- Render pipeline is observed (built-in, URP observed, HDRP unverified,
  custom unverified); shader/gameplay behavior still needs runtime evidence.

## Capability and degradation model

`capture` probes optional subsystems through reflection/API boundaries:
Input System, Cinemachine, uGUI, UI Toolkit, URP, HDRP, Test Framework,
Timeline, Addressables and TextMesh Pro, plus built-in source analysis,
adapter hub, controlled editing and MCP/environment integration. Each reports
`available`, `verified`, version where available, fallback guidance and
limitations. Missing optional capabilities add bounded `degradationPlan`
entries and never fail core teaching/inspection.

## Portable paths and configurable runtime storage

- `IsPortablePath` accepts Unicode and spaces, normalizes separators to
  forward slashes, rejects dot traversal/control characters, and flags paths
  over 240 characters.
- Runtime storage defaults to project `UserSettings/TutorStudy`. It can be
  configured with the read-only check argument `runtimePath`, environment
  `TUTOR_STUDY_RUNTIME_PATH`, or client setup. Diagnostics only validate and
  report paths; they never create, migrate or delete directories.
- Client configuration templates preserve Unicode/space project paths in
  generated JSON/TOML.

## Error manifest

Bounded error codes with meaning/recovery/retryable fields:
`UNITY_VERSION_UNVERIFIED`, `PLATFORM_UNVERIFIED`,
`RENDER_PIPELINE_UNVERIFIED`, `OPTIONAL_DEPENDENCY_UNAVAILABLE`,
`PATH_NOT_PORTABLE`, `PATH_TOO_LONG`, `RUNTIME_PATH_INVALID`,
`PACKAGE_ROOT_UNAVAILABLE`, `NODE_RUNTIME_UNSUPPORTED` and
`BRIDGE_PROTOCOL_MISMATCH`.

## Verification procedures

- EditMode `TutorV125Regression` covers classification, optional degradation,
  Unicode/space paths, invalid paths, error lookup, bridge inspect and
  read-only scene state.
- `node TutorTools/test-compatibility.mjs` tests Unicode/space project config
  generation offline and, with `--project <UnityProject>`, live
  `tutor_compatibility` compact output and runtime-path validation without
  writes.
- Clean install/upgrade portability is exercised by `verify-standalone.mjs`
  and sandbox upgrades preserving `UserSettings`/trust hashes. Other hosts
  remain external acceptance work.
- `TutorTools/compatibility-matrix.json` and
  `TutorTools/compatibility-harness.mjs` record source-evidenced capability
  rows and provide offline archive/path/Node/compilation-log checks with
  explicit installed-editor selection (`--editor-version`, `--fresh-package`,
  `--prepare-only`). See `docs/tutor-compatibility-harness.md`; no claim is
  made for unrun hosts or Unity 7000.0.0b2 beta.
- Unity object, scene, selection and serialized-reference identities pass
  through the small `TutorIdentity` adapter rather than calling legacy
  instance-ID APIs directly. Its 7000+ branch maps the same identity values to
  64-bit entity/raw scene IDs, while the 6000.3 branch retains the legacy
  int-compatible values; diagnostics and compatibility classification still
  treat `7000.0.0b2` as `outside-declared-range`. Isolated fresh-package
  disposable probes on 7000.0.0b2 passed compile, no-input/with-input PlayMode,
  lifecycle and autonomy on Windows, recorded as beta probe evidence only
  (not a declared-range or broad Unity 7 support claim).
