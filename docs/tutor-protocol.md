# Tutor Study bridge and MCP protocol

## Layers

Tutor Study has two separately versioned protocols:

1. **Editor file bridge (`tutor-study-bridge-2`)** - Unity Editor reads and
   writes request/response JSON files under `Library/TutorStudy`. Requests carry
   an `id`, `action` and `protocolVersion`; responses carry the matching `id`,
   `status`, `detail`, `tutorVersion`, `projectPath`, capabilities, state flags,
   `heartbeatUnix`, optional inspection/evidence/check/measurement payloads and
   focused error information (`errorCode`, `retryable`). Incompatible protocols
   return `PROTOCOL_INCOMPATIBLE`.
2. **Tutor MCP (`2025-06-18`, `2025-03-26`, `2024-11-05`)** - optional Node.js
   stdio JSON-RPC 2.0 server (`Tools/tutor-mcp.mjs`). It negotiates a supported
   MCP protocol version and advertises tools, resources, prompts and logging.
   Unknown requested versions fall back to the latest supported version.

## Authorization

The bridge and MCP server never bypass Editor authorization. Actions are grouped
as read-only, routine, runtime and approval-gated. Local Trust enablement is
explicit and stored outside the package so upgrades preserve it. Trust now uses
the per-client `tutor-trust-2` schema: each clientId has its own key and scopes,
authentication matches both client and key in fixed time, and legacy
single-client files must be migrated explicitly (they are never accepted or
rewritten implicitly). Multiple clients require `--trust-client <id>` or
matching request credentials. Supplied invalid credentials fail closed
(`AUTH_FAILED`) instead of using session allowances; untrusted callers cannot
cancel another client's dependent operation; trusted response recovery requires
an active local trust selection matching the response client binding hash, which
must always be present on trusted replies (missing binding fails closed with
`TRUST_CLIENT_UNBOUND`, mismatches fail with `TRUST_CLIENT_MISMATCH`).
State-changing MCP tools require `approved=true`; trust keys are never printed
in tool output, logs, diagnostics or configuration templates.

Bounded task scopes authorize runtime work such as `play.enter`, `play.exit`,
`input.sequence`, `input.start` and `verify.run`: a local trusted client holding
the matching task capability may perform these bridge actions without a separate
per-request `approved=true`. `input.observe` and visual capture start always
require explicit `approved=true` in addition to their scopes. Collaboration mode
blocks unsafe Play/input/verification requests with `COLLABORATION_BLOCKED`
while preserving safe read-only and learner-controlled operations.

## Transport and bounds

Request IDs are idempotent: retry the same request ID after recovery, and never
send a mutating request under a fresh ID. Responses and reports are bounded
(items, evidence, console, hierarchy, values, measurements, logs and archive
sizes). MCP tool results cap at 24,000 characters and guide documents at 12,000.
Inspection and diagnostics are read-only; they do not enable actions or mutate
scene state. The underlying Node bridge/MCP scripts require Node.js only for AI
client interoperability; the Unity package itself does not install Node or open
network connections.
