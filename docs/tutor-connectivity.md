# Tutor Study universal AI connectivity and client setup (v1.13.0)

Tutor Study's optional MCP server (`Tools/tutor-mcp.mjs`, source
`TutorTools/tutor-mcp.mjs`) now supports discovery and guided configuration for
nine AI client targets without depending on Chat on Steroids, OpenCode or
another Unity MCP package. Transport remains local stdio with no network
listener; Node.js is required only for this adapter.

## Connectivity discovery

- `tutor_connectivity` (read-only MCP tool) reports server version/transport,
  `networkListener:false`, Node path, project scope, discovered Tutor Editors
  and their health/heartbeat, multi-editor conflict when no project was selected,
  selected editor, discovered AI client config candidates, config root,
  config-write capability and recovery guidance.
- If exactly one Editor is live it is selected automatically. If several are
  live without `--project`, `conflict:true` is reported and no mutation is
  attempted. If a project was supplied and no Editor matches it, recovery
  explains that no live Editor matches the requested project.

## Guided client setup

- Supported clients: `claude-desktop`, `claude-code`, `cursor`, `vscode`,
  `windsurf`, `opencode`, `codex`, `gemini-cli` and `generic-stdio`.
- `--print-config --client <name> --project <path>` and
  `tutor_guide(topic=client-config, client=<name>)` generate snippets. JSON and
  TOML (managed Codex block) are supported; `claude-code` uses a CLI command.
- `tutor_client_setup` operations:
  - `discover` and `plan` list candidate targets and show the exact snippet and
    path without writing.
  - `validate` checks an existing JSON/TOML target for a valid `tutor-study`
    entry and `tutor-mcp.mjs` launch path (or managed TOML markers).
  - `apply` and `rollback` are refused unless the MCP server was started with
    `--allow-config-write` and the request carries explicit `approved=true`.
  - JSON targets preserve unrelated keys. Existing files are backed up beside
    the target as `<target>.tutor-backup` with a rollback marker; a rollback
    restores the exact original or deletes a newly created file. Codex TOML
    uses idempotent `# >>> tutor-study managed MCP >>>` markers.
  - Rollback markers written by this version carry `markerVersion: 2` and a
    64-hex `appliedSha256`. Rollback validates marker JSON, version, target,
    backup path and the applied-content hash before changing anything. Legacy
    markers without `appliedSha256`, malformed/corrupt markers, unsupported
    versions and later config changes/deletions are refused without modifying
    the config, backup or marker; inspect and restore manually in that case.
  - Targets must stay inside `--config-root` (or the platform default user
    config root); traversal, symlinks, command-configured clients, invalid
    existing JSON/TOML and unsupported clients are rejected safely.
- `tutor_connectivity`/`tutor_client_setup` never print trust keys. Local Trust
  in Tutor Study remains a separate per-project authorization.

## Usability corrective flow (v1.37.1)

- AI Connection and Guided Setup share one accessible human flow: choose one of
  the nine supported clients, read client-specific instructions, request the
  actual `--print-config` preview/command from the bundled server, authorize or
  revoke local trust, check honest connection health, then open Tutor Study or
  the optional library.
- The health check reports bridge readiness (live heartbeat, stale or not
  running) separately from actual AI activity (last authorized request). It
  states that Unity cannot detect whether an external AI client is open, and
  never claims connectivity from a file's existence.
- Unsupported clients receive truthful alternatives (`generic-stdio` or the
  local file bridge fallback). Raw snapshots, paths and commands stay behind
  Technical details and credentials are never printed. Applying or rolling back
  client configuration remains behind the existing `tutor_client_setup`
  explicit approval, backup and rollback contract.

## Supported-client onboarding discoverability (v1.38 development)

- Initialize instructions name all nine supported clients and the read-only
  `tutor_client_setup` discover/plan/validate path; apply/rollback require both
  `approved=true` and server `--allow-config-write`.
- Compact `tutor_onboarding` includes a bounded `clientSetup` summary with the
  supported client ids, read-only operations, write requirements,
  command-configured client (`claude-code`) and portable template
  (`generic-stdio`), without increasing the four-step/few-tool onboarding shape.
- Compact `tutor_status` includes a `clientSetup` summary and curated bridge
  capability names (`capabilityCount`/`capabilitiesTruncated` signal that
  `detail=full` has the complete list). `tutor_client_setup` discover/plan
  metadata is explicit about supported clients and read-only versus write
  operations; no trust key is returned.

## Verification boundary

`node TutorTools/test-mcp.mjs` (offline 21 checks),
`node TutorTools/test-client-setup.mjs` (10 isolated checks),
`node TutorTools/test-fresh-onboarding.mjs` (9 offline checks, including
supported-client onboarding) and
`node TutorTools/test-mcp-attempt-protections.mjs` (4 isolated fake-bridge
checks) verify discovery, all nine mappings, validation, backup, idempotence,
rollback, legacy-marker refusal, attempt input/approval checks, note omission,
legacy-output redaction and optional learner pinning without a live Editor.
Live Editor/client connection uses `test-mcp.mjs --project <path>` and
`test-fresh-onboarding.mjs --project <path>`. No real external AI client
configuration is modified by tests or installation steps; independent
desktop/client acceptance remains external.
