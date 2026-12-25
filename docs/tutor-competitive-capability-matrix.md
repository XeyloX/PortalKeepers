# Unity Tutor / Unity MCP / Educational Framework Competitive Capability Matrix

This matrix is intentionally evidence-gated: a capability is checked only when reproducible verification exists. Competitor capabilities are not fabricated; entries without independent testing remain unverified. Unity Tutor is compared at the feature category level only.

| Capability | Unity Tutor evidence | Status | Competitor/matrix note |
| --- | --- | --- | --- |
| Local file bridge discovery and trust | Bridge manifest + registry; sandbox live status/trust/discovery v1.5.4 | Verified | CoplayDev Unity MCP is present in sandbox as an independent test tool; capability parity not audited |
| Request idempotency/conflict safety | Editor hash/conflict tests; helper reused-ID guard | Verified in EditMode/helper syntax + sandbox live reuse refusal | Established MCP tools not independently benchmarked |
| Autonomous Play Mode verification | Sandbox live verify.run entered/exited owned Play Mode and reported checks | Verified live | Independent Unity MCP offers editor automation; full parity matrix pending |
| Deterministic runtime measurements | EditMode reference tests, standalone Play Mode input measurements | Verified deterministic/local | Live comparison against independent MCP observations pending |
| Bounded virtual keyboard/mouse input | Standalone with-Input System tests + EditMode | Verified | Competitor scope not independently tested |
| Temporary lessons and progress isolation | EditMode temporary lesson tests + v1.5.2 fixtures | Verified | Educational frameworks not independently audited |
| Dedicated Unity Tutor MCP (A01-A10) | Not built | Not started | Major requirement; design future interfaces without coupling to file bridge/CoS |
| Multi-OS and multi-Unity distribution (D03/D04) | Windows 6000.3.28f1 only | Limited | macOS/Linux/other Unity versions unverified |
| Public readiness/security/licensing audit (D10) | Package guards exist; independent audit pending | Not ready | Do not claim public-ready status |

Update this matrix only with reproducible evidence and exact commit/test/evidence references.

## Live sandbox verification evidence (v1.5.4)

| Evidence | Observed result | Verification status |
| --- | --- | --- |
| Full Editor restart trust persistence | Trust file hash unchanged across Editor PID change 6092 -> 42428; trusted bridge diagnostics returned OK with trusted true | Verified on UnityTutorSandbox 6000.3.28f1 |
| Independent runtime measurement comparison | Unity MCP execute_code observed analytic displacement 0.6 m, speed 0.6 m/s and net rotation 60 degrees matching RuntimeMeasurements output | Verified on UnityTutorSandbox 6000.3.28f1 |
| Stage B inspection/diagnostics/adapters (I/E/S/U) | Not implemented yet | Pending |
| Stage C teaching/release maturity (T/R) and public readiness (A/D) | Not implemented yet | Pending |


## Stage B foundation evidence (unreleased)
- Inspect scopes `inspect.capabilities/input/camera/settings/performance/editor/assets/subsystems/collaboration/all` return versioned `tutor-inspection-1` reports with bounded structured evidence; EditMode 103/103 passed on the foundation checkpoint. Full Stage B I/E/S/U matrix coverage remains pending.


## Requirement status reconciliation (142 IDs)
Derived from the master checklist requirement table after adding UX01-UX10:
- Verified complete: 20
- Implemented, awaiting acceptance: 0
- Partially implemented: 4
- Not started: 118
- Blocked by external acceptance: 0
- Total: 142

Only requirements with reproducible verification evidence are marked verified complete. Stage B inspection work remains partial; I01-I04 are partially implemented.


## Status reconciliation (2026-12-26)

- Total tracked requirement IDs: 142 (20 B/M verified complete; 9 partially implemented; 113 not started; 0 awaiting acceptance; 0 external-blocked).
- Stage B checkpoints 3c2abc9 and 6e2c164 add read-only focus/cursor and runtime InputAction inspection evidence; full Stage B acceptance remains pending.
- UX01-UX10 added to master checklist; primary menu/learning interface consolidation deferred to Stage C as authorized.
