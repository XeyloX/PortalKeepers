# Tutor Study versioned lesson packages and drafts (M07 slice)

This slice adds a standalone lesson-pack import/preview/apply service and a
read-only template/project-aware draft generator. It does not edit
`StudyWindow.cs`, `Lessons.cs`, `Review.cs`, `TutorLearningPanel.cs`,
`LocalBridge.cs`, MCP tools, or global package/release metadata. Bridge, MCP, and
UI wiring remain an explicit integration contract (below).

Source files:

- `Assets/Editor/TutorStudy/TutorLessonPacks.cs` (+ `.meta`): package models,
  bounded validation, read-only preview, explicit approved apply, manifests and
  backups.
- `Assets/Editor/TutorStudy/TutorLessonDrafts.cs` (+ `.meta`): functional
  templates, bounded project probe, and validated draft/preview generation.
- `Assets/Editor/Tests/TutorV137LessonsRegression.cs` (+ `.meta`): NUnit
  regression coverage.
- `TutorialPacks/LessonPackFixtures/*.json`: representative valid, versioned,
  malformed, malicious, and conflict fixtures.

All execution is local, deterministic, and read-only unless `Apply` is called
with explicit `approved=true`. No automatic code execution, network access,
script compilation, or automatic import/apply exists in this slice.

## Package schema (`tutor-lesson-pack-1`)

Input JSON is deserialized into `TutorLessonPacks.Package`; schema, format
version, and pack version must be present explicitly (no defaults hide omitted
fields).

```json
{
  "schema": "tutor-lesson-pack-1",
  "formatVersion": 1,
  "id": "fixture-multi",
  "packVersion": 3,
  "title": "Fixture Multi",
  "author": "Fixture Author",
  "exportedUtc": "2026-12-26T00:00:00Z",
  "lessons": [
    {
      "id": "fixture-base",
      "title": "Fixture Base",
      "requires": "first-object",
      "version": 1,
      "objectives": [
        { "id": "fixture-base-obj-1", "text": "Confirm the checkpoint exists.", "step": 0 }
      ],
      "steps": [
        {
          "text": "Confirm the checkpoint object exists in the scene.",
          "kind": "exists",
          "target": "Checkpoint",
          "hint": "Look in the Hierarchy.",
          "alternatives": [],
          "value": "",
          "property": "",
          "position": { "x": 0, "y": 1, "z": 0 },
          "tolerance": 0.01,
          "expected": false
        }
      ]
    }
  ]
}
```

Rules enforced before any write:

- Raw package text: 1-240,000 characters. JSON parse errors yield `json`.
- `schema` must equal `tutor-lesson-pack-1`; `formatVersion` must equal `1`;
  `packVersion` is 1-1,000,000.
- Package id and lesson id: `^[a-z][a-z0-9-]{0,47}$`. Lesson file path is
  derived only from the validated id (`lesson-<id>.json`), never from input
  paths. Duplicate lesson ids are rejected.
- Lesson title 1-120 characters; package title 1-120 characters; author is
  optional (empty or `anonymous` when omitted) and at most 48 characters with
  no control characters or credential-like fragments; `exportedUtc` is optional
  short printable text.
- 1-24 lessons per package; 1-100 steps per lesson; 1-32 objectives per lesson.
- Objective ids match `^[a-z][a-z0-9-]{0,63}$` and are unique across the whole
  package. Objective text is 1-240 non-control characters; `step` is a valid
  zero-based index; every step must be covered by at least one objective.
- Step fields are bounded/control-character checked, and each lesson is
  converted to the real `Lessons.Pack`/`Lessons.Step` shape and passed through
  the existing `TutorTeaching.ValidatePortable` (on a prerequisite-free clone,
  then the combined set through actual `Lessons.Validate`). Unsafe targets,
  non-`Assets/` asset paths, non-`.unity` scene paths, oversized hints, and
  invalid assertion shapes therefore surface as `portable-*` issues. No second
  assertion schema is invented.
- Prerequisite (`requires`) is empty or a portable lesson id. Unknown
  prerequisites produce a blocking `missing-prerequisite` issue plus sorted
  `missingDependencies`, with `valid=true`/`portable=true` and status
  `blocked`. Cycles and self-prerequisites are invalid.
- Preview is bounded (`MaxIssues=64`, `MaxItems=48`) and redacts lesson step
  text, hint text, raw package JSON, absolute paths, and invalid input content.
  Invalid echoes become safe placeholders (`invalid`, `anonymous`).

## Preview API (read-only)

```csharp
TutorLessonPacks.Preview TutorLessonPacks.Inspect(
    string packageJson, string projectRoot = null, bool replaceExisting = false);

ApplyResult TutorLessonPacks.Apply(
    string packageJson, bool approved, bool replaceExisting = false, string projectRoot = null);

Lessons.Pack TutorLessonPacks.ToPack(Lesson lesson);
string TutorLessonPacks.Serialize(Package package, bool pretty = false);
```

`Preview` schema is `tutor-lesson-pack-preview-1`. It includes package id,
title, author, version, hashes, counts, `valid`, `portable`, `status`,
`missingDependencies`, bounded `lessons` summaries (`id`, `title`, `requires`,
`version`, `stepCount`, `objectiveCount`, `action`, `sha256`,
`existingOwner`, `requiresReplace`, `objectiveIds`), `issues`, `conflicts`,
`items`, and `limitations`. Fixed flags: `readOnly=true`,
`hintsRedacted=true`, `progressMutation=false`,
`explicitApprovalRequired=true`.

Status precedence:

1. `invalid` - validation failed (`valid=false`); no apply is possible.
2. `blocked` - valid/portable package with blocking missing dependencies or
   conflicts at the requested `replaceExisting` setting.
3. `up-to-date` - the same package version/hash is already installed and every
   installed lesson file matches.
4. `ready` - safe to apply; all remaining actions are create/update/replace or
   explicitly approved replacement.

`Inspect` only reads `TutorialPacks/Lessons`, `TutorialPacks/LessonPacks`, the
built-in starter IDs, and (optionally) package/prerequisite metadata. It never
creates directories or files, reloads lessons, selects a lesson, or touches
progress.

## Explicit safe apply

`Apply` requirements:

- `approved=false` throws `InvalidOperationException` immediately, before any
  inspection, directory creation, or write.
- Invalid packages throw `InvalidDataException`; blocked packages throw
  `InvalidOperationException`. Both leave the project byte-for-byte unchanged.
- `up-to-date` returns `applied=false`, `upToDate=true`, `reloadRequired=false`,
  no written files, and no backups. No writes occur.
- `ready` writes only:
  - `TutorialPacks/Lessons/lesson-<lessonId>.json` (pretty-printed engine
    `Lessons.Pack` JSON for the new/changed lessons),
  - `TutorialPacks/LessonPacks/<packageId>.json` (manifest schema
    `tutor-lesson-pack-manifest-1`, package version/hash, UTC apply timestamp,
    and per-lesson id/version/objective ids/file/source hash/engine-pack hash).
- Existing overwritten lesson files and an existing package manifest are first
  copied verbatim into
  `TutorialPacks/LessonPackBackups/<packageId>/<UTC stamp>-<index>-<fileName>`.
  Backup paths are returned in `ApplyResult.backups`.
- Writes are precomputed and staged as dot-prefixed `.tmp` files adjacent to
  targets, then installed with `File.Replace`/`File.Move`. Any exception during
  staging/backup/commit triggers rollback: previously existing files are
  restored from captured bytes, newly created files are deleted, temporary
  files are removed, and newly created backups are removed. Rollback errors are
  surfaced as `AggregateException`.
- `Apply` never touches `UserSettings/`, progress files, `Assets/`, lesson
  selection, temporary lesson state, or runtime lesson state. It never calls
  `Lessons.Reload`, `Lessons.Select`, or `Lessons.SetTemporary`.
- A successful apply returns `applied=true`, `approved=true`,
  `progressMutation=false`, `reloadRequired=true`, relative-only
  `writtenFiles`/`backups`/`unchangedLessons`, and fixed `limitations`.
- Lessons from the previous package version that are absent from the newer
  package are not deleted; their files and progress entries remain untouched.
  Progress preservation relies on the existing `Lessons.Book.For` behavior,
  which keeps old entries when pack content changes.

### Conflict/version matrix

| Code | Meaning | Replaceable? |
| --- | --- | --- |
| `builtin-lesson` | Target lesson id is a built-in starter lesson | No, fatal |
| `package-downgrade` | Incoming `packVersion` is lower than installed manifest | No, fatal |
| `package-content-drift` | Same package version with different canonical package hash | No, fatal |
| `lesson-downgrade` | Same lesson id from owning package with lower lesson `version` | No, fatal |
| `lesson-content-drift` | Same lesson version with different canonical lesson hash | No, fatal |
| `foreign-lesson` | Lesson id is owned by a different installed package | Yes (`replaceExisting=true`) |
| `existing-local` / `existing-path` | Unmanaged local lesson file occupies the target | Yes |
| `existing-unreadable` / `manifest-unreadable` / `ownership-ambiguous` | Local state cannot be trusted or is ambiguous | No, fatal |
| `target-not-file` | Target lesson/manifest path is a directory | No, fatal |
| `installed-file-modified` | Installed package lesson file was edited after apply | Yes; replacement restores it |
| `installed-file-missing` | Installed package lesson file was deleted (non-blocking informational conflict; file is restored on apply) | No block; apply restores |

`replaceExisting=true` is an explicit operator choice and is surfaced in
preview conflicts (`requiresReplace`/`blocksApply`) and summaries. Built-in
lessons and fatal conflicts can never be replaced; unmanaged existing files and
foreign package lessons are never silently replaced: each requires explicit
`replaceExisting=true`, and backups are created for any replaced local file.

## Templates and project-aware drafts

`TutorLessonDrafts` (schema `tutor-lesson-draft-1`) exposes:

```csharp
TemplateInfo[] Templates();
ProjectFacts ProbeProject(string projectRoot = null);
TutorLessonPacks.Package CreatePackage(
    string templateId, string lessonId = null, string author = "",
    string projectRoot = null, string prerequisiteLessonId = null);
Draft CreateDraft(
    string templateId, string lessonId = null, string author = "",
    string projectRoot = null, string prerequisiteLessonId = null);
```

All templates produce real `Lessons.Step` assertions whose kinds are accepted by
`Lessons.Validate`, `TutorTeaching.ValidatePortable`, and actual
`RuntimeChecks.Supports`. Every step gets a deterministic objective id
`<lessonId>-obj-<n>` and `objective.step` mapping, so drafts are complete,
validated packages with stable portable ids.

Built-in templates:

- `create-checkpoint`: `exists`, `selected`, `position` (Checkpoint at
  `(0,1,0)` tolerance `0.01`). Generic.
- `collider-trigger`: `component` (BoxCollider with SphereCollider alternative)
  and `trigger` expected true, default prerequisite `first-object`. Generic.
- `input-system-setup`: `package` (`com.unity.inputsystem`) and `inputSystem`.
  Generic.
- `project-tour`: bounded read-only probe of the project's `Assets/` tree and
  `Packages/manifest.json`; targets the first discovered scene (`sceneOpen`),
  script (`scriptAsset`), prefab (`asset`), and non-module package (`package`),
  falling back to checkpoint steps when no facts are available.

Project probing is pure filesystem reads: depth <=12, <=4096 files, <=512
directories, <=8 facts per category, <=32 package ids, <=64 KiB manifest,
reparse points skipped, common generated folders skipped, and only safe
`Assets/...` or package-id strings returned. Drafts are in-memory only
(`written=false`, `autoImported=false`, `progressMutation=false`,
`explicitApprovalRequired=true`). A draft may be valid/portable yet `blocked`
when an explicitly requested prerequisite is unavailable or a local conflict
requires explicit replacement; the preview reports those conditions.

## Representative fixtures

`TutorialPacks/LessonPackFixtures/` (repository test data, not packaged):

- `valid-multi-solution-prerequisites.json`: three dependent lessons, multiple
  valid solution alternatives (`BoxCollider`/`SphereCollider`), a built-in
  prerequisite and an intra-package prerequisite, objective mappings, and
  private hint sentinels for redaction checks.
- `package-v1.json`, `package-v2.json`,
  `package-v2-same-version-drift.json`: upgrade/downgrade/backup/progress
  preservation and same-version drift scenarios.
- `invalid-malicious.json`: unsafe asset target, oversized property/hint,
  credential-like author, duplicate/out-of-range objective mappings, prefix
  collision, and unmapped steps; assertions verify preview invalid/redacted and
  no writes.
- `invalid-schema-version.json`, `invalid-malformed.json`: schema/version and
  malformed JSON rejection.

Additional conflict cases (built-in collision, local unmanaged collisions,
foreign-package replacement, missing prerequisite, cycles, omitted required
schema fields) are constructed in `TutorV137LessonsRegression.cs`.

## Offline verification limits

The Unity Editor was not launched for this slice. Verification used an offline
.NET runtime harness with UnityEngine/UnityEditor shims around the actual
production `Lessons`, `ProgressStore`, `TutorTeaching`, `RuntimeChecks`, new
service files, NUnit-style tests, and a Roslyn compile check against the
installed Unity 6000.3.28f1 assemblies using a minimal NUnit signature stub.
Live Unity EditMode test execution, Unity serialization differences, UI
interaction, bridge/MCP routing, and real-world disk fault injection remain
integration-time verification items. `Lessons.ValidatePortable`'s existing
behavior (it calls `Lessons.Validate` on a single pack and therefore rejects a
non-empty `requires` standalone) is handled by validating a prerequisite-free
clone through `ValidatePortable` and the combined set through `Lessons.Validate`.

## Integration contract (for v1.36 integration owner)

This slice intentionally leaves restricted integration surfaces untouched.
To wire it into the distributed package and assistant surfaces:

1. **Package manifest**: add `'TutorLessonPacks.cs'` and
   `'TutorLessonDrafts.cs'` to the explicit `for (const file of [...])` list in
   `TutorTools/package.mjs`; their `.meta` files already exist and the script
   reads `file` plus `file + '.meta'`. Do not add test files or fixtures
   (`TutorialPacks/LessonPackFixtures` is repository test data, not packaged
   content). No other package/release metadata is changed here.
2. **Read-only preview/action**: add a bounded read-only LocalBridge action
   (for example `lesson.package.preview`) that accepts a bounded `packageJson`
   string (respect the existing 64 KiB lesson request cap or raise it
   deliberately with a matching bound) and optional boolean
   `replaceExisting`, calls `TutorLessonPacks.Inspect(packageJson, null,
   replaceExisting)`, and returns the serializable `Preview` plus
   `progressMutation=false`, `readOnly=true`. Do not expose raw package JSON,
   hints, or absolute paths in the response. Never auto-apply from preview.
3. **Draft generation**: add a bounded read-only action/resource (for example
   `lesson.package.draft`) exposing template metadata from `Templates()` and
   generating an in-memory `Draft` via `CreateDraft(...)` with validated
   template/lesson id/author/prerequisite parameters. Return the draft and
   preview; do not write, import, reload, or execute it. Keep `ProjectFacts`
   bounded and relative-only.
4. **Explicit approved apply**: add a mutating action gated exactly like
   existing approval-gated actions (for example `lesson.package.apply`) that
   requires the caller's explicit `approved=true` flag, optional
   `replaceExisting` (default false), and bounded `packageJson`; calls
   `TutorLessonPacks.Apply(packageJson, approved, replaceExisting, null)`.
   Reject `approved=false` without writing. After a successful result with
   `reloadRequired=true`, the caller/UI must explicitly invoke the existing
   `Lessons.Reload()` before selecting or displaying imported lessons; selection
   remains a separate explicit user action. Never reload or select inside
   preview/draft generation or silently on failed/blocked apply.
5. **MCP/UI**: document the new tools/resources in the MCP server and show a
   preview-before-apply flow with clear missing-dependency/conflict messages and
   replacement confirmation. Keep action allowlists, source-size limits, and
   MCP response redaction consistent with existing patterns. No automatic
   execution of generated or imported lesson content, and no network or
   credential handling is introduced by this slice.
