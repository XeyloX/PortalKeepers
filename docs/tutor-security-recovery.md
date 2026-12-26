# Security, privacy and recovery audit (v1.27.0)

`tutor-security-audit-1` is a read-only, metadata-only report exposed through
the read-only bridge action `security.audit` and the MCP tool
`tutor_security_audit` (compact default, optional `detail=full`). It never
writes files, changes trust or progress, opens sockets, or reads lesson/store
contents. It never exposes the trust key or an absolute project path.

## Report fields

- Autonomous safety flags: `readOnly=true`, `bounded=true`,
  `networkRequired=false`, `telemetryEnabled=false`, `secretsExposed=false`,
  `thirdPartyCodeBundled=false`, `licenseFilePresent`.
- Permission/connection state: trust configured, reads/actions toggles,
  automation active, busy, editor state, protocol version, task scope count,
  pending request count, active automation label (no trust keys/client IDs).
- Project binding: project name and a SHA-256 prefix of the normalized project
  path; no absolute path is serialized.
- Bound caps: request bytes 131072, response chars 24000, docs chars 12000,
  store inventory entries 24, dependency entries 32, recovery actions 12.
- Privacy and untrusted-content policies: secret redaction, untrusted
  temporary lesson validation, screenshot privacy (no automatic capture),
  physical-input observation policy (explicit approval, focused unpaused Play
  Mode only, bounded duration/samples, no background capture, no device
  creation, excludes Tutor virtual devices; synthetic devices and hardware
  identity are not verified), export bounds, deletion prohibition
  (never automatic deletion or repair), stale-request troubleshooting.
- Store inventory: logical store names, existence, byte size, backup/temp
  presence and recoverability metadata only — never store contents.
- Recovery actions: advisory codes, severity, meaning and next step with
  `automatic=false`; e.g. trust disabled, pending/stale requests, backup
  present, collaboration guard active, local toggles disabled.
- Dependencies/licensing inventory: package/bridge/MCP/Node and optional
  Unity packages (Input System, Cinemachine, uGUI, UI Toolkit, Test
  Framework), plus `licenseFilePresent=false` while no LICENSE file exists.
  Licensing choice remains an owner/public-release blocker.

## Defensive validation helpers

- Secret/credential-like text and absolute paths are redacted.
- Untrusted lesson JSON is bounded (65536 bytes), passed through portable
  lesson validation, and scanned for unsafe values, control characters,
  credential-like tokens, path escapes and prompt-injection phrases.
- Export names are restricted to safe portable identifiers.
- Path containment checks reject traversal outside an approved root.

## Limits and external blockers

This is a defensive local audit, not an independent third-party security
review. No automatic backup deletion, repair or recovery occurs. Public
release, licensing, external independent new-user testing, non-Windows/older
Unity compatibility and live collaboration/AI-client acceptance remain
external and are not claimed here.
\n## v1.31.0 corrective security changes (F09-F14)\n\nConfig rollback hashes applied content and refuses later changes; interrupted act markers are non-retryable uncertain outcomes; trust revoke reports deletion failure and invalidates in-session trust; collaboration blocks edit mutations; measurement metrics validate kind compatibility; developer profile selection derives only from authenticated trust identity.\n