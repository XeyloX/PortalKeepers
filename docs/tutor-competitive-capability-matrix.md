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


## C# tooling capability audit (2026-12-26)

Bounded read-only audit of development tooling. No tools were installed and no changes were made to the Unity Tutor package or its distributed archive.

Legend: **Verified** = exercised in this audit and behaved as described; **Available, unverified** = exposed but not safely or fully exercised; **Unsupported** = not present; **Failed/incorrect** = exercised and contradicted expected behavior.

| Capability | Native OpenCode (v2.6.7) | Serena C# Roslyn LS 5.5.0 | Unity MCP (sandbox, PID 42428) |
| --- | --- | --- | --- |
| C# language server active | Unsupported / not configured. No C# LSP process, no `lsp` config or CLI, and no LSP tool exposed to this model. | **Verified active**: Roslyn language server processes with `Microsoft.CodeAnalysis.LanguageServer.dll`, project recognized. | **Verified live**: MCP endpoint `http://127.0.0.1:8080` reconnected; `manage_editor` ping/status and `read_console` succeeded. |
| Document symbol overview | Unsupported. | **Failed/incorrect/incomplete**: `get_symbols_overview(TutorInspection.cs, depth=4)` returned only root namespace `TutorStudy` (33 ms); raw `symbol_root.children` contains the full class/method tree, so rendering/API depth does not expose hierarchy to the model. | Unsupported. |
| Go to definition | Unsupported. | **Verified** for declaration lookup with regex capture group: `find_declaration(LocalBridge.cs, "(CurrentProcessingId)")` returned property `string LocalBridge.CurrentProcessingId { get; }` (133 ms). Regex without exactly one capture group raises `ValueError`. | Not provided as symbol navigation; runtime inspection only. |
| Find references across files | Unsupported. | **Failed/incorrect**: `find_referencing_symbols("LocalBridge/CurrentProcessingId")` returned 0 refs (60 ms) despite 4 same-file sites and cross-file `TutorAutomation.cs:337`; `RuntimeChecks.Resolve` returned only 8 same-file refs (707 ms; one earlier run ~34 s) and missed 5 known cross-file uses. | Unsupported. |
| Hover / type information | Unsupported. | **Verified**: `find_symbol(..., include_info=True)` returned exact signatures including overloads for `TutorInspection.Run(string, string)`, `RuntimeMeasurements.Session.Finish()` and `Finish(Clock)` (23-94 ms). | Unsupported for static source; `execute_code` can inspect runtime objects only. |
| Compiler / semantic diagnostics (scripts) | Unsupported. | **Available, partially verified**: `get_diagnostics_for_file` returned empty diagnostics for clean `TutorInspection.cs` (~1.4 s); cross-file accuracy is suspect given reference failures and error-file diagnosis was not separately verified. | **Partial via CodeDOM only**: `execute_code` default and explicit `codedom` ran valid code (42) and reported syntax `Unexpected symbol` and unresolved name `DoesNotExist` diagnostics; explicit `compiler:"roslyn"` failed: Roslyn is not installed in MCP package. `validate_script` Standard accepted unresolved type `MissingType` with 0 diagnostics. |
| Syntax validation | Unsupported. | Available via Roslyn diagnostics API (clean-file result only). | **Verified limited**: `validate_script` Standard caught unbalanced delimiters (`expected '}'`), but is heuristic/delimiter based; `ValidateScriptSyntaxUnity` produced false-positive `Start() should not have parameters` on a valid `RuntimeMeasurements` copy. |
| Cross-file type/reference resolution | Unsupported. | **Partially verified**: symbols can be located by file/path; cross-file reference search was incorrect. | **Unsupported without recompilation/Roslyn**: `validate_script` accepted a known unresolved type and a cross-file dependency with zero diagnostics. |
| Unity-specific analyzer diagnostics | Unsupported. | No analyzers configured in repo; not demonstrated. | **Unsupported**: no Unity analyzers reported; `validate_script` Unity checks are string heuristics (`Contains` patterns such as FindObjectOfType in Update, Start signature, GetComponent\<T>, etc.). |
| Rename support | Unsupported. | **Available, unverified**: `rename_symbol` API exists but has no dry-run and would modify files, so it was not executed. | Not provided for C# symbols. |
| Static execution / runtime observation | Unsupported. | Not an execution engine. | **Verified**: `execute_code` runs code in the live Editor via CodeDOM (default fallback) and `manage_editor` telemetry/status + `read_console` work. |

### Audit evidence notes

- Native OpenCode: v2.6.7, config keys `plugin,mcp,model,small_model`; no `lsp` config; no LSP command in `opencode --help`/`opencode debug --help`.
- Serena: `find_symbol`/hover is fast and useful (23-94 ms); declaration lookup is useful (133 ms); overview hierarchy and cross-file reference search are not reliable enough for semantic navigation. Diagnostics lookup adds ~1.4 s.
- Unity MCP: reconnection confirmed by `telemetry_ping`/`status`, `read_console` (3 MCP startup log lines, server ready on `http://127.0.0.1:8080`), and `unity status` (PID 42428, Unity 6000.3.28f1, port 7800). Server reported 50 tools at reconnect; log last event `mcp connected` at 22:32:46 after older `ECONNREFUSED` warnings at 22:28:56/22:29:46; no new transport errors observed after reconnection.
- Unity MCP source: `com.coplaydev.unity-mcp@7aaca10fb7e5/Editor/Tools/ManageScript.cs` gates Roslyn syntax/semantic validation behind `#if USE_ROSLYN`; that symbol is not defined by any asmdef/csproj/props in the installed package. Unity checks in `ValidateScriptSyntaxUnity` (L2578-2638) are simple string heuristics; `ValidateSemanticRules` is only Comprehensive and Roslyn-dependent.
- Temporary sandbox fixtures (`Assets/TutorAuditTemp~` containing Alpha/Beta/BadRef/SyntaxBad/UnityApis and copies of installed RuntimeMeasurements/LocalBridge) were removed; no distributed package or repo source was changed by the audit. The only repo edit from this audit is this capability matrix documentation.

### Static analysis inventory

- `dotnet` SDKs installed: 9.0.312, 9.0.321, 10.0.201, 10.0.204, 10.0.403, 10.0.405, 11.0.100-preview.2.26159.112 (no `csharp-ls`, OmniSharp, csharpier or msbuild on PATH).
- Unity 6000.3.28f1 ships Roslyn compiler binaries under `Editor/Data/DotNetSdkRoslyn` (`csc.dll`, `vbc.dll`, `Microsoft.CodeAnalysis*.dll`); no `Editor/Data/Tools/Roslyn`.
- Repo has no `.editorconfig`, `Directory.Build.props/targets`, `global.json` or `NuGet.config`. Unity-generated csproj: `<LangVersion>9.0</LangVersion>`, `<TreatWarningsAsErrors>False</TreatWarningsAsErrors>`; analyzer references only Unity source generators (`Unity.SourceGenerators.dll`, `Unity.Properties.SourceGenerator.dll`, `Unity.UIToolkit.SourceGenerator.dll`) and Pipeline `IlInterpreterAnalyzer.dll`.
- No Microsoft.Unity.Analyzers, Roslynator, StyleCop, AnalysisMode or EnforceCodeStyleInBuild configuration was found in the repo or NuGet package cache.

### Recommendations (do not install yet)

1. **Keep Unity MCP** as the live Editor/runtime verification and independent observation tool; it is the only audited integration that executes in the live Editor. Treat `validate_script` as structural/heuristic unless `USE_ROSLYN` is enabled and verified.
2. **Keep Serena** for fast symbol lookup, signatures/hover and declaration lookup, but treat overview hierarchy and cross-file reference results as unreliable; use `rg`/compiler output as ground truth for references.
3. **Native OpenCode** has no usable C# language server today. Configuring an OpenCode C# LSP could fill editor-native symbol/reference/hover gaps, but would require verification that the model actually receives an LSP tool.
4. **A dedicated Roslyn MCP** would add genuine compiler diagnostics and reliable cross-file symbol/reference/rename analysis not delivered by the audited Serena or Unity MCP paths. Before installing one, first determine whether enabling `USE_ROSLYN` in Unity MCP (with compatible Roslyn assemblies) is supported; otherwise a dedicated development-only Roslyn MCP is the clearest gap-filler. It would not automatically provide Unity analyzers.
5. **Microsoft.Unity.Analyzers + .editorconfig** is the appropriate development-only static analysis enhancement for Unity-specific diagnostics (null checks, FindObjectOfType, lifecycle/performance patterns) compatible with Unity's C# 9 compiler; it should be installed/configured only after approval and kept out of the distributed package.
6. Context7 remains optional for narrow version-sensitive Unity package API questions; local package source is authoritative for this codebase.
