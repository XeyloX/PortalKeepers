# Unity Tutor

Editor-only local bridge for Portal Keepers. Unity 6000.3.28f1.
Implementation: Assets/Editor/UnityTutorPing.cs and UnityTutorTools.cs.
No network service or third-party package required.

## COS command protocol

Use the approved /portalkeepers workspace. Write a UTF-8 JSON command to a
temporary file inside Library/UnityTutor, then atomically rename it to
tools.request.json. Do not overwrite a pending request. Every command must have
a unique alphanumeric/hyphen/underscore id (max 80 characters). Read <id>.json
for the response. Library is ignored by Git. Only one command is pending at a time.

Legacy asset ping protocol remains available: highlight-click.request, with
four lines: request ID, Assets-relative path, duration in seconds, true/false
taskbar flash. Results: ping.result. Existing highlight.request and ping.request
are still accepted. Default manual README ping is 20 seconds.

## Actions

| Action | Additional fields |
| --- | --- |
| status / selftest | none; selftest reads Player, Ground, README and logs |
| hierarchy / marker | target (unique name or Parent/Child), seconds, flash; marker label optional |
| inspector | target, component, property (serialized property path), seconds, flash |
| cancel | none; stops both guide and asset ping |
| validate / lesson | steps array (see below); lesson opens the shared Unity Tutor panel |
| lesson.status / lesson.clear | none |
| snapshot / monitor.start | target, optional component name |
| monitor.stop | none; monitor.json updates twice per second while active |
| console | optional kind (Log, Warning, Error, Assert, Exception) |
| capture | kind: scene, game or inspector; requires requested tab focused and visible |
| play | kind: start, stop, pause, resume, step; start refuses dirty scenes |
| play.reload | kind: status, fast or default; changes require approved=true and clean Edit mode |
| primitive | kind: Cube, Sphere, Capsule, Plane etc; label, position, scale |
| material | path (new .mat under Assets), color (r/g/b/a) |
| material.apply | target, path (existing material) |
| prefab.create | target, path (new .prefab) |
| prefab | path (existing prefab), position |
| import | source filename staged in Library/UnityTutor/imports, path (new Assets destination) |

Example: {"id":"player-guide-1","action":"hierarchy","target":"Player","seconds":20,"flash":true}

Example: {"id":"check-1","action":"validate","steps":[{"label":"Player exists","kind":"object","target":"Player"},{"label":"Correct height","kind":"position","target":"Player","vector":{"x":0,"y":1,"z":0},"tolerance":0.01}]}

Supported checks include object, component, componentAbsent, componentEnabled,
asset, folder, scriptAsset, script, position, rotation, scale, property, mesh,
tag, layer, active, selected, selectedAsset, parent, prefabInstance, sceneOpen,
sceneSaved and manual. Use expected="true"/"false" for active/componentEnabled,
tag or layer name for tag/layer, parent hierarchy path (empty for root) for parent,
and an Assets-relative path for prefabInstance. For scriptAsset, target is the
script path and expected is the optional compiled MonoBehaviour type name; script
checks require target object, component type, and expected exact script asset path.
Checks verify resulting state, not individual menu clicks. Property checks compare supported serialized scalar values with expected
(string). Lesson checks are live, not historical proof of completing a task.
Close the Unity Tutor panel without deleting lesson progress; reopen it from Tools > Unity Tutor > Open panel.

## Safety and limitations

- Read-only inspection by default; asset/scene changes need an explicit action.
- New assets never overwrite existing assets. Scene changes use Undo and are
  not automatically saved. Asset creation itself is persistent.
- Import is local staging only, not asset store search or internet downloading.
- Inspector highlighting depends on Unity exposing a matching serialized
  property identifier; NOT_VISIBLE means no control was found. Hierarchy and
  legacy Project asset highlights cancel on clicking the target.
- Screen capture is explicit and only works on the focused Unity editor tab.
  Never captures the entire desktop. The screenshot resides in Library.
- Console returns up to 200 messages observed since this domain loaded, not
  full historical Console contents or guaranteed compilation diagnostics.
- Runtime monitor exposes Transform, Rigidbody/CharacterController velocity,
  and visible serialized fields, not arbitrary private C# state. Monitor and
  lessons survive script domain reload via SessionState.
- Play transitions report REQUESTED; query status to confirm actual state.
- Portal Keepers uses Fast Play mode (domain reload disabled, scene reload enabled).
  This does not skip recompilation or script-change domain reloads. Runtime static fields
  and static event subscriptions need explicit reset/cleanup as new gameplay systems are added.
  The bridge clears session logs and transient guides at Play boundaries and cancels active input probes.
  Use play.reload with kind default and approved=true to restore both reloads when investigating state leakage.
- A new guide supersedes an existing guide; no simultaneous guide queue.
- Do not claim runtime success without matching response evidence.

## Guided action queue (single-window presentation)

Implementation: UnityTutorQueue.cs and UnityTutorTools.cs (TutorLessonWindow). Queue commands
can use queue.request.json instead of tools.request.json (same atomic staging
rules). This avoids old assemblies consuming new commands before a refresh.

Actions: queue.start, queue.status, queue.next, queue.back, queue.repeat,
queue.cancel, queue.selftest. queue.start accepts a queue array and optional flash.
Read queue.json for live step state; the per-command result also contains queueState.

Each queue item has text, mode, advance, and optional anchor, target, component,
property and check. Modes: message, asset, hierarchy, inspector, marker.
Anchors: cursor, hierarchy, project, inspector, scene. Advancement:

- click: left click the highlighted asset or hierarchy object, or manually Next.
- manual: use the visible Next button after carrying out the instruction, or Finish on the last step. Validated steps cannot be bypassed by these buttons. AI review checkpoints still require review.
- validate: automatic when a check changes from false to true, including after a
  script reload or while Unity is unfocused. Set autoSkip=true to skip already
  satisfied checks. Omit advance entirely to default to validate + autoSkip
  when check/checks are supplied, otherwise manual. Explicit manual stays manual.
  Author explicit checks for tags, script attachment, saved scenes, and Inspector
  edits instead of relying on instruction-text interpretation.
- newObject: detects a new matching scene object not present when the step began.
  check.target is the object name; optional check.component and check.expected
  are component type and mesh name.

Example:
{"id":"plane-walkthrough","action":"queue.start","flash":true,"queue":[{"text":"Right-click in the Hierarchy, hover over 3D Object, then click Plane.","mode":"message","anchor":"hierarchy","advance":"newObject","check":{"target":"Plane","component":"MeshFilter","expected":"Plane"}},{"text":"Click the new Plane.","mode":"hierarchy","target":"Plane","anchor":"hierarchy","advance":"click"}]}

The message step covers the full native menu path; individual native menu hover
and click events are not claimed. All instruction modes, live checklists, hints,
current/expected values, and Back/Repeat/Next/Finish/Cancel controls now share
the existing grey, dockable Unity Tutor EditorWindow. No separate native white
popup or Scene View instruction box is shown. Hierarchy, Project, Inspector and
Scene marker highlights remain independent of the instruction panel. The window
is not repositioned automatically; the learner can dock, move, resize or close it.
Tools > Unity Tutor > Open panel (and the existing Lesson and Queue/Open panel
menus) reopen the same window. Queue state is retained through script reloads
via SessionState; terminal results are restored from queue.json. A new standalone
highlight cancels the queue. The legacy anchor field and floating response field
are retained for protocol compatibility (floating is always false).
Manual docking, resizing and readability require live visual acceptance.
## Tutorial packs (v0.6)

Versioned lesson packs are data-only JSON files in TutorialPacks/. Each contains
an id, title, and steps. The automatic steps have advance=validate, autoSkip=true,
and one check or checks (all must pass). The final step must have advance=review.
Passed setup steps skip automatically, and all conditions are checked again at
the final checkpoint. Failure details and optional hints appear in the queue.
Supported additional checks: rotation (local Euler angles, tolerance in degrees),
mesh (shared mesh name), script (target, component name, expected asset path,
enabled), sceneSaved (active scene path, edit mode and not dirty).

Use pack.request.json with the same atomic staging rules as the queue:
{"id":"movement-setup-run-1","action":"pack.start","pack":"movement-setup","flash":true}

pack.status returns queue state. pack.selftest validates the movement pack's
schema, current prerequisites and negative cases. Active pack progress is saved
in Library/UnityTutor/active-pack.json and restored on domain reload or restart.
Each AI checkpoint writes Library/UnityTutor/reviews/<run-id>.json, including
the completed checks, scene, Player snapshot, script path/hash and review prompt.
The checkpoint cannot be skipped using Next. ChatGPT must independently review
the current state, then send pack.reviewed with target=<run-id> and text=<actual
review evidence>. This rechecks the prerequisites before acknowledging review.

Request ChatGPT review in the Unity Tutor panel copies a prepared prompt. If the user
has configured the exact conversation URL using Tools > Unity Tutor > Set review
chat URL from clipboard, it also opens that chat. The URL stays in EditorPrefs,
not source control. The user must send the copied message: the bridge cannot
initiate a ChatGPT turn or receive live AI feedback by itself. No network
requests or browser input automation are performed by the plugin.

Current pack: movement-setup. It stops before the first C# movement exercise;
do not invent later setup or implement gameplay code on the learner's behalf.

Stage 1.3 pack: keyboard-movement-setup. Reuses the existing
Assets/InputSystem_Actions.inputactions asset. New checks:
inputSystem (compiled ENABLE_INPUT_SYSTEM), moveAction (expected asset path,
Player/Move Value Vector2 action and WASD composite), playerInput (target
GameObject, expected exact asset path, one enabled component, Player default
map, Keyboard&Mouse scheme, Invoke C Sharp Events behavior). The pack stops
before C# polling of the Move action. It does not edit input bindings, scene
objects or learner code. Actual keyboard input and movement require a separate
runtime test after the coding lesson.

## Runtime input probes and focus policy (v0.7)

Only run a test without user focus when every required observation is available
without focus, and the method has been verified for that environment. A simulation
test is not a physical keyboard, OS routing, visual or camera verification.
If a probe is inconclusive, do not mark the test passed.

After explicit authorization, start a clean, disposable Play session with the
existing play command and confirm it is playing. Send:
{"id":"movement-probe-1","action":"input.test","kind":"keyboard-movement","target":"Player","expectedSpeed":3,"approved":true}

Poll the same response file until terminal (RUNNING is not a result). The
probe tests idle, W/A/S/D, normalized W+D, and released using a temporary
virtual keyboard and mouse paired only to the active PlayerInput. It validates
both Move values and world displacement per game second, with at least five
game frames per measurement. It uses a temporary clone of InputSettings,
restores settings and device pairing where possible, removes its devices,
and has a 45-second timeout. No operating-system keys are sent. It reports
foreground observation for each phase; only all-background observations
establish that this particular probe works without focus. Always stop the
disposable Play session, verify Edit mode and the script hash, and check
console errors. On failure, interrupt with input.cancel and stop Play mode.
Never use this probe in an existing user-owned gameplay session.

For a focus-dependent test, first pause the test workflow and ask the user to
approve and focus Unity (Game tab for gameplay). Do not send any OS input,
capture, or run the focus-dependent portion before approval. After the user
responds, send:
{"id":"focus-game-1","action":"focus.wait","kind":"game","approved":true}

Without approved=true the command returns NEEDS_APPROVAL. Otherwise it checks
for actual foreground Unity and the requested window (game or editor) for
up to 10 seconds, without stealing focus. Poll the response until OK or
FOCUS_TIMEOUT. Recheck focus immediately before and throughout any physical
input or capture. Abort safely and release keys on focus loss. A timeout
means no test ran; report it and request another opportunity. A focus check
does not itself run any test. The assistant must execute the approved test
after the focus gate passes. status now includes focused and gameFocused.
input.cancel cancels an active probe or focus wait.

### Verified runtime measurement (2026-11-30)

Input and displacement sampling now run in a temporary PlayerLoop callback
after gameplay Update, rather than EditorApplication.update. The editor
loop owns the timeout, completion report and cleanup. This avoids reading
the editor's input state instead of the game's input state.

Verified in Unity 6000.3.28f1, Input System 1.20.1, SampleScene, on the
working tree based on commit 8e9c0d2:

- v07-gameloop-live-1-probe.json: 7/7 movement cases passed in foreground.
- v07-gameloop-background-1-probe.json: 7/7 cases passed with no foreground
  observed during any phase. W/A/S/D measured 3 units/game-second;
  W+D measured 2.121 on each horizontal axis; idle and released were zero.
- Both sessions returned to clean Edit mode and reported zero captured
  console errors. PlayerMovement.cs hash was unchanged; the background
  run also verified the saved scene file hash was unchanged.
- v07-live-1-deny.json and v07-live-1-focus.json: permission requirement
  and 10-second focus timeout verified.

These response files are local Library/UnityTutor evidence, not committed
test assets. Background virtual keyboard movement is now runtime-verified
for this configuration. This does not verify real keyboard routing,
visual output, arbitrary input actions, other gameplay systems, or future
Input System configurations. Use the approval/focus fallback whenever
the required observations cannot be collected reliably in the background.

### Checklist-based guidance (2026-12-03)

Validation groups now show every check in the Unity Tutor panel, including current and
expected values when available. Author independent checks in Inspector order;
use human-readable labels and serialized property paths only for targeting.
All incomplete visible fields on the selected object are outlined together.
Collapsed or off-screen fields are reported as such; parent outlines are
fallback guidance, not exact matches. The existing validators, pack review
and gameplay probe contracts remain unchanged. Tutorial Framework 5.0.4 is
pinned for IMGUI rectangle resolution, not masking; the Tutor owns non-picking
outlines and clears them when guidance ends. Unity MCP remains an optional
isolated evaluation dependency, not a production dependency.

Run UnityTutor.EditModeTests in the Unity Test Runner for regression checks.
Visual Inspector acceptance and gameplay input probes are separate checks.

### Automatic lesson authoring

Use a concrete check for each observable outcome. Omit advance to select automatic validation when a check is supplied. For example, use tag with target Player and expected Player, scriptAsset with the C# asset path, script with the target object, component type and exact script path, and sceneSaved with the scene asset path. Queue status exposes continueLabel and canContinue for normal steps. Never mark these detectable actions manual merely because their instructions are written as text.


### Optional official Pipeline diagnostics (2026-12-11)

Unity Tutor remains the primary learning bridge; the optional Node 18+ host-side
adapter at `TutorTools/pipeline.mjs` uses the official Unity CLI and the project's
existing `com.unity.pipeline` package for read-only readiness and diagnostics.
No gameplay code, lesson state, scene, package version or Editor preference is changed.
Run from a checkout containing the Tutor; the adapter pins every invocation to
that checkout's canonical project directory and refuses missing/ambiguous targets.

```powershell
node TutorTools/pipeline.mjs --self-test
node TutorTools/pipeline.mjs status
node TutorTools/pipeline.mjs status --wait
node TutorTools/pipeline.mjs evidence
```

The default checks Pipeline status, Editor lifecycle and actual Console status.
`--wait` explicitly requests a bounded 20-second readiness wait; subprocesses
have a 35-second deadline. `evidence` additionally reads last compilation and
last test status where supported. Unknown output schemas, no CLI, missing
Pipeline, wrong project, dialogs and compile errors are never treated as clean.
A clean report is only an observation, not a build/test receipt for changed
source. A historical completed test does not verify today's code. The adapter
never starts Play mode, triggers compilation, runs tests, changes background
settings, clears logs, installs packages, or automatically falls back to a
mutation through another backend. The Tutor's existing file bridge, focus gates
and probes are unchanged and remain available when appropriate.

For actual compile/test work, inspect the installed package's Documentation~
for its version, discover supported commands, use `unity recompile` pinned to
this checkout, check compilation diagnostics, and only then run the required
filtered Unity Test Runner tests. Do not trust results from old assemblies.
Use versioned temporary test source outside Assets with supported Pipeline
script-run/dry-run commands when appropriate, rather than adding a permanent
probe for every new check. Explicitly authorize any runtime operation and
restore disposable sessions. Never change the learner's saved gameplay.

Upstream guidance: [Unity CLI](https://github.com/Unity-Technologies/skills/tree/47a7723ca7f8d4e8fccd26eeb9bb98ab29716ae3/skills/unity-cli),
[Unity Pipeline](https://github.com/Unity-Technologies/skills/tree/47a7723ca7f8d4e8fccd26eeb9bb98ab29716ae3/skills/unity-pipeline).
The adapter's self-test uses deterministic mock CLI results; actual CLI/package
compatibility and visual/runtime behavior require a live Editor acceptance check.

## Unattended checks and recovery

From the project root with the editor open, use Node on a local filesystem
supporting hard links. Run one client at a time. Commands target the local
Library/UnityTutor folder. No browser or desktop focus switch is needed.

```sh
node TutorTools/check.mjs selftest
node TutorTools/check.mjs bench
node TutorTools/check.mjs suite --disposable
node TutorTools/check.mjs run path-to-command.json
node TutorTools/check.mjs recover job-UUID
node TutorTools/check.mjs diff job-UUID job-UUID
node TutorTools/check.mjs replay job-UUID
```

- selftest expects clean Edit mode in SampleScene. Four expected ERROR
  responses test invalid or unsafe requests. It also checks the scene, API,
  lesson pack and duplicate suppression. The pack self-test selects the
  replacement collider checks once Player has a CharacterController.
- bench compares three separate reads with a single snapshot.multi request
  in a stationary scene. It compares the shared fields and prints wall time.
- suite --disposable starts and stops fresh Play sessions for switching.json,
  plate.json and progression.test. It requires the Stage 2.11.5 scene, waiting
  labels, controls and gameplay changes. Earlier checkouts can fail these
  assertions. It never saves the scene. Allow roughly a minute. Each session
  alters runtime state. Stop on failure and examine the result ID.
- run reads a JSON command. The runner assigns a fresh ID and publishes a
  complete request without overwriting a pending command. IDs go to stderr.
  For job- IDs the editor claims each once before dispatch. Retain .claim,
  .request and .json evidence together in Library. recover reads the result
  without resending. Missing or RUNNING after interruption means uncertain.
  Inspect current state before any retry. Never automatically repeat writes.
  replay explicitly reissues only a recorded input.sequence with a new ID
  in Play mode. No physical keyboard events are recorded.
- cancel-test requires a disposable, idle Play session. It interrupts a
  simultaneous two-key sequence. Use input.cancel to stop a running sequence.
  Play exit and assembly reload cancel sequences. Restart from a fresh scene
  after interruption. The runner never resumes held keys.

### Read-only commands

| Action | Fields and scope |
| --- | --- |
| snapshot.multi | targets array of 1–16 unique scene paths or names, optional component filter. Includes enabled flags and agent waiting state. diff compares two saved results with the same targets. |
| diagnostics | Unity version, frame and active sequence ID. elapsedMs measures editor work only. |
| audit.scene | Loaded scene objects including inactive children, missing scripts and broken visible MonoBehaviour references. Reports up to 100 findings. Unassigned fields with zero instance ID are excluded. |
| api.inspect | component type name, optional property member name. Reports loaded Component types and public member counts. Check counts before relying on a method. |
| capture.background | kind game or scene. Renders the main or Scene camera into a temporary texture, width 960. Excludes editor chrome and screen-space overlay UI. PNG stays in Library. |
| runtime.assert | Play mode read action. steps array of 1–100 non-manual checks. Portable kinds are movement, grounded, navigation, waiting, exists, object, selected, active, component, componentAbsent, componentEnabled, enabled, trigger, position, rotation, scale, tag, layer, parent, prefabInstance, script, mesh, property, asset, folder, scriptAsset, saved, sceneSaved, sceneOpen, package and inputSystem. Project checks remain available on this project. Any failed check returns FAIL; unknown kinds return a failed check with a clear detail and invalid bounds return ERROR. |

### Virtual input

Use action input.sequence, approved true, target Player and phases.
Each phase holds the listed Input System keys and sends one optional dx/dy
mouse delta. An empty keys array releases previous keys. duration is 0.05–5
seconds, up to 64 phases and 25 seconds total. An optional until array ends
the phase early when all conditions pass, failing on timeout. assertions
are sampled at phase end. Results include individual evidence. The runner
clones InputSystem.settings rather than editing the persistent asset. It
restores paired devices and the control scheme when available, removes its
virtual keyboard and mouse, restores original settings and hide flags,
destroys the temporary clone and restores background and auto-switch settings
on completion, failure, timeout, cancellation, Play exit or assembly reload.
Cleanup problems are reported in the result.

Portable generic kinds also cover exists/object, selected, active,
component, componentAbsent, componentEnabled/enabled, trigger, position,
rotation, scale, tag, layer, parent, prefabInstance, script, mesh, property,
asset, folder, scriptAsset, saved/sceneSaved, sceneOpen, package and
inputSystem. Boolean kinds take expected true or false; component checks take
component and optional alternatives. property reads a serialized field using
component, property and expected. Asset and script checks use Assets/ paths.
Invalid bounds return ERROR and unsupported kinds return a failed check. Each
response check contains label, passed and detail; passes start with Verified - .

In addition to the portable checks, movement compares the current position
with the sequence start baseline or an explicit nonzero vector. distance sets
the minimum movement; otherwise a positive expected number is used and
defaults to 0.1 metres. Tolerance is finite slack at the minimum, and a positive
maxDistance adds an upper bound. Stayed values false, none, no, still,
stationary, stay, staystill, notmoved, didnotmove, nomove or unmoved require
displacement within maxDistance when positive or tolerance otherwise. grounded
requires an active enabled CharacterController. navigation accepts a
NavMeshAgent expected boolean, states such as onNavMesh, moving, stopped,
complete or partial, a numeric remaining distance or distance as the maximum
remaining distance. waiting reads a live enabled on-mesh agent's stopped state.
Each boolean takes
expected as a boolean string. billboard checks visible TMP alignment within
tolerance in degrees. orbit checks Main Camera rotation beyond tolerance since
sequence start. Unsupported kinds return a failed check. doorOpen checks
collider, renderer and NavMeshObstacle together. See switching.json and
plate.json for executable examples.

### Local Tutor Study bridge

Tools > Unity Tutor > Local checks this session enables only read-only actions
in Library/TutorStudy/request.json. Tools > Unity Tutor > Local actions this
session is a separate session toggle for mutating actions. Both default off.
The request file is at most 8192 bytes with a fresh 32-character hexadecimal
ID and no reparse points. The response is written atomically to the same ID
with a .json extension and includes readsEnabled, actionsEnabled, busy and
supported flags.

Read-only actions are status, project, selected, timing, frames, catalog,
lesson.current, check, navigation, runtime.assert and input.status.
lesson.current reports the selected or next incomplete lesson, progress and the
current step without writing progress. Every response includes tutorVersion
and projectPath; status also lists capabilities. runtime.assert requires
Play mode and 1–100 non-manual checks. Portable kinds are movement, grounded,
navigation, waiting, exists, object, selected, active, component,
componentAbsent, componentEnabled, enabled, trigger, position, rotation, scale,
tag, layer, parent, prefabInstance, script, mesh, property, asset, folder,
scriptAsset, saved, sceneSaved, sceneOpen, package and inputSystem. Kinds are
matched without regard to case.
Inputs outside the limits, non-finite values, manual checks and invalid
requests return ERROR. Failed checks return FAIL with individual evidence.
input.status reports supported, busy, the latest status and checks. It returns
UNSUPPORTED when the optional Input System integration is unavailable. It is
available when either local checks or local actions are enabled.

Mutating actions are only input.sequence (alias input.start) and input.cancel.
They are rejected while local actions are disabled. Starting requires approved
true, target naming one PlayerInput or default Player, and 1–64 phases. Each
phase has keys, duration 0.05–5 seconds, optional dx/dy mouse delta, optional
assertions sampled at phase end and optional until polled every 80 ms. Up to
25 seconds total. Key names use the Input System Key enum other than None, at
most 64 per phase. Mouse deltas must be finite and at most 10000 in magnitude.
The runner uses one active PlayerInput with exactly one paired keyboard and
mouse and dynamic input updates, adds virtual devices, switches to them and
queues key edges and mouse deltas. It clones InputSystem.settings and restores
original devices, scheme, settings, hide flags, background and auto-switch
state and removes virtual devices on completion, failure, timeout, cancel,
Play exit or assembly reload. Cleanup issues are reported. Without Input
System, input.status reports UNSUPPORTED and start/cancel return ERROR.
Starting a sequence answers RUNNING and writes the final OK, FAIL, ERROR or
CANCELLED response to the same ID. input.status does not start input. A busy
or unapproved start returns ERROR. Cancelling an idle runner returns OK Idle.

Files are claimed by renaming request.json to claim-<guid>.tmp and classifying
to read-<guid>.tmp or act-<guid>.tmp. Only a recent read claim (at most ten
minutes) can resume, one per poll and only while local checks are enabled. A
read claim can never execute a mutating action. Abandoned claim and act files
are deleted and never resumed or replayed. Mutating requests must be submitted
again explicitly with a fresh ID. Local bridge actions are separate from the
project-specific Library/UnityTutor bridge.


## Smart checks and Live Watch

From the project root, use `node TutorTools/smart.mjs plan` for a read-only
preview. It hashes tracked and unignored files in Assets, Packages,
ProjectSettings and TutorTools. It includes staged and unstaged content
and compares the working files to the last successful local run. The
affected list follows serialized GUID references through text assets,
materials, scenes and prefabs. It cannot infer dynamic loads or all C#
dependencies. Scenario selection uses conservative explicit rules.

- `node TutorTools/smart.mjs run --disposable` waits for a clean editor,
  checks the scene and runs selected scenarios in disposable Play sessions.
  Save changes first. Shared, unknown, new and deleted files select the
  full suite. PuzzleDoor and PressurePlate select plate. PortalTrigger,
  EnergyCrystal, NotificationHUD, InteractionSwitch and Portal.prefab
  select progression. Scenario JSON edits select that scenario. No changes
  means an audit only. Unsaved source buffers are invisible to the scan.
- `node TutorTools/smart.mjs full --disposable` forces all three scenarios.
  Use this after external changes, before releases or whenever uncertain.
  The same Stage 2.11.5 prerequisites as the unattended suite apply.
- `node TutorTools/smart.mjs status` shows completed scenarios and whether
  the saved pending run matches the current files. Rerun with run to resume
  after the last completed scenario. Incomplete scenarios start in fresh
  Play mode. Held keys never resume. Evidence is kept locally under
  Library/UnityTutor/smart-v1.json. Deleting Library resets this history.
  If the Node process crashes, check the PID in smart.lock, confirm no
  runner is active and return to Edit mode before removing the stale lock.
- `node TutorTools/smart.mjs review` offers line-specific questions about
  common per-frame patterns. This is a lightweight text scan. Confirm the
  code path before changing code. `node TutorTools/smart.mjs test` runs
  the planner checks without touching Unity.

Open Tools > Unity Tutor > Live Watch, select a scene object and optionally
pin it. In Play mode, inspect velocity, grounded state and up to 64 simple
project fields. The bridge action watch.fields accepts a target. Both read
declared fields directly without calling gameplay property getters. Strings
and collections are excluded. Scene guides are opt-in. Cyan shows forward,
green shows velocity scaled by 0.4, yellow shows the current navigation path
and magenta shows world-aligned trigger bounds. Closing the window removes
the guides. No scene objects are created or saved.

## Practice and diagnostics

Open Tools > Unity Tutor > Open panel and choose Practice. Five questions
cover control transfer, plate occupancy, interaction direction, displacement
and jump buffering. Each offers two optional hints and an explanation after
a correct answer. The first-try score excludes answers reached with hints.
Progress is saved after each action in UserSettings/TutorPractice-v1.json.
Returning to Lesson leaves the practice checkpoint intact. This practice
deck keeps its own local progress.

Live Watch scene guides also show an interaction ray with its first hit,
a grounded-state disc and an orange walk-jump estimate. The estimate assumes
constant forward walk speed, the current jump height and gravity, a level
landing and no collisions. It is illustrative. The ground disc shows the
controller base and its most recent grounded flag.

Run commands from the project root with the editor connected.

- `node TutorTools/check.mjs lab` runs isolated practice and action-conversion
  checks and lists prefab overrides. The audit.prefabs command reads loaded
  scene instances. It counts structural overrides and lists up to 15 property
  paths per root, with 150 lines total. Missing prefabs fail the audit.
  Overrides can be intentional. No apply or revert occurs.
- `node TutorTools/check.mjs profile 3` samples 1–8 seconds of unpaused Play
  mode. profile.sample records up to 4096 observations. Frame times and
  main-thread times are milliseconds. Heap size is managed MiB, allocations
  are mean bytes per observed frame and collections count generation zero.
  A counter value of -1 means unavailable. These measurements include Editor
  activity and can miss frames. Use matching workloads and focus conditions.
- `node TutorTools/check.mjs history` compares the last ten samples for
  the latest scene and Unity version from Library/UnityTutor/profiles.jsonl.
- `node TutorTools/smart.mjs analyze` builds the optional local Roslyn tool
  with a .NET 10 compatible SDK. Build output stays under Library/UnityTutor.
  It parses Assets/Scripts, maps project type names and flags possible
  repeated lookups, unmatched event handlers and input timing issues.
  Name matching is approximate. Check conditional paths and actual binding
  before changing code. Use analyze --test for the small fixture.
- `node TutorTools/smart.mjs run --disposable` now includes the prefab audit.

### Gameplay takes

In a disposable Play session choose Tools > Unity Tutor > Record gameplay
(12 seconds) and focus Game within ten seconds. The recorder samples only
the Player actions Move, Jump, Sprint, Interact, Next and ToggleFollow, plus mouse Look.
It maps movement to discrete keyboard directions. No typing, absolute pointer positions or audio are captured. Leaving Game stops the take.
Pause, Play exit or 64 phases also end capture. The Console prints the
local Library/UnityTutor/take-ID.json path. Use a fresh Play session with
the same initial conditions and run `node TutorTools/check.mjs take take-ID`
without the extension. Short phases are rounded up to 50 ms. Frame timing,
bindings, obstacles and camera orientation can change the outcome.
Replay completion alone does not prove the gameplay result.

### Integration decisions

The public CoplayDev/unity-mcp documentation describes multi-instance
routing and a Python-backed setup. AnkleBreaker-Studio/unity-mcp-server
documents profiling, prefab operations and test jobs. This project retains
the existing local bridge, editor counters and scoped read-only audits.
No third-party MCP package, server or source code was added.

## Spaced review and session continuity

Open Tools > Unity Tutor > Open panel > Review. The original Practice deck
and its score stay separate. Review loads JSON files from TutorialPacks/Practice
on first use and on Reload review decks. Copy the structure in keepers.json.
A card needs a stable unique id, concept, prompt, 2–6 options, a zero-based
answer, one feedback message per option, two hints, an explanation and an
exercise. Changing a card's content starts a new record and preserves its
earlier history. The exercise is a suggestion, not an automatically graded task.

Wrong answers show feedback and leave the question open. Hinted or retried
successes return after ten minutes. First-try recall without hints schedules
1, 3, 7, 14 and then 30 days. Due reviews come before new cards. The concept
summary counts cards recalled independently twice in succession. Times are
stored in UTC and displayed locally. Review history stays in
UserSettings/TutorReviews-v1.json. The editor-only TutorStudy.Editor assembly
is independent of gameplay types. For a manual source install, copy Assets/Editor/TutorStudy
and a practice deck into another Unity project and call TutorStudy.Review.Draw()
from an editor window's OnGUI. Other tutor tools still use Portal Keepers types.

Ordinary queues and manual lesson checklists now have local checkpoints
under Library/UnityTutor. These survive session loss unless Library is cleared.
On a cold start the new-object step rebuilds its baseline to avoid treating
changed instance IDs as proof of creation. Resume by reopening the tutor.
No Play session or held input is resumed.

## Inspection updates

- Live Watch samples a selected or pinned object about five times per second
  while playing. Inspect history freezes the last 150 samples in memory.
  Scrub to read position, fields and controller speed. The graph auto-scales.
  Scene guides stay live. Changing target or closing the window resets history.
- Mouse Look actions now accumulate into approximately 200 ms buckets during
  focused recording. Replay sends one relative delta per phase. The 64-phase
  cap still applies. This is approximate and excludes gamepad camera movement.
- smart.mjs analyze uses Roslyn to resolve symbols against local Unity
  Assembly-CSharp compiler references and defines when available. Check mode,
  missing, errors and links. Missing reference files or an absent response
  file cause a syntax-only fallback. Analysis covers Assets/Scripts and
  excludes other assemblies, generators and external source trees. It is
  separate from Unity compilation. A direct controller velocity passed to
  CharacterController.Move is flagged for displacement review.

## Tutor Study 1.0.0 (historical release)

In a different Unity 6000.3 project open Package Manager, choose Install
package from tarball and select TutorTools/Releases/com.xeylox.tutor-study-1.0.0.tgz.
Keep the archive at a stable location. Portal Keepers already builds these
sources directly. Do not install a second copy there. Build the current release archive
with node TutorTools/package.mjs using Node and tar. The new file goes under
Library/UnityTutor. Releases use a versioned archive and a matching package
manifest. Never include UserSettings or Library evidence in the package.

Tools > Unity Tutor > Spaced Review and Live Watch are available without
Portal Keepers. Two starter cards appear if no local decks exist. Exercises
marked as tested are learner reports, separate from automatic test results.
Review offers guided repetition after a missed question and a variation
challenge after two independent recalls. Live Watch uses the ProjectGuides
event for project-specific rendering. PortalKeepersTutorAdapter supplies the
interaction and walk-jump guides. The command bridge, lesson packs, input
tests, custom gameplay checks and command-line tools remain project-specific.

Live Watch reports the last six observed overlap transitions on the selected
object during Play. It uses sampled geometry and the default physics scene.
It can miss short contacts, resting contacts and unsupported collider pairs.
It does not add scripts to objects or claim to log Unity callback delivery.

## Regression evidence

Run node TutorTools/check.mjs profile 3 idle during Play to label a sample.
Use the same label, scene, Unity version, duration, hardware and workload
when comparing. A minimum of three earlier matching samples with at least
30 frames are required. The last five eligible samples supply median values.
Check p95 frame time, mean main-thread time and mean per-frame allocations.
A review alert requires both a rise over 25 percent and an absolute increase
over 2 ms, 1 ms or 4096 bytes respectively. Alerts are diagnostic prompts.
Unlabelled samples still work and are excluded from automatic comparisons.

A failed assertion in a disposable suite gets one repeat in a fresh Play
session. The original failure remains a failure. A local job-ID.failure.json
records the first failed assertion, both job IDs when available, Git revision,
changed paths, a troubleshooting hint and a rerun command. Matching number
and label count as a repeated failure. A passing rerun flags intermittency.
Unknown transport outcomes are never automatically retried. Run
node TutorTools/check.mjs diagnostic-test for the comparison fixtures.

## Sharing Tutor Study 1.5.4

Tutor Study 1.5.2 is a standalone, globally reusable Unity 6000.3 editor
package with the neutral identifier `com.tutorstudy.editor`. It is a patch of
1.5.0 that adds package discovery fields, current-lesson recovery, clearer
ChatGPT-through-CoS handoff and teaching guidance, and reproducible standalone
verification fixtures. It does not depend on Portal Keepers gameplay types, a
service, an account, a login or a companion application. Share only
`TutorTools/Releases/com.tutorstudy.editor-1.5.4.tgz`.

### Install, upgrade and verify the archive

1. Keep the original archive at a stable location outside `Assets`.
2. In another Unity 6000.3 project open Window > Package Manager, choose the
   add menu and Install package from tarball, then select the 1.5.2 archive.
3. Use Tools > Unity Tutor to open the standalone tools. Lesson progress,
   review history and practice records are stored in that project's
   `UserSettings`; local bridge evidence stays in its `Library`.
4. To upgrade from 1.5.0 or earlier with identifier
   `com.tutorstudy.editor`, install the 1.5.2 tarball. Existing `UserSettings`
   progress files are kept. Keep exactly one installation. Remove a
   differently named older package or a second source copy before installing.
   Do not extract the package over an existing source copy.
5. From the repository root, run
   `node TutorTools/verify-standalone.mjs --archive TutorTools/Releases/com.tutorstudy.editor-1.5.4.tgz --unity "<Unity Editor executable>"`.
   It creates disposable projects and runs the repository fixtures under
   `TutorTools/Verification` with and without Input System in Play Mode plus
   Play exit and assembly reload lifecycle checks. Evidence is written under
   `Library/UnityTutor/Verification`; temporary projects are removed after a
   successful run unless `--keep` is used. See
   `TutorTools/Verification/README.md`. Never add results or verification
   projects to the release archive.
6. Rebuild with `node TutorTools/package.mjs`. The output is written under
   `Library/UnityTutor`. The builder selects an explicit file list, normalizes
   to LF, writes canonical USTAR headers without owner, host, absolute paths or
   timestamps and verifies its gzip payload. Compare its SHA-256 with the
   distributed archive before sharing. The archive excludes `UserSettings`,
   `Library`, captures, recorded takes, project assets, repository fixtures and
   tests.

### Discover the package and recover saved progress

A new assistant should first confirm the active project root by checking that
`Assets` and `ProjectSettings` exist. It can check whether the extension is
installed by reading `Packages/manifest.json` and `Packages/packages-lock.json`
for `com.tutorstudy.editor`; the installed version is also in the package cache
folder's `package.json`. Do not assume drive paths or another developer's
folder, and do not extract archives into `Assets` or delete `Library` or
`UserSettings`.

With Local checks enabled, `status` returns `tutorVersion`, `projectPath`,
`capabilities[]`, `supported`, `readsEnabled`, `actionsEnabled`, `status` and
`detail`. `capabilities` includes available features and indicates
`input.unsupported` or the optional input actions. `project` reports optional
dependency versions and scene facts. The read-only `lesson.current` action
recovers the selected or next incomplete lesson, progress index and total,
prerequisite state, current instruction, check kind, target and the verify
action to use. It reports `hintAvailable` and `hintRevealed`, and includes the
hint text only after the learner already revealed it in Unity; it never saves
progress. Use `check` to validate the current step and explain its detail.

Safe assistant install/upgrade flow: explain the verified archive and ask the
developer to select it in Unity Package Manager; verify `tutorVersion` with
`status` afterward. Never silently edit the project manifest, delete progress,
or write into `Library/TutorStudy` unless the developer enabled the relevant
session option.

### Portable runtime assertions

`runtime.assert` is a read-only local bridge action and requires Play mode.
It accepts 1–100 non-manual checks in `steps`. Kinds are case-insensitive,
labels are optional and targets use a unique scene name or a full hierarchy
path. `tolerance` defaults to 0.01; tolerance, `distance` and `maxDistance` must
be finite and in 0–10000. All `vector` values must be finite. `alternatives`
accepts up to 32 non-empty component type names. Non-finite or out-of-range
bounds and manual checks return ERROR. A missing required component, property
or expected value and an unknown kind return a failed check with a clear
detail. A response is OK only when every check passed, otherwise FAIL.
Each evidence item has `label`, `passed` and `detail`; passing details begin
with `Verified - `.

The portable movement, physics and navigation kinds are:

- `movement` compares displacement from the sequence start baseline or an
  explicit nonzero start `vector`. Direct `runtime.assert` calls need the
  vector because no sequence baseline exists. `distance` sets the minimum
  movement; otherwise a positive numeric `expected` is used and the default
  minimum is 0.1 metres. Tolerance is slack bounded by the minimum. A positive
  `maxDistance` caps movement at that value plus slack. Stayed values
  `false`, `none`, `no`, `still`, `stationary`, `stay`, `staystill`, `notmoved`,
  `didnotmove`, `nomove` or `unmoved` require displacement within
  `maxDistance` when positive or otherwise within tolerance; a stayed check
  cannot also require a positive distance. Missing baselines and invalid
  bounds fail or error rather than silently passing.
- `grounded` needs an active enabled CharacterController and compares
  `isGrounded` with boolean `expected`.
- `waiting` needs an active enabled on-mesh NavMeshAgent and compares
  `isStopped` with boolean `expected`.
- `navigation` needs an active enabled on-mesh NavMeshAgent. Boolean
  `expected` asks whether a usable path is ready; a number, numeric `distance`
  or state checks remaining distance or path state. States include
  `onNavMesh`, `moving`, `active`, `stopped`, `waiting`, `idle`, `hasPath`,
  `complete`, `path`, `partial`, `invalid`, `reached`, `arrived` and
  `atdestination`. Tolerance applies to distance states.

The generic portable kinds are `exists`/`object`, `selected`, `active`,
`component`, `componentAbsent`, `componentEnabled`/`enabled`, `trigger`,
`position`, `rotation`, `scale`, `tag`, `layer`, `parent`,
`prefabInstance`, `script`, `mesh`, `property`, `asset`, `folder`,
`scriptAsset`, `saved`/`sceneSaved`, `sceneOpen`, `package` and
`inputSystem`. Component kinds take `component` and optional `alternatives`;
boolean kinds take `expected` true or false. `position` checks world position,
`rotation` checks local Euler rotation and `scale` checks local scale against
`vector` within tolerance. `tag`, `layer`, `parent`, `prefabInstance`,
`script` and `mesh` use `expected`; empty parent means a root object.
`property` takes component, serialized field name and expected value, handling
booleans, integers, floats, strings, vectors, enums and object references.
`asset`, `folder` and `scriptAsset` require `Assets/` paths and no dot path
segments. `saved` checks the active scene has a path and is not dirty;
`sceneOpen` checks a path in Edit mode. `package` checks an installed package
name and optional version prefix. `inputSystem` checks the compile symbol.
Project-specific lesson checks can extend the same action in a project build.

### Virtual input, bridge commands and lifecycle

The optional Input System integration compiles separately and is active with
Input System 1.7 or newer. Without it, the package and portable assertions
still work: `input.status` returns UNSUPPORTED with `supported` false and
input start/cancel return ERROR.

Tools > Unity Tutor > Local checks this session and Tools > Unity Tutor >
Local actions this session are separate editor-session options and default
off. Requests are `Library/TutorStudy/request.json`, at most 8192 bytes, not a
reparse point, with a fresh 32-character hexadecimal `id`. Responses are
atomic `<id>.json` files in the same folder and include `id`, `status`,
`detail`, `unity`, `tutorVersion`, `projectPath`, `playing`, `dirty`, `busy`,
`supported`, `readsEnabled`, `actionsEnabled`, plus `items` or `checks` where
relevant; `status` also includes `capabilities`.

Read-only actions are `status`, `project`, `selected`, `timing`, `frames`,
`catalog`, `lesson.current`, `check`, `navigation`, `runtime.assert` and
`input.status`. `check` takes `lesson` and zero-based `index`.
`lesson.current` reports the selected or next incomplete lesson, progress and
the current step without writing progress. Mutating actions are only
`input.sequence` and its alias `input.start`, plus `input.cancel`. Enabling
read checks never permits mutating actions. Turning local actions off cancels
a running virtual input operation.

A virtual start requires local actions enabled, `approved: true`, 1–64
`phases`, an unpaused Play session, dynamic Input System updates, one active
enabled PlayerInput and exactly one paired keyboard and one mouse. The target
may name a scene object or default to `Player`. Each phase has `duration` from
0.05 to 5 seconds, optional `keys` up to 64 valid Input System Key enum names
other than None, optional finite `dx` and `dy` mouse delta at most 10000 in
magnitude, optional `assertions` sampled at phase end and optional `until`
polled about every 80 ms after the next frame. Empty `keys` releases held
keys. Total duration may not exceed 25 seconds. `until` ends the phase early
when every check passes and records a condition-timeout FAIL at phase end;
`assertions` and `until` each permit 1–100 non-manual runtime checks. Movement
baselines are captured for every movement check target before phase one.
Unsupported keys, invalid phases, out-of-range values, missing approval, a
busy runner or invalid targets return ERROR. Starting writes RUNNING and
the final OK, FAIL, CANCELLED or ERROR result overwrites the same ID.
`input.status` reports supported, busy, latest status and latest evidence and
does not start input. `input.cancel` cancels a running sequence: its response
is OK/Cancelled while the sequence ID receives CANCELLED; cancelling while
idle returns OK/Idle; a busy non-cancellable operation returns ERROR.

Before work starts the runner clones `InputSystem.settings` instead of
editing the persistent settings asset. On completion, failed assertions,
condition timeout, error, `input.cancel`, disabling local actions, Play mode
exit or assembly reload it unregisters callbacks, restores the original
control scheme and paired devices when available, removes its virtual
keyboard and mouse, restores original Input System settings and hide flags,
destroys the temporary clone, and restores `Application.runInBackground` and
the PlayerInput `neverAutoSwitchControlSchemes` value. Cleanup exceptions are
reported as cleanup detail and error status. If original devices or the player
are unavailable, the response says so. Held keys and interrupted sequences are
never resumed.

The bridge claims `request.json` by rename and classifies it into read or act
temp files. Only a valid read claim no older than ten minutes may resume, one
per poll and only while local checks are enabled. A read claim can never
execute a mutating action. Claim and act files are deleted and never replayed.
If a mutating request is interrupted or leaves RUNNING without a final
response, inspect current state and request again explicitly with a fresh ID
and fresh approval. Do not automatically resend it.

### Tutor teaching guidance

The extension supplies saved lesson state and behavioral checks; these rules
belong in the assistant's tutor instructions and handoff prompt.

- Ask whether the learner wants teaching mode or implementation mode. Default
  to teaching mode for learning and practice requests.
- In teaching mode give one meaningful next step at a time and let the learner
  write their own code and scene changes. Do not paste a complete solution or
  edit gameplay scripts and scene assets for them.
- Use progressive hints: ask for a prediction, offer the smallest clue, then
  reveal more only after an attempt. Respect `hintAvailable` and
  `hintRevealed` from `lesson.current` and the Unity Hint button.
- Verify actual behavior instead of compilation alone. Use `check` for the
  current lesson step and `runtime.assert` for Play mode behavior. Do not ask
  for redundant manual retesting when an automated check is available.
- Explain a failed check as the unmet observable condition, why it matters and
  one next action. Report a pass only after reading its evidence.
- Adapt to saved progress and the project's existing architecture. Use
  `lesson.current`, `catalog` and `project`, inspect real scripts and
  components, and never assume names or structure from another project.
- Recover lesson context between conversations from saved progress. Do not
  restart a lesson or repeat completed steps.
- Switch to implementation mode only after an explicit learner request. State
  the scope, follow existing project patterns, keep changes minimal and verify
  the result.

### ChatGPT through CoS or a local bridge client

A ChatGPT session routed through CoS (Code on Steroids), or any local
assistant workspace with access to the project folder, can use this file
bridge. No port, server, network endpoint, account link or special plugin is
required. CoS must be working in that developer's Unity project root (or be
given its `Library/TutorStudy` location), and both sides operate on the same
local files.

1. Confirm the workspace is the active project root by checking `Assets` and
   `ProjectSettings`. Check `Packages/manifest.json` and
   `Packages/packages-lock.json` for `com.tutorstudy.editor`; the version is
   also in the package cache folder's `package.json`. If it is missing, explain
   safe install/upgrade steps and ask the developer to select the verified
   archive in Package Manager. Do not extract into `Assets`, delete `Library`
   or `UserSettings`, or edit the manifest without explicit authorization.
   Verify the archive digest before sharing or installing.
2. The developer opens the project in Unity and enables Local checks for
   read-only inspection. Local actions stays off until the developer decides
   to authorize virtual input.
3. ChatGPT sends a read-only `status` request with a fresh ID, reports
   `tutorVersion`, `projectPath`, `capabilities`, flags, status and detail, then
   uses `project`, `selected`, `timing`, `frames`, `catalog`, `lesson.current`,
   `check`, `navigation`, `input.status` and, in Play mode, `runtime.assert`.
   It starts with `status` and `lesson.current` to recover progress and the
   current step, and reports status, detail and failed checks instead of
   assuming success.
4. For virtual input the developer enters an unpaused Play session with the
   paired PlayerInput. ChatGPT proposes exact phases, target, movement bounds
   and assertions and waits for explicit approval. Only then does it enable
   local actions if needed, send `input.sequence` with `approved: true` and a
   new ID, read RUNNING and wait for the final response to overwrite that ID.
   On FAIL, ERROR, CANCELLED, missing response or RUNNING after interruption it
   inspects status and reports evidence, asks for fresh approval and never
   automatically resends a mutating request.
5. The developer can request `input.cancel` to stop a running sequence, disables
   both session toggles when finished and may exit Play mode. Evidence remains
   local and should not be copied into a shared package.

### Reusable ChatGPT handoff prompt

    You are helping me use Tutor Study 1.5.2 in my local Unity project at
    <PROJECT_ROOT>. Work only inside this project folder. First confirm this
    workspace is the active Unity project root by checking that Assets and
    ProjectSettings exist. Do not assume another developer's path, scene names
    or project architecture.

    Before using the bridge, check whether com.tutorstudy.editor appears in
    Packages/manifest.json or Packages/packages-lock.json and read its version
    from the matching package cache package.json. If it is missing, explain
    safe install or upgrade steps and ask me to select the verified tarball in
    Unity Package Manager. Do not extract an archive into Assets, delete
    Library or UserSettings, or edit the package manifest without my explicit
    authorization. If Library/TutorStudy is unavailable, ask me to enable
    Tools > Unity Tutor > Local checks this session in Unity.

    Use the local file bridge at Library/TutorStudy when I have enabled Local
    checks this session for read-only access or Local actions this session for
    approved virtual input. Write a read-only status request with a fresh
    32-character lowercase hexadecimal id to Library/TutorStudy/request.json
    atomically and wait for <id>.json. Report the response id, status, detail,
    tutorVersion, projectPath, capabilities, supported, readsEnabled and
    actionsEnabled. Use only read actions for inspection: status, project,
    selected, timing, frames, catalog, lesson.current, check, navigation,
    runtime.assert and input.status. Start with status and lesson.current to
    recover my progress and current step. Ask me to enter Play mode before
    runtime.assert. Do not edit scene files, gameplay scripts or settings as a
    substitute for a bridge action.

    Default to teaching mode and ask before switching to implementation mode.
    In teaching mode give me one meaningful next step at a time, let me write
    my own code, and use progressive hints instead of a complete solution. Do
    not paste the answer unless I explicitly switch to implementation mode and
    confirm the scope. Use check for the current lesson step and runtime.assert
    for Play mode behavior instead of asking me to repeat manual tests when the
    bridge can verify the behavior. When a check fails, explain the unmet
    observable condition and one next action in plain language. Adapt to my
    saved progress and inspect the project's existing architecture rather than
    assuming names from another project.

    For virtual input first verify the session is in unpaused Play mode, has
    one active PlayerInput paired with keyboard and mouse, and is not busy.
    Show me the proposed phases, target, assertions and movement bounds. Do
    not send input.sequence or input.start until I explicitly approve that
    exact plan. After approval use a new id and approved true, read RUNNING
    and wait for the final response overwriting the same id. One request may
    be pending at a time. If a response is missing, still RUNNING after an
    interruption, CANCELLED or ERROR, or has failed checks, inspect status and
    report evidence. Never automatically resend a mutating request or reuse an
    id. Ask for fresh approval instead. Use input.cancel only when I ask to
    stop. Finish by reporting every response and check, cancel any running
    sequence and remind me to disable both session options. Never copy
    Library or UserSettings files into a shared archive.

### Multiple developers and independent connections

Install the same verified tarball independently in each developer's Unity
6000.3 project and connect each developer's own ChatGPT or CoS workspace to
that developer's own project folder. Each project has its own
`Library/TutorStudy`, its own session toggles and its own `UserSettings`
progress. There is no shared server, cloud state, account or centralized
connection to configure, so separate projects and editors can run in parallel
without interfering.

Each developer must enable their own Local checks or Local actions option and
explicitly approve their own virtual input in their own editor; another person
or assistant cannot enable those switches remotely. Only one assistant should
write a project's `request.json` at a time, and every request needs a globally
fresh 32-character hexadecimal ID. Share only the release archive and its
SHA-256. Never share `UserSettings`, `Library`, bridge request/response files,
captures or an open editor session. To collaborate, review read-only responses
or have the developer who owns the editor run the approved command and share
the resulting evidence.

## Tutor Study 1.5.2 autonomous gameplay verification

Tutor Study 1.5.2 adds optional persistent local trust, discovery, task-scoped
authorization, autonomous Play Mode verification, bridge diagnostics, remote
lesson-window controls, mouse buttons and scrolling, per-phase baselines,
rotation assertions, continuous measurements, structured check evidence,
cleanup reports and temporary in-memory lessons. It remains file-based with
no network endpoint, server, MCP server or account.

### Trust, discovery and task authorization

Enable Tools > Unity Tutor > Enable trusted local assistant once per project.
This writes UserSettings/TutorStudy/trust.json locally. Never commit, package
or share it. Revoke with Tools > Unity Tutor > Revoke trusted local assistant
and task scopes, which immediately deletes trust and clears task scopes. The
local credential is never placed in discovery files, responses, diagnostics,
logs or archive files.

The Editor writes Library/TutorStudy/bridge.json and a per-project heartbeat
registry under UnityTutor/editors in the local application data folder. Use
the manifest or bridge.diagnostics to discover the active project path,
Editor PID/id, heartbeat, version, state, capabilities, optional dependencies,
authorization state, pending requests and recovery guidance. Explicitly select
the project path when multiple Editors or worktrees are open. Catch up on
stale registry entries by requiring a fresh heartbeat and matching project
path. Never send a request without confirming the intended project.

Trusted local clients can call read-only actions and routine lesson-window
actions without menu toggles or repeated approval. Routine actions are
task.begin, task.end, window.open, window.focus, lesson.select, lesson.reload,
lesson.temporary and lesson.clearTemporary. Play and input actions require
task-scoped authorization: send task.begin with capabilities playmode and/or
input and ttlSeconds 1-3600 (default 300), then task.end. play.enter,
play.exit and verify.run need playmode; input.sequence, input.start and
input.cancel need input. Expired or revoked scopes fail closed. Unknown
clients and missing/forged credentials fall back to legacy session toggles
and explicit approval, never automatic trust. No action grants unrestricted
editor mutation, arbitrary code execution, file editing or network access.

### Autonomous Play Mode and diagnostics

play.enter and verify.run detect compiling, importing, paused, transition and
playing states, wait for real Play readiness, evaluate runtime assertions, and
exit only Play Mode that Tutor started. They never save or discard scenes and
report dirty state. Learner-started Play Mode is preserved unless play.exit
sets force true. Compile failures, pauses, scene issues, timeouts and
interruptions return precise blockers and recovery guidance. Pending work is
persisted in Editor SessionState across domain reloads; a RUNNING response is
overwritten only by its own terminal result, and duplicate requests cannot
overwrite it.

bridge.diagnostics returns state, version, project path, heartbeat, last
contact, last response time, pending request identifiers, trust/task scope
state, Input System and Scene Fusion status, active automation stage, last
timeout cause and recovery guidance. Responses also include state,
heartbeatUnix, lastContactUtc, lastResponseMs, pendingRequests, diagnostics,
trusted, taskScopes, cleanup and measurements where relevant.

### Remote lesson window and temporary lessons

Trusted routine actions window.open (lessons or review), window.focus,
lesson.select, lesson.reload, lesson.current and lesson.temporary control the
existing Tutor Study window. They never advance learner progress; selecting
a lesson saves only selection. lesson.temporary accepts one validated pack in
lessonJson, stores it in memory only, makes its steps inspectable through
check/lesson APIs and does not alter lesson files or UserSettings progress.
lesson.clearTemporary removes it. Invalid, duplicate or oversized definitions
return ERROR.

### Virtual mouse, baselines, rotation and measurements

Input phases accept buttons (up to three unique names from left, right and
middle), scroll (finite, magnitude at most 10000) and combined dx/dy movement.
An empty buttons array releases held buttons; held buttons persist across
phases until changed. Movement and rotation checks default to a per-phase
baseline captured before each phase input; set baseline to sequence for the
initial sequence baseline. Movement accepts direction and directionTolerance
in degrees. Rotation supports local (default), world, delta, facing and
relative modes with relativeTo, configurable angular tolerance and correct
quaternion wrapping.

Requests may include measurements with 1-16 entries. Built-in kinds are
displacement, speed, velocity, peakHeight, jumpHeight, grounding,
groundedTransitions, landingTime and rotation. Sampling is bounded and results
are aggregates. Optional project adapters register with
RuntimeMeasurements.RegisterAdapter. Check evidence includes target, expected,
actual, unit, tolerance, explanation and explanationBasis measured/inferred,
plus likelyCause when inferred. Cleanup evidence lists devices, controlScheme,
virtualDevices, heldInput, inputSettings, inputSettingsHideFlags,
backgroundBehavior and autoSwitch with restored/status/detail and overall
full/partial/failed; cleanup failures produce ERROR.

### Scene Fusion findings and limits

The installed Scene Fusion 2.0.5 package was inspected read-only. Its
SceneFusion singleton exposes Service.IsConnected and SessionInfo, and it
handles temporary disconnect/reconnect around Play Mode. Tutor Study uses an
optional reflection-only probe (with RegisterSceneFusionProbe override) and
never modifies Scene Fusion internals, disconnects a session or creates
edit-mode temporary scene objects that could replicate into a shared session.
When a connected Scene Fusion session is reported, autonomous play.enter and
verify.run are blocked with an explicit limitation and safe alternative:
finish collaboration or use read-only checks in an existing Play session.
Live Scene Fusion collaboration was not available for automated verification;
do not claim it verified. External acceptance checklist:

1. In a disposable two-Editor shared scene, confirm connected detection and
   that play.enter/verify.run return a clear blocked error without disconnecting
   or changing remote objects.
2. Confirm Tutor creates no edit-mode scene objects during collaboration and
   that all temporary runtime objects exist only in Tutor-started Play Mode.
3. Confirm target identity, remote property changes and reconnect behavior in a
   learner-started Play session; check that verify.run leaves it running.
4. With a live two-developer CoS/ChatGPT session, verify one-time trust,
   bridge.diagnostics discovery, task.begin/end, autonomous verify.run, cleanup
   evidence and immediate revocation without asking the learner to toggle menus.
5. Record exact package versions, limitations and any blocked scenario; never
   present simulated collaboration as live verification.

## Tutor Study 1.5.4 reliability and measurement correctness

Version 1.5.4 adds a versioned bridge protocol (tutor-study-bridge-2), request integrity hashes, idempotent replay with same id/payload, ID_CONFLICT sidecars for different payloads and durable INTERRUPTED_NOT_REPLAYED cleanup for abandoned claim/act files. Authentication failures stop dependent automation and virtual input while legacy explicit session authorization remains available. The local helper adds state classification, bounded discovery retries/backoff, exclusive publication, timeout versus cancellation guidance and recovery by request id without resending. The Editor heartbeat refreshes every 0.5 s and runs durable maintenance even when toggles are off. Measurements report requested/actual durations, sample/frame counts, interval statistics, explicit time domains, landing status/origin, cumulative versus net rotation, horizontal/vertical/total speed and per-phase results; numerical measurement assertions use bounded operators/tolerances/units and fail on invalid or missing results. UnityTutorSandbox with Unity 6000.3.28f1 and Unity MCP is used for independent API inspection, MCP capability comparison, clean install and disposable runtime/fixture verification; Tutor150Work remains the primary source repository, Gates of Numerealms remains read-only reference, no project dependency enters the package, and future public-release testing must include additional Unity versions, operating systems and AI clients.

## Sharing Tutor Study 1.3.0

Share only TutorTools/Releases/com.tutorstudy.editor-1.3.0.tgz. Install from
tarball in a different Unity project. Use the existing source in Portal
Keepers. The 1.2 setup instructions below also apply to this release.

Under Tools > Unity Tutor, Script Connections shows Inspector dependencies
and offers questions for unassigned fields and simple GetComponent calls.
Check proposed findings against runtime initialization. Aliases, conditional
compilation, dynamically added components and hidden fields can affect the
result. Lesson Builder captures checks from example objects in Edit mode.
It writes a new validated JSON file only when saved. Custom lessons are
separate from the package.

Runtime Lab can sample a second object, draw paths in Scene view and mark
changes in sampled 3D overlaps. Select Analyze to summarize a single trace.
GC samples can lag by one frame, and timings include editor and tutor work.
Use the Profiler to investigate the cause. Gameplay Takes compares each
replay with the reference using elapsed time and relative world positions.
A match does not assert identical contacts, game logic or starting state.

### Portal Keepers movement regression

Run node TutorTools/check.mjs reproduce --disposable in clean Edit mode in
SampleScene. An optional final argument sets minimum horizontal travel in
metres (default 0.5). Runs virtual W, repeats the trace, checks device state
and records movement and frame observations under Library/UnityTutor.
A failed expectation runs once more in a new Play session. REPRODUCED
means at least one check failed both times. INTERMITTENT means the second
attempt passed. DIFFERENT_FAILURE means different checks failed. All three
return a failure exit code. Interrupted operations are not automatically
retried. Never run this on a scene with real save or network side effects.

## Sharing Tutor Study 1.2.0 (historical release)

Send just TutorTools/Releases/com.tutorstudy.editor-1.2.0.tgz. Keep the file
in a stable location outside Assets. Choose Package Manager > Install
package from tarball in another Unity 6000.3 project. Upgrading from 1.1.0
keeps the same identifier and local progress files. Remove the differently
named 1.0.0 package first. Portal Keepers already has the source installed.

Open Tools > Unity Tutor. Try Debug Lab > Experiments without entering
Play mode. Each run starts with new state. For a script review, select a
script or a GameObject with behaviours, then choose Script questions and
Read selected scripts. Questions link to the original lines. Reveal an
explanation or a suggested test separately. Rerun after editing the file.

In a practice scene open Runtime Lab, refresh the overview, then enter
Play mode. Select a moving object and trace it. Pause, step or stop and
browse the most recent 600 frames. Browsing does not rewind game state.
Capture the rendered game and HUD while unpaused. Images are kept under
Library/TutorStudy/Captures. Selected objects, project facts and recent
frames also have read-only queries named selected, project and frames.
Local checks default to off. Once enabled they can recover an interrupted
read for ten minutes. Progress uses a validated .tmp file and one .previous
generation. Preserve all copies if no progress file passes validation.

Gameplay Takes is optional. Use one active PlayerInput paired to keyboard
and mouse, dynamic updates and Input System 1.7 or later. Select the player,
test W movement and replay the virtual test. Peak displacement depends on
the scene and timing. Recording a personal take requires explicit arming
and Game view focus. Switching focus stops it. Takes stay in memory for
the current session. Normal game logic can save data during playback.
The optional input assembly was exercised with version 1.20.1.

Rebuild with node TutorTools/package.mjs. The output in Library/UnityTutor
uses a fixed list of Editor files, neutral tar headers and LF line endings.
Compare its SHA-256 with the release before sharing. The package README
contains the standalone instructions. The Portal Keepers automation,
tests, saved data, captures and project files stay outside the archive.

## Sharing Tutor Study 1.1.0 (historical release)

Share only TutorTools/Releases/com.tutorstudy.editor-1.1.0.tgz. This is an
independent Unity 6000.3 editor package with a neutral package identifier.
Use Package Manager > Install package from tarball in a different project.
Remove the 1.0.0 package first if installed. Do not install alongside the
source copy in Portal Keepers. The package build selects editor sources and
metadata explicitly and excludes project content, recorded takes, reviews,
account data, custom decks and local history. It needs no server or login.
The project-specific bridge and developer scripts stay in this repository.

Tools > Unity Tutor > Guided Lessons includes two practice lessons. The
second unlocks after the first. The panel checks current conditions before
allowing Next or Finish. Lessons use the active scene, support unique names
or full paths and can accept alternative components. Each pack version has
its own position and hint state in UserSettings/TutorLessons-v1.json.
Author new packs under TutorialPacks/Lessons using the included README.
Live Watch explains common navigation states of the selected agent.

Local checks this session starts disabled. Enabling it permits a local
client to submit status, catalog, navigation or individual lesson checks
through Library/TutorStudy/request.json. The file must be at most 8192
bytes with a fresh 32-digit hexadecimal ID. Use the example below with a
new ID. The response file uses the same ID and a .json extension. Requests
cannot advance progress, write scene data, inject input or execute code.

    {"id":"00000000000000000000000000000001","action":"check","lesson":"first-object","index":0}

### Portal Keepers only

The walk-jump visualization checks each estimated segment with a capsule
sweep and marks a possible obstruction. This approximation does not model
future movement of other objects, controller sliding or changes in input.
The command node TutorTools/smart.mjs coach gives review questions and
verified gameplay evidence from the last matching source fingerprint.
Add --hints for suggested approaches. Successful automated checks show
game behavior only. They do not score a learner's understanding.
## Sharing Tutor Study 1.6.0

Tutor Study 1.6.0 is the Stage B inspection and diagnostics development
release. It adds the read-only inspect scopes and the tutor-inspection-1
evidence report described in the package README, including Input System focus,
model value, runtime action and mouse snapshot diagnostics; runtime yaw, pitch
and roll assertions; cameraMovement assertions; bounded motion history; and
optional reflection-only Cinemachine diagnostics. Existing lesson progress,
review history and v1.5.4 archives are preserved. Install
com.tutorstudy.editor-1.6.0.tgz with Package Manager or upgrade from 1.5.4.
The release is a private development milestone; dedicated Tutor MCP,
distribution acceptance and final v2.0 stabilization remain in progress.

## Sharing Tutor Study 1.6.1

Tutor Study 1.6.1 packages bounded structured diagnostic evidence in the
evidence field of inspection, runtime assertion, input and automation
responses. Reports separate observations, measured values, explanations,
hypotheses, prerequisites, blocked dependents, bounded follow-ups and log
traces, and input sequences add per-phase timestamps and before/after transform
snapshots. This private development release preserves prior archives and
lesson progress; dedicated Tutor MCP and final public-readiness acceptance
remain in progress.

## Sharing Tutor Study 1.6.2

Tutor Study 1.6.2 adds collaboration safety guards for optional Scene Fusion sessions, safe-operation capability reporting, independent live-state input restoration checks, and verification of credential and scope isolation for a second independent developer environment. Blocked actions under collaboration are rejected with COLLABORATION_BLOCKED while read-only inspection and diagnostics remain available. Install com.tutorstudy.editor-1.6.2.tgz or upgrade from 1.6.1; existing release archives are preserved.

## Sharing Tutor Study 1.6.3

Tutor Study 1.6.3 is the Unity-wide project settings inspection development
release. It adds the unified tutor-project-settings-1 report under
inspect.settings for Player, Editor, Physics, Physics2D, Time, Quality,
Graphics, build targets and profiles, tags/layers/collision matrix and package
metadata, plus read-only projectSetting, projectSettingAtLeast and
projectSettingAtMost runtime assertions. It preserves 1.6.2 collaboration
safety, structured diagnostic evidence and existing release archives. Install
com.tutorstudy.editor-1.6.3.tgz with Package Manager. Dedicated Tutor MCP,
further Unity-wide subsystem adapters and final v2.0 stabilization remain in
progress.

## Sharing Tutor Study 1.6.4

Tutor Study 1.6.4 is the performance inspection development release. It adds
the read-only tutor-performance-1 report to inspect.performance with bounded
FPS, frame time, delta time, memory, GC, optional ProfilerRecorder, render and
physics diagnostics, an eight-sample rolling ring, before/after comparison,
and performance threshold runtime assertions. Existing archives remain
available. Install com.tutorstudy.editor-1.6.4.tgz or upgrade from 1.6.3.
This is a private development milestone; final v2.0 stabilization remains in
progress.


## Sharing Tutor Study 1.6.5

Tutor Study 1.6.5 is the incremental Unity-wide Editor diagnostics release.
It adds the bounded tutor-editor-inspection-1 report for console, compilation,
Game/Scene view, selection, hierarchy, missing scripts and broken references,
serialized-vs-runtime properties, undo/dirty state, asset metadata/dependencies
and prefab overrides through inspect.editor. Reports are read-only snapshots
with fixed bounds and explicit partial limitations. Install
com.tutorstudy.editor-1.6.5.tgz or upgrade from 1.6.4; existing lesson progress
and prior archives are preserved. This remains a private development release.


## Sharing Tutor Study 1.6.6

Tutor Study 1.6.6 completes the initial Stage B Unity-wide inspection slices
with bounded subsystem adapters for Input System, optional Cinemachine,
Animator, NavMesh, Rigidbody/CharacterController, UI/UI Toolkit, Audio,
Terrain, Scene Fusion and process-local extensions, exposed through
inspect.subsystems and in compact form through inspect.all. Adapter reports
are read-only, bounded to ten details each and report unavailable optional
packages explicitly. Install com.tutorstudy.editor-1.6.6.tgz or upgrade from
1.6.5; existing artifacts are preserved. This remains a private development
release.

## Sharing Tutor Study 1.7.0

Tutor Study 1.7.0 is the teaching workflow and authoring-quality development
release. It adds portable lesson audits and temporary diagnostic lessons
without progress advancement, implementation-versus-knowledge assessment,
separate deferred issue tracking, per-developer progress isolation, hint
protection, measured runtime explanations, and remote Study window control.
Install com.tutorstudy.editor-1.7.0.tgz or upgrade from an earlier private
development archive; all existing release archives and progress remain.
This remains a private development milestone, not a public release.

## Sharing Tutor Study 1.8.0

Tutor Study 1.8.0 adds a dedicated standard MCP stdio server bundled at
Tools/tutor-mcp.mjs, independent of Chat on Steroids, OpenCode or other Unity
MCP packages. It exposes bounded tools, progressive resources, reusable
prompts, onboarding instructions and protocol/capability discovery for AI
tutors. The core package still works locally with no service or network.
Run node Tools/tutor-mcp.mjs --print-config --client <client> --project <path>
for guided Claude Desktop, Claude Code, Cursor, VS Code, Windsurf or OpenCode
configuration, or use the fallback bridge guide with partial/no-MCP clients.
Existing lessons, progress, trust and v1.5.4-v1.7.0 release archives remain
intact. Independent live AI-client and fresh-conversation acceptance remain
follow-up milestones.


## Sharing Tutor Study 1.9.0

Tutor Study 1.9.0 is a private cross-cutting release-integrity and
documentation milestone. It adds the hashed release manifest for prior
archives, a read-only release audit, and a reusable acceptance runner while
preserving all v1.5.4 and v1.6.0-v1.8.0 archives. Documentation now covers
protocol versions and authorization, units/time/sampling semantics, an honest
compatibility matrix, known limitations, installation/upgrade/AI connection and
the milestone checklist. No public publication is made. Independent external
acceptance, remaining UX consolidation and final v2.0 stabilization remain
future work.


## Sharing Tutor Study 1.10.0

Tutor Study 1.10.0 is the private AI-first interface consolidation release. The default Tools/Unity Tutor menu now has four primary entries: Open Unity Tutor, AI Connection, Settings and Advanced Tools; legacy manual tools remain under Advanced Tools. Open Unity Tutor integrates guided lessons, progress and spaced review with direct setup/settings buttons; AI Connection shows bounded status, permissions, task scopes and trust controls without exposing trust keys; Settings and Guided Setup cover preferences and first-time authorization/client connection. Independent unfamiliar-learner acceptance remains pending external verification. No public release is made.

## Sharing Tutor Study 1.12.0

Tutor Study 1.12.0 adds tutor-environment-1 diagnostics through environment.status and the dedicated MCP tutor_environment read-only tool. It reports package resolution/source/version, manifest/lock consistency, Node 18+ runtime discovery, MCP script path/existence, bridge freshness/state/protocol/version, trust/read/action readiness booleans without exposing credentials, and optional dependency availability for Input System, Cinemachine, uGUI, Test Framework, URP and Pipeline. Eight actionable checks include recovery next steps. Existing archives and learner data are preserved; no public release.

## Sharing Tutor Study 1.13.0

Tutor Study 1.13.0 adds universal AI connectivity discovery and guided client setup through the dedicated MCP server. Nine client mappings (Claude Desktop, Claude Code, Cursor, VS Code, Windsurf, OpenCode, Codex, Gemini CLI and generic stdio) are discoverable and validated locally. Config writes are opt-in only with explicit server flag and learner approval, confined to a config root, backed up and reversible. Existing themes, lessons, progress, trust and archives remain. This is a private development release.

## Sharing Tutor Study 1.14.0

Tutor Study 1.14.0 adds bounded onboarding context for fresh or resumed AI
conversations: read-only tutor-context-1 snapshots with section revisions,
incremental sinceRevision responses, expected-revision conflict detection,
hidden-hint/PII/secret redaction, start-or-resume selection and progressive
context documentation. It preserves original 142 requirements, all prior
v1.5.4-v1.13.0 archives, learner progress, trust and settings. No public
release or registry publication. Install com.tutorstudy.editor-1.14.0.tgz or
upgrade from 1.13.0; independent human acceptance remains deferred.

## Sharing Tutor Study 1.15.0

Tutor Study 1.15.0 adds read-only adaptive teaching intelligence: modes
teaching, practice, diagnostic, review and implement; enforced assistance
levels 0-5; one next step, alternatives, progressive support, partial objective,
learner-controlled advancement, prerequisite-aware adaptive difficulty and
practice exercises, recurring mistakes or attempts from bounded history,
implementation-vs-knowledge assessment boundaries, measured explanation
boundaries and redacted hint planning. The MCP server exposes
tutor_teaching_plan, topic adaptive-teaching and prompt guide_next_teaching_step.
Existing lesson progress, trust, settings and archives remain untouched. Install
com.tutorstudy.editor-1.15.0.tgz or upgrade from 1.14.0; private development
release only, not public-ready.

## Sharing Tutor Study 1.16.0

Tutor Study 1.16.0 is the interactive learning UI development release. The primary Study window now includes an integrated read-only learning view with objective, expected-versus-actual validation, assessment boundaries, safe highlight status, review summary, redacted connection state and accessible Compact/Large text/High contrast/RTL preferences. MCP clients gain the read-only tutor_learning_view tool and learning-ui progressive topic. Existing lessons, progress, trust, archives v1.5.4-v1.15.0 and safeguards remain intact. Install com.tutorstudy.editor-1.16.0.tgz or upgrade from an earlier private archive. This is a private development release, not public-ready.


## Sharing Tutor Study 1.17.0

Tutor Study 1.17.0 adds portable read-only C# structural and heuristic source analysis through code.analyze and the dedicated MCP tool tutor_code_analysis. Reports are bounded, redact secrets, strip comments/strings, classify structural, heuristic and runtime-boundary findings with alternatives, and expose documented limits. No Roslyn/Microsoft.CodeAnalysis binary or end-user analyzer dependency is bundled. This is a private development release; independent external acceptance remains pending. Archive: com.tutorstudy.editor-1.17.0.tgz 199301 bytes SHA-256 bc8e85a39825fa992c923931f25f089c27646965196e3f74e8958533a6a98570.


## Sharing Tutor Study 1.18.0

Tutor Study 1.18.0 adds portable, read-only advanced gameplay verification primitives: a bounded catalog of suites, generic patterns, input primitives and measurement kinds, deterministic seeded read-only plans with validated phases/measurements/assertions and prerequisite warnings, outcome classification with cleanup/expected-failure/regression handling, bounded history/comparison, and dedicated MCP tool tutor_verification with progressive gameplay-verification guidance. Plans execute nothing and never mutate saves or progress; approved execution remains separate. Archive: com.tutorstudy.editor-1.18.0.tgz. Private development release; external acceptance remains pending.

## Sharing Tutor Study 1.19.0

Tutor Study 1.19.0 adds the comprehensive read-only Unity-wide adapter hub
(tutor-adapters-1): 15 bounded domains for physics/movement, rendering,
animation, input, cameras, UI, navigation, audio, terrain, prefabs, assets,
scenes/build, effects, networking availability and collaboration, with
filtering, offset/limit pagination (default 12/max 24), summary/full detail,
no mutations/network/trust-key leaks and optional packages reported unavailable.
It is exposed through adapters.query and MCP tutor_adapters with progressive
documentation. Install com.tutorstudy.editor-1.19.0.tgz or upgrade from 1.18.0;
existing archives, trust, progress and configuration remain. Private
development release; external acceptance remains pending.

## Sharing Tutor Study 1.20.0

Tutor Study 1.20.0 adds bounded read-only visual debugging evidence:
FrameTrace-derived path/speed/frame-time metrics, lightweight SVG graph markup,
console/state correlation, bounded 8-view comparison history and structured
MCP/Editor endpoints without screenshots, image files, mutations or progress
advance. Empty traces are explicit. Install
com.tutorstudy.editor-1.20.0.tgz or upgrade from 1.19.0; prior archives, trust,
progress and config remain preserved. Private development release; external
acceptance remains pending.

## Sharing Tutor Study 1.21.0

Tutor Study 1.21.0 adds local collaborative learning profiles and shared
objectives with explicit consent, independent-AI declarations, isolated
progress, owner-controlled completion, conflict detection and a two-developer
procedure. Read-only reports and approval-gated local actions expose this via
MCP without credentials, scene writes, automatic Scene Fusion actions or
learner-progress mutation. Install com.tutorstudy.editor-1.21.0.tgz or upgrade
from 1.20.0; prior archives/trust/progress remain. Private development release;
external two-developer acceptance remains pending.

## Sharing Tutor Study 1.22.0

Tutor Study 1.22.0 adds portable lesson sharing bundles (tutor-lesson-share-1)
with SHA-256 integrity, portable-rule validation, credential-like text
rejection and redacted previews. Approved local export writes bounded bundles
only under Library/TutorStudy/Shared for manual sharing; nothing imports
automatically or writes Assets/progress/saves. Install
com.tutorstudy.editor-1.22.0.tgz or upgrade from 1.21.0; prior archives/trust/
progress remain. Private development release; external acceptance pending.

## Sharing Tutor Study 1.23.0

Tutor Study 1.23.0 is the knowledge, retention and mastery assessment private release. It adds the local evidence-backed mastery ledger and read-only assessment/export plus approved evidence recording/import through bridge and MCP, separating implementation checks, completion and AI-assisted practice from independent understanding and application. Retained mastery requires independent understanding and application, score/retention thresholds and prerequisite satisfaction; reviews are scheduled and recommendations are advisory. Local progress/config/trust and all prior archives are preserved. Install com.tutorstudy.editor-1.23.0.tgz or upgrade from 1.22.0. This remains a private development release.

## Sharing Tutor Study 1.24.0

Tutor Study 1.24.0 adds permission-controlled Editor implementation for bounded
practice fixtures. Dry-run previews and a 16-entry journal are read-only;
apply/rollback require explicit learner approval plus a trusted local task scope
with capability edit. Only marker-owned TutorStudyPractice_ fixtures and
allowlisted components/properties are supported; no arbitrary objects, scripts,
assets, saves, network or progress mutations. Install
com.tutorstudy.editor-1.24.0.tgz or upgrade from 1.23.0; prior archives, trust
and progress remain. Private development release; external acceptance pending.

## Sharing Tutor Study 1.25.0

Tutor Study 1.25.0 adds the read-only compatibility architecture report and MCP tutor_compatibility tool: explicit verified WindowsEditor/Unity 6000.3.28f1 boundaries, honest unverified OS/Unity/pipeline reporting, optional capability isolation and degradation plans, portable Unicode/space path validation without writes, configurable runtime-path checks, and actionable error codes with recovery. Install com.tutorstudy.editor-1.25.0.tgz or upgrade privately; no public release or registry publication.

## Sharing Tutor Study 1.26.0

Tutor Study 1.26.0 is the performance and context-efficiency development release. It adds compact MCP tutor_onboarding and compact/full tutor_status, progressive documentation retained, bounded minimal onboarding under the 2000-token target, measurable startup/latency/memory/context/Editor-overhead benchmarks and documented procedures. All existing capabilities remain available through full detail or progressive topics. Install com.tutorstudy.editor-1.26.0.tgz or upgrade privately; this remains a local development release, not a public release or v2.0 readiness claim.

## Sharing Tutor Study 1.27.0

Tutor Study 1.27.0 adds a read-only metadata-only security, privacy and recovery report (tutor-security-audit-1) available through security.audit and MCP tutor_security_audit, with defensive redaction and untrusted lesson validation helpers. Reports contain only safety flags, hashed project binding, store metadata, advisory recovery actions, dependency/license inventory and privacy policies; no trust keys, absolute paths, telemetry, network actions, automatic deletion or repair. Install com.tutorstudy.editor-1.27.0.tgz or upgrade privately; this remains a local development release, not a public release or v2.0 readiness claim.

## Sharing Tutor Study 1.28.0

Tutor Study 1.28.0 is the distribution, reproducibility and maintenance-readiness development release. It adds read-only tutor-distribution-1 via distribution.status / MCP tutor_distribution, reproducible package-only archive verification, dependency/license inventory and complete maintenance guidance (quickstart, upgrade/migration, changelog, troubleshooting, AI/instructor guides, bug template, diagnostics, offline/uninstall, readiness). Distribution remains a private local tarball; no public registry publication, LICENSE or v2.0 public-ready claim. Install com.tutorstudy.editor-1.28.0.tgz or upgrade privately.

## Sharing Tutor Study 1.29.0

Tutor Study 1.29.0 adds the read-only acceptance matrix snapshot (tutor-acceptance-matrix-1 via acceptance.matrix / MCP tutor_acceptance_matrix), deterministic nine-category benchmark fixture corpus (TutorTools/test-fixtures.mjs), and acceptance matrix validator/generator (TutorTools/acceptance-matrix.mjs, docs/tutor-acceptance-matrix.json/.md). Original 142 counts remain 132 verified, 7 awaiting external acceptance, 0 partial/not-started, 3 external-blocked; X01-X18 are verified-local; publicReady=false. Private local tarball only; no public release or external acceptance claim. Install com.tutorstudy.editor-1.29.0.tgz or upgrade privately.

## Sharing Tutor Study 1.30.0

Tutor Study 1.30.0 adds deterministic per-finding teaching fields (concept, explanation, verification) to the bounded structural/heuristic code analysis, plus the full original-prompt/X01-X18 reconciliation audit. No compiler/Roslyn dependency, runtime proof or public readiness is claimed. Install com.tutorstudy.editor-1.30.0.tgz or upgrade privately; external acceptance remains deferred.
\n## Sharing Tutor Study 1.31.0 corrective cycle\n\nPrivate corrective release after independent audit of v1.30.0. Fixes all 22 registered F01-F22 safety/evidence defects and replaces optimistic completion totals with evidence-derived reconciliation. External acceptance, licensing and broader missing scope remain pending; no public release. Install com.tutorstudy.editor-1.31.0.tgz privately.\n
## Sharing Tutor Study 1.32.0

Tutor Study 1.32.0 adds durable bounded local attempt history and mistake grouping via MCP tutor_attempts/tutor_attempt_record and bridge attempt.list/attempt.record. Attempts are candidate evidence only and require approved=true for writes; no progress, mastery, scene or network mutations. Install com.tutorstudy.editor-1.32.0.tgz privately; external acceptance and corrective re-audit remain pending.
