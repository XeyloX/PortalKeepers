# Environment diagnostics and self-service setup

Tutor Study 1.12.0 adds the read-only `tutor-environment-1` report through the
local bridge action `environment.status` and the MCP tool
`tutor_environment`. It helps a learner or AI assistant diagnose installation,
dependency, Node/MCP and bridge readiness without editing project files or
displaying secrets.

## Report

The report contains package version, resolved path, package source, package
manifest/lock versions and consistency flags, optional dependency records,
Node runtime discovery and version support, resolved MCP server path, bridge
manifest freshness/state/version/protocol, trust configured and reads/actions
toggles, plus progress storage location. It never includes trust keys.

Eight actionable checks are reported with `id`, `ok`, `status`, `detail` and
`nextStep`:

- `package-resolved`
- `version-consistency`
- `package-source`
- `node-runtime` (Node 18+ supported; optional for the MCP adapter only)
- `mcp-server-script`
- `bridge-manifest`
- `trust-configuration`
- `progress-storage`

Optional dependency inventory covers Input System, Cinemachine, uGUI,
Test Framework, URP and Pipeline from `Packages/packages-lock.json` plus loaded
runtime type detection. Presence does not assert gameplay behavior.

## Self-service workflow

1. Call `environment.status` (bridge) or `tutor_environment` (MCP).
2. If `package-resolved` is action-needed, install the tarball from Package
   Manager and wait for compilation.
3. If `node-runtime` fails, install Node.js 18+ or set `TUTOR_NODE_PATH`, then
   restart the MCP client/Unity.
4. If `mcp-server-script` fails, reinstall the archive or use the resolved
   packaged `Tools/tutor-mcp.mjs` path shown by Guided Setup.
5. If `bridge-manifest` is missing/stale, open the Unity project and wait for
   the Editor update loop; check compilation errors before retrying.
6. If `trust-configuration` is false, use AI Connection > Enable Local Trust
   after confirming the assistant is controlled by the learner.
7. Re-run the environment report after changes; never hand-edit lock files or
   copy trust keys into prompts or logs.

This diagnostics feature is point-in-time and read-only. It does not repair
packages, mutate project settings, install Node, download dependencies or
publish anything.
