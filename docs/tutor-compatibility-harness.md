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
