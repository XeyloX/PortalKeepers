# Tutor Study bounded-overhead benchmarks (v1.11.0)

Measured 2026-12-26 for the private v1.11.0 package on Windows, Node
`v26.15.1`, Unity Editor `6000.3.28f1` with the packaged MCP server
(`Library/PackageCache/com.tutorstudy.editor@e19350705785/Tools/tutor-mcp.mjs`)
connected to `F:\UnityProjects\UnityTutorSandbox`. Raw data is in
`docs/tutor-benchmark-results.json`; rerun with:

```powershell
node TutorTools/benchmark.mjs --project <live Unity project> --out docs/tutor-benchmark-results.json
node TutorTools/test-fresh-onboarding.mjs --project <live Unity project>
```

## Measured envelope

| Area | Measurement | Bound / note |
| --- | --- | --- |
| MCP startup | 3 samples: 170.34, 170.38, 240.77 ms; median 163.83 ms in final run, 198.79 ms max in run | Fresh stdio process + initialize; one-shot local measurement |
| MCP Node memory | RSS 44,957,696 bytes; heap used 5,982,344; external 2,672,392 | Optional MCP adapter process only; not Editor memory |
| MCP process CPU | user 15 ms; system 31 ms at status snapshot | Point-in-time counters from `process.cpuUsage()` |
| MCP results | Live 12 calls min 3,117 / median 11,829 / max 23,751 chars | Hard valid-JSON cap 24,000 chars; oversized inspection responses are compacted, not cut mid-JSON |
| AI context docs | initialize 1,144; quickstart 312/1,005; overview 190/511; fallback 267/1,110 chars (summary/full) | Hard guide cap 12,000 chars |
| MCP discovery schemas | tools/list 6,191; resources/list 4,349; prompts/list 795 chars | Bounded lists |
| Live bridge latency | 12 calls: min 203.22 / median 470.49 / p95 812.79 / max 827.16 ms | Includes local request-file polling and bounded Editor inspection |
| Live inspection | input 32 items/11 evidence; camera 6/1; settings 175/9 compacted; performance 58/2; editor 29/2 compacted; subsystems 47/18 compacted; collaboration 11/2; all 194/47 compacted | Item cap 400; evidence cap 200; 64 limitations |
| Editor process | Working set 1,254,547,456 -> 1,217,597,440 bytes (-36,950,016); CPU 10,962.58 -> 10,966.02 s (+3.44 s); 121 threads; bridge manifest 3,443 bytes | Point-in-time before/after; working-set decrease is GC/runtime activity, not a memory claim |
| Network | 0 external calls | MCP stdio and local file bridge only; no HTTP/socket calls in package scripts |

## Fresh-session onboarding check

`test-fresh-onboarding.mjs` passes 7/7 offline and live with a fresh MCP
initialize session. Initialize instructions are 873 characters, quickstart
summary 312, fallback 267, live transcript 14,459 characters (~3,615
approximate tokens at four characters per token). No trust key is present in
the transcript.

## Limitations

These are short point-in-time measurements on one Windows host, not sustained
profiling or a claim about all Unity projects, platforms or Node versions.
Large Editor projects can produce larger underlying bridge payloads before
MCP compaction. The MCP adapter is optional and its Node process memory is
reported separately from the Unity Editor. Re-run the benchmark for each
release candidate and environment; do not extrapolate these numbers to
unmeasured platforms. D08 is verified only within this documented envelope.
