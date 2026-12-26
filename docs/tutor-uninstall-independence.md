# Uninstall independence release gate

`TutorTools/verify-uninstall-independence.mjs` is the reproducible private
development release gate that proves a disposable project using the actual
private release archive can be safely uninstalled without losing gameplay
behavior, serialized references, scripts, or game assets.

## Scope

The gate creates a fresh disposable Unity project under an isolated temporary
run directory, installs the manifest dependency from the actual archive, and
uses only one headless Unity Editor process at a time. It never touches real
learner data, host client configuration, `UnityTutorSandbox`, PortalKeepers,
`Gates`, system Unity installs, public registries, licenses, or package
versions.

The fixture is ordinary gameplay code with no Tutor compile-time references:
`PlayerMotor`, `Pickup`, `ScoreKeeper`, `FixtureLevel`, and
`FixtureSmokeRunner`. The Editor setup creates `Assets/Scenes/Gameplay.unity`
and `Assets/Prefabs/CrystalPickup.prefab` with serialized references, a prefab
instance, and deterministic smoke assertions. A separate fixture-owned probe
under `Assets/TutorGateProbe` compiles against the installed Tutor package and
exercises bounded project/editor/assets/settings inspection and `RuntimeChecks`
on the scene before it is removed as fixture-owned transient data.

## Gate sequence

1. Validate the archive metadata, version, byte size, SHA-256, and release
   manifest record against `TutorTools/package.mjs`.
2. Verify the installed editor version from `ProjectSettings/ProjectVersion.txt`
   and `Data/PlaybackEngines/windowsstandalonesupport`. Missing editor/build
   support reports `status: blocked` with exit code 2; it never reports pass.
3. Create the disposable project, fixture assets, planted synthetic canary token
   (not a credential), manifest dependency, and project version.
4. Run fixture setup, then run the installed Tutor inspection/verification probe.
5. Build a real local `StandaloneWindows64` player and run the deterministic
   in-player smoke (`tutor-uninstall-smoke-1`); require all assertions to pass.
6. Snapshot game asset SHA-256 hashes and scan the installed build for Tutor
   markers and the synthetic canary.
7. Run maintenance `uninstall` dry-run, confirm the manifest is unchanged, then
   apply the same plan with `--approved` using only the disposable project,
   isolated `--config-root`, and isolated `--backup-root`.
8. Remove only fixture-owned transient Tutor/probe/package-cache/lockfile and
   compiled cache state from that disposable project; game scripts, scene,
   prefab, manifests' remaining dependencies, and other user files are preserved.
9. Reopen Unity headless to resolve/compile from the post-uninstall manifest,
   verify zero missing scripts and zero broken references, and rebuild the same
   player to a separate output directory.
10. Run the same smoke on the removed-package build, compare deterministic
    results, game asset hashes, manifest dependency diff, managed assembly
    sets, build scans, and synthetic canary absence. Structured evidence is
    written as `uninstall-independence-evidence.json` plus `summary.txt` with
    schema `tutor-uninstall-independence-evidence-1`.

## Running

```powershell
node TutorTools/test-uninstall-independence.mjs
node TutorTools/verify-uninstall-independence.mjs --evidence <evidence-dir>
node TutorTools/verify-acceptance.mjs --run-uninstall-independence --evidence <evidence-dir>
```

Optional flags: `--unity <path>`, `--archive <path>`, `--work <dir>`,
`--keep`, and `--help`. The live gate is development-only and is deliberately
not auto-run by ordinary offline acceptance; before v2.0, release readiness
requires a passing uninstall-independence run with retained evidence. A
blocked result (exit code 2) is an explicit limitation, not acceptance.

## Evidence and honest limitations

- Covered: one local Windows x64 Unity 6000.3.28f1 Mono StandaloneWindows64
  fixture, real package archive inspection/verification, player smoke before
  and after uninstall, asset/reference/manifest/dependency equivalence, build
  content scan for the known Tutor markers and synthetic canary.
- Not covered: public release or distribution publication, licensing changes,
  cross-platform or IL2CPP builds, GPU/graphics/UI/network behavior, unrelated
  Tutor features, host maintenance rollback, or real learner/client data.
- `install-maintenance.mjs uninstall` intentionally leaves `packages-lock.json`
  and `Library/PackageCache` untouched. The gate removes those generated
  fixture caches plus compiled script/build caches as fixture cleanup to prove
  clean reimport; it does not claim the maintenance tool performs that cleanup.
- Build content scanning is marker/canary based and does not prove absence of
  every conceivable obfuscated payload.
- The gate must not be used as authorization to publish publicly; independent
  security/licensing/acceptance preconditions still apply.
