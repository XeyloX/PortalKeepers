# Portable compatibility matrix and harness (v1.37.1 development checkpoint)

This document records the source-evidenced compatibility work on the isolated
compatibility branch. It does not expand the verified support boundary:
Windows Editor with Unity `6000.3.28f1` remains the only locally verified
host. All other rows are explicitly unverified or outside the declared range.

## Files

- `TutorTools/compatibility-matrix.json` (`tutor-compatibility-capability-matrix-1`)
  lists the declared package boundary, package dependencies, optional
  dependency inventory with manifest versions, observed capability statuses,
  host/version targets and offline safety notes. `TutorTools/test-compatibility.mjs`
  checks it against `package.mjs`, `TutorCompatibility.VerifiedUnity`,
  `ProjectVersion.txt` and the optional packages in `Packages/manifest.json`.
- `TutorTools/compatibility-harness.mjs` is the shared, dependency-free Node
  18+ helper. It resolves an explicitly installed editor or Hub editor by
  version without installing or modifying anything, parses `ProjectVersion.txt`,
  reads package archives with a bounded USTAR parser, validates the matrix,
  extracts compilation diagnostics from logs, and probes Node executables.
- `TutorTools/verify-standalone.mjs` now accepts `--editor-version`,
  `--fresh-package`, `--prepare-only` and `--help` in addition to its prior
  options. It validates archive version metadata, checks Node 18+, writes
  `harness-runtime.json` plus compilation-error logs, and refuses unsafe
  work directories (the repository itself or any directory containing `.git`,
  `Assets`, `Packages` or `ProjectSettings`). A failed run retains disposable
  projects and evidence; a successful run removes only directories it created.

## Capability and version policy

The matrix is a record of evidence, not an automatic upgrade. The package
manifest still declares Unity `6000.3`; `6000.3.28f1` is `verified-local`;
other `6000.3.x` builds are `compatible-unverified`; `7000.0.0b2` and
pre-6000 versions are `outside-declared-range`; macOS and Linux are
`unverified`. Render pipelines remain observed only. Optional Input System,
Cinemachine, uGUI, Test Framework, URP, Pipeline, Timeline, AI Navigation and
UI Toolkit modules are optional and must never become mandatory dependencies.

## Safe offline checks

```sh
node TutorTools/test-compatibility.mjs
node TutorTools/test-distribution.mjs
node TutorTools/release-audit.mjs
node TutorTools/verify-standalone.mjs --fresh-package --editor-version 7000.0.0b2 --unity "<installed Unity executable>" --prepare-only --work "<new Unicode/space temp directory>"
```

`--prepare-only` builds the current branch package into the repository's
private `Library/UnityTutor` output, creates and validates both the no-input
and with-input disposable fixtures, records the selected installed editor and
Node runtime, and exits without launching Unity. It never overwrites
`TutorTools/Releases/` archives.

## Sequential real-Editor commands (run only by the primary worker)

Run one Editor at a time, only when no other Unity process owns the machine.
Use the isolated worktree and explicit installed executables; these commands
launch no installer and never open the real projects.

```powershell
Set-Location 'F:\UnityProjects\TutorParallel-v1371-compat'
node .\TutorTools\verify-standalone.mjs --fresh-package --editor-version 6000.3.28f1 --unity 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe' --work "$env:TEMP\TutorCompat-v1371-6000.3.28f1" --evidence 'F:\UnityProjects\TutorCoordination-v132\v1371-compat-evidence\6000.3.28f1'
node .\TutorTools\verify-standalone.mjs --fresh-package --editor-version 7000.0.0b2 --unity 'C:\Program Files\Unity\Hub\Editor\7000.0.0b2\Editor\Unity.exe' --work "$env:TEMP\TutorCompat-v1371-7000.0.0b2" --evidence 'F:\UnityProjects\TutorCoordination-v132\v1371-compat-evidence\7000.0.0b2'
```

The `6000.3.28f1` run is the baseline release-archive-equivalent standalone
fixture. The `7000.0.0b2` run is an isolated beta probe; compatibility
diagnostics are expected to report `outside-declared-range` unless and until
new evidence supports a different boundary. Both commands build the fresh
private package from the current branch, so the registered `1.37.1` tarball
remains untouched. Any real-Editor failure keeps its fixture and writes the
compiler lines to `<log>-compiler-errors.txt`; do not treat offline checks as
a substitute for those results.

### Primary integration evidence (2026-12-27)

- Combined branch `tutor/v1.5.0` at `d8596a7` (lesson guidance/auto-flow milestone
  `c020cec` plus compatibility harness `d8596a7`), private fresh package SHA-256
  `99f361424d635b49f6ce12ff9da33bd1a2b2c59c053ff28fe3c9780bd4b96351`
  (`512370` bytes, `147` entries); registered `1.37.1` archive unchanged at
  SHA-256 `18763534506a32cae702ba55be2a104b47347c4117347f1f58d6d741dc651bbf`.
- `6000.3.28f1` standalone disposable run passed: no-input PlayMode `2/2`,
  with-input PlayMode `17/17`, lifecycle `PlayExit`/`Reload` and autonomy `OK`
  (evidence under `TutorCoordination-v132/overnight-primary-evidence/6000.3.28f1`).
- `7000.0.0b2` isolated disposable probe failed at package compilation with 27
  unique `CS0619` obsolete-as-error diagnostics in the raw log (the initial
  compiler-error extractor cap printed only the first 20):
  `Object.GetInstanceID`,
  `SerializedProperty.objectReferenceInstanceIDValue`,
  `Selection.activeInstanceID`, implicit `SceneHandle` conversions and implicit
  `int`/`SceneHandle` conversions. It did not reach PlayMode. Evidence is
  retained under `TutorCoordination-v132/overnight-primary-evidence/7000.0.0b2`
  (the raw log is authoritative for the 27 lines); the disposable work
  directory was removed. This was a compile blocker on the beta, not a claim
  about future Unity 7 releases.

### Corrective identity compatibility pass (offline evidence only)

- Added packaged `Assets/Editor/TutorStudy/TutorIdentity.cs` (+`.meta`, added to
  the fixed `TutorTools/package.mjs` file list). On `UNITY_7000_0_OR_NEWER` it
  reads 64-bit `EntityId`/`SceneHandle` raw values and
  `SerializedProperty.objectReferenceEntityIdValue`; on 6000.3 it preserves the
  exact legacy `GetInstanceID`, `Selection.activeInstanceID`,
  `SceneHandle` int, and `objectReferenceInstanceIDValue` semantics. Package
  APIs that key, compare or fingerprint objects, selection, scene handles and
  serialized references call this adapter.
- Added EditMode fixture
  `Assets/Editor/Tests/TutorV1371IdentityCompatibilityRegression.cs` covering
  null-safe/stable object IDs, selection identity, valid/invalid scene IDs and
  unassigned/assigned/missing serialized references. It compiles against both
  installed metadata sets with the repository's Roslyn SDK, but has not yet
  run in a Unity Editor; only the primary worker may launch Unity.
- `TutorTools/compatibility-harness.mjs` now defaults
  `extractCompilationErrors` to a 200-line cap (per-line 320-character bound and
  deduplication unchanged). `test-compatibility.mjs` checks that 27 unique
  errors are retained and that an explicit smaller limit is still honored.
- Offline Roslyn compilation of the packaged top-level source and the new test
  fixture against installed `6000.3.28f1` and `7000.0.0b2` managed assemblies
  succeeded with 0 errors (the 7000 compile supplied
  `UNITY_7000_0_OR_NEWER`). This is source/build-side evidence, not an Editor
  package compile or PlayMode run. Non-blocking `CS0618` warnings remain in
  unchanged optional/diagnostic probes and are not claimed resolved.
- `node TutorTools/test-compatibility.mjs` (5/5), `test-distribution.mjs`
  (5/5, 149 archive entries), `release-audit.mjs` (40 archives, registered
  `1.37.1` SHA-256 `18763534506a...` preserved), `requirements-audit.mjs`
  (142/142) and `verify-acceptance.mjs --skip-analyzer --skip-standalone`
  (11 steps, 0 failures) passed offline after the change.
- Primary result after cherry-picking the identity adapter: the two sequential
  fresh-package standalone runs passed on the combined tree with private
  package SHA-256 `c66c5a51fb0f35b1cc815758c4e461d03caec90c27b76a99776bcb6bb4c32a2d`
  (`149` entries, `518278` bytes; registered `1.37.1` archive still
  `18763534506a...`). On `6000.3.28f1`: no-input `2/2`, with-input `17/17`,
  lifecycle `PlayExit`/`Reload` OK and autonomy OK. On `7000.0.0b2`:
  no-input `2/2`, with-input `17/17`, lifecycle `PlayExit`/`Reload` OK and
  autonomy OK. Evidence is under
  `TutorCoordination-v132/v1371-practical-evidence/{6000.3.28f1,7000.0.0b2}`.
  The 7000 beta still reports `outside-declared-range` and non-blocking
  `CS0618` warnings remain; this is a disposable local probe, not a broad
  Unity 7 support or public acceptance claim.
