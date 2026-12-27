# Tutor Study performance and context efficiency (v1.26.0)

This document records the bounded-overhead design, controls, targets and
measurement procedure. Measurements are point-in-time observations on the
current development host and do not guarantee future results.

## Context efficiency

- `tutor_onboarding` returns a minimal `tutor-onboarding-1` first-contact
  response: four first steps, six recommended tools, three progressive
  resource links, three reusable prompts, approval rule, privacy and token
  guidance. It performs no bridge call, no project write and exposes no trust
  key or absolute project path. Offline size is about 1,358 characters.
- Initialize instructions are deliberately concise (~1,504 chars). Detailed
  feature guidance remains available progressively through `tutor_guide` and
  MCP resources rather than being repeated in every session.
- `tutor_status` defaults to `detail=compact`: key tools, resource entry,
  prompts, compact bridge health/capabilities and counts. Use `detail=full`
  only when complete tool/resource lists, server CPU/memory counters or full
  bridge fields are needed.
- Existing teaching, inspection, adapter, verification, learning, environment,
  compatibility and mastery tools default to bounded compact/summary output;
  caller can request `detail=full` where documented.
- `tutor_context` supports revisioned incremental updates via `sinceRevision`
  and expected-revision conflict reporting.

Measured offline (v1.26.0):
- Initialize instructions: 1,775 chars including protocol metadata, ~444 tokens.
- Minimal onboarding: init + `tutor_onboarding` = 3,133 chars, ~784 tokens
  (target under 2,000 tokens).
- Compact status: 1,994 chars, ~499 tokens (target under 500 tokens).
- Fresh acceptance transcript is tracked separately from minimum onboarding;
  the full harness exercises status, docs, context, environment, teaching plan
  and current lesson checks. Full transcript ~31,863 chars (~7,966 tokens) is
  not what a minimal learner session must consume.

## Runtime overhead targets and procedure

Targets (development host, measured, not a guarantee):
- MCP stdio startup + initialize median < 1,000 ms.
- Compact status response < 500 ms and < 500 estimated tokens.
- Live read-only inspect p95 < 1,000 ms.
- MCP process RSS < 100 MiB.
- Minimal onboarding < 2,000 estimated tokens.
- External network calls: 0 (stdio JSON-RPC + local file bridge only).

Procedure:
1. Build/install the release archive and start the Unity Editor sandbox.
2. Offline: `node TutorTools/benchmark.mjs --out <file>`.
3. Live: `node TutorTools/benchmark.mjs --project <UnityProject> --out docs/tutor-benchmark-results.json`.
4. Run `node TutorTools/test-mcp.mjs --project <UnityProject>` and
   `node TutorTools/test-fresh-onboarding.mjs --project <UnityProject>`.
5. Check MCP startup/initialize, onboarding and compact status sizes, status
   latency, inspect p95 latency, MCP RSS, response caps, Editor working-set/CPU
   deltas and zero external network calls.
6. Treat Editor memory/CPU deltas as point-in-time observations; comparison
   should use the same project, play state and host. The benchmark never
   modifies project assets, saves scenes, changes trust keys or opens network
   connections. Paths are passed only to local Node stdio processes.

Limitations:
- Windows Editor 6000.3.28f1 measured only; other platforms not measured.
- Editor working-set/CPU deltas include background Editor activity and are
  not CPU profiles; no sustained multi-hour soak is claimed.
- Token estimates use 4 characters/token; real client tokenizers may differ.
- Full tool/resource lists (`tutor_status detail=full`, `tools/list`) are
  larger and intentionally opt-in for discovery, not initial onboarding.

## v1.38 development measurements (point-in-time, not a guarantee)

Host: Windows development host, Node v26.15.1, Unity 6000.3.28f1; no Unity
launch or project mutation was performed by this worker. Offline benchmark
(`node TutorTools/benchmark.mjs --out <temp>`):

- MCP startup median: ~147-159 ms; tools/list: 37,562 chars; initialize: 4,410
  chars (including protocol metadata).
- `tutor_onboarding`: 1,831 chars (7 recommended tools including
  `tutor_client_setup` plus bounded `clientSetup`); minimal initialize +
  onboarding 6,241 chars / ~1,561 estimated tokens (target < 2,000).
- Compact `tutor_status`: 1,686 chars / ~422 tokens (target < 500 tokens).
  Curated capability names plus `capabilityCount`/`capabilitiesTruncated`,
  `detail=full` for the complete inventory.
- Full fresh acceptance transcript in the offline/non-live run: 9,533 chars /
  ~2,384 estimated tokens (live optional checks vary by project state).

Offline synthetic source-index workload
(`node TutorTools/test-source-index-offline.mjs`, disposable dotnet SDK
project compiling the pure `TutorSource*.cs` engine; no Unity launch):
512 synthetic C# files, 2,299,904 bytes total. Initial refresh (read, SHA-256
and parse): 327 ms; unchanged refresh (metadata probe + reuse, no reparse):
130 ms; `filesRehashed` 512 -> 0, `filesStatReused` 0 -> 512. Editing one file
rehashes only that file; the 10th refresh generation forces full content
verification and catches a same-size/same-timestamp edit; locked files still
report `readErrors` and retain their prior entry; 600-file input indexes the
first 512 deterministically and reports 88 skipped. Wall-clock values vary by
host/filesystem and are reported as point-in-time observations.
