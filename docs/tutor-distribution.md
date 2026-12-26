# Tutor Study distribution and maintenance guide (v1.28.0)

Tutor Study is distributed as a **private local Unity Package Manager tarball**
(`com.tutorstudy.editor-<version>.tgz`). No public registry publication,
marketing site or paid service is used. The tarball is package-only: `package/`
contains package.json, README.md, Editor sources/metas and the optional Node MCP
tools (`Tools/tutor-mcp.mjs`, `Tools/bridge.mjs`, `Tools/install-maintenance.mjs`)
with metas. Private workspace
files (`.serena/`, `TutorTools/`, docs, temporary reports) are excluded.

## Quickstart (private)

1. Verify the archive and release manifest: `node TutorTools/release-audit.mjs`
   and `node TutorTools/test-distribution.mjs`.
2. In Unity 6000.3 choose Window > Package Manager, add package from tarball,
   select `TutorTools/Releases/com.tutorstudy.editor-<version>.tgz`.
3. Optional AI client connection: `node Tools/tutor-mcp.mjs --print-config
   --client <client> --project <UnityProject>` and restart the client.
4. Open Tutor Study from the primary menu; grant trust only when needed.
5. No account, network service, telemetry or companion app is required.

## Upgrade and migration

- Keep `UserSettings/` (trust, learner progress, review, deferred issues,
  mastery, profile isolation) outside the package; upgrades never overwrite it.
- Before upgrading, copy the archive and keep a backup of `Packages/manifest.json`
  and `Packages/packages-lock.json`. Resolve/reopen Unity after replacing the
  tarball. For automated uninstall, preserve `UserSettings/` unless the learner
  explicitly exports/deletes safe data.
- Dedicated maintenance tooling: `TutorTools/install-maintenance.mjs` in the
  checkout (also packaged as `Tools/install-maintenance.mjs` inside the release
  archive since v1.33.0) (`inspect`, `repair`, `migrate`, `uninstall`, `history`, `rollback`) uses
  explicit roots, dry-run plans unless `--approved`, journaled backups, and
  refuses to overwrite locally modified client configs. It never edits
  `packages-lock.json` or deletes archives/trust data. See
  `docs/tutor-installation.md` and run `node TutorTools/test-install-maintenance.mjs`;
  public readiness is not claimed by this local tooling.
- A failed resolve or Editor restart leaves the previous archive available. In
  the disposable sandbox, `unity close <project> --force` then `unity open` was
  used only as a recovery procedure; normal projects should use the Editor UI.
- Run `node TutorTools/requirements-audit.mjs` and `release-audit.mjs` after each
  release manifest update. Original 142 requirement counts remain 132 verified,
  7 awaiting external acceptance, 0 partial/not-started, 3 external-blocked.

## Changelog

See repository `CHANGELOG.md` for the private version history v1.5.4 through
v1.28.0. New features always keep full detail available progressively when MCP
defaults are compact.

## Troubleshooting

- No live Editor: check `node TutorTools/bridge.mjs status --json`; start/reopen
  the Unity project with Tutor Study installed, then use `tutor_connectivity`.
- Empty Node/MCP runtime: verify Node >=18 and the resolved `Tools/tutor-mcp.mjs`
  path via `tutor_environment`/`tutor_distribution`.
- Bridge protocol mismatch/auth: inspect diagnostics and task scopes, re-enable
  local trust through the Learner UI; never edit/copy trust keys or weaken checks.
- Package layout warnings: run `release-audit.mjs` and `test-distribution.mjs`;
  reinstall the verified archive rather than patching package cache files.

## AI guide and instructor guide

- AI guide: start with `tutor_status`, `tutor_onboarding`, `tutor_guide
  (quickstart, summary)`, then `tutor_inspect`/lesson info. Never bypass hidden
  hints, reveal trust keys or claim verification without evidence. Use
  approved=true only after explicit learner approval. See `docs/tutor-mcp.md`.
- Instructor guide: use `lesson.audit`/`lesson.diagnostic` for portable lesson
  validation and non-advancing diagnostics; `tutor_adapters`/`tutor_inspect`
  for bounded Unity diagnostics; keep assessment evidence-based.

## Bug report template

```
Tutor Study version: <packageVersion>
Unity version / OS: <versions>
Setup: private tarball / source checkout / MCP client
Summary: <one sentence>
Steps to reproduce: 1) ... 2) ... 3) ...
Expected / actual: <observed>
Diagnostics (redacted): tutor_status, tutor_environment, tutor_security_audit,
bridge.diagnostics; no trust keys, secrets or absolute private paths.
```

## Diagnostics and offline behavior

Run `tutor_status` (compact/full), `tutor_environment`, `tutor_compatibility`,
`tutor_security_audit` and `tutor_distribution`; the Node MCP adapter makes no
external network calls. Reports never print trust keys or telemetry. The core
package has zero external network dependency; Node is only needed for optional
MCP adapter usage.

## Offline / uninstall

- Disable local trust and task scopes before removing the package.
- Uninstall through Package Manager; `UserSettings/` remains for reinstall or
  explicit safe export. No cloud account/data deletion occurs.
- No automatic update notification or registry polling is performed; releases
  are manual local archives.
- `node TutorTools/install-maintenance.mjs uninstall ...` previews and (with
  `--approved`) removes Tutor manifest dependencies and restores/removes managed
  client configs, with rollback journal; `--keep-package` leaves the package in
  the manifest. `UserSettings/`, trust files and all release archives are kept.
  Lockfile/cache refreshes remain a Unity resolve step (manual `claude-code`
  configs and any client config changed after Tutor apply stay manual).
- Uninstall independence release gate (development-only, disposable projects
  only): `node TutorTools/verify-uninstall-independence.mjs --evidence <dir>`
  installs the actual archive, runs Tutor inspection/verification, builds and
  smoke-tests a local Windows player, applies approved safe uninstall to that
  fixture only, cleans fixture-owned transient caches, reimports/recompiles/
  rebuilds, and verifies equivalent behavior, preserved game asset hashes,
  zero missing scripts/broken references, matching build dependencies, and no
  Tutor build residue or synthetic canary leak. Missing editor or
  StandaloneWindows64 support reports `blocked` (exit 2). Run the offline
  negative regression suite with `node TutorTools/test-uninstall-independence.mjs`.
  See `docs/tutor-uninstall-independence.md`; a passing retained evidence file
  is required before v2.0.

## Dependency and license inventory

- Unity package identifier `com.tutorstudy.editor`; dependencies are Unity
  built-in modules only (physics, AI, screencapture, imageconversion) resolved
  by Unity. Optional packages (Input System, Cinemachine, uGUI, UI Toolkit,
  Test Framework, render pipelines) are detected reflectively and degrade safely
  when absent.
- Optional MCP adapter uses Node.js built-ins only; no third-party npm modules,
  no dependency on Chat on Steroids, OpenCode or another Unity MCP package.
- **No LICENSE file exists in this private repository baseline.** Licensing
  terms must be chosen and reviewed by the owner before any public release;
  this guide grants no license.

## Release readiness report

Private local distribution is ready for incremental development/testing when
release-audit, deterministic reproducible rebuild, package-only layout,
dependency inventory, smoke tests and sandbox upgrade preservation pass. Before
v2.0, a passing `node TutorTools/verify-uninstall-independence.mjs` gate with
retained structured evidence for the candidate archive is required; a blocked
result from missing Unity editor/StandaloneWindows64 support is an unresolved
external limitation, not acceptance. Public readiness is **not** claimed: owner
licensing, independent security review, independent new-user acceptance
(D09/UX10), non-Windows/older Unity validation (D03/D04), live
AI-client/fresh-conversation acceptance (A09/A10) and two-developer Scene
Fusion acceptance (S01/S09) remain external.
\n## v1.31.0 readiness correction (F20)\n\nDistribution reports internalReady separately from external blockers: internal failures classify internal-blockers, external license/acceptance blockers classify private-ready-external-blockers.\n