# Portable C# source index and continuous change tracking (M02)

This is the M02 source-intelligence slice: a System-only, compiler-free C#
source index with bounded, evidence-labelled semantic name resolution plus
content-hash change tracking. It has **no** UnityEngine/UnityEditor/Roslyn
dependency in the core (`TutorSource*.cs`, except `TutorSourceIndexWatcher.cs`
which is the Editor polling wrapper). It never claims compiler proof,
serialization behavior or runtime outcome.

## Files

| File | Role |
| --- | --- |
| `Assets/Editor/TutorStudy/TutorSourceLexer.cs` | Deterministic lexer: identifiers/literals/operators, skipped comments, char/verbatim/interpolated/raw strings, skipped preprocessor lines, token/bracket balance signals, `MaxTokens=120000` guard. |
| `Assets/Editor/TutorStudy/TutorSourceSyntax.cs` | Recursive bounded parser: namespaces (block/file-scoped), usings/aliases/static, attributes, modifiers, classes/structs/interfaces/enums/records/delegates, generics/constraints, bases, fields (multi-declarator), properties, methods, constructors/initializers, indexers, operators/conversions, events, destructors, parameters/defaults, body segments, local declarations (including `var x = new T()`), candidate usage chains, per-file diagnostics, SHA-256/bytes/lines. Caps: 192 types/file, 512 members/type, 256 type refs/member, 384 candidates/member. |
| `Assets/Editor/TutorStudy/TutorSourceIndexModels.cs` | `[Serializable]` public-field report models for `JsonUtility`, schema constants and caps. |
| `Assets/Editor/TutorStudy/TutorSourceIndexResolver.cs` | Partial-declaration merge by full name + arity, bounded source-only type resolution, base/interface chain, Unity `MonoBehaviour` transitive flag, member lookup/return type inference. |
| `Assets/Editor/TutorStudy/TutorSourceIndexReferences.cs` | Member type refs, candidate-chain resolution (local, parameter, field/property/event, nested type, base/this, events `.Invoke()`), reference dedupe/dependencies (`dependsOn`/`referencedBy`), lifecycle/serialization classification, symbol/type/file/report projection, `items`. |
| `Assets/Editor/TutorStudy/TutorSourceIndexTracker.cs` | `TutorSourceChangeTracker`: direct working-tree fingerprinting, incremental reparse, monotonic revision, change log, cached report, filtering. |
| `Assets/Editor/TutorStudy/TutorSourceIndexWatcher.cs` | `[InitializeOnLoad]` Editor-only watcher polling every 2 s while not compiling/updating/playing; calls `TutorCodeAnalysis.RefreshSourceIndex()`. `TutorSourceIndexWatcher.Enabled=false` pauses polling. Never blocks compilation or Play Mode. |
| `Assets/Editor/TutorStudy/TutorCodeAnalysis.cs` | Existing heuristic analyzer left intact; additive wrapper API only (`SourceIndexSchema`, `AnalyzeSourceIndex`, `CaptureSourceIndex`, `RefreshSourceIndex`, `ResetSourceIndex`). |
| `Assets/Editor/Tests/TutorV132SourceIndexRegression.cs` | EditMode NUnit regression tests for parser recovery, symbols/lifecycle, cross-file semantic resolution/partials, tracker and additive API compatibility. |

All new `.cs` files have checked-in `.meta` files. `TutorCodeAnalysis.cs` was
already in the package list.

## Report: `tutor-source-index-1`

Mode `semantic-source-index`, `readOnly=true`, `bounded=true`. Top-level
fields (`SourceIndexReport`, all public serializable fields):

- `schema`, `version` (set by wrapper to `LocalBridge.Version`), `generatedUtc`, `mode`, `filter`, `readOnly`, `bounded`, `truncated`
- `revision`, `filesIndexed`, `filesSkipped`, `skippedLarge`, `skippedBudget`, `totalBytes`
- `typeCount`, `symbolCount`, `memberCount`, `methodCount`, `fieldCount`, `propertyCount`, `eventCount`, `lifecycleHookCount`, `serializedFieldCount`, `diagnosticCount`
- `referenceCount`, `resolvedReferenceCount`, `unresolvedReferenceCount`, `crossFileReferenceCount`, `changeCount`
- `limitations`, `items` (bounded summary strings: `source.schema=...`, `source.counts=...`, `source.type[i]=...`, `source.reference[i]=...`, `source.change[i]=...`, `source.limitation[i]=...`)
- `files[]` (`SourceIndexFile`): `path`, `sha256`, `bytes`, `lines`, `typeCount`, `memberCount`, `syntaxBalanced`, `unterminated`, `lexTruncated`, `parseTruncated`, `usings`, `typeKeys`, `diagnostics`
- `types[]` (`SourceIndexType`): `key`, `fullName`, `name`, `ns`, `kind`, `declaringType`, `baseList`, `baseClass`, `baseTypes` (raw, order retained), `resolvedBases`, `interfaces`, `baseChain`, `attributes`, `lifecycleHooks`, `dependsOn`, `referencedBy`, `arity`, `line`, `endLine`, `declarationCount`, `memberCount`, flags (`partial`, `isStatic`, `isAbstract`, `isSealed`, visibility, `isReadonly`, `isNew`, `isUnityBehaviour`), `sourceFiles`, `members[]`
- `members[]` (`SourceIndexSymbol`): `owner`, `ownerKind`, `name`, `kind` (`method`, `constructor`, `field`, `property`, `indexer`, `event`, `enum-member`, `operator`, `delegate`), `signature`, `returnType`, `resolvedReturnType`, `modifiers`, `attributes`, `typeParameters`, `parameterTypes`, `resolvedParameterTypes`, `references` (bounded resolved target strings), `line`, `endLine`, `genericArity`, `parameterCount`, modifiers/flags (`isStatic`, visibility, `isReadonly`, `isConst`, `isAsync`, `isVirtual`, `isOverride`, `isAbstract`, `isPartial`, `isNew`, `isSealed`, `isUnsafe`, `isExtern`, `hasInitializer`), `isSerializedField`, `isEvent`, `isLifecycleHook`
- `references[]` (`SourceIndexReference`): `fromType`, `fromMember`, `file`, `toType`, `toMember`, `target`, `kind` (`base`, `interface`, `type`, `call`, `member`, `event`, declaration kinds like `field-type`, `return-type`, `parameter`, `local`, `attribute-type`, ...; unresolved candidates use `unresolved`), `confidence` (`resolved`, `inferred` for unique simple-name fallback, `unresolved`), `line`, `resolved`, `crossFile`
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
order, reads UTF-8 content directly from disk and compares SHA-256 of
content. Unchanged files keep their parsed model (no reparse). Added files
and content-modified files are parsed immediately; modified files whose
content now fails to parse still update (with diagnostics/unbalanced flag)
without waiting for compilation. Removed files leave the tracked set and
emit `removed` relative to the previous refresh; first refresh emits all
present files as `added` at revision 1 (revision 0 when nothing changed/
tracked). A refresh with one or more changes increments `revision` once for
the whole batch and increments `changeCount`/`TotalChangeCount` per change;
the persisted `changes` log keeps the last 128 entries while totals remain
accurate. Unchanged refresh keeps revision and returns `changed=false`.
Read failures retain prior entries where available and report `readErrors`
plus a limitation; missing root is safe (entries cleared with limitation,
revision unchanged if empty). Directory budget overflow is explicit via
`filesSkipped`/`skippedLarge`/`skippedBudget` and `truncated`.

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
  - `ExistingHeuristicSchemaAndAdditiveSourceIndexApiRemainCompatible`
- Existing `TutorV117Regression`/`TutorV131RemediationRegression` code-analysis
  tests are untouched and must remain passing.
- Unity was deliberately **not** launched in this worker (shared-editor
  policy). Local verification used a temporary .NET 11 console harness in
  `C:\Users\itays\AppData\Local\Temp\opencode\sourceindex-harness` that
  compiles the pure `TutorSource*.cs` files plus `TutorCodeAnalysis.cs`
  against minimal Unity/LocalBridge stubs and executes (a) self-tests (92
  checks) and (b) the NUnit regression class through a tiny NUnit stub.
  Also parsed all 103 `Assets/**/*.cs` files (including new sources):
  0 diagnostics, 0 unbalanced, 0 truncated. This is not a substitute for
  the Unity EditMode run.

Prime/CI commands to run on the coordinated Unity copy:
- Unity EditMode tests filtered to `TutorV132SourceIndexRegression`,
  `TutorV117Regression` and `TutorV131RemediationRegression`.
- Existing package/MCP checks after wiring (`node TutorTools/test-mcp.mjs`,
  analyzer/package gates) as required by project policy.

## Integration changes required from prime (not edited by worker)

Worker owns only `TutorCodeAnalysis.cs` (additive) and the new `TutorSource*`
files/tests/docs/metas. Shared files owned by prime were not modified:

1. `TutorTools/package.mjs` fixed source list (line ~29 array of file names)
   must add all new files: `'TutorSourceLexer.cs'`,
   `'TutorSourceSyntax.cs'`, `'TutorSourceIndexModels.cs'`,
   `'TutorSourceIndexResolver.cs'`, `'TutorSourceIndexReferences.cs'`,
   `'TutorSourceIndexTracker.cs'`, `'TutorSourceIndexWatcher.cs'`.
   Otherwise packaging will compile `TutorCodeAnalysis.cs` without its
   additive dependencies (its existing analyzer paths still compile, but
   wrapper API will fail). Ensure the new `.meta` files are handled by the
   package/verification flow consistently with existing `.cs` files.
2. Optional bridge exposure (for MCP/editor consumers): `LocalBridge.cs`
   currently only maps `code.analyze` → `TutorCodeAnalysis.Capture(target)`.
   To expose the index read-only, add response fields (e.g.
   `public TutorStudy.SourceIndexReport codeIndex;` and
   `public TutorStudy.SourceIndexChangeBatch codeChanges;`), read-only
   action(s) such as `code.index` (capture with filter + refresh) and
   `code.index.refresh` (refresh only) to the allow-list/case switch, and
   preserve no-write/read-only classification. Do not change existing
   `code.analyze` response semantics. Then update `TutorTools/tutor-mcp.mjs`
   (tool definition, dispatch, compact/full serialization and
   `tutor://docs/code-analysis` resource text) and `TutorTools/test-mcp.mjs`
   assertions; note default serialization of the full index can be large, so
   prefer bounded summary/`items` + filters or a dedicated compacted view.
   Keep the existing `tutor_code_analysis` behavior/schema unchanged.
3. `TutorTools/tutor-mcp.mjs` `tutor://docs/code-analysis` resource is
   currently hardcoded summary text in `TOPICS['code-analysis']`; update it
   to mention the additive `docs/tutor-source-index.md` / source index and
   continuous tracker after bridge wiring, respecting the 12k MCP docs cap.
4. `TutorTools/remediation-ledger.json` and
   `docs/tutor-remediation-checklist.md` M02 row/audit section are prime-owned;
   update only after Unity EditMode verification and external review.
5. Any new architecture/design note or package version bump is prime-owned.

## Known follow-ups (bounded scope)

- Resolver does not read `.asmdef`/compiled assemblies or skip excluded
  directories (e.g. `Library`, `Temp` are outside `Assets` when rooted at
  `Application.dataPath`, so the wrapper only walks Assets C#). Package/
  Plugins code under Assets is indexed as source; external types remain
  unresolved.
- Preprocessor branch selection is not evaluated; diagnostics are
  best-effort recovery signals, not compiler errors.
- Full-index serialization may exceed MCP result caps; prime should decide
  filtering/summary strategy for bridge/MCP exposure.
