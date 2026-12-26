# Tutor Study requirement audit (v1.11.0)

Audited against the master live checklist (152 physical rows -> 142 unique
requirement IDs) and the source-controlled snapshot
`TutorTools/requirements.json`. The reusable check is:

```powershell
node TutorTools/requirements-audit.mjs
```

It verifies 142 unique IDs with exact prefix counts (B10, M10, I14, E10, S10,
T10, U40, R8, A10, D10, UX10), no placeholder/TBD/empty implementation,
evidence or limitation fields, valid statuses, non-verified blockers, summary
counts equal to unique-row counts, and checklist/snapshot agreement. Duplicate
legacy/current UX table rows are checked for agreement.

## Result

- Unique requirements: **142/142**; physical table rows: 152 (duplicate legacy
  UX tables agree with current rows).
- Verified complete: **132**; Implemented awaiting acceptance: **7** (S01, S09,
  A09, A10, D01, D03, D04); Partially implemented: **0**; Not started: **0**;
  Blocked by external acceptance: **3** (D09, D10, UX10); Total 142.
- No TBD/placeholder fields remain in requirement implementation, evidence or
  limitations columns.
- Non-verified rows all carry explicit external blockers or acceptance limits;
  no unexecuted independent/external test is marked complete.

## Gaps found and fixed during finalization

- Onboarding step 3 previously printed a relative `Tools/tutor-mcp.mjs` path
  that would not resolve from a Unity project root. It now resolves the
  installed package script through `PackageInfo` (with repository/package-cache
  fallback) and displays the full quoted command. Tested in
  `TutorV110Regression`.
- Auto-highlighting was previously only a guidance toggle and required manual
  buttons. `TutorHub.AutoHighlight` + trust/evidence gating +
  `Lessons.TryAutoHighlight` now performs bounded, deduplicated, read-only
  `PingObject` highlighting for the current step when local trust is configured
  and preferences allow it; tests verify trust gating, dedupe, preference off
  and no selection changes.
- Oversized MCP tool responses could be cut mid-JSON at the 24,000-char cap.
  They are now compacted into valid JSON summaries with original counts,
  bounded items/evidence and a summary note. `test-mcp` verifies `inspect.all`
  is valid bounded JSON; `benchmark.mjs` verifies all scopes.
- All 30 previously TBD rows (E01-E10, S01-S10, T01-T10) were filled with
  concrete evidence and limitations.
- D08 now has measured bounds and reusable benchmark/fresh-onboarding
  procedures in `docs/tutor-benchmarks.md` and
  `docs/tutor-benchmark-results.json`; status is updated to Verified complete
  within the documented point-in-time envelope.

## What remains genuinely external

- S01/S09: independent live two-developer Scene Fusion environment.
- A09/A10: independent live AI-client matrix and fresh-conversation acceptance.
- D01/D03/D04: public registry authorization, non-Windows testing, broader
  Unity-version testing.
- D09/D10/UX10: independent new-user testing and public-release
  licensing/security/readiness sign-off.
