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

## Development tooling improvements verified (2026-12-26)

### Roslyn-Backed-MCP 5.5.1

- Installed globally with `dotnet tool install -g Darylmcd.RoslynMcp --version 5.5.1` (MIT; package `Darylmcd.RoslynMcp` 5.5.1; executable `C:\Users\itays\.dotnet\tools\roslynmcp.exe`). .NET 10 SDK/runtime is present.
- OpenCode config `C:\Users\itays\.config\opencode\opencode.json` now contains direct entry `mcp.roslyn` with `type: local`, command array pointing at `roslynmcp.exe`, `enabled: true`, `codemode: false`, cwd `F:/UnityProjects/Tutor150Work`, `ROSLYNMCP_SANCTIONED_ROOTS=F:/UnityProjects/Tutor150Work`, `ROSLYNMCP_TOOL_TIERS=stable`. Existing `context7`, `serena`, `unity` and legacy `servers` entries were preserved; configuration backup is `opencode.json.pre-roslyn-1798239010072.bak`.
- OpenCode daemon log shows `mcp connected server=roslyn tools=91` (stable profile) for the configured workspace; the current already-running interactive agent session did not refresh its tool schema (`tools` namespace still lacked `roslyn`), so live use requires a new OpenCode session/restart. Direct stdio JSON-RPC verification succeeded against the same executable and environment.

Verified through direct MCP stdio (workspace `Tutor150Work.sln`, workspace id `290f5b9fed5b4515947f5b35476d29c7`):
- `workspace_load` completed in 45.3 s (79 projects, 4114 documents), adaptive-load readiness with cacheHit true; no repo writes.
- `document_symbols` returned hierarchical symbols for `TutorInspection.cs` (3.8 s) and `LocalBridge.cs` (3.1 s), including nested types/members; unlike Serena overview it is not limited to the namespace node.
- `find_references` on `LocalBridge.CurrentProcessingId` returned the two actual property reads in `TutorAutomation.cs:337` (cols 62 and 116) in 18.9 s; Serena returned zero. Case-insensitive grep had also matched lowercase field assignments/reflection strings, which Roslyn correctly did not treat as property references.
- `find_references` on `RuntimeChecks.Resolve` returned all 18 references in 4.4 s: 2 in tests, 4 in `GameplayTakes.cs`, 1 in `LocalBridge.cs`, 8 internal to `RuntimeChecks.cs`, 2 in `RuntimeMeasurements.cs`, and 1 in `UnityTutorAutomation.cs`.
- `go_to_definition` on a `LocalBridge.CurrentProcessingId` use returned the property at `LocalBridge.cs:66` (6.4 s).
- `symbol_info` / `symbol_signature_help` returned accurate signatures: `RuntimeMeasurements.Session.Finish(Clock)` (3.2 s), `TutorInspection.Run(string, string)` (3.5 s), and `Report TutorInspection.Run(string action, string targetFilter = null)` (3.1 s), including parameter and return types.
- `project_diagnostics` summary and `compile_check` exposed 11 compiler errors and 44 warnings. All 11 errors are in the installed `Library/PackageCache/com.unity.inputsystem@2436e68c60c4` package sources/tests (e.g. `InputSystemTestHooks.cs`, `InputTestStateManager.cs`); no Tutor source errors were listed. Workspace summary: 11 errors, 44 warnings, 53 info, 108 total.
- `rename_preview` for `CurrentProcessingId -> CurrentProcessingIdPreview` returned a preview token and cross-file edits in `LocalBridge.cs` and `TutorAutomation.cs` (4.0 s); `workspace_changes` was empty before and after, confirming the preview was non-destructive. No `rename_apply` call was made.
- Isolated fixture under OS temp (`roslyn-audit-fixture-20261226`, removed after test) reported CS0246 for `Missing.Namespace`, `MissingType`, and `OtherMissingType` in `Bad.cs`. The fixture project was un-restored, so framework-reference noise (40 errors including CS0518) prevented a clean cross-file `Good.Value` proof; treat that sub-check as inconclusive, not passed.

Comparison: Roslyn MCP is materially more accurate than Serena for cross-file references and symbols and provides compiler-grade diagnostics, signatures, definitions and safe rename preview. Cost: large workspace load (~45 s), broad diagnostics (~32 s), and full tier list must be constrained with `ROSLYNMCP_TOOL_TIERS=stable` and sanctioned roots. Recommended as the primary semantic C# tool for future sessions; retain Serena only selectively for lightweight declaration/hover until a new session proves Roslyn stable; native OpenCode still has no active C# language server.

### Microsoft.Unity.Analyzers 1.28.0 (development only)

- MIT analyzer package restored into `%USERPROFILE%\.nuget\packages\microsoft.unity.analyzers\1.28.0` using dev-only `TutorTools/DevAnalyzers/DevAnalyzers.csproj`; no project/package runtime dependency.
- Root `Directory.Build.targets` conditionally adds the analyzer DLL only to `TutorStudy.Editor.csproj`, `TutorStudy.Input.Editor.csproj`, and `UnityTutor.EditModeTests.csproj` when `EnableUnityTutorDevAnalyzers` is not false; Unity-generated csproj files are untouched.
- Root `.editorconfig` scopes rules to `Assets/Editor/**/*.cs`: all UNT0001-UNT0046 disabled except selected correctness/type-safety rules UNT0003, 0004, 0006, 0007, 0008, 0009, 0010, 0011, 0012, 0013, 0014, 0015, 0016, 0020, 0023, 0025, 0029, 0030, 0033, 0039, 0040, 0043 at warning.
- `node TutorTools/check-analyzers.mjs` runs deterministic `--no-incremental` builds for the three dev projects, parses UNT diagnostics, and compares against `TutorTools/analyzers-baseline.json` (supports `--update-baseline`). Passing run: `18 UNT diagnostics across 3 dev projects; 0 new entries, 0 resolved entries`/`OK analyzers`. Baseline currently contains only existing `UNT0008` null-propagation warnings: `LessonBuilder.cs` count 12, `Lessons.cs` count 6.
- Temporary representative fixture outside the repo triggered 7 distinct Unity-specific rules: UNT0006 (bad `Update` signature), UNT0008 (null propagation on Unity object), UNT0010 (new Component), UNT0011 (new ScriptableObject), UNT0012 (coroutine misuse), UNT0020 (`MenuItem` non-static), and UNT0030 (`Destroy(transform)`); fixture deleted after test.
- Limitations: baseline warnings are informational and intentionally recorded rather than refactored; the representative fixture also had a direct `new Transform()` compile error, but analyzer diagnostics were still emitted. No Unity-generated csproj was modified and no end-user dependency was added.

### Final development-only tooling recommendation

Keep Unity MCP connected for live Editor/runtime verification. Use Roslyn-Backed-MCP 5.5.1 as the primary compiler-aware C# MCP in new OpenCode sessions, with stable tier and sanctioned roots, while retaining Serena selectively only for quick declarations/hover. Enable dev-only Microsoft.Unity.Analyzers via the checked-in Directory.Build.targets/.editorconfig/check script. Do not add any of these tools to the distributed Unity Tutor package or require them for end users.
## Development tooling improvements verified (2026-12-26)

### Roslyn-Backed-MCP 5.5.1

- Installed globally with `dotnet tool install -g Darylmcd.RoslynMcp --version 5.5.1` (MIT; package `Darylmcd.RoslynMcp` 5.5.1; executable `C:\Users\itays\.dotnet\tools\roslynmcp.exe`). .NET 10 SDK/runtime is present.
- OpenCode config `C:\Users\itays\.config\opencode\opencode.json` now contains direct entry `mcp.roslyn` with `type: local`, command array pointing at `roslynmcp.exe`, `enabled: true`, `codemode: false`, cwd `F:/UnityProjects/Tutor150Work`, `ROSLYNMCP_SANCTIONED_ROOTS=F:/UnityProjects/Tutor150Work`, `ROSLYNMCP_TOOL_TIERS=stable`. Existing `context7`, `serena`, `unity` and legacy `servers` entries were preserved; configuration backup is `opencode.json.pre-roslyn-1798239010072.bak`.
- OpenCode daemon log shows `mcp connected server=roslyn tools=91` (stable profile) for the configured workspace; the current already-running interactive agent session did not refresh its tool schema (`tools` namespace still lacked `roslyn`), so live use requires a new OpenCode session/restart. Direct stdio JSON-RPC verification succeeded against the same executable and environment.

Verified through direct MCP stdio (workspace `Tutor150Work.sln`, workspace id `290f5b9fed5b4515947f5b35476d29c7`):
- `workspace_load` completed in 45.3 s (79 projects, 4114 documents), adaptive-load readiness with cacheHit true; no repo writes.
- `document_symbols` returned hierarchical symbols for `TutorInspection.cs` (3.8 s) and `LocalBridge.cs` (3.1 s), including nested types/members; unlike Serena overview it is not limited to the namespace node.
- `find_references` on `LocalBridge.CurrentProcessingId` returned the two actual property reads in `TutorAutomation.cs:337` (cols 62 and 116) in 18.9 s; Serena returned zero. Case-insensitive grep had also matched lowercase field assignments/reflection strings, which Roslyn correctly did not treat as property references.
- `find_references` on `RuntimeChecks.Resolve` returned all 18 references in 4.4 s: 2 in tests, 4 in `GameplayTakes.cs`, 1 in `LocalBridge.cs`, 8 internal to `RuntimeChecks.cs`, 2 in `RuntimeMeasurements.cs`, and 1 in `UnityTutorAutomation.cs`.
- `go_to_definition` on a `LocalBridge.CurrentProcessingId` use returned the property at `LocalBridge.cs:66` (6.4 s).
- `symbol_info` / `symbol_signature_help` returned accurate signatures: `RuntimeMeasurements.Session.Finish(Clock)` (3.2 s), `TutorInspection.Run(string, string)` (3.5 s), and `Report TutorInspection.Run(string action, string targetFilter = null)` (3.1 s), including parameter and return types.
- `project_diagnostics` summary and `compile_check` exposed 11 compiler errors and 44 warnings. All 11 errors are in the installed `Library/PackageCache/com.unity.inputsystem@2436e68c60c4` package sources/tests (e.g. `InputSystemTestHooks.cs`, `InputTestStateManager.cs`); no Tutor source errors were listed. Workspace summary: 11 errors, 44 warnings, 53 info, 108 total.
- `rename_preview` for `CurrentProcessingId -> CurrentProcessingIdPreview` returned a preview token and cross-file edits in `LocalBridge.cs` and `TutorAutomation.cs` (4.0 s); `workspace_changes` was empty before and after, confirming the preview was non-destructive. No `rename_apply` call was made.
- Isolated fixture under OS temp (`roslyn-audit-fixture-20261226`, removed after test) reported CS0246 for `Missing.Namespace`, `MissingType`, and `OtherMissingType` in `Bad.cs`. The fixture project was un-restored, so framework-reference noise (40 errors including CS0518) prevented a clean cross-file `Good.Value` proof; treat that sub-check as inconclusive, not passed.

Comparison: Roslyn MCP is materially more accurate than Serena for cross-file references and symbols and provides compiler-grade diagnostics, signatures, definitions and safe rename preview. Cost: large workspace load (~45 s), broad diagnostics (~32 s), and full tier list must be constrained with `ROSLYNMCP_TOOL_TIERS=stable` and sanctioned roots. Recommended as the primary semantic C# tool for future sessions; retain Serena only selectively for lightweight declaration/hover until a new session proves Roslyn stable; native OpenCode still has no active C# language server.

### Microsoft.Unity.Analyzers 1.28.0 (development only)

- MIT analyzer package restored into `%USERPROFILE%\.nuget\packages\microsoft.unity.analyzers\1.28.0` using dev-only `TutorTools/DevAnalyzers/DevAnalyzers.csproj`; no project/package runtime dependency.
- Root `Directory.Build.targets` conditionally adds the analyzer DLL only to `TutorStudy.Editor.csproj`, `TutorStudy.Input.Editor.csproj`, and `UnityTutor.EditModeTests.csproj` when `EnableUnityTutorDevAnalyzers` is not false; Unity-generated csproj files are untouched.
- Root `.editorconfig` scopes rules to `Assets/Editor/**/*.cs`: all UNT0001-UNT0046 disabled except selected correctness/type-safety rules UNT0003, 0004, 0006, 0007, 0008, 0009, 0010, 0011, 0012, 0013, 0014, 0015, 0016, 0020, 0023, 0025, 0029, 0030, 0033, 0039, 0040, 0043 at warning.
- `node TutorTools/check-analyzers.mjs` runs deterministic `--no-incremental` builds for the three dev projects, parses UNT diagnostics, and compares against `TutorTools/analyzers-baseline.json` (supports `--update-baseline`). Passing run: `18 UNT diagnostics across 3 dev projects; 0 new entries, 0 resolved entries`/`OK analyzers`. Baseline currently contains only existing `UNT0008` null-propagation warnings: `LessonBuilder.cs` count 12, `Lessons.cs` count 6.
- Temporary representative fixture outside the repo triggered 7 distinct Unity-specific rules: UNT0006 (bad `Update` signature), UNT0008 (null propagation on Unity object), UNT0010 (new Component), UNT0011 (new ScriptableObject), UNT0012 (coroutine misuse), UNT0020 (`MenuItem` non-static), and UNT0030 (`Destroy(transform)`); fixture deleted after test.
- Limitations: baseline warnings are informational and intentionally recorded rather than refactored; the representative fixture also had a direct `new Transform()` compile error, but analyzer diagnostics were still emitted. No Unity-generated csproj was modified and no end-user dependency was added.

### Final development-only tooling recommendation

Keep Unity MCP connected for live Editor/runtime verification. Use Roslyn-Backed-MCP 5.5.1 as the primary compiler-aware C# MCP in new OpenCode sessions, with stable tier and sanctioned roots, while retaining Serena selectively only for quick declarations/hover. Enable dev-only Microsoft.Unity.Analyzers via the checked-in Directory.Build.targets/.editorconfig/check script. Do not add any of these tools to the distributed Unity Tutor package or require them for end users.


## Stage B I01-I04 input/camera inspection evidence (2026-12-26)

- Runtime assertions: RuntimeChecks kinds cursorLock, cursorVisible, applicationFocus and gameViewFocus are implemented with structured expected/actual/unit/tolerance/explanation evidence (measured vs inferred) and verified by EditMode test CursorAndFocusAssertionsReportStructuredOutcomes. Live Unity MCP execute_code against sandbox dev package 1.6.0-preview.1 reported cursorLock, cursorVisible, applicationFocus and gameViewFocus all passed with boolean structured evidence.
- Cursor/focus inspection: TutorInspection.InputProbe reports cursor.lockState, cursor.visible, application.focused, application.isPlaying, editor.focusedWindow, gameViewFocused with input.focus evidence; live inspect.input exposed those values during Play Mode.
- PlayerInput and InputAction inspection (I03/I04): bounded reflection reads up to 16 PlayerInputs and 8 action maps / 32 actions, including active, scheme, default map, paired devices, action type, enabled state, bound control count and ReadValueAsObject value; live trusted inspect.input in sandbox Play Mode returned status OK with 21 items / 9 evidence, active=true scheme=Keyboard&Mouse defaultMap=Gameplay pairedDevices=2, Gameplay.Move type=Value enabled=true controls=1, Gameplay.Jump type=Button enabled=true controls=1 (values null because unactuated) and structured PlayerInput/PlayerInputActions evidence. A WithInput standalone fixture regression test was added.
- Cleanup and gate: trusted play.exit returned state edit, dirty=false; MCP verification showed fixture=False playing=False scene=SampleScene dirty=False. `node TutorTools/check-analyzers.mjs` passed 18 baseline UNT diagnostics, 0 new, exit 0.
- Dev archive (temporary validation artifact, not published release): `C:\Users\itays\AppData\Local\Temp\opencode\tutor-stageb-dev\com.tutorstudy.editor-1.6.0-preview.1.tgz`, 90,737 bytes, SHA-256 25bece39335d3d3f9d3548b7dcac5c51fefc27aa4251d03d3039e95c9df9781c. Published v1.5.4 archive unchanged.
- Limitations: cursor/focus are environment-controlled and reported/asserted without forcing state; PlayerInput/action enumeration is bounded and read-only; unactuated action values are null. Remaining Stage B requirements I05-I14, E01-E10, S01-S10, U01-U40 and Stage C/A/D/UX remain pending.


## Stage B I04 acceptance correction and actuated InputAction evidence (2026-12-26)

- Correction: I04 was temporarily returned to Partially implemented because earlier inspection reported value=null for unactuated actions.
- Production fix in TutorInspection.InputProbe: when InputAction.ReadValueAsObject returns null, the read-only probe inspects action.valueType or expectedControlType and invokes the zero-argument generic InputAction.ReadValue<T>() through reflection to report numeric/struct zero values for enabled but currently released/unactuated actions. It never enables, modifies or binds actions.
- WithInput fixture now creates Gameplay.Move (Button <Keyboard>/w), Gameplay.Jump (Button <Keyboard>/space) and Gameplay.Walk (Value Vector2, 2DVector composite W/S/A/D) and verifies runtime action instance selection (`player.actions` same runtime asset).
- The actuated-playmode test uses VirtualInput.Start with a 1.2s W+Space sequence (real GameplayTakes virtual-input pipeline), polls runtime values, asserts Move/Jump/Walk pressed values are non-zero, calls inspect.input while active and asserts non-null action values plus PlayerInputActions evidence, then waits for release and asserts runtime values and Inspect.input values return to zero. Version checks in fixtures now use LocalBridge.Version instead of literals.
- Standalone verification with local dev archive 1.6.0-preview.1 SHA-256 29f5edfff7571696982deb783accf29016dcf20f9b2d17572377c4a67d520e09 passed: no-input-playmode 2/2 (40.8s), input-playmode 9/9 (56.0s), lifecycle PlayExit OK, Reload OK, autonomy OK, exit 0. Evidence: C:\Users\itays\AppData\Local\Temp\opencode\tutor-stageb-evidence-i04c. Verifier header used package.mjs version 1.5.4 as a label mismatch; tests compared installed assembly version dynamically and passed.
- Live sandbox verification: Editor running dev 1.6.0-preview.1 PID 37224. Platform-level live inspect.input verified 21 items/9 evidence and structured PlayerInput/PlayerInputActions entries; temporary fixture cleanup confirmed fixture=False playing=False dirty=False scene=SampleScene. Hard focus/InputSystem update routing in the unfocused sandbox Editor prevented raw hardware-key Dynamic updates from being observed live (despite runInBackground, IgnoreFocus, manual onBeforeUpdate and manager update attempts); actuated action values were therefore verified in the standalone PlayMode test runner, which exercises the actual GameplayTakes virtual input path. Sandbox Play Mode exited cleanly; scene clean.
- Analyzer gate: `node TutorTools/check-analyzers.mjs` => 18 UNT baseline diagnostics, 0 new, 0 resolved, exit 0.
- Requirement reconciliation: Verified complete 24/142; Implemented awaiting acceptance 0; Partially implemented 5 (UX03, UX06, UX07, UX08, UX09); Not started 113; Blocked by external acceptance 0.


## v1.6.0 Stage B input and camera diagnostics (2026-12-26)

- Release scope: cohesive I05-I14 batch, dev release com.tutorstudy.editor-1.6.0.tgz (SHA-256 b48f6ddbc6687cde67baef3e54e31a35f5c4f0b3423aacd3dca05867b8639665, 94,599 bytes). Published v1.5.4 release archive remains unchanged; no public publication.
- Input inspection: Mouse delta/position/scroll/left/right/middle observed through reflection with per-frame pixel-delta and scroll-vector semantics, consumption note distinguishing delivered state from gameplay consumption, bounded 8-snapshot timestamped MotionHistory with active/idle/unobserved pattern, and explicit observation bounds (64 devices, 24 runtime action values, 8 motion samples). PlayerInput reports actionsSelection=runtime and actionsInstance asset identity; runtime action values continue to use the active PlayerInput actions instance.
- Camera inspection: optional Cinemachine is reflection-only. Presence/availability is reported; up to 4 brains expose enabled, blending and active virtual camera, up to 4 CinemachineCamera/CinemachineVirtualCamera entries expose name, enabled, priority, FOV, near and far clip planes with evidence; absence reports limitations and keeps Camera transform/FOV as fallback. Camera yaw/pitch/roll convention is Y/X/Z.
- Runtime assertions: rotation modes yaw, pitch and roll compare wrapped angle differences in degrees against tolerance with structured expected/actual/cause; cameraMovement assertion supports target, optional reference (Camera.main fallback), forward/back/backward/left/right/up/down axes, phase/sequence baseline or explicit start, distance/max bounds and direction tolerance in metres/degrees. Invalid cameraMovement modes are rejected.
- Verification: EditMode 107/107; standalone no-input 2/2 and input 11/11 on the v1.6.0 archive, including actuated virtual mouse buttons/scroll/motion-history inspection and fixture-stub Cinemachine brain/camera fields plus runtime Move/Jump/Walk action values; lifecycle PlayExit OK, Reload OK, autonomy OK. Analyzer gate 18 baseline UNT diagnostics, 0 new, 0 resolved.
- Live sandbox: upgraded to v1.6.0. inspect.input OK (25 items/11 evidence, version 1.6.0); inspect.camera OK (6 items/1 evidence/1 optional-package limitation in the absence of Cinemachine). The verifier header/summary now derives the effective version from the selected archive package.json.
- Limitations carried into dev release: hardware pointer/key actuation in the unfocused sandbox Editor remains blocked by InputSystem update routing, so actuated values use the standalone PlayMode virtual-input pipeline; the real Cinemachine package is not installed (reflection fields verified with fixture stub types, absence path verified live); I14 uses a fixture-level camera/player rig rather than a full game third-person controller. These are noncritical for this development release and do not change mandatory security/read-only/trust safeguards.
- Requirement reconciliation: Verified complete 34; awaiting acceptance 0; Partially implemented 5 (UX03, UX06-UX09); Not started 103; external-blocked 0; Total 142. Remaining: E01-E10, S01-S10, U01-U40, Stage C T/R, A/D and UX items.


## v1.6.1 structured diagnostic evidence (E01-E10)

Released as com.tutorstudy.editor-1.6.1 archive SHA-256 e8d83483333b731380a3b83b227901b1d1c26817010fb696855226f2044321c6.

- E01: actual runtime component/property values in structured checks/values/observations (stamped kind/component/property/unit).
- E02-E03: GameplayTakes sequence phase lifecycle records index, label, frame and scaled/real timestamps plus before/after target position and Euler snapshots.
- E04-E05: measured explanations, observed values and inferred hypotheses are separate collections with explicit explanationBasis; result categories are distinct and bounded.
- E06-E07: prerequisites (editor, scene, Play mode, Input System, trusted/approved request) report satisfied state and produce dependent blocked results when unsatisfied.
- E08-E10: bounded follow-up checks, bounded rolling trace logs (24 entries) and the bounded tutor-evidence-1 structured report embedded in bridge responses (64 values/observations/checks, 32 measurements/phases, 8 follow-ups, 12 prerequisites, 80 items).

Verification: EditMode 109/109; standalone no-input 2/2, input 11/11 including confirmed phase evidence and measured explanations, PlayExit/Reload lifecycle OK, autonomy OK; live sandbox v1.6.1 inspect.input (11 values), inspect.camera (1 value), input.status (4 prerequisites, 1 blocked dependent, 1 follow-up) and bounded logs. Analyzer gate 18 baseline UNT, 0 new. Checklist counts: 44 verified complete, 0 awaiting acceptance, 5 partial, 93 not started, total 142.


## v1.6.2 collaboration safety capabilities (S01-S10)

Archive com.tutorstudy.editor-1.6.2.tgz SHA-256 b64812252a4b369506e1e92cb8f08bdb8eafff3c117e8d845041626e702d5dbe.

- Added TutorCollaboration policy: when optional Scene Fusion reports connected, play.enter, play.exit, verify.run, input.sequence and input.start are rejected with COLLABORATION_BLOCKED before automation/input starts; read-only inspection, runtime diagnostics, input.status/cancel and local task/window/lesson management remain safe.
- Reports mode, connection, play owner, blockedActions, safeOperations and capability names in inspect.collaboration, diagnostics and manifest. Learner-started Play is preserved and owned Play cleanup remains scoped.
- Added independentRestoration to input cleanup, live-state verifying virtual device removal, Input System settings/hide flags, background behavior and PlayerInput scheme/devices.
- Verification: EditMode 111/111; standalone no-input 2/2, input 12/12, lifecycle PlayExit/Reload OK, autonomy OK; analyzer 18 baseline/0 new; live sandbox 1.6.2 inspect.collaboration and input.status OK. S02-S08/S10 verified; S01/S09 implemented with live external two-developer Scene Fusion acceptance documented as pending.

## v1.6.3 Unity-wide project settings inspection (2026-12-26)

- Implemented U01-U10 as a read-only project settings batch in TutorProjectInspection.cs (schema tutor-project-settings-1, bounded 160 entries/32 overrides/64 packages/16 scenes/32 collision rows). inspect.settings returns detailed project.* items and structured settings evidence subjects ProjectSettings, PlatformOverrides, Physics, Time, Graphics, PlayerBuild, TagsLayers and Packages; inspect.all keeps a compact summary within existing item bounds.
- Unified entries cover PlayerSettings, Application, EditorSettings/EditorApplication, EditorUserBuildSettings and EditorBuildSettings, optional Build Profile reflection, Physics and Physics2D, Time configuration and live values, QualitySettings/GraphicsSettings/SystemInfo render pipeline and device data, SerializedObject platform/quality override summaries, InternalEditorUtility tags/layers, SortingLayer and TagManager collision matrix, and package metadata from registered API reflection or Packages/packages-lock.json fallback.
- RuntimeChecks adds projectSetting (string or numeric tolerance equality), projectSettingAtLeast and projectSettingAtMost assertions stamped with ProjectSettings component and key property, structured detail and likely causes for missing keys or failed thresholds.
- Evidence: EditMode 112/112; standalone release archive cdd81e2b7865d425e97e33ac96a9e1924154cff9ea2b04a855205516ae1d9d46 no-input 2/2, input 12/12, PlayExit/Reload/autonomy OK; analyzer gate 18 baseline/0 new; live sandbox tutorVersion 1.6.3 inspect.settings OK 175 items/9 evidence with 89 project entries, 4 overrides and 61 registered packages.
- Limitations: non-active build target overrides are not evaluated; runtime values are active Editor values; collision matrix and package listing are bounded; package compatibility is metadata-level and not proof of build success on every target. U11-U40 and later milestones remain.


## v1.6.4 performance inspection (U11-U20)

- Added read-only bounded tutor-performance-1 diagnostic report through inspect.performance: FPS/frame time/frame count, scaled/unscaled/fixed/smooth/maximum delta, CPU/GPU present-wait/render ProfilerRecorder observations with explicit unavailable flags, managed/mono/native/allocated/reserved/working-set/graphics memory, GC counts and optional per-frame allocation, render counts, bounded loaded-scene Rigidbody/Collider/2D counts, max-8 sample ring, prior-capture comparison with hasBaseline and deltas, and RuntimePerformance threshold assertions (AtLeast/AtMost/Equals).
- EditMode 113/113; standalone verifier on com.tutorstudy.editor-1.6.4.tgz SHA-256 e4a3f4c17a38bd51e8f5b0872d034092cf3ebf8ba724c27d609937da27a92d8c: header 1.6.4, no-input 2/2, input 12/12, lifecycle/autonomy OK, exit0. Analyzer gate 18 UNT baseline / 0 new / 0 resolved. Live sandbox inspect.performance OK on 1.6.4 (50 items, 2 evidence, sampleCount 1, managedBytes 49405952). Point-in-time observations and platform-dependent markers are documented limitations.
- Reconciliation: Verified complete 72; implemented awaiting acceptance 2; partially implemented 5; not started 63; blocked by external acceptance 0; total 142.


## v1.6.5 Unity-wide Editor inspection (U21-U30)

- Added tutor-editor-inspection-1 through inspect.editor/inspect.all: bounded console errors/warnings/exceptions, compilation state/events, Game view resolution/focus/aspect, Scene view and selection, complete bounded hierarchy, missing scripts and broken serialized references, serialized-vs-runtime property snapshots, undo/unsaved state, asset importer settings/dependencies and prefab overrides/relationships, with explicit bounded partial limitations and EditorDiagnostics evidence.
- EditMode 114/114; analyzer gate 18 baseline UNT / 0 new / 0 resolved; standalone verification on com.tutorstudy.editor-1.6.5.tgz SHA-256 e6295e9c4e139ebd1d71ffc08e2c58742b01b0c19f018ee3420c18b825ae6aae: header 1.6.5, no-input 2/2, input 12/12, lifecycle/autonomy OK, exit0. Live sandbox 1.6.5 inspect.editor OK (29 items, 2 evidence, hierarchy 3, properties 48, scene clean) and inspect.all OK (168 items, 37 evidence).
- Reconciliation: Verified complete 82; implemented awaiting acceptance 2 (S01, S09); partially implemented 5 (UX03, UX06-UX09); not started 53; blocked by external acceptance 0; total 142.


## v1.6.6 Unity-wide subsystem adapters (U31-U40)

- Added tutor-subsystems-1 bounded read-only subsystem inventory (inspect.subsystems/inspect.all) covering Input System, optional Cinemachine, Animator, NavMesh, Rigidbody/CharacterController, UI/UI Toolkit, Audio, Terrain, Scene Fusion status and process-local extension adapters. Max 16 adapters, 8 sampled objects and 10 detail lines each; optional dependencies and unavailable packages are reported explicitly. UI EventSystem/Selectable/raycaster types are reflected so clean installs without optional uGUI still compile.
- EditMode 115/115; analyzer gate 18 baseline UNT / 0 new / 0 resolved; standalone verification on final com.tutorstudy.editor-1.6.6.tgz SHA-256 4b6da20848e8c6893a7981e0e4f101cc0aed7fc71ebc64facb5c2e0936a7f9b5: header 1.6.6, no-input 2/2, input 12/12, lifecycle/autonomy OK, exit0. Live sandbox 1.6.6 inspect.subsystems OK (47 items, 18 evidence, 10 adapters) and inspect.all OK (178 items, 47 evidence), scene clean.
- Reconciliation: Verified complete 92; implemented awaiting acceptance 2 (S01, S09); partially implemented 5 (UX03, UX06-UX09); not started 43; blocked by external acceptance 0; total 142. Stage B initial Unity-wide inspection slices are complete; teaching/UX (v1.7.x) is next.

## v1.7.0 Teaching workflow and authoring quality (T01-T10)

- Added read-only tutor-teaching-1 helpers and bridge surface: lesson.audit/ValidatePortable (portable id/target/path checks; hints counted but redacted), lesson.diagnostic/Diagnose (temporary diagnostic checks with progressMutation=false and no hint disclosure), lesson.assessment/Assess (implementation verified vs knowledge not-assessed/external-review/partial/ready-to-advance/complete/prerequisite-blocked), deferred gameplay/tutor/lesson/content issues stored separately in UserSettings/TutorDeferredIssues-v1.json with atomic add/resolve (progress unchanged), measured-vs-inferred runtime explanations, and hash-isolated per-developer progress profiles via UseDeveloper.
- Added StudyWindow.StateItems and RemoteControl with hint-safe filtered lesson state; LocalBridge accepts lesson.audit/diagnostic/assessment/issues/developer, window.state/window.control and deferred issue add/resolve.
- Evidence: EditMode 118/118; standalone com.tutorstudy.editor-1.7.0.tgz SHA-256 50df89bd66336d8863458ea7087712db124f07903665c73aac9e870147f4fe94 header 1.7.0, no-input 2/2, input 12/12, PlayExit/Reload OK, autonomy OK, exit 0; analyzer 18 baseline/0 new; live sandbox 1.7.0 lesson.assessment/audit/diagnostic/developer/issues OK, approved window.control lessons/review/focus/refresh open+focused true and invalid rejected, issue add/resolve OK; window/actions/reads/developer restored clean and artifacts removed.
- Remaining UX acceptance (UX01-UX10) is not claimed; teaching slice supports partial UX03 and UX06-UX09 only.


## v1.8.0 Dedicated Tutor MCP (A01-A10)

- Shipped optional dedicated MCP stdio server `TutorTools/tutor-mcp.mjs` packaged as `Tools/tutor-mcp.mjs` with `Tools/bridge.mjs`; independent of Chat on Steroids, OpenCode and other Unity MCP packages; no third-party packages, service or network; Node.js required only for the optional adapter.
- Standard MCP interfaces: initialize instructions + protocol negotiation (2025-06-18/2025-03-26/2024-11-05, unknown->latest), ping, 11 structured tools with readOnly annotations, 12 progressive docs resources/templates, 3 reusable prompts, logging level. Tool output capped 24000 chars, docs capped 12000.
- Onboarding: quickstart/overview/teaching/resources, handoff prompt/resource and fallback CLI guide for clients with partial/no MCP support; --print-config and tutor_guide client-config verified for Claude Desktop, Claude Code, Cursor, VS Code, Windsurf and OpenCode (templates only, no config auto-edit).
- Security: read-only-first tools; approved=true required for window/lesson/temp/deferred/task state changes; bridge trust, capability task scopes, expiry, collaboration guard and authorization remain enforced; no raw project mutation endpoint; no trust key output.
- Verification: `TutorTools/test-mcp.mjs` offline 12/12 + live packaged sandbox 17/17 (version 1.8.0; inspect.input 26 items/11 evidence; lesson current; window state hides hints; runtime assert EditMode error handled). Protocol negotiation shell tests passed. Standalone v1.8.0 archive 63 files SHA-256 6eea3a7c7730b0d41e8cfb6fa282f14758f19f7da0bb8ae80c48f20806439783, no-input 2/2, input 12/12, lifecycle/autonomy OK; analyzer 18 baseline/0 new; release header `Tutor Study 1.8.0 on Unity 6000.3.28f1`. Sandbox upgraded to 1.8.0 PackageCache com.tutorstudy.editor@2a930cda24f8.
- A01-A08 Verified complete for this incremental release. A09 (live interoperability across supported AI clients) and A10 (independent fresh-conversation acceptance) are Implemented, awaiting acceptance; internal standard MCP harness is not represented as independent AI-client acceptance.
- Totals: Verified complete 110/142; Implemented awaiting acceptance 4 (S01, S09, A09, A10); Partially implemented 5 (UX03, UX06-UX09); Not started 23; Blocked by external acceptance 0.

## v1.9.0 release integrity, compatibility and acceptance tooling (R01-R08, D01-D10)

- Private release manifest `TutorTools/release-manifest.json` records v1.5.4 through v1.9.0 with exact archive byte sizes and SHA-256 hashes, source/release commits, and `publicRegistryPublished=false`. `TutorTools/release-audit.mjs` verified all 11 archives, reachable commits, safe paths/no traversal, package metadata/version agreement, layered packaged files, obvious secret shapes, docs presence and current package/MCP version agreement (v1.9.0). Archive `com.tutorstudy.editor-1.9.0.tgz`: 63 files, 151,532 bytes, SHA-256 `166c3861457fee031fc034432e41a258c663ebb11968e89330b83bf060b28ab3`. Preserved all prior archives including published v1.5.4.
- Added reusable `TutorTools/verify-acceptance.mjs` milestone orchestrator (audit, MCP offline/live, analyzer gate, standalone package verification, optional EditMode/live health) with JSON report support. Verified orchestration: release audit PASS, analyzer gate PASS (18 baseline UNT, 0 new), standalone PASS (header Tutor Study 1.9.0; no-input 2/2, input 12/12, lifecycle PlayExit/Reload OK, autonomy OK). MCP protocol test now derives server version dynamically; offline suite 12/12 and live sandbox suite 17/17 passed after sandbox upgrade. First live MCP inspect request timed out while the freshly reloaded Editor was busy, then recovered by the same request ID with OK; retry passed and is documented as transient Editor reload latency, not an input failure.
- Documentation added: `docs/tutor-protocol.md` (bridge protocol tutor-study-bridge-2 and MCP protocol negotiation/authorization bounds), `docs/tutor-units-semantics.md` (units, time domains, sampling, measured/observed/inferred evidence), `docs/tutor-compatibility.md` (Windows Unity 6000.3.28f1 verified; macOS/Linux and older Unity untested), `docs/tutor-known-limitations.md`, `docs/tutor-release-checklist.md`, `docs/tutor-installation.md`.
- Sandbox upgraded v1.8.0 -> v1.9.0 using local archive copy and package resolve; bridge reports version 1.9.0 state edit, trust/progress persisted. Node version verified v26.15.1 (older Node untested).
- Requirement disposition: R01-R08 Verified complete (reusable acceptance runner, manifest/audit evidence, upgrade/preservation checks, documented matrix/protocol/units/limitations, checksums/commits). D02/D05/D06/D07 Verified complete for verified development environment (guided MCP setup/docs, clean disposable-project installs, multi-release sandbox upgrades, diagnostics/recovery). D01/D03/D04 Implemented, awaiting acceptance (local tarball only/public registry not authorized; macOS/Linux and older Unity untested). D08 Partially implemented (bounded reports/MCP context verified; sustained CPU/memory overhead benchmark pending). D09/D10 Blocked by external acceptance (independent new-user and public-release security/licensing audit not performed; public release not authorized).
- Counts after v1.9.0: Verified complete 122; Implemented awaiting acceptance 7; Partially implemented 6; Not started 5 (UX01, UX02, UX04, UX05, UX10); Blocked by external acceptance 2 (D09, D10); Total 142. No public release.

## v1.10.0 AI-first interface consolidation and onboarding (UX01-UX09)

- Added `Assets/Editor/TutorStudy/TutorHub.cs` with consolidated menu constants and three bounded Editor windows: TutorConnectionWindow (AI Connection status/permissions/task scopes, enable/revoke trust, cancel automation, no secret display/copy), TutorSettingsWindow (EditorPrefs UI preferences and reset), TutorOnboardingWindow (guided four-step setup: package, authorization, client config command, open learning view). TutorHub snapshots explicitly set trustKeyExposed=false and exclude trust key/storage path.
- Reorganized default Tools/Unity Tutor menu to four primary entries: Open Unity Tutor, AI Connection, Settings, Advanced Tools. Open Unity Tutor (StudyWindow) is the primary learning interface integrating Guided Lessons, Spaced Review, evidence guidance and direct connection/setup/settings buttons. Legacy tools and manual session/trust menus are preserved under Advanced Tools for compatibility/manual operation.
- EditMode suite `TutorV110Regression` validates primary menu consolidation/advanced compatibility and confirms trust key redaction across connection/settings/onboarding snapshots: EditMode 120/120 passed, 0 failed (results `C:\Users\itays\AppData\Local\Temp\opencode\tutor110-editmode.xml`).
- Package `com.tutorstudy.editor-1.10.0.tgz`: 65 files, 154,485 bytes, SHA-256 `7b21cbb7a3246afcccc86c5851d9895668326c5d48e77629f884a7066d42863c`; release audit verified 12 private archives and all prior archives preserved. MCP server version aligned to 1.10.0.
- Disposition: UX01-UX09 Verified complete for private development interface/capability implementation with documented limitations; UX10 remains blocked by external new-user acceptance (not self-certified). Documented in docs/tutor-user-interface.md.


## v1.11.0 final requirement audit, bounded overhead and UX/onboarding fixes (2026-12-26)

- Requirement reconciliation: 142 unique IDs (152 physical rows incl consistent legacy UX duplicates), all placeholder TBD fields replaced, requirements audit tooling added (TutorTools/requirements-audit.mjs, TutorTools/requirements.json).
- UX/safety fixes: installed-package MCP path resolution in onboarding; trust-gated, preference-gated, deduplicated read-only auto-highlight via PingObject with no selection change; MCP oversized tool results compacted to valid bounded JSON (<=24,000 chars) with counts/note, no mid-JSON truncation.
- D08 bounded overhead verified: reusable benchmark.mjs + test-fresh-onboarding.mjs; v1.11.0 archive 156,694 bytes SHA-256 e1949f31bb453fa770fb5bc70cc3c5a169fe1ac037ecba1b3ca747f2ce8358a0; MCP startup median 163.83ms, Node RSS 44,957,696B; live 12 calls median 470.49ms/p95 812.79ms/max 827.16ms; response max 23,751 chars; inspect.all compacted valid JSON 194 items/47 evidence; Editor working-set delta -36,950,016B/CPU +3.44s point-in-time; 0 external network calls; fresh onboarding 7/7 offline/live; live MCP 18/18; EditMode 122/122; analyzer baseline 0 new; standalone no-input 2/2 input 12/12 lifecycle/autonomy OK; sandbox 1.11.0 live and UserSettings/trust hashes preserved.
- Final status: Verified complete 132/142; Implemented awaiting acceptance 7 (S01,S09,A09,A10,D01,D03,D04); Partially implemented 0; Not started 0; Blocked by external acceptance 3 (D09,D10,UX10); Total 142. No public release; no LICENSE file; public-registry/independent multi-client/fresh-user/two-developer acceptance remain external. v1.11.0 is the private stabilization candidate, not a public-ready v2.0 release.


## v1.12.0 environment diagnostics/self-service (X01)

- Added TutorEnvironment.cs read-only tutor-environment-1 report via LocalBridge environment.status and MCP tutor_environment. Reports package resolution/source/version, manifest/lock consistency, cached Node >=18 discovery with bounded process probe, resolved packaged MCP script, bridge manifest freshness/state/protocol/version, trust/read/action booleans, and Input System/Cinemachine/uGUI/Test Framework/URP/Pipeline dependency inventory. Eight checks provide concrete self-service next steps; trust credentials are never included.
- Verification: EditMode 124/124; MCP offline 12/12; live MCP 19/19 including tutor_environment checks=8/7, node v26.15.1, package 1.12.0; fresh onboarding offline 7/7 and live 8/8 with bounded transcript 15,631 chars (budget 16,000); analyzer gate 18 baseline/0 new; release audit 14 private archives; standalone verifier no-input 2/2, input 12/12, lifecycle PlayExit/Reload OK, autonomy OK; acceptance orchestrator steps=9 failed=0.
- Final archive v1.12.0 rebuilt after hardening: 163,637 bytes SHA-256 b7710b02ef63730abcfa0c5f23483179e55424d09675c18e04573ae9048a9e22. Added `TutorAutomation.IsAssetImportWorker` guard so background asset-import workers cannot overwrite `Library/TutorStudy/bridge.json` with a stale `source` manifest, plus bounded compact `tutor_status`/`tutor_environment` summaries with `detail=full` escape hatch. Live sandbox v1.12.0 upgraded with UserSettings/trust hashes preserved. No public publication.
- Original 142 requirement counts unchanged: Verified 132; Awaiting acceptance 7 (S01,S09,A09,A10,D01,D03,D04); Partial 0; Not started 0; External-blocked 3 (D09,D10,UX10). Expansion X01 is a separate private roadmap item.


## v1.13.0 Universal AI connectivity and guided client setup (X02)

- MCP v1.13.0: 14 tools (read-only `tutor_connectivity`, approval-gated `tutor_client_setup`), 13 progressive docs, 3 prompts; 9 client templates including Codex TOML and generic stdio. Connectivity report `tutor-connectivity-1` covers Editor/client discovery, multi-Editor/project conflicts, Node path, bounded recovery, read-only plan/validation.
- Client setup safety: apply/rollback needs explicit `approved=true` plus `--allow-config-write`; targets confined to `--config-root`; atomic writes, exact backups, rollback markers, idempotent TOML managed markers, preservation of unrelated JSON/TOML, removal of newly created files on rollback, traversal/symlink/command-client/invalid JSON rejection. Real external client config not modified.
- Verification: MCP offline 13/13; isolated client setup 7/7; live packaged MCP 21/21 v1.13.0; fresh onboarding offline 7/7 and live 8/8 (15,024 chars); standalone v1.13.0 no-input 2/2, input 12/12, lifecycle/autonomy OK; release audit 15 private archives; original 142 requirements audit clean; sandbox upgraded to v1.13.0 (PackageCache com.tutorstudy.editor@cb723ed8bace) preserving UserSettings/trust hashes. Archive 168,385 bytes SHA-256 b3880affd2ba37adc7ac211e89d769099912470c90e67a9655fbfea60100ee2c.
- External live AI-client/fresh-human acceptance remains under A09/A10/UX10. Private development only; no public release.


## v1.14.0 Onboarding and bounded project context (X03)

- Added read-only bounded `tutor-context-1` report via `context.snapshot` (LocalBridge) and MCP `tutor_context` tool: six sections (environment, project, lesson, issues, verification, preferences), up to 24 facts each, deterministic per-section 64-hex revisions and 24-hex combined revision, 30-second freshness metadata, incremental `sinceRevision` filtering, expectedLessonRevision/expectedProjectRevision conflicts, cacheMiss guidance, start-or-resume mode, existing developer progress isolation. Excludes trust keys, absolute project paths, raw client identifiers, issue summaries, hidden hint text (only availability/revealed booleans) and separates observed implementation evidence from knowledge assessment.
- MCP v1.14.0: 15 tools (added read-only `tutor_context`), 14 progressive docs resources (context topic with incremental/staleness/privacy/resume guidance), 4 prompts (added `resume_tutor_session`). Compact onboarding returns bounded context (4,949 chars / 88 facts live); fresh 9-step live onboarding transcript 21,384 chars (~5,346 estimated tokens), within the explicit 24,000-char bound.
- Verification: EditMode 125/125; analyzer gate 18 baseline UNT/0 new; MCP offline 13/13; client setup isolated harness 7/7; packaged live MCP 24/24 v1.14.0 (sandbox PackageCache `com.tutorstudy.editor@469a87f98c56`), context revision 6103ca77 unchanged-refresh and lesson conflict tests included; fresh onboarding offline 7/7 and live 9/9; standalone v1.14.0 no-input 2/2, input 12/12, PlayExit/Reload OK, autonomy OK; release audit 16 private archives; original 142 requirement audit clean. Archive `TutorTools/Releases/com.tutorstudy.editor-1.14.0.tgz`, 69 files, 174,932 bytes, SHA-256 `feaa9642c2ccbd52c9cc4719789995f4c027a338709525405db99f954ca095aa`.
- Sandbox upgraded v1.13.0 -> v1.14.0 (PID27408, PackageCache `com.tutorstudy.editor@469a87f98c56`); EditorUserSettings, Search index/settings, deferred issue previous and trust.json hashes unchanged; generated project settings noise restored.
- Limitations: context is bounded point-in-time observation (30s freshness); runtime Play mode and performance facts are reported as not observed/incomplete outside Play mode where unavailable; external independent AI clients and fresh human onboarding acceptance remain A09/A10/UX10. Next: X04 v1.15.0 adaptive teaching.


## v1.15.0 Adaptive teaching intelligence (X04)

- Added read-only `tutor-teaching-plan-1` in `TutorAdaptiveTeaching.cs`, exposed as bridge `teaching.plan` and MCP `tutor_teaching_plan` (readOnlyHint true) with progressive topic `tutor://docs/adaptive-teaching` and prompt `guide_next_teaching_step`.
- Modes teaching/practice/diagnostic/review/implement and assistance levels 0-5 are validated and enforced. Plans provide one next step, 3 alternatives, progressive support, partial objective, explicit learner-controlled advancement (no automatic advance/progress mutation), prerequisite-aware adaptive difficulty and safe generic practice, recurring mistakes/prior attempts/observed failures, implementation-vs-knowledge classification and independent-vs-AI-assisted explanation boundaries; raw hidden hint text is never disclosed.
- MCP v1.15.0 exposes 16 tools, 15 docs resources and 5 prompts; default compact teaching response omits duplicate item strings (detail=full returns complete bounded payload). Docs `docs/tutor-adaptive-teaching.md` and package README/UnityTutor/Verification updates.
- Verification: EditMode **126/126**; analyzer gate 18 baseline UNT/0 new; MCP offline **14/14**; isolated client setup **7/7**; fresh onboarding offline **7/7**; packaged live MCP **26/26** v1.15.0 on sandbox PackageCache `com.tutorstudy.editor@1cfe53279569` (teaching plan mode teaching level 5, 3,552 compact JSON chars, hint redacted/raw false, automatic mutation false); fresh live **10/10** (25,670 chars ~6,418 tokens <=36,000). Standalone archive `TutorTools/Releases/com.tutorstudy.editor-1.15.0.tgz`, 71 files, 180,703 bytes, SHA-256 `ca3f24e382668ede7aaf7071b9b18317fe0c4a31ce0d610b23b78b27afa58f04`: no-input 2/2, input 12/12, PlayExit/Reload OK, autonomy OK.
- Release audit 17 private archives; original 142 requirements unchanged (132 verified, 7 awaiting acceptance, 0 partial/notstarted, 3 external blocked). Sandbox v1.15.0 PID36620; trust/progress/editor/search hashes preserved, layout UI file updated by Editor. External independent AI-client/human acceptance remains pending. X05 v1.16.0 next.


## v1.16.0 Integrated interactive learning view and accessibility (X05)

- Added read-only `tutor-learning-view-1` in `TutorLearningPanel.cs` through LocalBridge `learning.view` / Response.learning and MCP `tutor_learning_view`: objective, expected-vs-actual live values, status/classification, implementation-vs-knowledge assessment boundaries, hint availability/revealed only (hintTextIncluded/rawHintDisclosed false), safe highlight availability/kind/auto gating, review summary, redacted connection/automation summary and Compact/Large text/High contrast/RTL preferences. Progress mutation/selection mutation disabled; no trust key or hidden hint text.
- StudyWindow now integrates the view and preference toolbar; TutorHub SettingsSnapshot exposes UI prefs and Reset UI layout; Review.Summary and Lessons expected/actual display added; docs/tutor-learning-ui.md and embedded package README/matrix updated.
- MCP v1.16.0 exposes 17 tools (read-only tutor_learning_view), 16 progressive docs resources (learning-ui), 5 prompts. Verification: EditMode 127/127; analyzer 18 baseline UNT/0 new; MCP offline 14/14; client setup 7/7; fresh offline 7/7; packaged live MCP 27/27 v1.16.0 (learning view status=needs-work, hintIncluded=false, 16,483 chars, no leaks); fresh live 10/10 (26,727 chars ~6,682 tokens); standalone archive SHA-256 87e1c9252164e6aa63506672e387e6e965239dd12e38c64de25083b6ef2d1ce8 no-input 2/2, input 12/12, lifecycle/autonomy OK; release audit 18 archives; original 142 requirements unchanged (132 verified, 7 awaiting acceptance, 3 external-blocked).
- Sandbox PID28972 PackageCache com.tutorstudy.editor@2c5e08f1300b v1.16.0; UserSettings/trust/progress/editor/search hashes preserved; only Unity layout default-6000.dwlt rewritten. External independent AI client/human accessibility acceptance remains pending A09/A10/UX10; next X06 v1.17.0 C# structural/semantic analysis.


## v1.17.0 Portable C# structural and heuristic source analysis (X06)

- Added `TutorCodeAnalysis.cs` and read-only LocalBridge `code.analyze` (`Response.code`) with portable `tutor-code-analysis-1`: bounded Assets scan (80 files/512KB per file/4MB/160 findings/24 per file/24 types/180 items), comments/string stripping, syntax balance, namespaces/types/base lists/attributes/lifecycle hooks/events/serialized fields, hot-path component/find/camera/debug/LINQ/allocation heuristics, async-void, unchecked GetComponent dereference, tag string comparison, coroutine/LINQ/Instantiate/Destroy/Find patterns, lexical cross-file references and unused-script candidates. Concrete alternatives and runtime-boundary guidance are reported; scene/prefab GUID wiring and reflection AddComponent usage are not inspected; no Roslyn/Microsoft.CodeAnalysis binaries are bundled.
- MCP v1.17.0 (18 tools/17 docs resources/5 prompts): read-only `tutor_code_analysis` with optional `filter` and `detail=compact|full`, valid bounded JSON summary, code-analysis resource; docs `docs/tutor-code-analysis.md`, docs/tutor-mcp.md, package README, UnityTutor, Verification README updated. Report paths are project-relative; trust keys/secrets are never exposed; no files, assets or progress are mutated.
- Verification: EditMode 129/129; analyzer gate 18 baseline UNT/0 new/0 resolved; MCP offline 14/14; client setup 7/7; fresh offline 7/7; live packaged MCP sandbox 29/29 v1.17.0 (code report compact 3,128 chars, sandbox Assets files=2, findings=0, filter empty, no leaks); fresh live 10/10 (27,633 chars ~6,909 tokens); standalone v1.17.0 archive 199,301 bytes SHA-256 `bc8e85a39825fa992c923931f25f089c27646965196e3f74e8958533a6a98570` no-input 2/2 input 12/12 PlayExit/Reload/autonomy OK; release audit 19 private archives; original requirements audit 142/142 clean; sandbox PackageCache `com.tutorstudy.editor@22ca320640e0` PID17720 preserving UserSettings/trust hashes.
- Honest limits: heuristic/structural analysis only, not a compiler/full semantic model, no Roslyn end-user dependency, bounded scan, lexical references, GUID scene/prefab wiring not scanned; unused-script findings review candidates only. Original 142 checklist status counts unchanged (132 verified, 7 awaiting acceptance, 3 external-blocked, 0 partial/not-started).


## v1.18.0 Advanced gameplay verification primitives (X07)

- Added portable read-only `TutorGameplayVerification.cs` with schemas `tutor-verification-catalog-1`, `tutor-verification-plan-1`, `tutor-verification-outcome-1`: 5 suites (locomotion, jump, camera, input, all), 9 generic seeded patterns (walk/run/strafe/stop/jump/coyote-buffer/camera-orbit/camera-relative/mouse-drag-scroll), input primitives, builtin measurement kinds, deterministic 16-hex case IDs, bounded retries 0-2, prerequisite checks (input-system, playmode, target, actor-motion, grounding, cleanup-contract), expected-failure policy, phase/config/assertion validation, outcome classification (passed, expected-failure-observed, regression, cleanup-incomplete, inconclusive, blocked, no-response, cancelled, unclassified), bounded 16-item comparison history and compatible/regression/improved comparison. Planning is read-only with progressMutation=false and never starts input; execution remains via existing approved input.sequence/input.start in Play Mode. No game-specific classes or hardcoded project names.
- LocalBridge adds Request fields suite/pattern/baseline/seed/retries/expectedFailure and Response verificationCatalog/verification with read-only `verification.catalog`/`verification.plan` actions. MCP v1.18.0 exposes 19 tools (read-only `tutor_verification`), 18 progressive docs resources (gameplay-verification) and 5 prompts, compact/full valid bounded JSON with secret/redaction checks.
- Verification: EditMode 131/131; analyzer 18 baseline UNT / 0 new; MCP offline 14/14, client setup 7/7, fresh offline 7/7; packaged live MCP sandbox 32/32 (catalog 5/9, plan deterministic id be14c83d992516fb, compact 3,710 chars, full 17,481 chars valid JSON, progressMutation=false); fresh live 10/10 (28,719 chars ~7,180 tokens, no trust key leak); standalone final archive no-input 2/2, input 12/12, lifecycle/autonomy OK; release audit 20 private archives; original 142 requirements unchanged (132 verified, 7 awaiting acceptance, 3 external blocked).
- Release archive `TutorTools/Releases/com.tutorstudy.editor-1.18.0.tgz` 77 files, 209,808 bytes, SHA-256 `8dd211a616598aabf2337a02f7ce3ff0b68d828c76072008998ac3d3cb1234be`. Sandbox v1.18.0 PackageCache `com.tutorstudy.editor@6477ba600ae2` PID26244; UserSettings/trust/progress/editor/search hashes preserved; generated Settings noise restored. All v1.5.4-v1.17.0 archives preserved; no public release/new tools/paid/external edits.
- Honest limits: catalog/plan generation never executes input; runtime execution and hardware peripheral coverage remain bounded by the existing approved virtual-input/physical-observer path. External acceptance remains pending where documented.


## v1.19.0 Comprehensive Unity-wide adapters (X08)

- Added TutorAdapterHub.cs (+meta) read-only tutor-adapters-1 hub with 15 bounded domains: physics-movement, rendering, animation, input, cameras, ui, navigation, audio, terrain, prefabs, assets, scenes-build, effects, networking, collaboration. Bounds 20 adapters / 48 facts / 24 samples / 240 items, default page 12, max page 24, summary/full detail, adapter/category filters, offset pagination and hasMore. Optional packages reflected and reported unavailable; no network operations, mutations, trust-key output or absolute project paths. LocalBridge adapters.query + Response.adapters; MCP v1.19.0 readOnly tutor_adapters tool, 20 tools/19 docs resources/5 prompts, unity-adapters topic, compact bounded valid JSON (detail=full capped 24k).
- Verification: EditMode 133/133; analyzer gate 18 baseline UNT/0 new; standalone final archive bfb5298527f89cf26d55ddb9dd8cfe70d51b460fd2e02ae6d4e9e0d8bea76fc4 header 1.19.0 no-input 2/2 input 12/12 PlayExit/Reload/autonomy OK; MCP offline 14/14, client setup 7/7, fresh offline 7/7, packaged live MCP sandbox 35/35 v1.19.0 (adapters summary 12/15, full 15/15 valid bounded JSON chars 20192, rendering page 3, no secrets); fresh onboarding live 10/10 (29,378 chars ~7,345 tokens, no trust key).
- Sandbox upgraded to 1.19.0 PackageCache com.tutorstudy.editor@105364927955 PID43948, bridge version 1.19.0; UserSettings/search/issues/trust hashes SAME. Archive 79 files 220,547 bytes SHA-256 bfb5298527f89cf26d55ddb9dd8cfe70d51b460fd2e02ae6d4e9e0d8bea76fc4. Release audit 21 private archives; original 142 requirements audit unchanged (132 verified, 7 awaiting acceptance, 0 partial/notstarted, 3 external-blocked).


## v1.20.0 Bounded visual debugging evidence (X09)

- Added TutorVisualEvidence.cs (+meta) read-only tutor-visual-evidence-1: up to 64 FrameTrace samples uniformly bounded, metrics (duration, path, displacement, max/avg speed, min/max height, p95/max/avg frame ms, slow frames, grounded transitions, contacts, yaw span, allocation), two lightweight SVG graph markups without xmlns URL (top-down path and frame-time/speed), console/state signals, explicit empty-trace no-samples guidance, bounded 8-view history and comparison deltas/classification, Bundle JSON. No screenshots/image files, input, mutations or trust-key/absolute-path leaks. LocalBridge visual.evidence/Response.visual; MCP v1.20.0 21 tools/20 resources/5 prompts (+read-only tutor_visual_evidence, visual-evidence docs topic) summary/full capped valid JSON; docs/tutor-visual-evidence.md.
- Verification: EditMode 134/134; analyzer 18 baseline UNT/0 new; standalone final archive 81 files 226,678 bytes SHA-256 ceeab42db43f9930200f3ae4f1fd28aee77f8088123dc2d6293889bb46dc5f56 header 1.20.0 no-input 2/2 input 12/12 PlayExit/Reload/autonomy OK; MCP offline 14/14, client setup 7/7, fresh offline 7/7; packaged live MCP sandbox 36/36 v1.20.0 (empty trace explicit no-samples 1137 chars, adapters 12/15 summary and 15/15 full 20192 chars); fresh live 10/10 (30,201 chars ~7,551 tokens); release audit 22 archives; original 142 requirements audit unchanged (132 verified, 7 awaiting acceptance, 0 partial/notstarted, 3 external-blocked).
- Sandbox upgraded to v1.20.0 PackageCache com.tutorstudy.editor@b2ad8245c025 PID35020; UserSettings/search/issue/trust hashes all preserved; generated ProjectSettings noise restored.


## v1.21.0 Collaborative learning profiles and shared objectives (X10)

- Added TutorCollaborationLearning.cs (+meta) local bounded tutor-collab-learning-1: consenting participant profiles (id/display/role/independentAi/consent) max16, shared objectives max64 (owner-controlled publish/complete, sharedWith max8 requiring registered consenting peers), duplicate-title/withdrawn-consent conflicts, viewer filtering, redacted MCP views and six-step independent two-developer procedure; atomic JSON UserSettings store with previous backup; no network sync/fake ownership/mixed progress or credential acceptance. LocalBridge collab.learning read-only + approved collab.participant/objective; MCP v1.21.0 23 tools/21 resources/5 prompts (+read-only tutor_collab_learning, approval-gated tutor_collab_action, collab-learning docs); docs/tutor-collab-learning.md.
- Verification: EditMode 135/135; analyzer 18 baseline UNT/0 new; MCP offline 14/14, client setup 7/7, fresh offline 7/7; packaged live MCP sandbox 37/37 v1.21.0 (collab report, visual no-samples, adapters full 20250 chars); fresh live 10/10 (31,001 chars ~7,751 tokens); standalone final archive 83 files 232,286 bytes SHA-256 379ca8dbed8c4a7d2085a56e2ece1a8703040934964e512e5417df1ba0bb5711 header 1.21.0 no-input 2/2 input 12/12 PlayExit/Reload/autonomy OK; release audit 23 private archives; original 142 audit unchanged (132 verified, 7 awaiting acceptance, 0 partial/notstarted, 3 external-blocked).
- Sandbox upgraded v1.21.0 PackageCache com.tutorstudy.editor@52d927725a30 PID24332; UserSettings/search/issues/trust hashes all preserved; generated ProjectSettings noise restored. Live two-developer/Scene Fusion acceptance remains external.


## v1.22.0 Portable lesson sharing bundles (X11)

- Added TutorLessonSharing.cs (+meta) tutor-lesson-share-1 portable bundles: CreateBundle validates portable rules, sanitizes author (credential-like text rejected), SHA-256 over packJson; InspectPreview validates size<=90000, schema, lesson-id regex, portable issues, checksum/tamper, author, hint/step counts, returns redacted preview (no packJson/hint text, progressMutation=false). WriteSharedBundle/ExportToShared require valid portable bundle and atomically write Library/TutorStudy/Shared/<id>-<sha12>.json only. LocalBridge lesson.share.preview read-only + approved lesson.share.export; MCP v1.22.0 25 tools/22 resources/5 prompts (+read-only tutor_lesson_share_preview, approved tutor_lesson_share_export, lesson-sharing docs); docs/tutor-lesson-sharing.md. No network/git publication, Assets/saves/progress writes or auto-import.
- Verification: EditMode 136/136; analyzer 18 baseline UNT/0 new; MCP offline 14/14, client setup 7/7, fresh offline 7/7; packaged live MCP sandbox 38/38 v1.22.0 (live preview valid/redacted/checksum; adapters full 20250; visual explicit empty; collab report); fresh onboarding live 10/10 (31,702 chars ~7,926 tokens); standalone final archive 235,880 bytes SHA-256 0c4cfcf4a27c368292af4a89fe9d63dcee3b92e2807d95374450cc5a799f90c2 header 1.22.0 no-input 2/2 input 12/12 PlayExit/Reload/autonomy OK; release audit 24 private archives; original 142 audit unchanged (132 verified, 7 awaiting acceptance, 0 partial/notstarted, 3 external-blocked).
- Sandbox upgraded v1.22.0 PackageCache com.tutorstudy.editor@be35e0badfe1 PID29856; UserSettings/search/issues/trust hashes preserved; generated noise restored.


## v1.23.0 Knowledge, retention and mastery assessment (X12)

- Added TutorMasteryAssessment.cs (+meta) local ledger schema tutor-mastery-assessment-1 / bundle tutor-mastery-evidence-1: 11 evidence kinds, 5 independent kinds, rejects contradictory independent/AI flags, excludes AI-assisted practice/completion/elapsed time from independent mastery, weighted deterministic retention decay, review intervals 1/3/7/14/30 days, 6 levels (unproven, implemented-unverified, emerging, practicing, needs-review, retained), prerequisite graph gating, due reviews and actionable recommendations, bounded student-isolated 524288-char export/import merge with credential/path rejection.
- LocalBridge mastery.assessment/export read-only + mastery.evidence.add/import approved ledger actions; request cap raised to 128KiB; MCP 27 tools/23 resources including tutor_mastery_assessment, approved tutor_mastery_record and tutor://docs/mastery-assessment; docs/tutor-mastery-assessment.md.
- Verification: EditMode 137/137; analyzer 18 UNT baseline/0 new; MCP offline 14/14; client-setup 7/7; fresh offline 7/7; standalone v1.23.0 no-input 2/2 input 12/12 lifecycle/autonomy OK; live packaged MCP 40/40 on sandbox v1.23.0 (mastery assessment 6908 chars, export 177; no trust-key/path leak), fresh live 10/10 (32377 chars, ~8095 tokens); release audit 25 archives; requirements audit 142 clean. Archive 244,546 bytes SHA-256 c3d12a8682ba4e414e547649e8082a954a644b9aedc678f9ce447fe5e41625e2. Sandbox upgraded PID45828 PackageCache com.tutorstudy.editor@cd15b8ef1a56; UserSettings/search/issues/trust hashes preserved.
- Limitations: mastery is advisory evidence-based, not proof of ability; external human learning-outcome acceptance remains deferred; bridge request cap 128KiB.
