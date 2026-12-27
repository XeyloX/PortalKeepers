# v1.37.1 overnight primary handoff

## Result

Private v1.37.1 development package only. Registered archive
`TutorTools/Releases/com.tutorstudy.editor-1.37.1.tgz` was not overwritten
(SHA-256 `18763534506a32cae702ba55be2a104b47347c4117347f1f58d6d741dc651bbf`).
No public release, version bump or v2 claim.

Branch `tutor/v1.5.0` commits:
- `c020cec` Restore inspector guidance and automatic verified progression
- `d8596a7` Add portable compatibility matrix and harness (reviewed integration of `1cc49fe` from `tutor/parallel-v1371-compat`)

Private verified package built from the combined tree:
`Library/UnityTutor/com.tutorstudy.editor-1.37.1.tgz`, 147 entries, 512370 bytes,
SHA-256 `99f361424d635b49f6ce12ff9da33bd1a2b2c59c053ff28fe3c9780bd4b96351`.
Sandbox local dependency `UnityTutorSandbox/TutorPlaytest~/212d217/package`
matches that package file-for-file (147/147, 0 differences).

## Delivered

- **Portable Inspector guidance** (`TutorVisualGuidance.cs`, editor-only,
  standalone): resolves rendered Inspector serialized-property rows and
  component headers through guarded reflection with UI Toolkit and object/action
  fallbacks. Outlines are non-interactive, non-selecting overlays; no ping is
  claimed as exact. Missing components highlight Add Component when visible;
  hidden/multi-selection/locked/disabled states report truthful fallback.
  Cleanup on selection/layout/play-mode/settings/tab/window/domain-reload.
  Manual Highlight can purposefully select a scene target and ping it.
- **Safe automatic progression** (`TutorLessonFlow.cs` + `Lessons` commit path):
  short `DONE` pulse (0.9s), one observable verified step at a time, fresh UI
  heartbeat and full ticket revalidation (developer/storage/pack id+hash/index/
  scene handle/path/target id/check/environment), durable single save, rollback
  on save failure. Review checkpoints never auto-confirm. Back pauses; Next
  resumes/skips wait; regression/busy/compiling/play-mode/scene/reload/stale/
  navigation cancels. Settings toggle "Advance verified steps automatically"
  (default on; manual Next still works).
- **Visible task hierarchy and rich guidance** (`TutorLessonGuide.cs`):
  backward-compatible newline convention in existing `Step.text` (first line
  title, following lines how-to, `Why:` line short rationale) with derived
  how-to for legacy steps. Hidden `hint` remains hidden. Structured
  `tutor-learning-view-1` adds `taskTitle/taskHowTo/taskWhy/objectiveId/
  validationIntent`, highlight resolution fields, and progress mode/state,
  preserving old fields and secrets. Compact neutral tabs/toolbar padding keeps
  task text dominant at wide and narrow widths.
- **Representative dynamic lesson** (`TutorLessonGuide.PlayerMovement`):
  Ground/Player creation, origin/height transforms, CharacterController,
  learner-written PlayerMovement script asset + attachment, Move input action
  and W binding, optional Jump/Space, review/runtime verification prompt. Live
  demo in an isolated profile on the real sandbox advanced `0 -> 1 -> 2 -> 3 ->
  4 -> 5` automatically one step at a time and stopped at the missing learner
  script.
- **Compatibility integration**: portable harness/matrix and primary real-Editor
  runs recorded in `docs/tutor-compatibility-harness.md`. Unity
  `6000.3.28f1` standalone fresh-package disposable run passed no-input 2/2,
  with-input 17/17, lifecycle PlayExit/Reload, autonomy. Unity `7000.0.0b2`
  beta disposable probe failed compilation with 20 reported `CS0619`
  obsolete-as-error diagnostics and remains outside declared/unsupported in this
  checkpoint.

## Verification evidence

- Full Unity EditMode on combined tree: **255/255 passed** (includes 11 new
  overnight regressions; previous 244 preserved; one hidden-hint assertion
  updated to check full hidden hint text while allowing independently derived
  visible navigation).
- Analyzer gate: 18 baseline UNT diagnostics, 0 new, 0 resolved.
- Offline acceptance (`verify-acceptance.mjs --skip-analyzer --skip-standalone`):
  11/11 suites/steps passed (release audit 40 archives with registered v1.37.1
  `18763534506a...` preserved; requirements 142/142; MCP offline 21; lesson packs
  4; dedicated Play Mode harness 26; fresh onboarding 8; client setup 10;
  distribution 5; fixtures 5; compatibility 5; uninstall offline 21).
- Live Windows Editor `6000.3.28f1` sandbox:
  - property exact outline verified (`rendered-imgui`; BoxCollider Is Trigger
    row) and component header exact (`CharacterController`) with real
    `capture editor_window --window Inspector` screenshots inspected;
  - missing-component Add Component outline verified visually;
  - two-object selection preserved and returned object fallback, not exact;
  - isolated dynamic lesson live auto-advance observed through steps 0..5;
  - wide 1323x930, narrow 520x760 and `DONE` pending screenshots inspected;
  - live console errors 0, warnings 0 at final check.
- Sandbox preservation: `UserSettings` restored from pre-test backup
  `sandbox-overnight-p1-20261227-034416` with 0 hash differences and 0 extra
  files after a post-restore wait; owner scene objects unchanged
  (`Main Camera, Directional Light, Ground, Player`); selection restored none;
  live in-memory state left on default/welcome (`id=none`, flow inactive) so
  owner progress files do not advance while unattended.
- Test evidence directories:
  `TutorCoordination-v132/overnight-primary-evidence/` and
  `%TEMP%/opencode/overnight-*.xml|log|png`.

## Owner manual playtest steps

1. Open `Tools > Unity Tutor > Open Unity Tutor`. The sandbox is intentionally
   left on default/welcome because owner files were restored byte-identically.
   Ask the AI tutor to resume the saved `sandbox-basic-player-movement` lesson
   (profile `local-assistant`, step 4/7) or request a fresh structured movement
   lesson using visible how-to lines.
2. Open Settings (same window) and confirm "Advance verified steps
   automatically" (default On); optionally toggle it off to compare manual Next.
3. Select `Player` in the Hierarchy. On a property step inspect the amber
   Inspector row/component outline; on a missing-component step inspect the Add
   Component outline; verify Highlight selects/reveals only on explicit click.
4. On a passing step verify the short `✓ DONE` appears and the next step follows
   after about 0.9s one at a time; use Back to confirm pause until Next or a new
   valid action; confirm review checkpoints still require explicit confirmation.
5. Run a fresh realistic movement lesson (or ask the tutor to generate one with
   visible how-to instructions) and optionally run the existing runtime
   movement verification in a disposable project.

## Remaining blockers / priorities

- Owner visual/manual playtest acceptance remains pending; no external
  acceptance claimed.
- Unity `7000.0.0b2` beta compilation requires migrating obsolete object/scene
  IDs (`GetInstanceID`, `objectReferenceInstanceIDValue`,
  `Selection.activeInstanceID`, implicit `SceneHandle` conversions); not done
  in this private v1.37.1 checkpoint. 6000.3.28f1 Windows remains the only
  verified host; macOS/Linux/2022.3/2023.x remain unverified (no versions
  installed). No public registry/licensing/security certification.
- Possible next work: EntityId/SceneHandle compatibility shim for Unity 7 after
  stable 6000.3 playtest; add a packaged MCP helper/template entry for structured
  lesson creation if owners want one-click generated lessons; broader
  multi-version disposable runs when other Editors are explicitly installed.
