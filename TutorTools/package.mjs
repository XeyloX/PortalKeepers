import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {gzipSync,gunzipSync} from 'node:zlib';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../',import.meta.url));
const output=path.join(root,'Library/UnityTutor');
const source=path.join(root,'Assets/Editor/TutorStudy');
const metadata={name:'com.tutorstudy.editor',displayName:'Tutor Study',version:'1.41.0',
  description:'Local lessons, versioned lesson packages/templates, review, debugging exercises, frame history, bounded inspection, runtime checks, virtual input, project intelligence, primitive identity validation, adaptive teaching continuity, reusable gameplay scenarios, accessible high-contrast UI, explicitly approved focused Game view capture, local bridge and optional dedicated MCP server.',
  unity:'6000.3',dependencies:{'com.unity.modules.physics':'1.0.0','com.unity.modules.ai':'1.0.0',
    'com.unity.modules.screencapture':'1.0.0','com.unity.modules.imageconversion':'1.0.0'}};
const entries=new Map();
function add(name,data){
  const bytes=Buffer.from(data.toString().replace(/\r\n/g,'\n'));
  assert(Buffer.byteLength('package/'+name)<100 && !name.includes('..'),'Invalid package path');
  const scanText=name===`Tools/install-maintenance.mjs` ? bytes.toString().replace("const LEGACY_PACKAGES = ['com.xeylox.tutor-study'];", "const LEGACY_PACKAGES = [];" ) : bytes.toString();
  assert(!/devquest|portalkeepers|xeylox|itays|cloudflare|workers\.dev|github\.com/i.test(scanText),'Project or service identifier in '+name);
  assert(!entries.has('package/'+name));
  assert(!/https?:\/\/|UnityWebRequest|HttpClient|System\.Net|Application\.OpenURL|systemCopyBuffer|(?<![a-z])[a-z]:[\\/]|@\w+\.|api[_-]?key|Bearer |password|token\s*=|BEGIN .*PRIVATE KEY/i.test(bytes.toString()),'Unexpected external reference in '+name);
  entries.set('package/'+name,bytes);
}
add('package.json',JSON.stringify(metadata,null,2));
add('package.json.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd1\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('README.md.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd2\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Editor.meta',fs.readFileSync(source+'.meta'));
add('Editor/Actions.meta',fs.readFileSync(path.join(source,'Actions.meta')));
for(const file of ['LessonBuilder.cs','MotionRun.cs','Wiring.cs','DebugLab.cs','RuntimeLab.cs','ProgressStore.cs','RuntimeChecks.cs','VirtualInput.cs','TutorInspection.cs','TutorEvidence.cs','TutorProjectInspection.cs','TutorPerformanceInspection.cs','TutorEditorInspection.cs','TutorSubsystemInspection.cs','TutorTeaching.cs','TutorLessonEvidence.cs','TutorContext.cs','TutorContextRevision.cs','TutorAdaptivePolicy.cs','TutorAdaptiveTeaching.cs','TutorLearningPanel.cs','TutorAccessibilityModel.cs','TutorAccessibilityUI.cs','TutorCodeAnalysis.cs','TutorSourceLexer.cs','TutorSourceSyntax.cs','TutorSourceIndexModels.cs','TutorSourceIndexResolver.cs','TutorSourceIndexReferences.cs','TutorSourceIndexTracker.cs','TutorSourceIndexCompiler.cs','TutorSourceIndexWatcher.cs','TutorProjectIntelligence.cs','TutorPrimitiveIdentity.cs','TutorGameplayScenarios.cs','TutorGameplayVerification.cs','TutorAdapterHub.cs','TutorVisualEvidence.cs','TutorVisualCaptureCodec.cs','TutorVisualCaptureStore.cs','TutorVisualCapture.cs','TutorVisualCaptureRunner.cs','TutorCollaborationLearning.cs','TutorLessonSharing.cs','TutorLessonPacks.cs','TutorLessonDrafts.cs','TutorLessonPackUI.cs','TutorMasteryAssessment.cs','TutorControlledEditing.cs','TutorCompatibility.cs','TutorIdentity.cs','TutorHub.cs','TutorEnvironment.cs','TutorSecurityPrivacy.cs','TutorDistribution.cs','TutorAcceptanceMatrix.cs','TutorAttemptLedger.cs','TutorCollaboration.cs','RuntimeMeasurements.cs','TutorAutomation.cs','TutorTrust.cs','Actions/GameplayTakes.cs','Actions/PhysicalInputObserver.cs','Actions/TutorStudy.Input.Editor.asmdef','Lessons.cs','LocalBridge.cs','Review.cs','StudyWindow.cs','TutorLessonFlow.cs','TutorLessonGuide.cs','TutorVisualGuidance.cs','UnityTutorWatch.cs','TutorStudy.Editor.asmdef'])
  for(const ext of ['','.meta']) add('Editor/'+file+ext,fs.readFileSync(path.join(source,file+ext)));
add('Tools.meta','fileFormatVersion: 2\nguid: 94c49e562d1e4bb9ad3095d6ac620b11\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Tools/tutor-mcp.mjs.meta','fileFormatVersion: 2\nguid: 94c49e562d1e4bb9ad3095d6ac620b12\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Tools/bridge.mjs.meta','fileFormatVersion: 2\nguid: 94c49e562d1e4bb9ad3095d6ac620b13\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Tools/tutor-mcp.mjs',fs.readFileSync(path.join(root,'TutorTools/tutor-mcp.mjs')));
add('Tools/bridge.mjs',fs.readFileSync(path.join(root,'TutorTools/bridge.mjs')));
add('Tools/install-maintenance.mjs',fs.readFileSync(path.join(root,'TutorTools/install-maintenance.mjs')));
add('Tools/install-maintenance.mjs.meta','fileFormatVersion: 2\nguid: 94c49e562d1e4bb9ad3095d6ac620b14\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('README.md',`# Tutor Study 1.41.0

Tutor Study is a standalone editor package for Unity 6000.3. It provides local
guided lessons, lesson authoring, spaced review, debugging exercises, frame
history, portable runtime assertions, bounded virtual input and a local file
bridge for assistants. It needs no account, service, companion app, login or
network connection.

## Install, upgrade and verify the package

1. Keep the original release archive, com.tutorstudy.editor-1.41.0.tgz, at a
   stable location outside the Assets folder.
2. In Unity 6000.3 open Window > Package Manager, choose the add menu and
   Install package from tarball, then select the archive.
3. Open Tools > Unity Tutor. The lesson, review, runtime and bridge tools work
   without project-specific gameplay scripts.
4. To upgrade from an earlier package with package identifier
   com.tutorstudy.editor, select the 1.41.0 archive. Lesson progress, review
   history and practice data in UserSettings are preserved. Keep only one
   installation. Remove any differently named older package or separate source
   copy before installing.
5. To rebuild from source, run node TutorTools/package.mjs and compare the
   output SHA-256 with the distributed archive before sharing. The builder uses
   a fixed file list, LF line endings and canonical USTAR headers without owner,
   host, absolute path or timestamps. Never add UserSettings, Library evidence,
   captures or project content to the archive.

The package identifier is neutral. Sharing this archive does not share lesson
progress, reviews, captures, takes or local bridge requests.

## v1.41.0 private integration release

Tutor Study 1.41.0 separates setup checks, attached-script implementation
evidence, Play Mode runtime evidence and learner review attestations. Static
script inspection distinguishes empty lifecycle stubs from executable method
bodies; gameplay lessons with stub or missing implementation and unverified
runtime evidence remain Steps finished - evidence pending instead of
reporting complete. Review confirmation is explicitly an attestation, never
gameplay or mastery proof. runtime.assert and verify.run record bounded
per-developer runtime evidence in local UserSettings files; manual and
non-script lessons do not require runtime evidence. Authoring audit adds
non-blocking advisories for missing implementation guidance or runtime
verification and preserves flexible authored formats. The representative
PlayerMovement lesson teaches concrete intermediate implementation steps.
Adaptive teaching plans and learning views expose the separated evidence
fields, and auto-advance survives domain reload and transient capture failures
without stopping pacing. A read-only teaching-guide resource and advisory
presentation style options are available through the optional MCP server.
Private development release only; no public release, external acceptance or
manual visual acceptance claim.

## v1.40.0 private integration release

Tutor Study 1.40.0 adds read-only evidence-backed project intelligence
(project.intelligence / tutor_project_intelligence): bounded project-aware
retrieval, observed-versus-inferred script/component/prefab/scene relationship
summaries and change-affected candidate systems, with context source change
signal and no semantic or runtime overclaim. Primitive identity validation
inspects actual mesh geometry, collider/controller dimensions and scale for
lesson checks, rejects wrong primitives such as a Sphere named Player for a
Capsule requirement, supports explicit compatible alternatives, and
revalidates earlier observable prerequisites before DONE auto-advance or
legacy queue completion. Adaptive teaching adds durable repeated-mistake
guidance, bounded learner-controlled assistance preferences, concrete
solutions, separated independent versus assisted evidence and failure
explanations. Gameplay verification adds multi-stage scenario plans,
serialized-property change baselines, bounded outcome evidence and named
regression comparison with an isolated generic fixture. Private development
release only; no public release or external acceptance claim.

## Discover the package and capabilities

Before changing a project, a new assistant should confirm the active project
root by checking that Assets and ProjectSettings exist. Determine whether this
package is installed by checking Packages/manifest.json and
Packages/packages-lock.json for com.tutorstudy.editor. The installed version is
also in the package cache folder's package.json for com.tutorstudy.editor.
Never assume another developer's folder path or copy an archive into Assets.

With Unity open and Local checks enabled, send a read-only status request. Its
response includes tutorVersion, projectPath, capabilities, supported,
readsEnabled and actionsEnabled. capabilities lists installed features and
whether virtual input is available or unsupported. projectPath identifies the
active Unity project without hardcoded paths. Use project for optional package
versions and loaded scene facts. If the package is absent, explain the safe
tarball install or upgrade steps above and ask the developer to perform them;
do not edit the package manifest, delete Library or UserSettings, or write to
the bridge folder without the developer enabling the relevant session option.

## Guided lessons and lesson packs

Use Tools > Unity Tutor > Guided Lessons in a practice scene. Create a
Checkpoint object, then configure a trigger. Highlight object pings an existing
target. Hints and progress are local to the project. Review has two starter
questions. Live Watch shows selected objects and recent samples.

To author lessons put one JSON file per lesson in TutorialPacks/Lessons at the
project root. Use a unique id and optional requires pointing to another lesson
id. Supported lesson checks are exists, selected, active, component, enabled,
trigger, position, saved, tag, layer, parent, componentAbsent, scale, rotation,
prefabInstance, script, mesh, property, asset, folder, package, inputSystem,
sceneOpen, scriptAsset, inputAction, inputBinding, inputComposite and
reviewCheckpoint. Review checkpoints require external tutor review and explicit
learner confirmation; they are not automated verification. Target a unique name
or a full hierarchy path. Asset checks use project-relative paths. Input action
checks require the optional Input System integration. Example:

    {"id":"practice","title":"Practice","steps":[{"kind":"component","target":"Marker","component":"BoxCollider","alternatives":["SphereCollider"],"text":"Add a collider to Marker.","hint":"Use Add Component."}]}

UserSettings holds lesson and review progress. Share only the original archive.

## Versioned lesson packages, drafts and preview/apply

Tools > Unity Tutor > Open panel > Lesson Packs (or Advanced Tools > Lesson
Packs) opens a preview-first import and template surface. Package JSON is
untrusted data: validation uses the real lesson and runtime-check validators,
reports bounded issues, conflicts and missing prerequisites, and redacts hints,
step text and raw package content from preview results. Templates generate
validated in-memory drafts with bounded relative-only project facts; drafts are
not written, imported or executed.

Applying a package requires an explicit button/approved=true action after a
fresh preview; conflicting local or foreign lesson files require a separate
replacement confirmation. Apply writes only lesson pack files, an ownership
manifest and backups under TutorialPacks, and rolls back staged failures. It
never edits UserSettings progress, Assets, selection or runtime lesson state.
After a successful apply, explicitly reload lessons before selecting or
displaying them; selection remains a separate learner action. The optional
dedicated MCP server exposes the same bounded flow through tutor_lesson_package
and requires trusted task scope lessons for trusted clients; the bridge caps
packageJson at 24000 characters while the editor UI/service accepts up to
240000 characters.

## Local bridge menus and file protocol

Tools > Unity Tutor > Local checks this session enables read-only requests.
Tools > Unity Tutor > Local actions this session is a separate switch for
approved virtual input requests. Both are editor-session options and default to
off. Enable read-only checks for inspection. Enable actions only when you
intend to authorize a bounded virtual input sequence. Turning actions off
cancels a running virtual input operation.

Requests are UTF-8 JSON files at Library/TutorStudy/request.json. Do not write
there unless the needed menu is enabled. Write to a temporary file and move it
into place so a reader never sees partial JSON. The file must be at most 8192
bytes, must not be a reparse point and needs a fresh 32-character hexadecimal
id. Responses use the same id with a .json extension in the same folder and are
written atomically. One request may be pending at a time. Do not reuse an id.
Local inspection makes no remote requests, scene edits or automatic submissions.

Every response contains id, status, detail, unity, tutorVersion, projectPath,
playing, dirty, busy, supported, readsEnabled and actionsEnabled. Read
inspection results also add items, and check results add checks with label,
passed and detail. status also adds capabilities. A pass detail starts with
Verified - . Failed check details explain the unmet condition. status is OK,
FAIL, PENDING, RUNNING, CANCELLED, UNSUPPORTED or ERROR according to the action.

### Read-only actions

Read actions are status, project, selected, timing, frames, catalog,
lesson.current, check, navigation, runtime.assert and input.status. check
requires a lesson id and a zero-based index. lesson.current reports the
selected or next incomplete lesson, progress index and total, prerequisite
state, current step text, check kind, target and the verify action to use. It
adds hintAvailable and hintRevealed, and includes the hint text only after the
learner has already revealed it in Unity. It never writes progress. Use check
to validate the current step and explain its detail. runtime.assert requires
Play mode and an array of 1-100 non-manual runtime checks. Unknown read actions
return ERROR. Read actions are rejected while local checks is disabled, except
that input.status is accepted while local actions is enabled. Example:

    {"id":"00000000000000000000000000000001","action":"runtime.assert","steps":[{"label":"Player exists","kind":"exists","target":"Player"}]}

### Portable runtime assertions

runtime.assert accepts 1-100 checks with a non-empty kind, optional label and a
target where required. Kinds are case-insensitive. Targets use a unique scene
object name or full hierarchy path. Finite tolerance, distance and maxDistance
must be in 0-10000; default tolerance is 0.01. Vector values must be finite and
alternatives may hold at most 32 non-empty component names. Manual checks are
not automated assertions. Invalid bounds return ERROR. Unknown kinds and missing
required component fields return a failed check with an explanatory detail.

The kind movement compares current position with the captured sequence start
baseline or the nonzero vector start. Direct runtime.assert needs the explicit
vector start. distance sets the minimum movement; otherwise a positive expected
number is used and defaults to 0.1 metres. Tolerance is bounded slack at the
minimum. maxDistance, when positive, adds an upper bound of maxDistance plus
slack. Stayed values false, none, no, still, stationary, stay, staystill,
notmoved, didnotmove, nomove or unmoved assert displacement within maxDistance
when positive, otherwise within tolerance. A stayed check cannot also set a
positive distance. grounded reads an active enabled CharacterController.
waiting requires an active enabled on-mesh NavMeshAgent and compares
isStopped with the boolean expected. navigation accepts a usable-path boolean,
a numeric maximum remaining distance, distance as that maximum, or a state:
onNavMesh, onmesh, moving, active, stopped, waiting, idle, hasPath, complete,
path, partial, invalid, reached, arrived or atdestination. Tolerance is applied
to distance states.

Portable generic kinds are exists and object for a unique object, selected,
active for activeInHierarchy, component, componentAbsent, componentEnabled,
enabled, trigger, position, rotation, scale, tag, layer, parent,
prefabInstance, script, mesh, property, asset, folder, scriptAsset, saved and
sceneSaved, sceneOpen, package and inputSystem. Component checks take component
and optional alternatives. Boolean kinds active, trigger, componentEnabled and
enabled take true or false as expected. position, rotation and scale take a
vector and compare world position, local Euler rotation or local scale within
tolerance. tag, layer, parent, prefabInstance, script and mesh take expected;
an empty parent expected means a root object. property takes component,
property and expected and reads a serialized field, including bool, integer,
float, string, vector2, vector3, enum name and object reference forms. asset,
folder and scriptAsset use project-relative Assets/ paths; scriptAsset may also
take an expected class name. saved requires a loaded, non-dirty active scene.
sceneOpen takes an expected scene path in Edit mode. package takes the package
name as target and optional version prefix as expected. inputSystem checks the
ENABLE_INPUT_SYSTEM symbol. Unsupported or missing required values fail the
individual check rather than falling back to project code.

### Approved virtual input requests

Mutating bridge actions are input.sequence, its alias input.start, input.cancel
and input.observe. They are rejected while local actions is disabled. Starting a
virtual sequence also requires approved true, a target naming one PlayerInput or
default Player, and 1-64 phases. Each phase has keys, duration 0.05-5 seconds,
optional dx and dy mouse delta, optional mouse buttons/scroll, optional
gamepadButtons (14 canonical names, max 14), optional left/right stick axes
(-1 to 1), optional left/right triggers (0 to 1), optional normalized touches
(max 10 points, id 1-64, x/y 0-1, automatic Began/Moved/Stationary/Ended
lifecycle), and optional assertions and until arrays. Total duration must not
exceed 25 seconds. keys holds at most 64 Input System Key enum names other than
None; an empty array releases keys. Mouse deltas must be finite and at most
10000 in magnitude; they are sent once at phase start. Optional assertions are
sampled at phase end. Optional until is polled about every 80 ms after the next
frame and ends the phase early when all listed checks pass; failing by phase end
records the failed evidence and finishes FAIL. Movement baselines are captured
for every movement target in assertions and until before phase one starts. Both
lists are validated as 1-100 non-manual runtime checks when provided.

The optional Input System integration requires package 1.7 or newer, dynamic
input updates, an unpaused Play session and one active enabled PlayerInput.
Keyboard/mouse-only phases preserve the original pairing requirement (one
keyboard and one mouse). Gamepad and/or touch phases create only the bounded
virtual devices the phases request (one keyboard, one mouse, one gamepad, one
touchscreen at most), require a matching PlayerInput control scheme, switch to
it for the sequence and restore the original scheme and paired devices during
cleanup. A requested device combination that no single scheme covers is refused
with an explicit error; run separate device sequences. Without the optional
integration, input.status reports UNSUPPORTED with supported false, while start,
observe and cancel return ERROR. Other runtime assertions remain available.

A start writes RUNNING for its request id. The final OK, FAIL, CANCELLED or
ERROR result overwrites that same id response and carries aggregate checks and
detail. input.status reports supported, busy, the latest runner status and its
latest evidence without starting input. input.cancel cancels a running sequence
or physical observation: the running id receives CANCELLED and the cancel id
receives OK and Cancelled. Cancelling while idle returns OK and Idle. If another
input operation is busy and cannot be cancelled, cancel returns ERROR. A busy or
unapproved start returns ERROR. Inspect status before retrying any uncertain
command.

input.observe requires explicit approved true and unpaused Play Mode with the
Game view focused. It observes live Input System keyboard/mouse/gamepad/touch
device state for 0.1-10 seconds while focused, excludes Tutor-owned
TutorStudyVirtual* devices, creates no devices, never enables background capture
and stops immediately on focus loss, pause, Play Mode exit, cancellation or
timeout. The bounded report (schema tutor-physical-input-1) includes at most 8
device summaries and 64 sanitized samples with limitations; it does not verify
hardware provenance or prove gameplay consumption.

The runner clones InputSystem.settings instead of editing the persistent
settings asset. On completion, assertion failure, condition timeout, error,
cancellation, Play mode exit or assembly reload it unregisters callbacks,
restores the original paired devices and control scheme when available,
removes its owned virtual keyboard/mouse/gamepad/touchscreen, restores the
original Input System settings and hide flags, destroys the temporary clone,
restores the background run setting and the PlayerInput auto-switch setting.
Problems during cleanup
are reported in the result and change error status where applicable. Held keys
are never resumed after an interruption.

### Claims, interruption and resumption

The bridge claims request.json by renaming it to a temporary claim file and
classifies it as a read claim or act claim. Only a valid recent read claim, at
most ten minutes old, may resume. At most one read claim resumes per poll and
only while local checks is enabled. A read claim can never run a mutating
action. Completed or rejected processing files are deleted. Abandoned claim and
act files are deleted and never executed or replayed. A mutating request
interrupted before its response stays uncertain; inspect current state and
submit a new request with a fresh id and fresh explicit approval. The action
toggles are not saved between editor sessions.

## Teaching guidance for assistants

The extension supplies lesson state and behavioral checks; these teaching rules
belong in the assistant's instructions and handoff prompt.

- Ask whether the learner wants teaching mode or implementation mode. Default
  to teaching mode when the request is to learn or practice.
- In teaching mode give one meaningful next step at a time. Let the learner
  write their own script and scene changes. Do not paste a complete solution or
  edit gameplay code and scene assets for them.
- Use progressive hints: ask what the learner expects, offer the smallest clue,
  then reveal more only after an attempt. Respect hintAvailable and
  hintRevealed from lesson.current and the Unity Hint button. Do not dump all
  guidance at once.
- Verify actual behavior, not compilation alone. Use check for the current
  lesson step and runtime.assert for Play mode behavior when local checks is
  enabled. Do not ask for redundant manual retesting when an automated check is
  available.
- Explain each failed check in plain language: what observable condition is
  unmet, why it matters, and one next action. Celebrate a passing check only
  after reading its evidence.
- Adapt to the learner's progress and the project's architecture. Read
  lesson.current, catalog and project, inspect existing scripts and components,
  and use the project's real names and conventions. Never import assumptions
  from a different Unity project or tutorial.
- Recover context between conversations from saved progress instead of
  restarting the lesson. Do not reset progress or repeat finished steps.
- Switch to implementation mode only after an explicit learner request. State
  the scope, follow existing project patterns, keep changes minimal, and verify
  the result before reporting completion.

## ChatGPT through CoS and the local bridge

ChatGPT can use this bridge through a CoS session or any local assistant
workspace that can read and write files in the developer's own Unity project.
No plugin, open port, network endpoint, account link or remote service is
needed. The bridge is simply Library/TutorStudy/request.json and id.json.

1. Confirm the active Unity project root by checking that Assets and
   ProjectSettings exist inside the workspace. Inspect Packages/manifest.json
   and Packages/packages-lock.json for com.tutorstudy.editor; the installed
   version is also in the package cache folder's package.json. If the package
   is absent, explain the safe install or upgrade steps and ask the developer
   to select the verified archive in Package Manager. Do not extract archives
   into Assets, delete Library or UserSettings, or edit the package manifest
   without explicit authorization. Verify the archive digest before sharing or
   installing it.
2. The developer opens the project in Unity, enables Local checks for read-only
   inspection and, only when authorizing virtual input, enables Local actions.
   Both options belong to that editor session. If Library/TutorStudy or the
   menu is unavailable, ask the developer to enable the option in Unity.
3. Read responses from the same project's Library/TutorStudy folder. Start with
   status and report tutorVersion, projectPath, capabilities, supported,
   readsEnabled, actionsEnabled, status and detail. Then use project, selected,
   timing, frames, catalog, lesson.current, check, navigation, input.status and,
   only in Play mode, runtime.assert. Confirm response id, status, detail and
   checks.
4. For a virtual sequence the developer must enter an unpaused Play session
   with a paired PlayerInput. The assistant proposes phases and expected checks
   first. After explicit approval, it writes a new request with approved true.
   It reads RUNNING and waits for the final response with the same id. If the
   result is CANCELLED, ERROR, FAIL or RUNNING after an interruption, it reports
   the state and asks for fresh approval instead of resending the mutating
   request.
5. When finished, the developer cancels any running sequence, disables both
   session options and may exit Play mode. Keep bridge evidence local. Do not
   copy Library or UserSettings into the shared package.

Each developer connects their own ChatGPT or CoS workspace to their own project
folder. Every project has its own Library/TutorStudy request and response
files, so separate developers and separate editors do not need a shared server
or centralized setup. Install the same verified archive independently in each
Unity 6000.3 project. Share only the archive and its SHA-256. Never share
UserSettings progress, Library evidence, request files or an enabled editor
session. Only one assistant should write a project's request.json at a time.
Use a new 32-character hexadecimal id for every request. A developer must enable
actions and explicitly approve input in their own editor; another person cannot
enable those switches remotely.

### Reusable ChatGPT handoff prompt

    You are helping me use Tutor Study 1.32.0 in my local Unity project at
    <PROJECT_ROOT>. Work only inside this project folder. First confirm the
    workspace is the active Unity project root by checking that Assets and
    ProjectSettings exist. Do not assume another developer's path, scene names
    or project architecture.

    Before using the bridge, check whether com.tutorstudy.editor appears in
    Packages/manifest.json or Packages/packages-lock.json and read its installed
    version from the matching package cache package.json. If it is missing,
    explain the safe install or upgrade steps and ask me to use Package Manager
    with the verified tarball. Do not extract an archive into Assets, delete
    Library or UserSettings, or edit the package manifest without my explicit
    authorization. If Library/TutorStudy is unavailable, ask me to enable
    Tools > Unity Tutor > Local checks this session in Unity.

    Use the local file bridge at Library/TutorStudy when I have enabled Local
    checks this session (read-only) or Local actions this session (approved
    virtual input). Send a read-only status request with a fresh 32-character
    lowercase hexadecimal id by writing request.json atomically and waiting for
    <id>.json. Report status, detail, tutorVersion, projectPath, capabilities,
    supported, readsEnabled and actionsEnabled. Use only read actions for
    inspection: status, project, selected, timing, frames, catalog,
    lesson.current, check, navigation, runtime.assert and input.status. Start
    with status and lesson.current to recover my progress and current step.
    Ask me to enter Play mode before runtime.assert. Never edit scene files,
    gameplay scripts or settings as a substitute for a bridge action.

    Default to teaching mode and ask before switching to implementation mode.
    In teaching mode give me one meaningful next step at a time, let me write my
    own code, and give progressive hints instead of a complete solution. Do not
    paste the answer unless I explicitly switch to implementation mode and
    confirm the scope. Use check for the current lesson step and runtime.assert
    for Play mode behavior instead of asking me to repeat manual tests when the
    bridge can verify the behavior. When a check fails, explain the unmet
    observable condition and one next action in plain language. Adapt to my
    saved progress and inspect the project's existing architecture rather than
    assuming names from another project.

    For virtual input, first verify the session is in unpaused Play mode, has
    one active PlayerInput paired with keyboard and mouse, and is not busy.
    Show me the proposed phases, target, assertions and expected movement before
    acting. Do not send a mutating input.sequence or input.start request until I
    explicitly approve that exact plan. Once approved, use a new id and approved
    true, read RUNNING, then wait for the final response to overwrite the same
    id. Only one request may be pending. If a response is missing, RUNNING after
    interruption, CANCELLED, ERROR or has failed checks, inspect status and
    report evidence. Never automatically resend a mutating request or reuse its
    id. Ask for fresh approval instead. input.cancel may be used when I ask to
    stop. Finish by reporting every response and check, reminding me to disable
    the session options and cancel any running sequence, and never placing
    Library or UserSettings files in a shared archive.

## Script Connections and Lesson Builder

Inspect a selection or the active scene for serialized behaviour links,
unassigned references and simple GetComponent lookups. Locate the object and
reveal an exercise. Review optional fields, aliases, runtime setup and
same-named types yourself. The checks are suggestions, not compiler results.

Build a lesson in Edit mode. Choose a short lowercase ID and a title. Select
each example object, choose a check and enter an instruction. For component
checks drag the component from the Inspector. Capture its current state,
arrange the steps and save a new lesson. Existing files are never overwritten.
Custom packs stay in TutorialPacks/Lessons.

## Runtime Lab

Refresh the project overview for packages, scenes and missing scripts. In Play
mode select an object, choose Trace selection, then pause or step. Optionally
assign a second scene object and enable overlap sampling before starting. Draw
paths in the Scene view and analyze a snapshot at a 60 FPS budget. Overlap
changes sample geometry every 100 ms and can miss brief contacts. GC readings
are the latest available profiler values and may lag a frame. Timing and
allocation figures include editor and tracing work. Turn off Follow latest
frame to inspect the last 600 samples. The slider browses history without
rewinding the game. Grounding uses CharacterController. Use Capture Game view
with UI while the game is running and visible. Check the decoded dimensions and
path under Library/TutorStudy/Captures. Runtime Lab also offers portable
selection checks, a short virtual W tap and cancellation with latest input
evidence before a frame trace exists.

## Gameplay Takes

This optional menu needs Input System 1.7 or newer, dynamic updates and one
active PlayerInput with a paired keyboard and mouse. Select it in Play mode in
a practice scene. Gameplay can trigger normal save logic. Test forward movement
uses a virtual W bound to Move for about 0.4 seconds. Replay virtual movement
test compares elapsed time, peak travel and relative positions against the
original run. The first deviation over the chosen tolerance links the failure
to a suggested exercise. Personal takes use the same checks. Start from the same
position, facing and scene state. No rewind or automatic scene reset occurs. A
matching path alone cannot prove the gameplay is correct.

Record arms for five seconds. Focus Game to begin. Leave Game to finish. Only
keys bound to Move, Look, Jump, Sprint, Crouch and Interact and bound mouse
delta are sampled, up to 10 seconds or 1200 samples. Replay last take uses the
same action map and control scheme. Stay in the same Play session. Takes live
in memory. Replays preserve key transitions but timing, physics and starting
state can change the outcome. Pause cancels playback.

## Debug Lab

Run three in-memory experiments for movement, pressure plates and jump
buffering. Try a different strategy and compare the first failing event. Script
questions examines up to 12 selected scripts under Assets or scripts on selected
objects. Click a line reference to open the source, then reveal an explanation
and a test. These pattern checks are suggestions. They do not compile, edit or
submit code.

## Progress and local inspection

A previous generation is kept beside each progress file. If the primary is
damaged the tutor tries a staged checkpoint and then the previous save. If none
can be validated the files are retained for manual recovery. An interrupted
read from the last ten minutes can resume when local checks are enabled.
Mutating requests need local actions enabled and explicit approval; interrupted
mutating claims are never replayed. Input, captures and changes to play state
are unavailable over the local read toggle alone. A local trusted client with a
bounded task scope may run documented runtime actions (play/input sequence or
start/verify) without per-request approval; observation and capture start still
require approval.

## Trusted local automation, discovery and autonomous matching (1.6.0)

Unity Tutor 1.6.0 adds optional persistent local authorization and autonomous
Play Mode operations for an assistant running in the same developer workspace.
It still uses only local files. No server, port, network endpoint, account or
external service is opened or required.

### One-time local trust

Use Tools > Unity Tutor > Enable trusted local assistant once per project.
This creates UserSettings/TutorStudy/trust.json with a client id and a random
local credential. Keep that file private: never commit, share or package it.
The menu Tools > Unity Tutor > Revoke trusted local assistant and task scopes
deletes the trust file and clears all task scopes immediately.

Each request from a trusted workspace includes clientId and trustKey. Trusted
read-only requests and routine lesson-window actions run without session
toggles or repeated approval. Routine actions are task.begin, task.end,
window.open, window.focus, lesson.select, lesson.reload, lesson.temporary and
lesson.clearTemporary. Unknown clients, missing credentials or a revoked key
never receive trust: they can only use the explicit session toggles and legacy
approval rules. The trust key is never written to discovery files, responses,
diagnostics, logs or this package.

### Task-scoped authorization

Trusted gated actions require an active task scope. Send task.begin with
capabilities containing playmode and/or input and ttlSeconds from 1 to 3600
(default 300), then send task.end when finished. play.enter, play.exit and
verify.run require playmode. input.sequence, input.start and input.cancel
require input. Revoking trust or expiring a scope blocks subsequent gated
requests. No action provides unrestricted general editor mutation, scene file
editing, arbitrary code execution or external network access.

### Discovery and multi-project safety

The active Editor writes a heartbeat manifest at
Library/TutorStudy/bridge.json and a per-project registry file under the
local application data folder in UnityTutor/editors. The manifest includes
schema, package version, project path, Editor PID and id, current state,
heartbeat, request directory and response pattern, capabilities, optional
dependency status (Input System and Scene Fusion), session toggle state,
trusted-configured state and task scope count. It never contains the trust
key. Use bridge.diagnostics or the manifest to find the active project and
bridge without hardcoded paths. Validate projectPath and a fresh heartbeat
before sending a request. For multiple projects or Editors, select the
matching project path explicitly. One request is pending at a time and each
request needs a fresh 32-character lowercase hexadecimal id.

### Autonomous Play Mode and verification

Trusted task-scoped or explicitly approved legacy requests support play.enter,
verify.run and play.exit. The Editor checks compiling, importing, transition,
paused and playing state before acting. play.enter enters Play Mode only from
a clean idle Edit state and reports dirty scenes without saving or discarding
them. verify.run waits for real Play readiness, evaluates 1 to 100 runtime
assertions, returns individual and overall results, and exits Play Mode only
when Tutor started that Play session. Existing learner-started Play sessions
are left running unless play.exit includes force true. A 30 second timeout,
compile failure, paused Play or interruption returns a precise blocker and
diagnostics. Pending automation is persisted in editor session state across
domain reloads and its RUNNING response is overwritten with the final result.
Never resend a pending request; read status or bridge.diagnostics first.

### Bridge health and diagnostics

bridge.diagnostics is a read-only action returning state, version, project path,
heartbeat, last contact, last response time, pending request identifiers,
session toggles, trust configuration, active task scopes, optional dependency
status, active automation stage, last timeout cause and a recovery hint. Every
response also includes state, heartbeatUnix, lastContactUtc, lastResponseMs,
pendingRequests, diagnostics, trusted, taskScopes, cleanup and measurements
where relevant. An existing terminal response is never overwritten by a
duplicate request.

### Remote lesson window and temporary lessons

Trusted routine actions control the existing learner window without advancing
progress: window.open (target lessons, review or settings), window.focus, lesson.select
(lesson id), lesson.reload and lesson.current. lesson.select saves only the
selected lesson id. lesson.temporary accepts one validated lesson definition in
lessonJson, keeps it in memory only, never writes lesson files or progress,
and makes its steps available to check and inspect. lesson.clearTemporary
removes it. Invalid or duplicate temporary lesson definitions return ERROR.

## Gameplay verification extensions (1.6.0)

### Virtual mouse buttons and scrolling

Each input phase also accepts buttons (up to three unique names chosen from
left, right and middle) and a finite scroll value up to 10000 in magnitude.
An empty buttons array releases held buttons. Delta movement, scroll and
buttons can be combined in one phase, with held buttons persisting until a
later phase changes them. Invalid names, duplicates and non-finite values
return ERROR. Existing key and mouse delta behavior is preserved.

### Per-phase baselines, rotation and direction

Movement and rotation assertions use a phase baseline captured before each
phase input by default, or the sequence baseline when baseline is set to
sequence. An explicit nonzero movement vector still overrides the baseline.
Movement checks can add direction (a vector) and directionTolerance in degrees
to verify heading as well as distance and stayed behavior.

Rotation checks support tolerance in degrees and modes local (default), world,
delta (angular displacement from phase or sequence baseline), facing (forward
direction toward a target object or vector) and relative (against another
object using relativeTo with optional vector displacement). Quaternion angle
comparisons handle wrapping correctly. Invalid modes, vectors or tolerances
return ERROR.

### Continuous runtime measurements

A virtual input request may include measurements with 1 to 16 entries. Each
entry has kind, target, optional component and optional adapter. Built-in
kinds are displacement, speed, velocity, peakHeight, jumpHeight, grounding,
groundedTransitions, landingTime and rotation. Measurements aggregate bounded
samples only: no unbounded sample list is exposed. Optional project adapters
can be registered through RuntimeMeasurements.RegisterAdapter and validated by
name. Requests exceeding bounds or using unknown kinds return ERROR. Results
appear in the response measurements array with kind, target, unit, validity,
detail, error and aggregate values. Built-in measurements use portable
transforms, CharacterController when present, collider raycast and Rigidbody
without requiring project-specific component names.

### Structured assertion evidence and cleanup report

Every runtime check contains label, passed, detail, target, expected, actual,
unit and tolerance, plus explanation, explanationBasis and likelyCause when
available. explanationBasis is measured when it comes from observed values and
inferred when a likely cause is suggested from a failed measured condition;
the two are never blended silently. Multiple assertions return individual
checks and one overall OK, FAIL or ERROR status.

Sequence cleanup evidence is returned in cleanup with overall full, partial or
failed and per-item entries for devices, controlScheme, virtualDevices,
heldInput, inputSettings, inputSettingsHideFlags, backgroundBehavior and
autoSwitch. Each item records name, status, restored and detail. A cleanup
failure changes the final status to ERROR. input.status also exposes the
latest cleanup and measurements.

## Scene Fusion collaboration compatibility (1.6.0)

An optional reflection-only probe detects the installed Scene Fusion package
when present without modifying its internals, disconnecting a session or
changing safeguards. When a Scene Fusion collaboration session reports
connected, autonomous play.enter and verify.run are blocked with an explicit
limitation and a safe alternative: finish collaboration or use read-only
checks in an existing Play session. Tutor does not create edit-mode temporary
scene objects that could replicate into a shared session. Compatibility with
a live collaboration session is not claimed from unit tests alone; verify it
with a disposable shared project, one developer controlling Tutor and a second
observer before relying on it in a team session. Report the connected state,
any remote object conflicts and whether Play Mode auto-exit behaved as expected.

## External acceptance checklist for live integration

Use a disposable Unity project and two local workspaces for this check. Enter
Play manually once after ticking local checks: confirm an unknown client
without credentials is rejected, then enable trusted local assistant and
verify status reports trusted configured without exposing a credential.
Complete task.begin for playmode and input with a short ttl, run verify.run and
confirm Play Mode enters, readiness is reported, assertions pass, Tutor-owned
Play exits and pending diagnostics clear. Repeat with an existing learner Play
session and confirm verify.run leaves it running while play.exit without force
is rejected and with force true succeeds. Check lesson.select, lesson.reload,
window.focus and temporary lesson isolation. In a supported Scene Fusion
collaboration session confirm the probe reports connected, play.enter and
verify.run are blocked, no scene object is created or replicated, and the
session stays connected; then repeat after leaving collaboration manually.
Report any external network, platform, live CoS or live Scene Fusion limit
that was not exercised instead of claiming it passed.


## Reliability and measurement correctness (1.6.0)

Version 1.6.0 adds a versioned bridge protocol and safer recovery. Requests and
responses carry protocolVersion tutor-study-bridge-2 and focused errorCode and
retryable fields. Incompatible protocol versions fail with PROTOCOL_INCOMPATIBLE
and never modify an existing terminal response.

Requests include a request integrity hash that excludes trust credentials.
Repeating the same id with the same payload is idempotent and keeps the
existing terminal response. Reusing an id with a different payload returns an
ID_CONFLICT sidecar file and never overwrites the terminal response. Interrupted
or abandoned claim/act processing files are cleaned durably and return a
terminal ERROR with INTERRUPTED_NOT_REPLAYED when possible; read claims can
still resume only within the existing recent read window. Authentication
failures stop dependent automation or virtual input owned by that client while
legacy session authorization remains available for explicit requests.

The local helper supports bounded discovery retries with backoff, explicit
state classification (healthy, incompatible, stale, closed, reloading, blocked,
busy), exclusive request publication, progress guidance for timeout versus
cancellation, and recover by request id without resending the request. The
Editor heartbeat refreshes every half second and maintenance runs on each
heartbeat even when session menu toggles are off.

Runtime measurements now report requested versus actual simulated and real
durations, sample and frame counts, interval statistics, time domain and
validity reasons. Built-in displacement, speed, velocity, peak height, landing
and rotation measurements expose cumulative versus net rotation, horizontal,
vertical and total speed dimensions with configurable up, explicit landing
origin and status, and per-phase aggregation with phase labels. Numerical
runtime assertions can assert measurement values using comparison operators,
tolerance slack and units; an invalid or missing measurement always fails and
never passes silently. Aggregate samples stay bounded and invalid inputs return
ERROR.

## Stage B inspection and diagnostics (1.6.0)

Tutor Study 1.6.0 adds optional read-only inspection scopes for AI-directed
diagnostics. The installable package still requires no external service,
account or network connection. The ten inspect scopes are inspect.all,
inspect.capabilities, inspect.input, inspect.camera, inspect.settings,
inspect.performance, inspect.editor, inspect.assets, inspect.subsystems and
inspect.collaboration. inspect.input and inspect.camera cover the Stage B input
and camera diagnostics; the other scopes are a bounded foundation for later
Unity-wide capability adapters.

Each response contains the tutor-inspection-1 report in the inspection field,
with bounded items, limitations, capabilities and structured evidence. Every
evidence item records category, subject, observation, actual, expected, unit,
status, detail, source and timestampUtc. Evidence is read-only; it never
enables actions, modifies scene objects or advances lesson progress. Inspect
actions are read-only bridge requests and run automatically for a trusted local
assistant after one-time trust enablement.

Input diagnostics cover cursor lock and visibility assertions, application and
Game view focus assertions, Input System package and device availability,
current Keyboard, Mouse, Gamepad and Touchscreen presence, PlayerInput schemes,
default maps and paired devices, and runtime InputAction type, enabled state,
bound-control count and values. Runtime action values use the active PlayerInput
actions instance; pressed values are read from the active control and
unactuated or released enabled actions fall back to a typed default value.
Values are read without enabling or modifying actions. Mouse diagnostics report
current delta, position, scroll and left, right and middle button state, with a
bounded history of at most eight recent snapshots and an active, idle or
unobserved pattern label. Delivered input is evidence of delivery, not proof
that gameplay consumed it; compare action values and resulting transforms.

Camera diagnostics cover Camera count, enabled state, depth, field of view,
position, Euler angles and forward direction for up to eight cameras, plus
Camera.main and a rotation convention note (yaw Y, pitch X, roll Z). Optional
Cinemachine is read through reflection only. When present, up to four brains
report enabled, blending and active virtual camera state, and up to four
virtual cameras report name, enabled, priority, field of view, near and far clip
planes, with optional-package limitations when absent. Camera transform and
field of view remain the portable fallback.

Runtime assertions add rotation modes yaw, pitch and roll using wrapped angle
differences with a tolerance in degrees, and a cameraMovement assertion. A
cameraMovement check requires a target, an optional reference camera or
transform (Camera.main otherwise), a direction mode forward, back, right, left,
up or down, and a phase or sequence baseline or explicit nonzero start vector.
It checks distance bounds, direction tolerance and structured expected, actual
and target evidence. Development-only Microsoft Unity Analyzers are not part of
this package and are not installed for end users.

Stage B is an incremental development release. Full teaching maturity,
dedicated Tutor MCP interoperability, distribution acceptance and final v2.0
stabilization remain future milestones.

## Structured diagnostic evidence (1.6.2)

Tutor Study 1.6.2 adds the bounded tutor-evidence-1 report to inspection,
runtime assertion, input and automation responses in the evidence field. Each
report records schema, version, action, status, cleanup, summary, categories,
bounded values and observations, measurements, measured explanations, inferred
hypotheses, runtime checks and their component/property/actual values, phase
before/after transform snapshots and timestamps, prerequisites, blocked
dependents, bounded follow-up checks and a rolling log trace.

Input sequences capture before/after positions and rotations for the target and
assertion objects at each phase, record phase frames and scaled/real clocks,
and close unfinished phases on timeout or cancellation. Values are attributed
to components such as Transform, Collider, NavMeshAgent or RuntimeMeasurements.
Measured explanations remain separate from likely causes and inferred
hypotheses. Reports are limited to 64 values, 64 observations, 32 measurements,
64 checks, 32 phases, 8 follow-up checks, 16 prerequisites, 24 log entries and
80 items. Evidence is read-only; it never enables input or edits scene objects.

## Collaboration safety and independent input verification (1.6.2)

Tutor Study 1.6.2 adds collaboration safety for optional Scene Fusion sessions
and independent input restoration evidence. The optional collaboration state is
detected by the existing reflection-only probe; no external service or package
is required.

While Scene Fusion reports connected, guarded actions play.enter, play.exit,
verify.run, input.sequence and input.start are rejected with the
COLLABORATION_BLOCKED error code before automation or virtual input starts.
Read-only inspection, runtime assertions in an existing Play session,
input.status, input.cancel, task scopes and local task/window/lesson management
remain available. The policy never disconnects Scene Fusion, modifies scene
objects or stops learner-started Play Mode. Direct bridge requests,
inspect.collaboration, diagnostics and the discovery manifest report the active
mode, Play ownership, blocked actions and safe operations.

After every virtual-input sequence, cleanup now includes an independent live
state check (independentRestoration) that verifies temporary virtual devices
are absent, original Input System settings and hide flags are restored,
Application.runInBackground and PlayerInput auto-switch/device pairing are
restored, and the cleanup report remains bounded. Trust persists in
UserSettings/TutorStudy/trust.json without exposing the key in discovery, and
task scopes are isolated per client and session. External live Scene Fusion and
two-developer acceptance remains a documented future acceptance item.

## Unity-wide project settings inspection (1.7.0)

Tutor Study 1.7.0 adds the read-only tutor-project-settings-1 report to the
inspect.settings scope. A unified project.* interface exposes up to 160 bounded
entries for Player, Editor, Application, build, Physics, Physics2D, Time,
Quality, Graphics, tags, layers and package metadata. Each entry records key,
value, value kind, source, scope and active state.

Active platform, active build target and target group are reported alongside a
bounded summary of serialized platform and quality overrides. Non-active target
overrides are not evaluated; runtime values remain active Editor values. Physics
and Physics2D gravity, solver iterations, thresholds and contact offsets are
observed. Time configuration and live timing values are reported separately.
Quality levels, vSync, anti-aliasing, shadows, GraphicsSettings and
QualitySettings render pipelines, color space and graphics device details are
observed. Player settings include product, company, version, application
identifier, color space and background behavior, with reflection-safe scripting
backend, API compatibility and optional Build Profile metadata. Editor
serialization, enter-play-mode options, project namespace and line endings are
reported. Tags, layers, sorting layers and up to 32 serialized layer collision
matrix rows are exposed without modifying them. Package metadata lists up to 64
records with version, source, direct dependency and dependency count from the
registered package API or Packages/packages-lock.json fallback.

Runtime assertion kinds projectSetting, projectSettingAtLeast and
projectSettingAtMost compare a named project setting with exact/string or
numeric values and tolerances. Results carry target, expected, actual, unit,
source context and a likely cause when the setting is missing or does not
satisfy the assertion. Settings are never changed by inspection or assertions.
Project settings reports have bounded evidence items with source and timestamp,
and are available through inspect.settings and inspect.all.

## Unity-wide performance inspection (1.7.0)

Tutor Study 1.7.0 adds the read-only tutor-performance-1 report exposed through
inspect.performance. It captures bounded point-in-time performance diagnostics:
current FPS, frame time, frame count, scaled/unscaled/fixed/smooth/maximum delta
time, timeScale and time counters; optional CPU main-thread, GPU present-wait
and render statistics through ProfilerRecorder markers reported as unavailable
when unsupported; managed, mono, native, allocated, reserved, unused, working
set and graphics memory; GC collection counts and optional per-frame allocation;
render draw call/triangle/vertex observations; and bounded loaded-scene
Rigidbody, Collider, Rigidbody2D and Collider2D counts.

A bounded ring keeps at most eight recent performance samples for inspection
and comparison. Each capture is compared with the prior capture in the same
Editor session, reporting frame/FPS/frame-time, memory, GC, CPU and render
deltas with an explicit hasBaseline flag. Samples are observations, not
continuous profiling and never guarantee a frame budget.

Runtime assertions add performanceAtLeast, performanceAtMost and
performanceEquals (or kind performance with comparison atLeast, atMost or
equals). Metrics include fps, frameTimeMs, delta times, memory totals and GC
counters with structured RuntimePerformance actual/expected, units and likely
causes. Unknown metrics and unsupported hardware markers fail with explicit
evidence rather than fabricated values.



## Unity-wide Editor inspection (1.7.0)

Tutor Study 1.7.0 extends the read-only inspection surface with bounded Editor
diagnostics exposed through inspect.editor and included structurally in
inspect.all. The tutor-editor-inspection-1 report observes console warnings,
errors and exceptions (bounded ring with totals), compilation state and recent
compilation/undo events, Game view resolution/focus/aspect targets, Scene view
camera and pivot, selection summaries, a bounded hierarchy with components,
missing-script detection and unresolved serialized references, serialized
versus runtime property comparison for up to 48 properties, scene dirty and
undo group state, bounded asset importer/settings/dependency metadata, and
prefab instance status, overrides and added/removed objects or components.
All lists are fixed-bound snapshots; the reports remain read-only evidence for
local assistant diagnosis and do not edit scenes, assets, settings or undo.


## Subsystem inspection adapters (1.7.0)

Tutor Study 1.7.0 adds the bounded tutor-subsystems-1 read-only inventory
through inspect.subsystems and compactly in inspect.all. Adapters cover
Input System devices and update mode, optional Cinemachine, Animator
controllers/layers, NavMesh agents and settings, Rigidbody and
CharacterController state, Canvas/EventSystem/UI Toolkit presence, audio
listeners/sources/settings, active Terrain blocks/colliders, Scene Fusion
safety status and registered extension adapters. Each adapter reports
status, version, summary, object count and at most ten detail lines.
Registration is process-local and bounded; missing optional packages are
reported as unavailable rather than errors. Presence observations do not
prove gameplay behavior, and all sampling remains read-only.

## Teaching workflow and authoring quality (1.7.0)

Tutor Study 1.7.0 adds the read-only tutor-teaching-1 teaching workflow. It
keeps lesson authoring, assessment and collaboration safety practical while
preserving all legal checkpoints and saved learner progress.

- Authoring audit: lesson.audit validates a saved lesson or a supplied
  lessonJson pack (bounded to 64 KB) without scene writes. It checks portable
  ids, relative non-escaping targets, supported check kinds, property and
  hint length, and reports bounded issues. Hints are counted but redacted;
  audit output never reveals hidden hint text.
- Diagnostic lessons: lesson.diagnostic evaluates a saved or supplied lesson
  as a temporary diagnostic pack without changing progress entries. Report
  items separate passed and needs-work steps, set progressMutation=false,
  and never expose hint text.
- Assessment: lesson.assessment separates verified implementation from
  assessed knowledge. A passed check is implementation verification, not a
  knowledge assessment. Review checkpoints remain external-review until a
  learner manually confirms review. Partial, ready-to-advance, complete,
  in-progress and prerequisite-blocked states are explicit.
- Deferred issue tracking: lesson.issue.add records gameplay, tutor, lesson
  or content issues separately from lesson progress; lesson.issue.resolve
  records a resolution and timestamp; lesson.issues lists bounded results.
  Issue data is stored atomically in UserSettings/TutorDeferredIssues-v1.json
  and never advances or rewinds lesson progress.
- Portable validators: lesson checks remain project-specific and portable;
  reusable checks do not depend on project gameplay classes or private APIs.
- Developer isolation: lesson.developer reports the active client scope.
  Supplying a clientId to lesson or window inspect/routine requests selects
  an isolated per-developer progress file under
  UserSettings/TutorTeaching-Profiles; the default legacy progress file is
  preserved for existing users.
- Hint protection: lesson.current, window.state and audit diagnostics never
  include an unrevealed hint value. A revealed hint is shown only through
  the existing learner hint control.
- Measured explanations: RuntimeChecks checks can be explained with
  TutorTeaching.ExplainRuntime, separating measured actual/expected values
  from inferred likely-cause hypotheses.
- Remote lesson window control: window.state reports open, view and focus
  state with filtered current-lesson lines; window.control supports lessons,
  review, settings, focus and refresh commands without exposing hidden hints.

## Dedicated Tutor MCP and AI interoperability (1.8.0)

Tutor Study 1.8.0 ships an optional, dedicated MCP stdio server in
Tools/tutor-mcp.mjs with the local bridge helper in Tools/bridge.mjs. The MCP
adapter uses standard JSON-RPC MCP interfaces (initialize, tools, resources,
prompts and ping) and requires Node.js on the developer machine. The Unity
Editor package itself does not install Node, another Unity MCP package or any
external service and does not require a network connection. No Chat on
Steroids, OpenCode or other MCP package is required.

Initialize returns discoverable onboarding and teaching instructions. Eleven
tools are exposed: tutor_status, tutor_guide, tutor_inspect, tutor_lesson_info,
tutor_window_state, tutor_runtime_assert, tutor_window_control,
tutor_lesson_action, tutor_temp_lesson, tutor_deferred_issue and tutor_task.
Read-only tools are annotated accordingly and first. Oversized inspection
responses are compacted into valid JSON summaries under the 24000-character
result bound rather than cutting JSON mid-value. State-changing tools
require explicit learner approved=true, remain bounded by the local bridge
permissions, trust, task scopes, collaboration guard and authorization rules,
and never accept raw project mutation actions. Bridge-level trusted bounded task
scopes are the only exception: a local trusted client with the matching scope may
call play.enter, play.exit, input.sequence/start or verify.run without
per-request approval; input.observe and visual capture start always require
approved=true. Trust keys are read only by the
bridge helper and are never printed by the MCP server or this documentation.

Resources provide progressive documentation under tutor://docs/index with one
readable topic per request (overview, quickstart, teaching, inspection,
evidence, collaboration, troubleshooting, fallback, client-config, handoff and
bridge-protocol). Summaries are small; full guides and tool results are capped
to limit AI context consumption. Reusable prompts cover starting a lesson,
diagnosing a Unity issue and reviewing learner work before confirmation.

Protocol compatibility negotiation supports MCP protocol versions 2025-06-18,
2025-03-26 and 2024-11-05, and tutor_status reports dynamic server tools,
resources, prompts and live bridge protocol/capabilities/version. This is
independent from the lower versioned Tutor file bridge protocol.

Guided client setup: run
node Tools/tutor-mcp.mjs --print-config --client claude-desktop --project <path>
Supported templates: claude-desktop, claude-code, cursor, vscode, windsurf and
opencode. For clients with partial MCP support, use only tools (status, guide,
inspect, lesson info); for clients without MCP, follow the fallback guide and
use Tools/bridge.mjs discover/status/send/recover commands with the handoff
prompt. No client configuration file is edited automatically.

Security and safeguards: read-only inspect and lesson diagnostics run without
changing progress or scene objects; selection/temporary lesson/deferred issue/
task tools require explicit approval and preserve existing bridge safeguards.
Fresh-conversation independent acceptance and live AI client interoperability
remain documented acceptance items; the included protocol harness exercises
the standard stdio contract and live bridge.

## Audit, benchmarks, auto-highlight and onboarding path fixes (1.11.0)

Tutor Study 1.11.0 is a private hardening release. Guided first-run setup now
shows the resolved full path to the packaged \`Tools/tutor-mcp.mjs\` helper, and
Settings adds an opt-out for automatic read-only lesson target highlighting.
Auto-highlight runs only in trusted, authorized Edit mode, pings one unique
objective-like target without changing selection and deduplicates per step,
target and developer scope.

Added \`TutorTools/requirements-audit.mjs\`, \`TutorTools/benchmark.mjs\` and
security/release audit procedures plus measured MCP/context bounds in
\`docs/tutor-benchmarks.md\` and JSON results. The MCP status tool reports its
own bounded process memory and CPU counters for overhead measurement. Existing
safeguards, archives and learner data stay in place; independent external
acceptance remains required before any public release.

## Environment diagnostics and self-service setup (1.13.0)

Tutor Study 1.13.0 adds read-only environment diagnostics through bridge
action environment.status and MCP tool tutor_environment. The bounded
tutor-environment-1 report checks package resolution/source/version and
manifest/lock consistency, optional dependency presence (Input System,
Cinemachine, uGUI, Test Framework, URP, Pipeline), optional Node.js 18+ runtime
discovery, the resolved Tools/tutor-mcp.mjs path, bridge manifest freshness and
state, local trust/read/action status and progress storage. It reports eight
checks with actionable nextStep guidance and never displays trust keys.

MCP adds the environment progressive guide topic and tutor_environment
read-only tool. Guided onboarding and diagnostics can point the learner to the
resolved packaged MCP script or Node/bootstrap issues without modifying files,
packages, lock files or Editor settings. Diagnostics are point-in-time and do
not download, repair, import, publish or reconfigure anything.

## Universal AI connectivity and guided client setup (1.13.0)

Tutor Study 1.13.0 extends the dedicated MCP server with read-only
\`tutor_connectivity\` discovery and \`tutor_client_setup\` guided setup for nine
client targets: claude-desktop, claude-code, cursor, vscode, windsurf, opencode,
codex, gemini-cli and generic-stdio. Discovery reports live Editor ownership,
multi-editor conflict without an explicit project, client config candidates,
recovery guidance and config-write capability without secrets. Plan and
validate are read-only; apply/rollback require both --allow-config-write and
explicit approved=true, stay inside --config-root, back up originals and
restore/delete cleanly, preserve unrelated JSON keys, reject traversal/invalid
configs, and write Codex TOML through idempotent managed markers. Transport is
local stdio with no network listener; no dependency on other Unity MCP packages.

This is an incremental private development release. Later milestones cover
remaining distribution, final acceptance and public-readiness requirements.
## Cross-cutting release integrity and distribution documentation (1.9.0)

Tutor Study 1.9.0 adds private-release integrity and acceptance tooling. The
repository release manifest (TutorTools/release-manifest.json) records every
private development archive with its commit, byte size and SHA-256 hash and
keeps publicRegistryPublished=false. TutorTools/release-audit.mjs checks the
manifest, reachable release commits, archive hashes/sizes, path safety, package
metadata and version agreement, layered packaged files, obvious secret shapes
and required documentation. TutorTools/verify-acceptance.mjs composes the audit,
MCP protocol tests, analyzer gate, standalone package verification and optional
EditMode/live checks into one reproducible milestone run.

Documentation now defines the bridge and MCP protocol versions and authorization
boundaries (docs/tutor-protocol.md), units/time/sampling/evidence semantics
(docs/tutor-units-semantics.md), an honest compatibility matrix
(docs/tutor-compatibility.md; Windows Unity 6000.3.28f1 verified, macOS/Linux
and older Unity versions untested), documented known limitations
(docs/tutor-known-limitations.md), a milestone release checklist
(docs/tutor-release-checklist.md) and private installation/upgrade/AI
connection steps (docs/tutor-installation.md). These materials do not claim
public release readiness; independent acceptance items remain pending.

## Consolidated AI-first learning interface and onboarding (1.10.0)

Tutor Study 1.10.0 consolidates the default Tools/Unity Tutor menu to four
primary entries: Open Unity Tutor, AI Connection, Settings, and Advanced Tools.
Legacy manual tools (Lesson Builder, Runtime Lab, Debug Lab, Script Connections,
Live Watch, Spaced Review, local session toggles and assistant trust) remain
available under Advanced Tools for compatibility and manual operation, but are
removed from the default learning path.

Open Unity Tutor keeps guided lessons and spaced review in one primary window
and adds direct buttons for AI Connection, Guided Setup and Settings plus an
optional evidence guidance panel. AI Connection shows version, trust state,
read-write/action flags, active automation, task scope summaries, collaboration
mode and never displays or copies the trust key; it provides bounded buttons to
enable/revoke local trust and cancel active automation. Guided Setup walks
through package installation, authorization, AI client command templates and
opening the learning view. Settings stores UI preferences and reset actions in
EditorPrefs while preserving progress/trust stored outside the package.

These interface improvements are documented as development-release UI with
truthful limitations; independent unfamiliar-learner acceptance remains an
external acceptance item rather than self-certified.


## Onboarding and bounded project context (1.14.0)

Tutor Study 1.14.0 adds tutor_context, a read-only, private, bounded
tutor-context-1 snapshot for starting or resuming a fresh AI conversation. It
summarizes environment, project architecture and bounded project-relative
references, current lesson progress/objective and implementation-versus-
knowledge assessment, issue counts, last session verification checks and
non-secret preferences. Hidden hint text, trust keys, absolute user paths, raw
client identifiers and free-text issue summaries are excluded.

Sections are capped at 24 facts each. Every section has a deterministic
revision and the snapshot has a compact revision plus ttlSeconds=30. Passing
sinceRevision returns unchanged=true without repeating facts, changed sections
only when a cached prior snapshot exists, or a bounded full snapshot on a cache
miss. expectedLessonRevision/expectedProjectRevision mismatches report
conflicts and requireFreshVerification=true so a tutor re-checks instead of
replaying actions. Observations at generatedUtc are facts; learner knowledge is
not inferred from check passes and past context can become stale after 30
seconds. Progressive guidance and prompt resume_tutor_session support
cross-client start-or-resume without relying on prior chat memory.


## Adaptive teaching intelligence (1.15.0)

Tutor Study 1.15.0 adds read-only tutor-teaching-plan-1 guidance through the
bridge teaching.plan action, the MCP tutor_teaching_plan tool, progressive topic
tutor://docs/adaptive-teaching and prompt guide_next_teaching_step. It supports
teaching, practice, diagnostic, review and implement modes with assistance
levels 0-5 strictly enforced. Level 0 is Socratic objective-only; levels 1-5
progress from concept cues through targeted nudges, scaffolds, guided
comparison and verbal walkthroughs. Raw hidden hint text is never disclosed in
the plan; hint planning is redacted and learner-controlled hint UI remains
unchanged.

Plans return one next step, up to three alternatives, progressive support up
to the selected level, partial objective, prerequisite-aware adaptive
difficulty and practice exercise, recurring mistakes and prior attempts from
bounded caller history, observed runtime failures, and a clear boundary between
implementation evidence and learner knowledge. Learner-controlled advancement
is explicit; automatic progress mutation and automatic advance are false.
Independent practice and AI-assisted practice explanations remain separated.
Invalid modes or levels fail safely; no trust keys, secrets, absolute project
paths or unrevealed hints are included. The planner is advisory, not proof of
mastery. All existing archives remain preserved; this is a private development
release.

## Integrated interactive learning view and accessibility (1.16.0)

Tutor Study 1.16.0 adds the integrated read-only tutor-learning-view-1 view to
the primary Study window and to the dedicated MCP server. The toolbar exposes
Compact, Large text, High contrast and RTL label preferences, also available in
Tutor Study Settings with a Reset UI layout control. StudyWindow summarizes the
current objective, live expected versus actual values, implementation versus
knowledge assessment, safe highlight availability, review summary and redacted
connection/automation status without exposing hidden hint text or trust keys.

The view is a read-only presentation snapshot (readOnly=true,
progressMutation=false). Hint text is never included (hintTextIncluded=false,
rawHintDisclosed=false). Automatic highlighting remains gated by local trust,
evidence guidance and auto-highlight preferences in Edit mode and never changes
selection or advances progress. Review summary reports decks, concepts,
recalled twice, solved, due now, demonstrations, current card metadata and next
due time without revealing hidden hints. The learning.view local bridge action
and MCP tool tutor_learning_view expose the same structured view to authorized
assistants.


## Portable C# structural and heuristic analysis (1.17.0)

Tutor Study 1.17.0 adds the portable read-only tutor-code-analysis-1 report
through the code.analyze action and the dedicated MCP tool
tutor_code_analysis. It scans bounded Assets C# sources and reports type
declarations, base lists, lifecycle hooks, serialized fields, events, lexical
cross-file references, syntax balance, and heuristic findings with concrete
alternatives for suspected hot-path component/camera/debug/LINQ/allocation
lookups, serialized reference initialization, async void methods, unchecked
GetComponent dereferences, tag comparisons, coroutine/LINQ/Instantiate/Destroy
and Find patterns. Unused Unity script candidates are flagged only when no
other scanned source lexically references the type; scene/prefab GUID wiring
is not inspected and such findings are review candidates only.

The analyzer bundles no Roslyn or Microsoft.CodeAnalysis binaries and requires
no end-user analyzer dependency. Analysis levels are structural, heuristic
and runtime-boundary: source heuristics never replace the Unity compiler,
Play Mode/runtime.assert, read-only inspect scopes or learner assessment.
Bounds are 80 files, 512 KB per file, 4 MB total, 160 findings, 24 findings
and 24 types per file, 180 items with explicit truncation/limitations.
Project-relative paths only are returned; comments/strings are stripped before
pattern matching to reduce false positives; trust keys and secrets are never
reported. MCP response default is a valid bounded summary; detail=full returns
the bounded report. Use tutor_code_analysis to guide review, not to claim
correctness or learner mastery without runtime and assessment evidence.
## Advanced gameplay verification primitives (1.18.0)

Tutor Study 1.18.0 adds a bounded read-only gameplay verification catalog and
deterministic planner in TutorGameplayVerification.cs, exposed through the
verification.catalog and verification.plan bridge actions and the dedicated
read-only MCP tool tutor_verification.

The catalog uses schema tutor-verification-catalog-1 and covers suites
locomotion, jump, camera, input and all; nine generic patterns (walk-forward,
run-sprint, strafe-right, movement-stop, jump-arc, coyote-buffer, camera-orbit,
camera-relative, mouse-drag-scroll); nine input primitives for keyboard,
mouse and sustained/impulse/recovery phases; and nine builtin measurement
kinds. Patterns are generic probes without hardcoded gameplay classes.

Plans use schema tutor-verification-plan-1, derive deterministic case ids and
seeded timing jitter from pattern, target, seed, retry policy, expected-failure
policy and baseline; are bounded to 16 cases and 20 seconds estimated per case;
validate phases, measurements and assertions through existing validators; and
report prerequisites including Input System, Play Mode, target, motion
component, grounding and cleanup contract. Infrastructure gaps produce
warnings rather than fabricated success. Plans are read-only and perform no
progress mutation; execution requires a separate explicitly approved
input.sequence or other authorized automation.

Outcome classification uses schema tutor-verification-outcome-1 and reports
passed, expected-failure-observed, regression, cleanup-incomplete, inconclusive,
blocked, no-response, cancelled or unclassified; bounded history stores the
last 16 outcomes and comparison reports compatible, regression or improved
deltas. No real save files are written or overwritten. MCP default returns a
compact valid-JSON summary; detail=full is capped to 24,000 characters and
never includes trust keys, raw client ids or absolute project paths. Gamepad,
touch and physical-device timing are documented limitations of this primitive
catalog.


## Comprehensive Unity-wide adapters (1.19.0)

Tutor Study 1.19.0 adds the bounded read-only tutor-adapters-1 hub through the
adapters.query bridge action and dedicated MCP tutor_adapters tool. Fifteen
structured adapter domains summarize available Unity project state: physics
and movement, rendering and render pipelines, animation, input, cameras, UI
and UI Toolkit, navigation, audio, terrain, prefabs, assets, scenes and build
configuration, effects, optional networking types and collaboration status.

Queries support adapter/title/domain substring filtering, category filtering,
offset pagination, limit 0-24 (default 12) and detail summary/full. Reports
bound adapters to 20, facts to 48, samples to 24, items to 240 and pages to 12
by default; summary mode reduces per-adapter facts to 12 and samples to 6.
Invalid detail, negative offset or invalid limits are rejected. Optional
packages such as Cinemachine, URP/HDRP, Timeline, VFX, Addressables, Netcode or
Mirror are detected by reflection and reported as unavailable when absent.

All adapter observations are read-only, non-networking and non-mutating.
Reports expose no trust keys or absolute project paths. Adapter facts are
point-in-time component/scene/asset observations and do not prove gameplay
behavior; use inspect scopes, runtime assertions and lesson assessment for
deeper verification. MCP responses default to compact bounded valid JSON with
detail=full capped to 24,000 characters.

## Visual debugging evidence (1.20.0)

Tutor Study 1.20.0 adds the bounded read-only tutor-visual-evidence-1 report
through visual.evidence and the MCP tutor_visual_evidence tool. It samples the
existing FrameTrace ring (up to 64 points), computes duration/path/displacement,
speed, height, p95/average/max frame-time slow-frame counts, grounded
transitions, contacts, yaw span and allocation metrics, correlates bounded
console and missing-script/reference signals, and generates two lightweight
SVG graph strings (top-down path and frame-time/speed; max 16,384 chars each).
A bounded 8-view comparison history reports improved/regressed/similar metric
deltas. It is read-only, creates no screenshots/images, performs no input or
progress mutation, emits no absolute paths or trust keys, and reports empty
traces explicitly rather than fabricating success. MCP summary omits SVG bodies
and detail=full remains capped to 24,000 characters.

## Collaborative learning profiles and shared objectives (1.21.0)

Tutor Study 1.21.0 adds local bounded collaborative learning metadata: atomic
participant profiles with explicit consent and independent-AI declarations,
shared objectives visible only to owners/consenting peers, owner-controlled
completion, duplicate-title/withdrawn-consent conflict detection, viewer
filtering and a six-step independent two-developer procedure. Read-only
collab.learning/tutor_collab_learning reports redact display names, trust keys
and paths; mutations via collab.participant/objective or tutor_collab_action
require explicit approved=true, never share credentials, edit scenes or alter
learner progress. Scene Fusion safety remains authoritative and live two-
developer acceptance remains external.

## Portable lesson sharing bundles (1.22.0)

Tutor Study 1.22.0 adds bounded tutor-lesson-share-1 bundles for portable lesson
sharing: preview validates schema, portable target/path rules, lesson-id and
author text, SHA-256 pack integrity, credentials-like content rejection, and
returns bounded step/hint counts with redacted items and no pack/hint text.
Approved export writes only Library/TutorStudy/Shared/<lessonId>-<sha12>.json
atomically and never writes Assets/saves/progress or auto-imports. Preview is
not a signature/trust credential; learners explicitly activate shared lessons
in their own environment. MCP exposes read-only preview and approved export
with no network/git/trust-key disclosures.

## Knowledge, retention and mastery assessment (1.23.0)

Tutor Study 1.23.0 adds the local evidence-backed tutor-mastery-assessment-1
ledger and assessment engine. Implementation checks, diagnostic tests,
completion, elapsed time and AI-assisted practice are recorded but never
treated as independent mastery. Independent explanation, reconstruction,
debugging, transfer and application evidence are weighted and aged with
deterministic retention decay. Reports include concepts, evidence counts,
mastery levels (unproven, implemented-unverified, emerging, practicing,
needs-review, retained), due reviews, prerequisite satisfaction,
recommendations and explicit advisory limitations. Retained mastery requires
both independent understanding and independent application, average score at
least 70, retention at least 65 and no due review. Prerequisite gaps such as
camera control needing input actions are shown before recommending advancement.

The local ledger lives in UserSettings/TutorMastery-v1.json with atomic
ProgressStore backup/recovery and student isolation. Validation rejects
contradictory independent/AI-assisted flags, credential-like or control text,
out-of-range scores/weights and malformed bundles. Export/import uses bounded
tutor-mastery-evidence-1 JSON with optional merge that preserves existing
same-student evidence and rejects foreign overwrite. Bridge read-only actions
mastery.assessment/mastery.export and approved ledger actions
mastery.evidence.add/mastery.evidence.import are exposed through MCP as
tutor_mastery_assessment and tutor_mastery_record, with progressive docs at
tutor://docs/mastery-assessment. Bridge requests are bounded to 128 KiB; MCP
tool results remain capped at 24,000 characters. No network, trust keys,
absolute paths, project mutations or learner-progress changes are performed.
Mastery reports are advisory observations, not proof of ability, and long-term
learning-outcome validation remains external.

## Permission-controlled Editor implementation (1.24.0)

Tutor Study 1.24.0 adds an explicit-permission, dry-run-first implementation
controller for bounded practice fixtures. Reports use schemas
tutor-controlled-edit-preview-1 and tutor-controlled-edit-1. Read-only preview
and history are exposed through the edit.preview/edit.history bridge actions
and MCP tools tutor_editor_plan/tutor_editor_action.

Only temporary fixtures whose names begin TutorStudyPractice_ are owned, and
add-component/set-property act only on marker-owned fixtures. Components are
allowlisted (BoxCollider, SphereCollider, CapsuleCollider, Rigidbody,
CharacterController, AudioSource, Light, Camera, Animator, MeshFilter,
MeshRenderer); property changes are limited to named Transform fields or
bounded serialized values. Previews validate inputs, calculate deterministic
64-hex plan IDs, show current/proposed values and never mutate the scene.

Apply and rollback require both explicit learner approval (approved=true) and a
local trusted task scope granting capability edit; MCP cannot grant the scope.
A stale planId is rejected as a conflict, every apply is re-previewed, and only
this controller's changes can be rolled back. A bounded 16-entry journal records
attribution tutor-controlled-edit, dirty state before/after, verification and
issues. No arbitrary GameObjects, scripts, assets, prefabs, scene saves,
network calls, trust-key access or learner-progress mutations are allowed.
Collaboration and bridge authorization safeguards remain intact. Use only
disposable/practice scenes; verify results with read-only evidence after apply.


## Compatibility architecture and capability matrix (1.25.0)

Tutor Study 1.25.0 adds the read-only tutor-compatibility-1 diagnostic report
available through compatibility.report and the MCP tutor_compatibility tool.
It documents the locally verified boundary (WindowsEditor, Unity 6000.3.28f1,
Node 26.15.1 for the optional MCP adapter) and reports other Unity 6000.3.x
builds as compatible-unverified, other versions as outside-declared-range and
macOS/Linux platforms as unverified rather than claiming support.

The capability matrix probes Input System, Cinemachine, uGUI, UI Toolkit, URP,
HDRP, Test Framework, Timeline, Addressables, TextMesh Pro and built-in
analysis/adapters/controlled-editing/MCP integration through reflection or
managed boundaries. Missing optional capabilities provide fallbacks and a
bounded degradation plan without failing core Editor features. Render pipeline
and architecture are observed; pipeline-specific visuals still require runtime
checks.

Path portability accepts Unicode and spaces, normalizes forward slashes,
rejects traversal/control characters and flags long paths over 240 characters.
Runtime storage is configurable by runtimePath validation, environment
TUTOR_STUDY_RUNTIME_PATH or client setup without creating or migrating files
during diagnostics. A bounded error manifest with recovery guidance covers
unverified Unity/platform/pipeline, optional unavailable, invalid/long paths,
package root, unsupported Node and bridge protocol mismatch. The MCP result is
compact by default (absolute normalized paths omitted) with bounded full detail.
## Performance and context efficiency (1.30.0)

Tutor Study 1.30.0 reduces MCP onboarding context without removing access to
full capabilities. A compact tutor_onboarding response returns four first
steps, six recommended tools, three resources, three prompts, approval and
privacy rules and context-efficiency guidance in a bounded onboarding schema
(tutor-onboarding-1). tutor_status now supports detail=compact/full; compact
defaults keep health, protocol, state, capability counts and key tools while
requesting full detail when deeper diagnostics are needed. Full feature
documentation remains available progressively through tutor_guide/resources
and tutor_status detail=full.

Measured targets and benchmark coverage: MCP startup median <1000 ms; compact
onboarding transcript <2000 tokens; compact status <500 tokens; live status
p95 <500 ms; live inspection p95 <1000 ms; MCP process RSS <100 MB; zero
external network calls. Benchmark outputs include onboarding/status sizes,
startup, live call latency, inspection response bounds and point-in-time
Editor working set/CPU deltas. Results are observations, not universal
performance guarantees; optional package availability and host load affect
latency. See docs/tutor-benchmarks.md and TutorTools/benchmark.mjs.

## Security, privacy and recovery audit (1.30.0)

Tutor Study 1.30.0 adds read-only tutor-security-audit-1 through security.audit and MCP tutor_security_audit. The metadata-only report covers trust/read/action automation state, project binding hash (no absolute path), bounded store existence/size/backup metadata without reading contents, advisory recovery actions (automatic=false, never automatic deletion/repair), dependency/license inventory, and privacy/validation policies. It never prints trust keys, enables telemetry or network calls, or mutates trust, progress, scene or store data. Defensive helpers redact credential-like values and absolute paths and validate bounded untrusted lesson JSON against injection, control characters and traversal. See docs/tutor-security-recovery.md and docs/tutor-security-audit.md.

## Distribution and maintenance readiness (1.30.0)

Tutor Study 1.30.0 keeps distribution as a private local Unity Package Manager tarball with no public registry publication. The package-only archive excludes private workspace/docs/reports and is reproducibly rebuilt byte-for-byte by TutorTools/package.mjs, verified by release-audit.mjs and test-distribution.mjs (package layout, integrity/checksum, dependency/license inventory, guidance inventory and live installed layout).

Adds read-only tutor-distribution-1 through distribution.status / MCP tutor_distribution: package identity/source, package-only/private-file checks, README/tools/node-adapter presence, checks and maintenance guidance, explicit licenseFilePresent=false blocker and external-acceptance blocker, publicRegistryPublished=false/privateDevelopment=true/publicReady=false. It never publishes, auto-updates, writes/deletes files or reveals secrets.

Maintenance guidance is documented in docs/tutor-distribution.md and CHANGELOG.md: private quickstart, upgrade/migration preserving UserSettings trust/progress/config, troubleshooting, AI and instructor guides, bug report template, diagnostics, offline/uninstall behavior, dependency/license inventory and release readiness. Actual public readiness remains blocked by absent LICENSE, independent security review and external acceptance.

## Benchmark fixtures and acceptance matrix (1.30.0)

Tutor Study 1.30.0 adds a read-only acceptance matrix snapshot (tutor-acceptance-matrix-1) through acceptance.matrix and MCP tutor_acceptance_matrix, plus deterministic benchmark fixtures (TutorTools/test-fixtures.mjs) and an acceptance matrix generator/validator (TutorTools/acceptance-matrix.mjs). The report tracks original 142 requirement counts (132 verified complete, 7 awaiting external acceptance, 0 partial/not-started, 3 external-blocked), X01-X18 verified-local expansion, 9 fixture categories, 9 benchmark envelope targets, local harness availability (development checkout) and explicit external blockers; publicReady=false and externalAcceptanceRequired=true. It never runs tests, writes project files, publishes publicly or exposes trust keys/absolute paths.

The fixture corpus deterministically materializes 69 files across nine categories in disposable Unicode/space temporary roots: clean script, compile-error script, 60-source large project, Unicode/space data path, valid/injected/credential/corrupt lesson JSON and optional package manifest/lock stubs. The acceptance matrix generator validates original requirement counts/sets, X01-X18 evidence, release archive bytes/hash, benchmark checks and emits docs/tutor-acceptance-matrix.json and docs/tutor-acceptance-matrix.md. Synthetic fixtures and single-host benchmarks do not replace independent external acceptance, cross-platform validation or owner licensing review.

## Code-analysis teaching guidance (1.30.0)

Tutor Study 1.30.0 enriches every structural/heuristic code-analysis finding with deterministic teaching fields concept, explanation and verification alongside the existing alternative and message. Mapping covers serialized wiring, async-void, hot-path lookup/camera/log/allocation, tag strings, LINQ, unused candidates, unchecked GetComponent, coroutine lifetime and instancing/destroy symmetry, with an explicit generic heuristic fallback.

Bridge code.analyze items append concept/explanation/verification and MCP codeToolResult compact/full payloads include them automatically. No new dependencies, Roslyn, compiler proof, runtime mutation or network call is added; findings remain review hints that require focused Play Mode/runtime evidence. See docs/tutor-code-analysis.md and docs/tutor-full-prompt-audit.md.

## Corrective safety and evidence integrity (1.31.0)\n\nTutor Study 1.31.0 is the first corrective cycle release after the independent audit of v1.30.0. It fixes all 22 registered defects: destructive fixture rollback and stale controlled-edit plans; zero-evidence gameplay success; stale performance metrics; late visual events; implicit-private and expression-body lifecycle analysis; prefabInstance portability; config rollback overwrite; uncertain interrupted mutation retryability; revoke failure visibility and session invalidation; collaboration guard coverage for edit actions; measurement metric/kind mismatch; authenticated developer profile selection; 64-phase evidence; phase attribution isolation; speed/rotation statistics; adapter truncation/availability honesty; evidence-derived acceptance counts; internal-vs-external distribution readiness; coyote-buffer behavior assertions; and camera-relative diagonal checks.\n\nThe independent audit supersedes prior optimistic completion claims; historical records are preserved, while current reconciliation lives in docs/tutor-remediation-checklist.md and TutorTools/remediation-ledger.json (original prior verified rows conservatively downgraded pending re-audit and missing-scope completion). All public/external acceptance remains deferred; no LICENSE/public release.\n\n## Durable local attempt history (1.32.0)

Tutor Study 1.32.0 adds a bounded durable local attempt ledger (tutor-attempt-history-1) per learner: practice/diagnostic/explanation/debugging/review attempts with passed/failed/blocked/cancelled outcomes, optional independent flag and bounded note. Reads report totals, recent entries and grouped failure patterns for teaching follow-up. Writes require explicit approved=true and reject credentials, absolute paths, control characters and injection text. Attempt history is candidate evidence only and never mutates lesson progress, mastery, scenes or network state; max 512 entries globally with oldest eviction. MCP exposes read-only tutor_attempts and approved tutor_attempt_record.

## Gamepad, touch and physical input verification (1.34.0)

Tutor Study 1.34.0 extends optional Input System virtual input with validated gamepad buttons/sticks/triggers and normalized touch points while preserving keyboard/mouse pairing and no-Input-System portability. The runner creates at most one virtual keyboard, mouse, gamepad and touchscreen for the requested phases, requires one matching PlayerInput control scheme, restores devices/settings/background behavior and reports sanitized per-phase input evidence plus independent device-count restoration. A single approved input.observe action (and MCP tutor_input observe) performs bounded focused-only physical device observation for 0.1-10 seconds with no device creation and no background capture; it stops on focus loss, pause, exit or cancel and reports hardwareIdentityVerified=false and explicit limitations. The verification catalog adds gamepad-move, gamepad-jump and touch-drag-look; MCP adds tutor_input and the input-verification docs topic. No public release or external acceptance is claimed.

## Project intelligence, primitive identity, adaptive teaching and gameplay scenarios (1.40.0)

Tutor Study 1.40.0 adds bounded read-only project intelligence
(tutor-project-intelligence-1, bridge project.intelligence, MCP
tutor_project_intelligence): project-aware retrieval, observed versus inferred
script/component/prefab/scene relationships, active-scene and saved GUID
evidence, and change-affected candidate systems. It never claims semantic,
gameplay-intent or runtime proof and uses explicit bounds and limitations.
Context source.files now includes a compact changed/changes signal within
the existing 24-fact cap.

Primitive identity validation (tutor-primitive-identity-1) identifies mesh
geometry from bounds/vertices plus collider/controller dimensions instead of
object or mesh names. A Sphere named Player fails a Capsule requirement;
custom capsule-equivalent geometry and explicit compatible alternatives can
pass only with verified support dimensions; missing, ambiguous, wrong-dimension
and unknown evidence fail closed with actionable Inspector guidance and no
automatic changes. Modern lesson flow and the legacy Unity Tutor queue
revalidate earlier observable steps before DONE auto-advance or completion.

Adaptive teaching adds durable repeated-mistake guidance, advisory prerequisite
recommendations, bounded learner-controlled assistance preferences
(fixed/less/more), concrete valid solutions, separated independent versus
assisted/unmarked evidence and failure explanations. Gameplay scenario
verification adds bounded additive scenario plans, serialized-property
change/state baselines, retained check/measurement evidence and named
regression comparisons plus an isolated generic fixture; existing catalog
counts remain unchanged. Private development release only; no public release or
external acceptance claim.

## Defensive review hardening and atomic recovery (1.39.0)

Tutor Study 1.39.0 is a private defensive-integration release following the
v1.38.0 integration and independent source review. Trusted automation replies now
always record the hashed owning client identity at completion; bridge recovery
fails closed with TRUST_CLIENT_UNBOUND when a trusted reply lacks that binding
and TRUST_CLIENT_MISMATCH on a different selected client. Absolute-path
redaction and portable-content validation cover UNC, Unix root and home paths
while preserving ordinary prose; export names reject Windows reserved device
stems and trailing spaces.

Progress, mastery and collaboration stores use bounded, reparse-aware reads.
Corrupt, oversized or tampered stores fail closed and retain the original files
instead of silently resetting or trusting stored metadata; collaboration fields
are validated strictly and MCP projections redact unsafe legacy values. Atomic
replace helpers fsync the temporary file and never delete the existing target
before moving the replacement; bridge replies, automation writes and shared
bundles use them (with reparse checks for shared bundles).

MCP client setup rejects symlinked or junction parent components, bounds reads
of configs, rollback markers and backups, and fsyncs temporary config files
before replacement. Documentation now states that local trusted bounded task
scopes are the only bridge-level exception to per-request approval for
play/input-sequence-start/verify, while input observation and visual capture
start always require approval, and clarifies that security-audit reports omit
local paths while operator diagnostics may include them. Private development
release only; no public release or external acceptance claim.

## Practical integration and release hardening (1.38.0)

Tutor Study 1.38.0 is a private integration release collecting the verified
post-1.37.1 work. Lesson auto-advance is independent of repaint cadence: an
explicit view lifecycle drives observation and commit, transient Editor states
such as compile, update or Play mode switches pause with a truthful reason and
start a fresh pulse when ready, and stale callbacks from a disabled or destroyed
window are ignored. Lesson feedback reports actionable expected and actual
values, component alternatives, project-aware gameplay prerequisites (actor,
CharacterController, active MainCamera, PlayerInput) and honest ambiguous or
missing targets.

Source indexing retains bounds and failure details, uses disk-only source truth
and path-free compiler provenance, invalidates context on source changes and
recovers safely when an MCP baseline is lost. Bridge recovery reports compact
input failure context and distinguishes prerequisite failures from gameplay
failures. An identity adapter centralizes legacy and Unity 7 64-bit object,
selection, scene and serialized-reference identity; Unity 6000.3.28f1 remains
the declared verified baseline and Unity 7000.0.0b2 is an outside-range beta
probe only. Expired abandoned read claims older than ten minutes become durable
INTERRUPTED_NOT_REPLAYED evidence instead of staying pending forever; fresh
claims are still resumed. Private development release only; no public release
or external acceptance is claimed.

## Corrective preview authorization and safe rollback (1.37.1)

Tutor Study 1.37.1 is a private corrective integration. Lesson package previews
now carry a deterministic 64-character lowercase stateFingerprint and the
effective replaceExisting setting. Bridge apply requires the approved
preview's expectedStateFingerprint and the same replacement flag; missing,
invalid, stale, changed-payload or flag-mismatched requests are rejected before
any staging, backup or write. The MCP tool requires the same arguments, and
both MCP and the Lesson Packs UI discard stale previews, require a fresh preview
and fresh explicit confirmation, never auto-retry and never flip the
replacement flag. Raw package payload changes (including whitespace) invalidate
the preview.

Managed paths are validated segment by segment for containment, reparse points,
regular-file bounds and symlink-safe staging/backup creation. Rollback restores
or removes only targets that still match the bytes written by that apply, leaves
intervening learner edits untouched, preserves backups when any rollback step
fails and reports the failure without silent retry. Managed lesson and manifest
reads are bounded. Objective IDs remain metadata identity; progress is never
rewritten by package operations. Focused hardening regressions cover traversal
and reparse denial, bounded reads, rollback failures, intervening edits, stale
fingerprints and objective-ID progress preservation. Integration regressions
exercise the packaged bridge/UI/MCP paths with actual tutorial pack roots and
trusted authentication.

## Versioned lesson packages and templates (1.37.0)

Tutor Study 1.37.0 adds preview-first lesson package import/apply and in-memory
drafts through Tools > Unity Tutor > Open panel > Lesson Packs, bridge
lesson.package.templates/preview/draft/apply and MCP tutor_lesson_package.
Preview validates schema, portability, prerequisites and ownership conflicts
without echoing hints, step text, raw package JSON or absolute paths. Apply
requires explicit approval plus trusted task scope lessons for trusted clients,
confirms replacements separately, backs up replaced files and rolls back failed
staging/commit. It never edits progress, Assets, selection or runtime lesson
state. After a successful apply, reload lessons explicitly before selecting or
displaying them. The bridge caps packageJson at 24,000 characters; the Editor
UI/service accepts packages up to 240,000 characters.

## Accessibility preferences and keyboard controls (1.36.0)

Tutor Study 1.36.0 adds a persisted text-scale preference (100/125/150/175%) with legacy large-text mapping to 125%, WCAG contrast palettes for light, dark and high-contrast themes, bidi-safe RTL text layout with isolation for paths and code identifiers, wrapped narrow-width controls, and keyboard focus navigation with visible focus rings across lesson, review and learning windows. Confirmation banners support Enter/Space to confirm and Escape to cancel without mutating progress or hints on cancellation. The read-only learning view exposes additive textScale information.

## Explicitly approved Game view capture (1.36.0)

Tutor Study 1.36.0 adds optional local Play Mode Game view PNG capture through visual.capture.start/status/cancel/list/replay/frame/compare, the MCP tutor_visual_capture tool and the visual task capability. Start always requires explicit approved=true, a focused unpaused Game view, an active Play Mode session and a visual scope; untrusted clients also need enabled actions. No automatic, background, desktop, OS-window or clipboard capture exists. Sessions are bounded to 1-8 frames, 0.1-5 second intervals, at most 10 seconds, 128-1024 px maximum dimension, 1.5 MB per frame, 6 MB per session, 12 MB store and 4 retained sessions under Library/TutorStudy/VisualCaptures. Capture stops on focus loss, pause, cancellation, Play Mode exit or reload with independent restoration cleanup; stale staging and owned textures are cleaned up. Read operations are local-only and never mutate progress, scenes or assets. The frame MCP result returns a verified bounded PNG image content block with compact metadata; base64 frame data is never included in text summaries, errors or logs. Starting capture is blocked while Scene Fusion collaboration is connected; reads and cancel remain safe. Legacy single-client trust stores still require explicit migration and are never rewritten implicitly.

## Context expectations, compiler provenance and per-client trust (1.35.0)

Tutor Study 1.35.0 adds deterministic per-attribute context revisions, bounded incremental diffs, forwarded expectation checks (overall/section/attribute/attempt revisions plus observedUtc/maxAgeSeconds TTL), stale conflict reporting and safe-resume guidance to bridge context.snapshot and MCP tutor_context. Stale results set requiresFreshVerification and warn against replaying previous state-changing requests. Attempt continuity is summarized read-only for the authenticated developer (no learner ids or notes) and appears in tutor_context and tutor_teaching_plan; client-supplied learner overrides are never used for context.

Source indexing keeps deterministic source-only fallback and optionally uses a reflection-only local Roslyn compiler when available, exposing bounded semanticStatus/semanticBackend, fallbackReason, provenance, counters and compilerDiagnostics through tutor_source_index. Compiler evidence is bounded point-in-time support, not proof of runtime behavior or learner knowledge.

Local trust uses schema tutor-trust-2 with independent per-client records, keys and task scopes. Legacy single-client stores are refused until explicitly migrated with Tools > Unity Tutor > Advanced Tools > Assistant Trust > Migrate legacy single-client trust; they are never overwritten implicitly. Multiple clients require --trust-client <id> in the bridge/MCP tools or explicit matching credentials. Passing invalid credentials fails closed instead of falling back to session allowances, untrusted requests cannot cancel another client's active operation, and trusted response recovery requires a valid active local trust selection. Revocation stops only the matching client's operations where scoped, reports incomplete persistence, and denies in-session as a fail-closed measure. Never print trust keys or secrets.

`);


// Canonical USTAR headers contain no owner, host, absolute path or file timestamps.
const chunks=[];
for(const [name,bytes] of entries){
  const header=Buffer.alloc(512);
  const oct=(n,width)=>n.toString(8).padStart(width-1,'0')+'\0';
  header.write(name);
  header.write(oct(420,8),100); header.write(oct(0,8),108); header.write(oct(0,8),116);
  header.write(oct(bytes.length,12),124); header.write(oct(0,12),136);
  header.fill(32,148,156); header.write('0',156); header.write('ustar\0',257); header.write('00',263);
  header.write(oct(header.reduce((sum,n)=>sum+n,0),7)+' ',148);
  chunks.push(header,bytes,Buffer.alloc((512-bytes.length%512)%512));
}
chunks.push(Buffer.alloc(1024));
const archive=path.join(output,metadata.name+'-'+metadata.version+'.tgz');
fs.mkdirSync(output,{recursive:true});
const payload=Buffer.concat(chunks);
fs.writeFileSync(archive,gzipSync(payload,{level:9}));
const packed=fs.readFileSync(archive);
assert(gunzipSync(packed).equals(payload));
console.error(entries.size+' files; sha256 '+createHash('sha256').update(packed).digest('hex'));
console.log(archive);
