# Tutor Study versioned lesson packages and drafts (M07 slice)

This document describes the standalone versioned lesson-pack import/preview/
apply service and read-only template/project-aware draft generator, now wired
into LocalBridge, MCP, the accessible Study UI and the package in v1.37.0,
with mandatory preview authorization and rollback/path hardening in v1.37.1.
Source files:

- `Assets/Editor/TutorStudy/TutorLessonPacks.cs` (+ `.meta`): package models,
  bounded validation, read-only preview, explicit approved apply, manifests and
  backups.
- `Assets/Editor/TutorStudy/TutorLessonDrafts.cs` (+ `.meta`): functional
  templates, bounded project probe, and validated draft/preview generation.
- `Assets/Editor/TutorStudy/TutorLessonPackUI.cs` (+ `.meta`): accessible
  Lesson Packs window/controller with preview-first, replacement confirmation
  and explicit post-apply reload without auto-selection.
- `Assets/Editor/Tests/TutorV137LessonsRegression.cs` and
  `TutorV137IntegrationRegression.cs` (+ `.meta`): service and bridge/UI
  regression coverage.
- `TutorialPacks/LessonPackFixtures/*.json`: representative valid, versioned,
  malformed, malicious, and conflict fixtures (repository tests only, never
  packaged).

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
    string packageJson, bool approved, bool replaceExisting = false,
    string projectRoot = null, string expectedStateFingerprint = null);

Lessons.Pack TutorLessonPacks.ToPack(Lesson lesson);
string TutorLessonPacks.Serialize(Package package, bool pretty = false);
```

`Preview` schema is `tutor-lesson-pack-preview-1`. It includes package id,
title, author, version, hashes, counts, `valid`, `portable`, `status`,
`missingDependencies`, bounded `lessons` summaries (`id`, `title`, `requires`,
`version`, `stepCount`, `objectiveCount`, `action`, `sha256`,
`existingOwner`, `requiresReplace`, `objectiveIds`), `issues`, `conflicts`,
`items`, `limitations`, and `stateFingerprint` (64-character lowercase SHA-256
state token; it never exposes absolute paths or raw file contents). Fixed
flags: `readOnly=true`, `hintsRedacted=true`, `progressMutation=false`,
`explicitApprovalRequired=true`.

`stateFingerprint` binds the canonical project-root identity, canonical
package hash, requested `replaceExisting` setting, the complete preview
decision, raw hashes of inspected managed lesson/manifest files, and safety
metadata for inspected managed directories. Unchanged inputs and state produce
the same token. Adding, removing, or modifying lesson/manifest files (even
whitespace-only), changing managed/backup directory safety metadata, or making
any inspected managed path unsafe changes the token. The token itself is a
hash, so preview JSON remains free of absolute paths.

Status precedence:

1. `invalid` - validation failed (`valid=false`); no apply is possible.
2. `blocked` - valid/portable package with blocking missing dependencies or
   conflicts at the requested `replaceExisting` setting.
3. `up-to-date` - the same package version/hash is already installed and every
   installed lesson file matches.
4. `ready` - safe to apply; all remaining actions are create/update/replace or
   explicitly approved replacement.

`Inspect` only reads `TutorialPacks/Lessons`, `TutorialPacks/LessonPacks`,
`TutorialPacks/LessonPackBackups` metadata, the built-in starter IDs, and
(optionally) package/prerequisite metadata. It never creates directories or
files, reloads lessons, selects a lesson, or touches progress.

Path containment rules apply to the project root and every existing managed
path segment (lesson files/folders, manifest files/folders, backup folders and
package backup subfolders, staging siblings). The project root must exist as a
regular directory and not be a reparse point. Relative managed paths are
validated as canonical `/`-separated segments with no empty, `.`, `..`,
rooted, backslash, drive/colon, control, or invalid filename segments, and the
resolved full path must remain inside the root. Every existing segment is
checked with `File.GetAttributes` before use: any reparse point (symlink or
junction), device entry, non-directory ancestor, or unreadable segment fails
closed. Existing lesson/manifest/original files are read as bounded regular
files (attributes must be a regular non-reparse file; bytes are streamed with a
hard cap of `MaxExistingFileBytes`; missing/unreadable/oversized files become
fatal `existing-unreadable` / `manifest-unreadable` conflicts). Unsafe paths
are reported as fatal `unsafe-path` conflicts and block apply. `Inspect` never
follows reparse links or creates anything.

## Explicit safe apply

`Apply` requirements:

- `approved=false` throws `InvalidOperationException` immediately, before any
  inspection, directory creation, or write.
- When `expectedStateFingerprint` is non-null, `Apply` recomputes the preview
  and compares the current `stateFingerprint`. Any mismatch (local managed file
  changed/added/deleted, replacement setting changed, or preview decision
  changed) throws `InvalidOperationException` containing `preview-stale`
  before classification, directory creation, writes, backups, or up-to-date
  handling. Callers must re-run preview and obtain fresh explicit approval.
  Passing `null` preserves legacy source compatibility but does not bind a
  preview; UI/MCP integration must pass the token.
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
  read as bounded regular files and copied verbatim into
  `TutorialPacks/LessonPackBackups/<packageId>/<UTC stamp>-<index>-<fileName>`
  using exclusive create-new writes after every backup directory segment is
  validated. Backup paths are returned in `ApplyResult.backups`.
- Directories are created one validated segment at a time; reparse/unsafe
  segments fail closed. Writes are precomputed and staged as dot-prefixed `.tmp`
  files adjacent to targets using create-new files, then installed with
  `File.Replace`/`File.Move`. Target paths and parent segments are revalidated
  before staging, backup, and commit, and existing targets must still match
  their captured bytes before replacement. Any exception during
  staging/backup/commit triggers rollback:
  - An existing target is restored only if its current safe regular bytes still
    equal the bytes this apply wrote; a newly created target is deleted only
    under the same check. If a target is missing, changed by another writer,
    unreadable, or became an unsafe entry, rollback leaves it untouched and
    records an `IOException` describing the changed-after-write condition.
  - Temporary files are removed safely. Newly created backups are deleted only
    when rollback completed without any rollback error. If any restore, delete,
    verification, or temporary-cleanup error occurs, every backup created by the
    failed apply is preserved for recovery.
  - When rollback has errors, `Apply` throws `AggregateException` containing the
    original failure followed by each rollback error. A clean rollback rethrows
    the original failure.
- `TutorLessonPacks` exposes internal `TestHooks` delegates
  (`BeforeCommit`, `AfterCommit`, `BeforeRollbackRestore`,
  `BeforeRollbackDelete`, plus `Reset`) guarded by
  `[assembly: InternalsVisibleTo("UnityTutor.EditModeTests")]` so offline tests
  can inject commit/rollback faults and intervening edits. They are inert in
  production unless explicitly assigned by tests, which reset them in cleanup.
- `Apply` never touches `UserSettings/`, progress files, `Assets/`, lesson
  selection, temporary lesson state, or runtime lesson state. It never calls
  `Lessons.Reload`, `Lessons.Select`, or `Lessons.SetTemporary`.
- A successful apply returns `applied=true`, `approved=true`,
  `progressMutation=false`, `reloadRequired=true`, relative-only
  `writtenFiles`/`backups`/`unchangedLessons`, and fixed `limitations`.
- Lessons from the previous package version that are absent from the newer
  package are not deleted; their files and progress entries remain untouched.
  Progress preservation relies on the existing `Lessons.Book.For` behavior,
  which keys entries by the full canonical lesson content hash and keeps old
  entries when pack content changes; a changed lesson starts at index 0/hint
  false under its new key while older entries remain stored. Objective IDs are
  preserved exactly and in order from package preview into the manifest and
  engine lesson JSON; they are metadata/ownership identity, not a progress key.
  Draft generation remains deterministic (`<lessonId>-obj-<n>`). No preview,
  blocked/stale apply, rollback, or successful apply writes
  `UserSettings/TutorLessons-v1.json`.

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
| `existing-unreadable` / `manifest-unreadable` / `ownership-ambiguous` | Local state cannot be trusted or is ambiguous (including oversized/invalid files) | No, fatal |
| `unsafe-path` | Root or any existing managed segment is a reparse point/junction/symlink, device, non-directory ancestor, or otherwise unsafe/outside-root path | No, fatal |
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

`TutorV137HardeningRegression.cs` adds focused disposable-fixture regressions
using Windows directory junctions and internal fault-injection seams for:
project-root/managed-ancestor/target-leaf/backup-directory reparse denial with
no external reads or writes; bounded oversized lesson/manifest rejection;
rollback backup preservation and `AggregateException` on restore failure;
detection/preservation of intervening edits to updated and newly created
files; clean rollback restoring originals and removing its own backups; stable
state fingerprints with stale state/replacement-flag/up-to-date/raw-whitespace
rejection and no disk or progress mutation; and exact objective-id/manifest
preservation with no hidden progress writes.

## Offline verification limits

The Unity Editor was not launched for this slice. Verification used an offline
.NET runtime harness with UnityEngine/UnityEditor shims around the actual
production `Lessons`, `ProgressStore`, `TutorTeaching`, `RuntimeChecks`, new
service files, NUnit-style tests, and a Roslyn compile check against the
installed Unity 6000.3.28f1 assemblies using a minimal NUnit signature stub.
The focused suite executed 14 tests (6 existing `TutorV137LessonsRegression`
plus 8 `TutorV137HardeningRegression`) with 14 passed / 0 failed; Roslyn
compiled all 61 `Assets/Editor/TutorStudy` sources and the relevant tests as
`UnityTutor.EditModeTests.dll` against Unity 6000.3.28f1 assemblies. Windows
directory junctions exercised reparse denial; OS policy here did not permit
creating file symlinks, so file-reparse checks are covered by the same
attribute validation path but not by a file-symlink fixture. Live Unity
EditMode execution, Unity serialization differences, UI/bridge/MCP routing,
and real-world disk/permission faults remain integration-time verification
items. `Lessons.ValidatePortable`'s existing behavior (it calls
`Lessons.Validate` on a single pack and therefore rejects a non-empty
`requires` standalone) is handled by validating a prerequisite-free clone
through `ValidatePortable` and the combined set through `Lessons.Validate`.

## v1.37.0/v1.37.1 integration wiring (implemented)

- **LocalBridge actions**: read-only `lesson.package.templates`,
  `lesson.package.preview` and `lesson.package.draft`; gated
  `lesson.package.apply` requires `approved=true`, the approved preview's
  `expectedStateFingerprint` (64 lowercase hex characters) and, for trusted
  clients, a per-client task scope `lessons`. The replacement flag must match
  the previewed setting; missing/invalid/stale fingerprints and changed payloads
  (including raw whitespace) are rejected without writes or backups and require
  a fresh preview plus fresh explicit confirmation (never auto-retried).
  Untrusted callers need local
  actions enabled plus explicit approval. Applying is blocked while Scene Fusion
  is connected; reads remain safe. Package actions do not switch the active
  developer profile, reload, select or modify progress.
- **Transport bounds**: bridge/MCP packageJson is capped at 24,000 characters
  (`LocalBridge.MaxPackageJsonChars`) so the outer request stays below the
  existing 131,072-byte request-file bound even with worst-case escaping/UTF-8;
  the Editor UI/service can validate directly up to 240,000 characters. Preview
  and draft responses are bounded projections; raw package JSON, hidden hints,
  step text and absolute local paths are excluded. Preview responses always
  carry `stateFingerprint` and the effective `replaceExisting` setting.
- **MCP**: `tutor_lesson_package` exposes `templates`/`preview`/`draft` reads
  and approval-gated `apply` (`tutor://docs/lesson-packs`), requiring
  `expectedStateFingerprint` from the approved preview and the same
  `replaceExisting` flag. On `preview-stale` it returns a bounded error asking
  for a fresh preview and fresh confirmation and never retries. `tutor_task`
  accepts capability `lessons`. `tutor_lesson_action operation=reload
  approved=true` performs the explicit post-apply reload; selection remains a
  separate action and is never automatic.
- **UI**: `StudyWindow`/`Lessons` expose a Lesson Packs button opening
  `TutorLessonPackWindow`. The controller requires a fresh preview before
  apply, binds `ApplyPreviewed` to the previewed `stateFingerprint` and
  `replaceExisting` setting, exposes a separate confirmation button when
  `requiresReplace=true`, discards stale previews and requires a fresh preview
  plus fresh confirmation (never auto-retrying), never auto-applies in
  preview/draft, and explicitly calls `Lessons.Reload()` only after a successful
  apply. Progress and selection are left unchanged.
- **Security/ownership**: `TutorSecurityPrivacy` audits pack manifests and
  backups metadata-only and reports the `lessons` task scope policy;
  `TutorCollaboration` treats apply as unsafe while connected and previews/drafts
  as safe; the service tests plus `TutorV137IntegrationRegression` and
  `TutorV137HardeningRegression` cover bridge/UI gates, redaction, explicit
  replacement/backup, stale-preview rejection, path/reparse denial, rollback
  safety, objective-id/progress preservation and no hidden progress writes.

## Evidence-aware authoring diagnostics (v1.41.0)

`TutorTeaching.Audit` keeps portability checks unchanged and adds advisory
diagnostics for authored script lessons that omit implementation guidance,
runtime verification, or a learner explanation checkpoint
(`implementation-guidance-missing`, `runtime-verification-missing`,
`explanation-checkpoint-missing`). Advisories are non-blocking, inspect only
authored step text (never hidden hints), and preserve flexible authored text,
narrative formats and custom lesson structures without forcing a teaching
schema or full parser. Setup/implementation/runtime/knowledge evidence stays
separated when lessons are assessed; review confirmation is never gameplay
proof.
