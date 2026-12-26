# Tutor Study acceptance matrix (v1.29.0)

Generated from source-controlled snapshots by `node TutorTools/acceptance-matrix.mjs`. Private development only; not a public release or readiness claim.

## Snapshot summary

- Original 142 requirements: 132 verified complete; 7 implemented awaiting external acceptance; 0 partial/not started; 3 blocked by external acceptance.
- Expansion X01-X18: 18 verified-local private milestones.
- Private archives: 31 through v1.29.0; latest SHA-256 `c7db678dea0f81238ea4cba2b6e389603a0b0890765a41d6831d0a98d134e283`.
- Benchmark envelope: 9/9 checks passed; startup median 91.9 ms; compact onboarding 3133 chars; compact status 1994 chars; 0 external network calls.
- Fixture corpus: 9 category generator (`TutorTools/test-fixtures.mjs`).

## Matrix

| ID | Area | Total | Local evidence complete | Pending/external | Status | Boundary |
| --- | --- | --- | --- | --- | --- | --- |
| original | Original 142 requirements | 142 | 132 | 10 | local-audited-external-pending | External acceptance/testing and public-release decisions remain external |
| expansion | X01-X18 expansion | 18 | 18 | 0 | verified-local | Per-milestone external boundaries documented |
| fixtures | Benchmark fixture corpus | 9 | 9 | 0 | local-corpus | Synthetic fixtures do not replace customer/legacy projects |
| benchmark | Benchmark envelope checks | 9 | 9 | 0 | measured-local | Single-host point-in-time observations |
| release | Private release archive manifest | 31 | 31 | 0 | private-integrity-verified | No registry publication; LICENSE absent |
| external | External acceptance blockers | 4 | 0 | 4 | blocked-external | Independent new-user/UX10, live AI clients/A09/A10, Scene Fusion/S01/S09, cross-platform/public/legal review |

## Non-verified original requirements (10)

| ID | Status | Limitation |
| --- | --- | --- |
| A09 | Implemented, awaiting acceptance | Independent live tests across major AI clients (Claude Desktop/Code, Cursor, VS Code, Windsurf, OpenCode) not performed |
| A10 | Implemented, awaiting acceptance | Independent fresh-conversation human/LLM acceptance not performed |
| D01 | Implemented, awaiting acceptance | Public registry publication not authorized |
| D03 | Implemented, awaiting acceptance | External platform testing required |
| D04 | Implemented, awaiting acceptance | External version matrix pending |
| D09 | Blocked by external acceptance | Cannot self-certify |
| D10 | Blocked by external acceptance | No public publication |
| S01 | Implemented, awaiting acceptance | External live Scene Fusion two-developer session not available; acceptance blocked pending real collaboration environment. |
| S09 | Implemented, awaiting acceptance | Live second developer machine/session and Scene Fusion collaboration not exercised; awaiting external acceptance. |
| UX10 | Blocked by external acceptance | Blocked on independent human acceptance without developer intervention |

## Expansion milestones (18)

| ID | Release | Title | Status |
| --- | --- | --- | --- |
| X01 | v1.12.0 | Installation and dependency self-service | verified-local |
| X02 | v1.13.0 | Universal AI connectivity and client setup | verified-local |
| X03 | v1.14.0 | AI onboarding and bounded project context | verified-local |
| X04 | v1.15.0 | Adaptive teaching intelligence | verified-local |
| X05 | v1.16.0 | Interactive learning UI and highlighting | verified-local |
| X06 | v1.17.0 | C# structural and semantic analysis | verified-local |
| X07 | v1.18.0 | Advanced gameplay verification primitives | verified-local |
| X08 | v1.19.0 | Comprehensive Unity-wide adapters | verified-local |
| X09 | v1.20.0 | Visual debugging evidence | verified-local |
| X10 | v1.21.0 | Collaborative learning and profiles | verified-local |
| X11 | v1.22.0 | Visual lesson authoring and sharing | verified-local |
| X12 | v1.23.0 | Knowledge and mastery assessment | verified-local |
| X13 | v1.24.0 | Permission-controlled Editor implementation | verified-local |
| X14 | v1.25.0 | Compatibility architecture | verified-local |
| X15 | v1.26.0 | Performance and context efficiency | verified-local |
| X16 | v1.27.0 | Security, privacy and recovery | verified-local |
| X17 | v1.28.0 | Distribution and maintenance | verified-local |
| X18 | v1.29.0 | Benchmark fixtures and acceptance matrix | verified-local |

## Boundary

External acceptance remains deferred: independent fresh-human/UX10 and live AI-client testing, two-developer Scene Fusion collaboration, non-Windows/older Unity validation, independent security review and owner LICENSE selection before any public release. Synthetic fixtures and local benchmarks do not replace those activities.
