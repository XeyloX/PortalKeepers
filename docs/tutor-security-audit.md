# Tutor Study security, licensing and isolation audit (v1.11.0)

This is an internal pre-release audit for the private tarball, not an
independent security certification and not public-release approval.

## Automated checks and evidence

- `node TutorTools/release-audit.mjs` verifies 13 private archives (v1.5.4
  through v1.11.0): exact sizes/SHA-256, release commits reachable from HEAD,
  safe relative archive paths, entry and uncompressed-size bounds, expected
  packaged files, package name/version, README presence, absence of private-key
  blocks, AWS/GitHub token shapes and hard-coded trust-key shapes.
- Package build guards reject project-specific identifiers (PortalKeepers,
  DevQuest, personal/author identifiers), external URLs, `UnityWebRequest`,
  `HttpClient`, `System.Net`, `Application.OpenURL`, absolute drive paths
  (while allowing the `tutor://` MCP URI scheme), clipboard access, and
  credential patterns.
- `TutorTools/package.mjs` builds a deterministic canonical USTAR tarball with
  gzip level 9; `release-manifest.json` records checksums and commits.
- No public registry publication occurred (`publicRegistryPublished: false`);
  public-registry installation remains unauthorized/unverified (D01).
- MCP benchmark reports 0 external network calls: stdio MCP plus the local
  file bridge only.
- `verify-acceptance.mjs` and standalone verification confirm trust/collab
  safeguards in clean disposable projects and the sandbox.
- Upgrade preservation: before/after SHA-256 hashes of EditorUserSettings,
  Search.index, Search.settings, deferred issue store backup and
  `UserSettings/TutorStudy/trust.json` matched across the v1.11.0 upgrade.
- Trust keys are generated/stored locally in `UserSettings/TutorStudy` and are
  never printed in onboarding, diagnostics, MCP responses or documentation;
  removal/revocation tests cover trust and task scopes.

## Authorization, data integrity and collaboration

- Read-only requests are default; mutating/gated actions require local trust,
  task capability scopes, approval flags and expiry.
- Collaboration guard blocks autonomous Play/input/verify actions when Scene
  Fusion is connected; read-only diagnostics remain available.
- Deferred issues, progress and profiles use atomic `ProgressStore` writes with
  validation/recovery; developer profiles are hash-isolated.
- No raw project-mutation tools are exposed through MCP; state-changing MCP
  tools require explicit learner `approved=true`. A local trusted client with a
  bounded task scope may authorize specific runtime actions (`play.enter`,
  `play.exit`, `verify.run`, `input.sequence`/`input.start`) without
  per-request `approved=true`; `input.observe` and visual capture start always
  require `approved=true`.
- `.serena/` remains untracked and excluded from package archives.
- Gates of Numerealms / original PortalKeepers projects were not modified.

## Licensing and public-release blockers

- The repository currently has **no LICENSE file**. Public-release licensing
  terms must be chosen and reviewed by the owner before any public
  distribution; this private development audit does not grant a license.
- Independent security review, independent new-user acceptance (D09/UX10),
  live two-developer Scene Fusion acceptance (S01/S09), independent live
  AI-client/fresh-conversation acceptance (A09/A10), and non-Windows/older
  Unity testing (D03/D04) remain external.
- Therefore v1.11.0 is a private stabilization candidate only. A private v2.0
  RC/public release is not declared because external blockers and licensing
  remain unresolved.


## v1.27.0 metadata-only security, privacy and recovery report

v1.27.0 adds read-only tutor-security-audit-1 through security.audit / MCP tutor_security_audit. It reports only safety flags, project-binding hash/name, store existence/size/backup metadata (no contents), advisory automatic=false recovery actions, dependency/license inventory, and privacy/validation policies. It never exposes trust keys, absolute paths or telemetry/network actions; no automatic deletion or repair. Defensive helpers cover credential/path redaction and bounded untrusted lesson JSON validation. Latest EditMode suite: 143/143. Independent security review, licensing and external acceptance remain outstanding.

Scope clarification (v1.39.0): the security-audit report and its MCP projection are metadata-only and omit absolute paths, trust keys and store contents. Operator troubleshooting outputs such as `tutor_connectivity`, `tutor_environment`, `tutor_client_setup`, onboarding connectivity summaries and `tutor_client_setup` target/backup paths intentionally include local machine paths (for example config root and resolved MCP script path) to help diagnose setup; treat those outputs as local operator diagnostics and do not forward them to untrusted or remote consumers. Bounded store reads, reparse/symlink containment checks and atomic replace fallbacks were hardened in v1.39.0; see CHANGELOG.
