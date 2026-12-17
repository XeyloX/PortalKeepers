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
| runtime.assert | Play only, steps array of 1–100 non-manual checks. Any failed check returns FAIL. |

### Virtual input

Use action input.sequence, approved true, target Player and phases.
Each phase holds the listed Input System keys and sends one optional dx/dy
mouse delta. An empty keys array releases previous keys. duration is 0.05–5
seconds, up to 64 phases and 25 seconds total. An optional until array ends
the phase early when all conditions pass, failing on timeout. assertions
are sampled at phase end. Results include individual evidence. The runner
restores the paired devices and background setting and removes its virtual
devices on completion, error or cancellation.

In addition to the existing checks, waiting reads a live enabled on-mesh
agent's stopped state, grounded reads CharacterController, doorOpen checks
collider, renderer and NavMeshObstacle together. Each takes expected as a
boolean string. billboard checks visible TMP alignment within tolerance in
degrees. orbit checks Main Camera rotation beyond tolerance since sequence
start. See switching.json and plate.json for executable examples.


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