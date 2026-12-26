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
## v1.37.0 lesson pack ownership, preview redaction and explicit apply

- `lesson.package.templates`/`preview`/`draft` are bounded read-only actions;
  `packageJson` is untrusted data and package preview redacts hidden hints, step
  text, raw package JSON and absolute paths. Drafts are in-memory only.
  `lesson.package.apply` is gated and requires `approved=true` plus trusted
  per-client task scope `lessons` (untrusted local callers need actions enabled
  and approval); it is blocked while Scene Fusion is connected, writes only
  TutorialPacks lesson/manifest/backup files, rolls back staged/commit failures
  and never changes progress, Assets, selection or runtime lesson state.
- The security audit adds metadata-only `lesson-packs` and
  `lesson-pack-backups` store entries plus `security.lessonPackages` flags.
  Bridge/MCP transport caps package JSON at 24,000 characters (UI/service up to
  240,000); credential-like/unsafe content is rejected/redacted and no network
  or code execution is introduced. After successful apply, reload is a separate
  explicit action and lesson selection remains separate.
- v1.37.1 corrective hardening requires the approved preview's
  `stateFingerprint` (covering raw package payload, effective replacement flag
  and managed state) plus the same `replaceExisting` flag through UI, bridge and
  MCP; missing/invalid/stale/changed-payload applies reject before staging,
  backups or writes, stale UI previews are discarded and require fresh explicit
  confirmation with no auto-retry/flag flip. Managed paths reject traversal,
  reparse/device and unbounded reads; rollback touches only bytes written by
  that apply, preserves backups on failure and leaves intervening learner edits
  untouched; package operations never mutate progress or selection.

## v1.36.0 approved visual capture, accessibility and response bounds

- Privacy policy updated: no automatic, background, desktop, OS-window or clipboard capture exists. Optional explicitly approved, focused, unpaused Play Mode Game view PNG capture requires `approved=true`, a trusted `visual` task scope (or untrusted enabled actions plus approval), and is blocked while Scene Fusion is connected. Frames are bounded and stored locally under `Library/TutorStudy/VisualCaptures`, never uploaded, never mutate progress/scenes/assets, and base64 frame data is excluded from MCP text summaries/errors/logs. Frame MCP output uses a verified bounded image content block plus compact metadata; replay/compare are local read-only pixel analysis, not input replay.
- Security audit adds a metadata-only `visual-captures` store entry, policy `security.visualCapture` flags and `security.caps.responseFileChars` (4,000,000). LocalBridge `WriteResponseFile` replaces oversized responses (`RESPONSE_TOO_LARGE`, retryable false) and always deletes temporary reply files; `CleanupAbandoned` reads abandoned claim/act markers with a bounded 131,072-character cap; bridge/MCP response reads reject symlinked, non-regular, oversized or invalid files without reading payloads or logging base64.
- Accessibility preferences (text scale 100/125/150/175%, contrast palettes, RTL/bidi layout, keyboard focus and non-mutating cancel) are local UI preferences; they do not alter progress, trust, authorization or capture policy.

## v1.35.0 per-client trust and authorization hardening

- Trust storage is schema `tutor-trust-2` with up to 32 independent client records (clientId, unique 64-hex key, createdUtc) and fixed-time authentication of both client and key. Enabling/rotating a client rotates only that client's key and clears only its scopes. Per-client revocation removes only its record and stops only its matching active operation; all-client revocation clears all scopes. Incomplete revocation remains denied in-session and reports a non-secret error.
- Legacy single-client stores are recognized as migration-required and are never accepted, overwritten or rewritten by EnableTrust. Explicit migration via `TutorAutomation.MigrateLegacyTrust()` or Tools > Unity Tutor > Advanced Tools > Assistant Trust > Migrate legacy single-client trust atomically preserves the valid enabled legacy credential; corrupt, disabled, malformed or locked sources are refused untouched. The existing Trust/UI buttons still manage the default local-assistant/all-revoke flows; dedicated per-client UI management is a documented limitation.
- Invalid credentials fail closed with AUTH_FAILED and never fall back to local read/actions session toggles. Untrusted request clientId values are never matched against active operation owners, so incorrect credentials cannot cancel another client's active input/automation. Authorization failures never overwrite an existing trusted response; a conflict marker prevents cached trusted content from being returned, and bridge recover of a trusted response requires a valid active local trust selection matching the response client binding hash when present (anonymous/legacy/invalid/multi-client ambiguous/mismatched selections fail closed). These are client-separation controls, not an OS-level boundary against another process running as the same desktop user.
- Bridge/MCP diagnostics remain secret-free: trust keys never appear in status/manifest/errors/recovery output or package archives. Multi-client clients use `--trust-client <id>`; legacy refusal returns TRUST_MIGRATION_REQUIRED and invalid stores return TRUST_STORE_INVALID.
