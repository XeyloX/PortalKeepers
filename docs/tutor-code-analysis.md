# Portable C# source analysis (v1.17.0)

`TutorCodeAnalysis` (Action `code.analyze`, MCP tool `tutor_code_analysis`)
provides read-only, bounded structural and heuristic C# source inspection
without Roslyn, Microsoft.CodeAnalysis binaries, network access or changes to
project files/progress. It is available to editors and MCP clients during
teaching and debugging.

## Report

Schema `tutor-code-analysis-1`, mode `heuristic-structural`, readOnly=true,
bounded=true, version=installed package version, summary counters, bounded
`files` and `findings`, `analysisLevels`, `alternatives`, `limitations`,
`runtimeNextSteps` and compact `items`.

Limits: 80 C# files, 512 KB per file, 4 MB total read budget, 160 findings,
24 findings and 24 types per file, 180 items. `truncated` and limitations make
any cap explicit. Only project-relative `Assets/...` paths are emitted.
Comments/strings are stripped before pattern matching to reduce false
positives; preprocessing symbols are not evaluated.

## Findings and interpretation

- Structural: unmatched braces/parentheses, type/class/base-list declarations,
  Unity lifecycle hook names, event declarations, async void syntax, method
  counts. This is not a compiler: use Unity compilation and Console diagnostics
  for definitive errors.
- Heuristic: serialized reference/struct fields without initializers, hot-path
  GetComponent-family/Find/Camera.main/Debug.Log/LINQ/allocation patterns in
  Update/FixedUpdate/LateUpdate bodies, unchecked GetComponent dereference, tag
  string comparisons, coroutine/LINQ/Instantiate/Destroy/Find patterns, and
  lexical cross-file references. Unused Unity script candidates are flagged
  only when no other scanned source references the type; scene/prefab GUID
  wiring and reflection/AddComponent usage are not scanned.
- Runtime-boundary: every finding is a review candidate. Confirm behavior with
  the Unity compiler, Play Mode, `runtime.assert`, `inspect.*` and learner
  assessment before claiming correctness or mastery. Alternatives explain a
  valid approach without auto-editing code.

## Privacy and security

Source is read locally from `Assets`; no source contents, secrets or trust keys
are printed by the report. No Roslyn/Microsoft.CodeAnalysis dependency is
bundled or required for end users. Optional dev-only Microsoft.Unity.Analyzers
used in this repo remain development tooling and are not part of the package.

## Filtering and MCP usage

`filter` is an optional 128-character substring matched against relative paths
or type names. The MCP default returns a bounded valid-JSON summary
(`compacted=true` when condensed); `detail=full` returns the full bounded
bridge report still subject to the 24,000-character MCP result cap. Empty
filtered results report zero files and a matching limitation.


## v1.30.0 teaching guidance fields

Each finding now carries concept, explanation and verification alongside the structural alternative. The mapping is deterministic by finding code (serialized wiring, async-void, hot-path lookup/camera/log/allocation, tag strings, LINQ, unused candidate, unchecked GetComponent, coroutine lifetime and instancing/destroy symmetry) with a generic heuristic fallback. Items include ;concept=;explanation=;verification= and compact/full MCP findings include the fields. These are teaching hints, not compiler proof or runtime verdicts; confirm with focused Play Mode/Unity checks.
\n## v1.31.0 corrective parser fixes (F06/F07)\n\nImplicit-private lifecycle methods (void Update()) and expression-bodied lifecycle methods are parsed separately without borrowing later cold-method bodies. Per-finding concept/explanation/verification guidance remains.

## M02 additive source-index surface (tutor-source-index-1)

`TutorCodeAnalysis` now also wraps a portable, source-only semantic index in
new dedicated files (`TutorSourceLexer.cs`, `TutorSourceSyntax.cs`,
`TutorSourceIndexModels.cs`, `TutorSourceIndexResolver.cs`,
`TutorSourceIndexReferences.cs`, `TutorSourceIndexTracker.cs`,
`TutorSourceIndexWatcher.cs`). The existing `Capture(filter)` report above
(schema `tutor-code-analysis-1`, mode `heuristic-structural`) is unchanged.

Additive public entry points on `TutorCodeAnalysis`:
`AnalyzeSourceIndex(relativePath, source)`,
`CaptureSourceIndex(filter = "", refresh = true)`,
`RefreshSourceIndex()`, `ResetSourceIndex()` and
`SourceIndexSchema = "tutor-source-index-1"`. A separate
`TutorSourceChangeTracker(rootPath, displayPrefix)` can fingerprint and
reparse files directly without Unity. See `docs/tutor-source-index.md` for
the report schema, bounded semantic rules, lifecycle/serialization rules,
change-tracking notes, limitations, tests and required package/bridge/MCP
wiring owned by prime.\n