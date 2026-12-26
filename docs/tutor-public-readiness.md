# Tutor Study private readiness and independent test handoff (v1.11.0)

## Status

v1.11.0 is the final private audit/stabilization release in this cycle.
All autonomously executable implementation and local verification work is
complete within documented bounds. Public release readiness is **not**
claimed, and no public package was published.

- Verified complete: 132/142, including D08 bounded-overhead verification.
- Awaiting external acceptance: 7 (S01, S09, A09, A10, D01, D03, D04).
- Blocked by external acceptance: 3 (D09, D10, UX10).
- Partially implemented / not started: 0 / 0.

## Independent test procedures for tomorrow

Run from the repository root on Windows with the verified Unity Editor unless
otherwise noted.

1. Release/audit integrity:
   `node TutorTools/release-audit.mjs` and
   `node TutorTools/requirements-audit.mjs`.
2. C# EditMode suite (including v1.11.0 onboarding path and auto-highlight
   tests):
   `Unity.exe -batchmode -nographics -projectPath F:\UnityProjects\Tutor150Work -runTests -testPlatform EditMode -testResults <xml> -logFile <log>`.
3. Analyzer gate: `node TutorTools/check-analyzers.mjs`.
4. Full reusable acceptance:
   `node TutorTools/verify-acceptance.mjs --project <live Unity project> --evidence <dir> --work <dir> --keep`.
   This runs release audit, offline/live MCP suites, analyzer gate and
   standalone package verification.
5. Bounded overhead: `node TutorTools/benchmark.mjs --project <live project> --out docs/tutor-benchmark-results.json`.
6. Fresh-session onboarding harness:
   `node TutorTools/test-fresh-onboarding.mjs --project <live project>`.
7. Independent manual acceptance:
   install the private tarball in a fresh Unity project on each target OS/Unity
   version, configure a supported AI client using
   `node <package>/Tools/tutor-mcp.mjs --print-config --client <client> --project <path>`,
   start a brand-new conversation using the documented handoff prompt, complete
   a guided lesson without developer help, verify hidden hints stay hidden and
   permissions remain explicit, and record results against S01/S09/A09/A10/
   D03/D04/D09/UX10.
8. Two-developer collaboration: run the external Scene Fusion two-editor test
   and confirm unsafe Play/input/verify actions are rejected with
   `COLLABORATION_BLOCKED` while read-only inspection remains available.
9. Public-release gate: resolve repository licensing (currently no LICENSE),
   independent security review, registry/publication authorization and
   cross-platform compatibility evidence before considering any v2.0.0
   release. Until then, only private tarballs are authorized.

## Evidence locations

- Architecture/requirement matrix: `docs/tutor-competitive-capability-matrix.md`.
- Requirement audit: `docs/tutor-requirements-audit.md`,
  `TutorTools/requirements.json`.
- Benchmarks: `docs/tutor-benchmarks.md`, `docs/tutor-benchmark-results.json`.
- Compatibility/limitations: `docs/tutor-compatibility.md`,
  `docs/tutor-known-limitations.md`.
- Security/licensing/isolation: `docs/tutor-security-audit.md`.
- Protocol/units/UI/install/MCP: `docs/tutor-protocol.md`,
  `docs/tutor-units-semantics.md`, `docs/tutor-user-interface.md`,
  `docs/tutor-installation.md`, `docs/tutor-mcp.md`.
- Master live checklist: `C:\Users\itays\AppData\Local\Temp\opencode\tutor-next-checklist.md`
  (outside git; append-only evidence preserved).
