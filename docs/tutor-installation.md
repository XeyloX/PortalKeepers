# Private installation, upgrade and AI connection guide

## Install in a Unity project

1. Keep the release archive outside or inside the project at a stable path, for
   example `F:\Temp\TutorStudy\com.tutorstudy.editor-1.9.0.tgz`.
2. Add the package to `Packages/manifest.json` under `dependencies`:
   `"com.tutorstudy.editor": "file:<stable path to the .tgz>"` (use forward
   slashes in JSON).
3. In Unity open **Window > Package Manager**, refresh/resolve packages or use
   `UnityEditor.PackageManager.Client.Resolve()`. The package cache contains
   `com.tutorstudy.editor@<hash>` with the matching version in its
   `package.json`.
4. Open the Tutor Study window and review local Trust/authorization. Trust
   enablement is explicit; read-only diagnostics, routine actions and runtime
   actions remain separately controlled. Never share trust credentials.

## Upgrade safely

Copy the new archive to a stable temp path, update the manifest package path,
resolve packages, and confirm `tutorVersion` in diagnostics. Learner progress,
review history, developer-scoped lesson profiles, deferred issues and local
trust configuration are stored outside the package in project `UserSettings/`
and `Library/` locations so upgrades preserve them. Back up those files before
major upgrades. Do not delete prior release archives if rollback is needed.

## Connect an AI client with MCP

The optional MCP adapter is packaged under `Tools/` and requires Node.js:

```powershell
node Tools/tutor-mcp.mjs --print-config --client vscode --project C:\path\to\UnityProject
```

Supported templates: `claude-desktop`, `claude-code`, `cursor`, `vscode`,
`windsurf`, `opencode`. The server uses stdio MCP only; it does not publish a
network listener itself. The Unity Editor must have Local Bridge/Trust enabled.
State-changing MCP tools require explicit `approved=true`. Clients without MCP
can consume the bridge/JSON handoff and guide documents as a fallback.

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
