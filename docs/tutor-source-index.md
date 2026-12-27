# Portable C# source index and continuous change tracking (M02)

This is the M02 source-intelligence slice: a System-only, compiler-free C#
source index with bounded, evidence-labelled semantic name resolution plus
content-hash change tracking. An **optional compiler-validation layer**
(v1.35) can discover Unity's bundled Roslyn at runtime by reflection (no
compile-time or package dependency) to validate resolutions, upgrade
external Unity/BCL targets and record explicit provenance. When Roslyn or
compilation inputs are unavailable the index falls back to the source-only
report with `semanticStatus=fallback` and an explicit reason. It never claims
serialization behavior or runtime outcome, and compiler evidence is limited
to the supplied compilation units/references/defines.

## Files

| File | Role |
| --- | --- |
| `Assets/Editor/TutorStudy/TutorSourceLexer.cs` | Deterministic lexer: identifiers/literals/operators, skipped comments, char/verbatim/interpolated/raw strings, skipped preprocessor lines, token/bracket balance signals, `MaxTokens=120000` guard. |
| `Assets/Editor/TutorStudy/TutorSourceSyntax.cs` | Recursive bounded parser: namespaces (block/file-scoped), usings/aliases/static, attributes, modifiers, classes/structs/interfaces/enums/records/delegates, generics/constraints, bases, fields (multi-declarator), properties, methods, constructors/initializers, indexers, operators/conversions, events, destructors, parameters/defaults, body segments, local declarations (including `var x = new T()`), candidate usage chains, per-file diagnostics, SHA-256/bytes/lines. Caps: 192 types/file, 512 members/type, 256 type refs/member, 384 candidates/member. |
| `Assets/Editor/TutorStudy/TutorSourceIndexModels.cs` | `[Serializable]` public-field report models for `JsonUtility`, schema constants and caps. |
| `Assets/Editor/TutorStudy/TutorSourceIndexResolver.cs` | Partial-declaration merge by full name + arity, bounded source-only type resolution, base/interface chain, Unity `MonoBehaviour` transitive flag, member lookup/return type inference. |
| `Assets/Editor/TutorStudy/TutorSourceIndexReferences.cs` | Member type refs, candidate-chain resolution (local, parameter, field/property/event, nested type, base/this, events `.Invoke()`), reference dedupe/dependencies (`dependsOn`/`referencedBy`), lifecycle/serialization classification, symbol/type/file/report projection, `items`. |
| `Assets/Editor/TutorStudy/TutorSourceIndexTracker.cs` | `TutorSourceChangeTracker`: direct working-tree fingerprinting, incremental reparse, monotonic revision, change log, cached report, filtering, optional compiler context overload and bounded compiler cache. |
| `Assets/Editor/TutorStudy/TutorSourceIndexCompiler.cs` | Optional reflection-only Roslyn backend: assembles metadata references, compiles bounded units, extracts semantic occurrences/type facts, overlays/upgrades source references, records provenance/conflicts/fallback, caches syntax trees and unit facts. No `Microsoft.CodeAnalysis` compile-time reference. |
| `Assets/Editor/TutorStudy/TutorSourceIndexWatcher.cs` | `[InitializeOnLoad]` Editor-only watcher polling every 2 s while not compiling/updating/playing; calls `TutorCodeAnalysis.RefreshSourceIndex()`. `TutorSourceIndexWatcher.Enabled=false` pauses polling. Never blocks compilation or Play Mode. |
| `Assets/Editor/TutorStudy/TutorCodeAnalysis.cs` | Existing heuristic analyzer left intact; additive source-index wrapper API (`SourceIndexSchema`, `AnalyzeSourceIndex`, `CaptureSourceIndex` with optional explicit compiler context, `RefreshSourceIndex`, `ResetSourceIndex`, `CreateUnityCompilerContext`). |
| `Assets/Editor/TutorStudy/TutorProjectIntelligence.cs` | Bounded project intelligence (`tutor-project-intelligence-1`, v1.40): project-aware retrieval, observed/inferred script/component/prefab/scene relationship summaries, change-affected candidates, saved GUID wiring scan and active-scene observation. System-only core + `#if UNITY_EDITOR` wrapper; see `docs/tutor-project-intelligence.md`. |
| `Assets/Editor/Tests/TutorV132SourceIndexRegression.cs` | EditMode NUnit regression tests for parser recovery, symbols/lifecycle, cross-file semantic resolution/partials, tracker and additive API compatibility. |
| `Assets/Editor/Tests/TutorV135SemanticCompilerRegression.cs` | EditMode NUnit tests for compiler validation/upgrade/provenance, deterministic fallback, diagnostics/partial coverage, preprocessor defines, incremental tree/unit reuse and filtered compiler reports. |

All new `.cs` files have checked-in `.meta` files. `TutorCodeAnalysis.cs` was
already in the package list.

## Report: `tutor-source-index-1`

Mode `semantic-source-index`, `readOnly=true`, `bounded=true`. Top-level
fields (`SourceIndexReport`, all public serializable fields):

- `schema`, `version` (set by wrapper to `LocalBridge.Version`), `generatedUtc`, `mode`, `filter`, `readOnly`, `bounded`, `truncated`
- `revision`, `filesIndexed`, `filesSkipped`, `skippedLarge`, `skippedBudget`, `totalBytes`
- `typeCount`, `symbolCount`, `memberCount`, `methodCount`, `fieldCount`, `propertyCount`, `eventCount`, `lifecycleHookCount`, `serializedFieldCount`, `diagnosticCount`
- `referenceCount`, `resolvedReferenceCount`, `unresolvedReferenceCount`, `crossFileReferenceCount`, `changeCount`
- `limitations`, `items` (bounded summary strings: `source.schema=...`, `source.backend=...`, `source.counts=...`, `source.type[i]=...`, `source.reference[i]=...` with provenance/compiler status, `source.change[i]=...`, `source.limitation[i]=...`)
- Compiler provenance/status: `semanticBackend` (`roslyn-compiler` or `source-only`), `semanticStatus` (`compiler-validated`, `compiler-partial`, `fallback`), `fallback`, `fallbackReason`, `compilerAvailable`, `compilerVersion`, `compilerLocation`, `provenance[]`, `compilerRunCount`, `compilerUnitsCompiled/Reused/Failed`, `compilerSyntaxTreesParsed/Reused`, `compilerFilesCovered/Total`, `compilerDiagnosticCount/ErrorCount/WarningCount`, `compilerMissingReferenceCount`, `compilerDiagnostics[]` (bounded), `compilerValidatedReferenceCount`, `compilerUpgradedReferenceCount`, `compilerExternalReferenceCount`, `compilerConflictCount`, `compilerAmbiguousReferenceCount`, `compilerUnresolvedReferenceCount`, `compilerTypeVerifiedCount`, `compilerTypeConflictCount`
- `files[]` (`SourceIndexFile`): `path`, `sha256`, `bytes`, `lines`, `typeCount`, `memberCount`, `syntaxBalanced`, `unterminated`, `lexTruncated`, `parseTruncated`, `usings`, `typeKeys`, `diagnostics`
- `types[]` (`SourceIndexType`): `key`, `fullName`, `name`, `ns`, `kind`, `declaringType`, `baseList`, `baseClass`, `baseTypes` (raw, order retained), `resolvedBases`, `interfaces`, `baseChain`, `attributes`, `lifecycleHooks`, `dependsOn`, `referencedBy`, `arity`, `line`, `endLine`, `declarationCount`, `memberCount`, flags (`partial`, `isStatic`, `isAbstract`, `isSealed`, visibility, `isReadonly`, `isNew`, `isUnityBehaviour`), `sourceFiles`, `members[]`, and compiler fields (`compilerVerified`, `compilerStatus` (`verified`/`conflict`/`not-covered`/`not-observed`), `compilerBaseClass`, `compilerInterfaces`, `compilerUnityBehaviour`, `compilerUnityBehaviourKnown`). Compiler evidence is authoritative for `isUnityBehaviour` when available.
- `members[]` (`SourceIndexSymbol`): `owner`, `ownerKind`, `name`, `kind` (`method`, `constructor`, `field`, `property`, `indexer`, `event`, `enum-member`, `operator`, `delegate`), `signature`, `returnType`, `resolvedReturnType`, `modifiers`, `attributes`, `typeParameters`, `parameterTypes`, `resolvedParameterTypes`, `references` (bounded resolved target strings), `line`, `endLine`, `genericArity`, `parameterCount`, modifiers/flags (`isStatic`, visibility, `isReadonly`, `isConst`, `isAsync`, `isVirtual`, `isOverride`, `isAbstract`, `isPartial`, `isNew`, `isSealed`, `isUnsafe`, `isExtern`, `hasInitializer`), `isSerializedField`, `isEvent`, `isLifecycleHook`
- `references[]` (`SourceIndexReference`): `fromType`, `fromMember`, `file`, `toType`, `toMember`, `target`, `kind` (`base`, `interface`, `type`, `call`, `member`, `event`, declaration kinds like `field-type`, `return-type`, `parameter`, `local`, `attribute-type`, ...; unresolved candidates use `unresolved`), `confidence` (`resolved`, `inferred` for unique simple-name fallback, `compiler` after a compiler upgrade, `unresolved`), `line`, `resolved`, `crossFile`, and compiler provenance fields (`provenance` = `source-index`, `source-index+roslyn-compiler` or `roslyn-compiler`; `compilerVerified`; `compilerStatus` = `verified`, `upgraded`, `external`, `conflict`, `ambiguous`, `unresolved`, `not-covered`, `not-observed`; `compilerTarget`; `compilerKind`)
- `changes[]` (`SourceIndexChange`): bounded to last 128; `kind` (`added`, `modified`, `removed`), `path`, `detail`, `beforeSha256`, `afterSha256`, `bytesBefore`, `bytesAfter`, `typesAfter`, `revision`, `syntaxBalanced`

### Bounds (all caps explicit in `TutorSourceIndex`)

512 files, 512 KB/file, 8 MB total read budget, 2000 types indexed, 2048
members/type, 6000 references, 512 report files, 2000 report types, 24000
report members (truncates member arrays per type when reached), 128 change
log entries, 180 items, 64 symbol target refs/member, 32 parameter types.
File/token/type/member/candidate/ref caps set `truncated=true` where
applicable and add limitations. `skippedLarge`, `skippedBudget` and
`filesSkipped` report skipped file counts (directory enumeration is sorted
ordinal for determinism).

## Semantic resolution scope and rules (bounded, source-only)

- Type resolution order: builtins (`int`, `string`, `bool`, ... returned as
  `builtin:` keys and not emitted as user types), using aliases
  (`using Hp = Game.Core.Health;`), owner/nested prefixes, namespace and
  enclosing namespace prefixes, explicit/namespace usings (including static
  usings), then unique simple-name match across indexed source (confidence
  `inferred`). Multiple ambiguous simple-name matches stay unresolved.
- Partial declarations merge by full name + generic arity; flags and members
  are combined, `sourceFiles` lists every file.
- Base/interface classification uses resolved target kind; unresolved names
  use the `I[A-Z]` interface heuristic and treat the first non-interface base
  as the class base. `isUnityBehaviour` is true for direct/transitive
  `MonoBehaviour` or `UnityEngine.MonoBehaviour` bases resolvable in source.
- Member references: candidates resolve left-to-right through local
  variables (including `var x = new T()`), method parameters, own/base-chain
  members, fields/properties/event chains, nested and qualified types;
  `event?.Invoke(...)` / `event.Invoke(...)` resolves to the event symbol.
  Calls match by argument count (including optional parameters); data
  members match without call arity.
- Reference kinds preserve declaration type refs (attributes, return/field/
  property/event/indexer/parameter types, base list, constraints, locals)
  and usage candidates as `type`, `call`, `member`, `event`, or `unresolved`.
  Builtin type refs are omitted from `references` (counters count only
  emitted references); unresolved external type names, including
  `MonoBehaviour` and BCL/package types, stay as explicit unresolved
  references or raw `returnType`/`baseTypes` text.
- Dependencies: `dependsOn`/`referencedBy` are recorded for resolved
  references where `fromType != toType`; unresolved/external dependencies
  are not silently claimed resolved. `baseClass`/`baseChain`/`interfaces`
  cover the resolved source chain.
- Serialization candidate: field (`kind == "field"`), not `static`/`const`/
  `readonly`, no `[NonSerialized]`, and either `[SerializeField]` /
  `[SerializeReference]` or `public`. This is a source-level candidate only,
  not Unity serialization proof.
- Lifecycle candidates: non-static method whose name is in
  `TutorSourceIndex.LifecycleNames`, with 0 or 1 parameters; listed in
  canonical Unity order (`Awake`, `OnEnable`, `Start`, `FixedUpdate`,
  `Update`, ... ). Overloads with >1 parameters and static methods are
  excluded. Order is an ordering aid, not execution evidence.
- Diagnostics: unbalanced braces/parens/brackets, unterminated literals,
  unterminated namespace/type bodies, lex truncation and malformed constructs
  are recorded per-file instead of throwing; recovery retains recoverable
  types/members. Syntax balance is lexical/structural only, not compilation.

### Explicit limitations

- Resolver is name-based, not a C# compiler; overload resolution by types,
  generic inference, extension methods, `using static` member imports,
  conditional compilation defines, partial methods, `nameof`/reflection,
  attributes' semantic targets and external/BCL/Unity types are not resolved.
- Preprocessor directives are skipped and **both** branches are parsed as
  ordinary source; disabled branches can produce extra symbols and
  references.
- Not proof of compilation, serialization, Unity lifecycle invocation or
  runtime behavior. Confirm with Unity compiler, Play Mode, `runtime.assert`
  and `inspect.*`.
- Only project-relative `Assets/...` paths are emitted by the wrapper and
  tracker display prefix; no source text is embedded in the report (only
  signatures/names/types). Bounded arrays may be truncated and say so.
- `TutorSourceIndexWatcher` polls only while the Editor is idle in Edit Mode;
  changes made while compiling/updating/playing are picked up on a later
  poll or on explicit `RefreshSourceIndex()`/`CaptureSourceIndex()`. It does
  not run in players and does not trigger imports or writes.

## Optional compiler validation backend (v1.35)

`TutorSourceIndexCompiler` is reflection-only and has no compile-time Roslyn
dependency. A `SourceIndexCompilerContext` supplies bounded units
(`SourceIndexCompilationUnit`: `name`, `sourceFiles` display paths,
`metadataReferences` DLL paths, `preprocessorSymbols`), an optional
`roslynDirectory`, probe directories, `allowLoadedAssemblies`, and caps
(`maxDiagnostics=24`, `maxCompilerOccurrences=12000`, `maxCompilationUnits=64`,
`maxMetadataReferences=512`). When `roslynDirectory` is explicitly set only
that directory is probed (deterministic fallback tests); otherwise
`TUTOR_ROSLYN_DIR`, probe directories and loaded assemblies are tried.
Assemblies are loaded with `LoadFrom`/reflection and invoked through cached
reflection helpers so the same source compiles under Unity and offline .NET.

Semantic rules and provenance:

- Each unit is parsed with Roslyn (`CSharpParseOptions` plus its
  preprocessor symbols), compiled as a dynamically linked library against its
  metadata references, and walked with a `SemanticModel`. Diagnostics are
  bounded and counted (`compilerErrorCount`, `compilerWarningCount`,
  `compilerDiagnostics`).
- Real compiler declarations supply type facts (`compilerBaseClass`,
  `compilerInterfaces`, `compilerUnityBehaviour`, arity/full name) and
  identifier/member occurrences supply targets (including external Unity/BCL
  symbols). Source references on the same file/line/enclosing type/member are
  compared: matching resolved targets become `verified`; unresolved source
  references with compiler evidence are upgraded (`confidence=compiler`,
  `provenance=roslyn-compiler`) and set `crossFile`/`dependsOn`/`referencedBy`
  when the target is indexed; indexed upgrades are `upgraded`, external
  upgrades are `external`. Source/compiler disagreements are `conflict`
  (source target preserved, `compilerTarget` recorded), ambiguous candidates
  are `ambiguous`, unresolved compiler lookups are `unresolved`, and
  unobserved/out-of-coverage references are `not-observed`/`not-covered`.
- `semanticStatus=compiler-validated` only when every indexed file is covered,
  no unit failed, no compiler errors occurred and output was not truncated.
  Otherwise the report is `compiler-partial` with explicit limitations.
  Missing/unusable Roslyn or a null context produces `fallback` with
  `fallbackReason`, `provenance` (`compiler-fallback: ...`), retained
  source-only references and a `Compiler fallback:` limitation.
- Incremental caches are bounded (`MaxTrees=512`, `MaxUnits=64`). Unchanged
  files reuse cached syntax trees; unchanged unit fingerprints (file SHA-256,
  reference path/size/mtime, preprocessor symbols, host version, occurrence
  cap) reuse plain cached facts without Roslyn objects. `Capture` also caches
  the compiled report per context key; when a file changes only affected units
  and trees are recompiled/parsed.
- `TutorCodeAnalysis.CaptureSourceIndex(filter, refresh)` attempts
  `CreateUnityCompilerContext()`: reflection over
  `UnityEditor.Compilation.CompilationPipeline.GetAssemblies()` collects
  project source files, metadata references and defines, and discovers
  `DotNetSdkRoslyn` under `EditorApplication.applicationContentsPath`
  (or `TUTOR_ROSLYN_DIR`). Any failure returns null and falls back cleanly.
  `CaptureSourceIndex(filter, refresh, context)` and
  `AnalyzeSourceIndex(path, source, context)` accept explicit contexts.
- `TutorSourceChangeTracker.Capture(filter, version, compilerContext)` is
  additive; the old `Capture(filter, version)` delegates with a null context
  and remains source-only. `FilterReport` copies compiler/provenance fields
  and recomputes compiler reference/type counters.

Integrated MCP projection (v1.35.0): `LocalBridge` `code.index` calls
`TutorCodeAnalysis.CaptureSourceIndex(q.target)`, and MCP `tutor_source_index`
surfaces bounded `semanticBackend`, `semanticStatus`, `fallback`,
`fallbackReason`, `compilerAvailable`, `compilerVersion`,
`compilerLocationPresent`, `provenance` (<=12), `compilerDiagnostics` (<=12) and
the compiler counters/coverage fields, trimming arrays to keep the 24,000-char
MCP cap. The absolute `compilerLocation` path is intentionally reduced to a
presence boolean in MCP output. When no compiler context is available the report
is explicit `semanticStatus=fallback` with reason/limitation; derived counters
remain bounded and never claim runtime proof.

## Continuous change tracking

`TutorSourceChangeTracker(rootPath, displayPrefix = "Assets")` provides:

- `Refresh()` → `SourceIndexChangeBatch` (`tutor-source-index-changes-1`):
  `revision`, `trackedFiles`, `changed`, `truncated`, `readErrors`,
  `added`, `modified`, `removed`, `changeCount`, `limitations`, `changes[]`.
- `Capture(filter = "", version = "")` → cached `SourceIndexReport`
  (rebuilds only after changes/limitation changes; filter project is
  bounded to 128 chars and matches type full/simple/namespace/base/kind,
  member names, file paths and change paths, keeping aligned files/types/
  references/changes and recomputing counters).
- `Reset()` clears entries, change log, revision and cache.
- `Revision`, `TrackedFileCount`, `TotalChangeCount` synchronous snapshots.

Rules: every `Refresh` enumerates `*.cs` under root in deterministic sorted
order and bounds candidates to the sorted `MaxFiles + 64` window. For each
admitted file it computes length and last-write UTC metadata; new files and
files whose path, length or last-write time changed are read as UTF-8 from disk
and compared by SHA-256 content hash. Metadata-unchanged files are probed for
readability without reading content (so exclusive locks still report
`readErrors` and retain the prior entry) and reuse their existing parsed model
without re-reading, rehashing or reparsing. Every 10th refresh generation forces
a full content verification of all admitted files, bounding same-size and
same-timestamp edits to at most 10 refresh generations; the most recent report
exposes `filesRehashed`, `filesStatReused` and `fullContentVerification` as
explicit freshness-path telemetry. Added files and content-modified files are
parsed immediately; modified files whose content now fails to parse still
update (with diagnostics/unbalanced flag) without waiting for compilation.
Removed files leave the tracked set and emit `removed` relative to the previous
refresh; first refresh emits all present files as `added` at revision 1
(revision 0 when nothing changed/tracked). A refresh with one or more changes
increments `revision` once for the whole batch and increments
`changeCount`/`TotalChangeCount` per change; the persisted `changes` log keeps
the last 128 entries while totals remain accurate. Unchanged refresh keeps
revision and returns `changed=false`. Read failures retain prior entries where
available and report `readErrors` plus a limitation; enumeration failures also
retain all prior entries and the revision instead of fabricating removals.
Missing root is safe (entries cleared with limitation, revision unchanged if
empty). Directory budget overflow is explicit via
`filesSkipped`/`skippedLarge`/`skippedBudget` and `truncated`. Source snapshots
read saved working-tree files only: unsaved Editor buffers are not visible and
a compiler-validated report does not imply Unity's own last compilation
succeeded; fallback reasons/provenance strings never include the absolute
local compiler directory.

The wrapper `TutorCodeAnalysis.CaptureSourceIndex(filter, refresh = true)`
uses a singleton tracker rooted at `Application.dataPath` and sets
`report.version = LocalBridge.Version`. `RefreshSourceIndex()` returns the
batch; `ResetSourceIndex()` drops the singleton. `AnalyzeSourceIndex` evaluates
an in-memory source string without touching disk (for tests/probes).
The existing `TutorCodeAnalysis.Capture(filter)` (`tutor-code-analysis-1`,
`heuristic-structural`) is untouched and still used by `code.analyze`.

## Tests and verification

- NUnit EditMode tests: `Assets/Editor/Tests/TutorV132SourceIndexRegression.cs`
  (`TutorV132SourceIndexRegression`):
  - `SourceIndexParsesRawStringsPreprocessorCommentsAndBrokenRecovery`
  - `SourceIndexCapturesSignaturesFieldsInterfacesEventsAndLifecycleOrder`
  - `SourceIndexResolvesCrossFileSymbolsPartialsAliasesAndDependencies`
  - `SourceIndexTrackerTracksChangesWithoutCompilationAndHonorsFilter`
  - `SourceIndexTrackerReusesUnchangedMetadataAndPeriodicallyRehashesContent`
  - `ExistingHeuristicSchemaAndAdditiveSourceIndexApiRemainCompatible`
- Compiler regression tests: `Assets/Editor/Tests/TutorV135SemanticCompilerRegression.cs`
  (`TutorV135SemanticCompilerRegression`):
  - `CompilerValidatesInternalSymbolsAndUpgradesExternalUnityAndBclTargets`
  - `FallbackIsExplicitAndDeterministicWhenCompilerDirectoryIsUnavailable`
  - `CompilerReportsDiagnosticsPartialCoverageAndHonorsPreprocessorSymbols`
  - `IncrementalCompilerTrackingReusesUnitsAndSyntaxTreesAndSupportsFiltering`
- Existing `TutorV117Regression`/`TutorV131RemediationRegression` code-analysis
  tests are untouched and must remain passing.
- Offline disposable-workload regression: `node TutorTools/test-source-index-offline.mjs`
  compiles the seven pure `TutorSource*.cs` files with the local dotnet SDK in
  a temporary directory (no Unity launch or repo build artifact) and runs 512
  synthetic files (~2.3 MB). It checks initial rehash/parse, metadata reuse for
  all files on unchanged refresh, single-file rehash after an edit, forced full
  verification on generation 10 catching a same-size/same-timestamp edit,
  locked-file read-error retention, and 600-file bounds (`512` indexed, `88`
  skipped). Point-in-time dev host observation: initial refresh 327 ms,
  unchanged reuse refresh 130 ms; telemetry `filesRehashed 512 -> 0`,
  `filesStatReused 0 -> 512`.
- Unity was deliberately **not** launched in this worker (shared-editor
  policy). Local verification (v1.35) used a temporary .NET 11 console harness
  in `C:\Users\itays\AppData\Local\Temp\opencode\sourceindex-harness` that
  compiles the pure `TutorSource*.cs` files plus `TutorCodeAnalysis.cs`
  against minimal Unity/LocalBridge stubs, executing both regression classes
  through a tiny NUnit stub (9/9 passed: 5 v1.32 + 4 v1.35) with Unity
  bundled Roslyn 4.3.0.0 and Unity `NetStandard/ref/2.1.0` +
  `UnityEngine.CoreModule.dll` metadata references. The previous v1.33
  harness also ran self-tests. This is not a substitute for the Unity
  EditMode run or live MCP verification.

## Integration verification (v1.33.0 working tree)

The prime integration working tree wires the source index into packaging,
bridge, MCP and tests:

- `TutorTools/package.mjs` includes the seven `TutorSource*.cs` files and
  packages `Tools/install-maintenance.mjs`.
- `LocalBridge.cs` exposes read-only `code.index` (optional filter passed as
  `target`) and conditional `Response.sourceIndex` serialization in
  `WriteResponseFile`; unrelated bridge responses omit the field to avoid
  response-size bloat, and existing `code.analyze` semantics are unchanged.
- `TutorTools/tutor-mcp.mjs` exposes read-only `tutor_source_index` (37 tools
  total) with optional `<=128` filter, compacts the report to counts, first 24
  items and last 12 changes within the 24,000-character cap, and mentions it
  in the `code-analysis` docs topic.
- `TutorTools/test-mcp.mjs` checks tool discovery, live bounded normal/filter
  responses, schema/version, bounds and leak absence.

Evidence (2026-12-26):

- Main-repo Unity EditMode (`unity test --mode EditMode`): **175/175 passed**,
  including `TutorV132SourceIndexRegression`, `TutorV117Regression` and
  `TutorV131RemediationRegression`.
- Live packaged MCP against sandbox v1.33.0
  (`Library/PackageCache/com.tutorstudy.editor@a24377a73525`, archive SHA-256
  `b9e5da5c0b169a85dd739c4addac37d5b91135cbaf8f614ea22cec2e4d2e255f`):
  **54/54 passed**; source index revision=1, files=2, types=3, changes=2,
  chars=3413; empty filter chars=2053.
- Offline suites: MCP 17/17, attempt protections 4/4, install maintenance
  161/161, distribution 4/5 (only `release-manifest.json` current-version
  registration intentionally pending) / live 5/6 (same pending manifest check
  plus 5 passes).
- `TutorTools/remediation-ledger.json` and
  `docs/tutor-remediation-checklist.md` updates remain pending prime review;
  see `F:\UnityProjects\TutorCoordination-v132\integration.md` for the full
  integration record.

## Known follow-ups (bounded scope)

- Resolver does not read `.asmdef`/compiled assemblies or skip excluded
  directories (e.g. `Library`, `Temp` are outside `Assets` when rooted at
  `Application.dataPath`, so the wrapper only walks Assets C#). The v1.35
  compiler context reads Unity's compilation pipeline when available, but
  the source-only fallback still walks Assets C# directly.
- Preprocessor branch selection is not evaluated by the source pass;
  diagnostics there are best-effort recovery signals, not compiler errors.
  The compiler overlay applies per-unit defines only to compiler facts, so
  reports may retain inactive source symbols as `not-observed`.
- The automatic Unity compiler context is a single synthetic unit unioning
  indexed Assets sources, references and defines; assembly boundary/define
  differences between Unity assemblies are approximated in that unit, and
  external/package project validation is not yet part of the EditMode suite.
  Explicit `SourceIndexCompilerContext` units support accurate per-unit
  compilation for callers and tests.
- Full-index bridge JSON can exceed MCP result caps; MCP exposes a bounded
  compact projection (first 24 items, last 12 changes) and filters reduce the
  index, while the bridge only serializes `sourceIndex` for `code.index`
  responses.
