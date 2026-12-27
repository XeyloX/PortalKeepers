# Private installation, upgrade and AI connection guide

## Install in a Unity project

1. Keep the release archive outside or inside the project at a stable path, for
   example `F:\Temp\TutorStudy\com.tutorstudy.editor-1.39.0.tgz`. Always keep
   earlier archives instead of overwriting them. From the checkout,
   `node TutorTools/release-audit.mjs` verifies registered bytes, SHA-256,
   archive entries/versions and commit ancestry before use. For the private
   v1.39.0 archive the manifest-recorded size is `525544` bytes and SHA-256 is
   `897d084ed29f7142de4991d3cd3cc980b548b90f0ffc58bb778f9f868e2d2fa2`
   (`TutorTools/Releases/com.tutorstudy.editor-1.39.0.tgz`). The v1.38.0 archive
   (`519042` bytes, SHA-256 `eafc9d4c26bc3de7676cd6e0817a5881d6a38884a16c48b96643b585fd4d8f80`)
   and all earlier registered archives remain preserved. Private archives are
   not publicly published.
2. Add the package to `Packages/manifest.json` under `dependencies`:
   `"com.tutorstudy.editor": "file:<stable path to the .tgz>"` (use forward
   slashes in JSON, for example `file:F:/Temp/TutorStudy/com.tutorstudy.editor-1.39.0.tgz`).
   Alternatively, run `node TutorTools/install-maintenance.mjs migrate` without
   `--approved` to preview the change, then repeat with `--approved`.
3. In Unity open **Window > Package Manager**, refresh/resolve packages or use
   `UnityEditor.PackageManager.Client.Resolve()`. The package cache contains
   `com.tutorstudy.editor@<hash>` with the matching version in its
   `package.json`.
4. Open the Tutor Study window and review local Trust/authorization. Trust
   enablement is explicit; read-only diagnostics, routine actions and runtime
   actions remain separately controlled. Never share trust credentials.
5. Confirm the installed version and environment with `tutor_status` and the
   read-only compatibility diagnostics (`tutor_compatibility` over MCP, or
   `compatibility.report` over the Editor bridge). Compatibility output is
   advisory: Windows Editor with Unity `6000.3.28f1` is the declared verified
   baseline; other hosts and versions remain unverified unless separate evidence
   exists. Unity `7000.0.0b2` probe results are outside that declared range.

## Upgrade safely

Copy the new archive to a stable temp path, update the manifest package path
(`install-maintenance.mjs migrate --archive <new.tgz>` previews by default;
add `--approved` after reviewing the plan), resolve packages, and confirm
`tutorVersion` plus compatibility diagnostics. Learner progress, review history,
developer-scoped lesson profiles, deferred issues and local trust configuration
are stored outside the package in project `UserSettings/` and `Library/`
locations so upgrades preserve them. Back up those files before major upgrades.
Do not delete prior release archives if rollback is needed.

## Roll back safely

- **Package version rollback:** point the manifest dependency back to the
  previous archive's stable path (for example with
  `node TutorTools/install-maintenance.mjs migrate --project <project>
  --config-root <config-root> --archive <previous.tgz> --approved`), reopen or
  resolve Unity, and confirm `tutorVersion` returns to the previous version.
  Learner data and trust in `UserSettings/` are preserved; never delete newer or
  older archives to force a rollback.
- **Maintenance-change rollback:** list journals with
  `node TutorTools/install-maintenance.mjs history --backup-root <backup-root> --json`
  and preview `rollback --backup-root <backup-root> --journal <id>`. Repeat with
  `--approved` only after reviewing the plan. Rollback refuses with
  `ROLLBACK_CONFLICT` when a target changed after the Tutor operation, so merge
  manually rather than overwriting learner or client edits. `packages-lock.json`
  and `Library/PackageCache` are never edited by maintenance tooling; Unity
  resolves those after manifest changes.

## Connect an AI client with MCP

The optional MCP adapter is packaged under `Tools/` and requires Node.js:

```powershell
node Tools/tutor-mcp.mjs --print-config --client vscode --project C:\path\to\UnityProject
```

Supported templates: `claude-desktop`, `claude-code`, `cursor`, `vscode`,
`windsurf`, `opencode`. The server uses stdio MCP only; it does not publish a
network listener itself. The Unity Editor must have Local Bridge/Trust enabled.
State-changing MCP tools require explicit `approved=true`. The one bridge-level
exception is a local trusted client with a bounded task scope, which may run
`play.enter`, `play.exit`, `input.sequence`/`input.start` or `verify.run`
without per-request approval; `input.observe` and visual capture start always
require `approved=true`. Clients without MCP can consume the bridge/JSON handoff
and guide documents as a fallback.

## Safe repair, migration and uninstall automation

`TutorTools/install-maintenance.mjs` (also packaged as
`Tools/install-maintenance.mjs` inside the release archive since v1.33.0) is a
dedicated, local-only Node script (no network calls, no third-party npm modules)
for maintenance and repair. Use the checkout path below, or replace
`TutorTools` with
`<project>/Library/PackageCache/com.tutorstudy.editor@<hash>/Tools` when working
from an installed package:

```powershell
node TutorTools/install-maintenance.mjs inspect --project C:\path\to\UnityProject --config-root C:\Users\me --json
node TutorTools/install-maintenance.mjs migrate --project C:\path\to\UnityProject --config-root C:\Users\me --archive C:\Temp\new.tgz --mcp-script C:\path\to\Tools\tutor-mcp.mjs
node TutorTools/install-maintenance.mjs repair --project C:\path\to\UnityProject --config-root C:\Users\me --archive C:\Temp\new.tgz
node TutorTools/install-maintenance.mjs uninstall --project C:\path\to\UnityProject --config-root C:\Users\me
node TutorTools/install-maintenance.mjs history --backup-root C:\path\to\UnityProject\Library\TutorStudy\InstallBackups --json
node TutorTools/install-maintenance.mjs rollback --backup-root C:\path\to\UnityProject\Library\TutorStudy\InstallBackups --journal <id>
```

- Roots are explicit (`--project`/`--config-root`); the tool never guesses a home
  directory. Every mutating operation (`repair`, `migrate`, `uninstall`,
  `rollback`) is a dry-run plan unless `--approved` is supplied. `inspect` and
  `history` are read-only.
- Before applying changes, each changed/deleted file is copied into a journal
  under the backup root (default `Library/TutorStudy/InstallBackups`, or a
  config-root `.tutor-install-backups` directory, or `--backup-root`). Blockers
  make the operation all-or-nothing: nothing is written if any blocker exists.
- Rollback restores the journal only when the current file still matches the
  recorded after hash; if a learner or client changed the file later, rollback
  refuses and asks for manual merge instead of overwriting user changes. Managed
  MCP client configs use the existing `.tutor-rollback.json`/`.tutor-backup`
  contract, preserve unrelated client settings, and refuse automatic migration,
  repair or uninstall when the client config changed after Tutor apply or has no
  rollback marker.
- `repair` cleans interrupted apply temp artifacts, restores a missing managed
  client config from its backup, reverts an interrupted apply to pre-apply
  content, and can repoint a broken manifest archive reference when `--archive`
  is supplied.
- `migrate` updates the manifest archive reference (and removes legacy package
  keys), validates the new `.tgz`, and can update managed client launch
  script/project arguments. `uninstall` removes package dependency entries and
  restores or removes Tutor-managed client configs; `--keep-package` leaves the
  manifest untouched.
- `Packages/packages-lock.json` and `Library/PackageCache` are never edited:
  after a manifest change, reopen Unity or let Package Manager resolve. Learner
  progress, reviews, attempts, teaching profiles, `UserSettings/` and local
  trust files are preserved and only inventoried by metadata (trust contents are
  never read, printed, hashed or deleted). Release archives are never deleted.
  `claude-code` and command-configured clients remain manual.
- Offline focused tests: `node TutorTools/test-install-maintenance.mjs`
  (isolated temporary fixtures only; no Unity sandbox or host config touched).
- Uninstall-independence release gate: run
  `node TutorTools/test-uninstall-independence.mjs` for negative offline
  regression checks and `node TutorTools/verify-uninstall-independence.mjs
  --evidence <dir>` on a disposable fixture project using the actual archive.
  Missing Unity editor/StandaloneWindows64 support reports blocked (exit 2), not
  passed. See `docs/tutor-uninstall-independence.md`; required before v2.0.

## Troubleshooting

Use `bridge.diagnostics` or `tutor_status` to check heartbeat, version, read and
action permissions, task scopes and protocol compatibility. If a request is
stale, recover by the same request ID instead of sending a new mutating request.
Interrupted read claims can resume for 10 minutes; after that the Editor turns
an abandoned read claim into durable `INTERRUPTED_NOT_REPLAYED` evidence and
never replays it. See `docs/tutor-known-limitations.md` for documented bounds and environment
limitations.

## Verify a private release before distributing it

Run these from the checkout on the release commit; keep all Unity runs
sequential and point disposable work directories at empty folders under the
system temp directory:

```powershell
node TutorTools/release-audit.mjs
node TutorTools/requirements-audit.mjs
node TutorTools/check-analyzers.mjs
node TutorTools/verify-acceptance.mjs --skip-analyzer --skip-standalone --report <evidence-dir>\offline-acceptance.json
node TutorTools/verify-standalone.mjs --archive TutorTools/Releases/com.tutorstudy.editor-<version>.tgz --editor-version 6000.3.28f1 --work <empty-temp-dir> --evidence <evidence-dir>\standalone
node TutorTools/verify-uninstall-independence.mjs --archive TutorTools/Releases/com.tutorstudy.editor-<version>.tgz --work <empty-temp-dir> --evidence <evidence-dir>\uninstall
```

The offline acceptance covers MCP, lesson packs, onboarding, client setup,
deterministic package rebuild, fixtures, compatibility helpers and negative
uninstall-independence checks. Standalone verification installs the actual
registered archive into disposable NoInput/WithInput fixtures. The
uninstall-independence gate builds and runs a disposable Windows player before
and after an approved safe uninstall and reports `blocked` (exit code 2), never
pass, when required Editor/build support is missing. Full Unity EditMode
verification uses a disposable copy of the project with Unity `6000.3.28f1`
batch mode; it must not be pointed at a live sandbox project. These checks
establish local private-release evidence only, not owner acceptance, public
release approval or independent security certification.
