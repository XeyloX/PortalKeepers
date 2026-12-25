import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {gzipSync,gunzipSync} from 'node:zlib';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../',import.meta.url));
const output=path.join(root,'Library/UnityTutor');
const source=path.join(root,'Assets/Editor/TutorStudy');
const metadata={name:'com.tutorstudy.editor',displayName:'Tutor Study',version:'1.5.1',
  description:'Local lessons, review, debugging exercises, frame history, bounded runtime checks, virtual input and local bridge discovery.',
  unity:'6000.3',dependencies:{'com.unity.modules.physics':'1.0.0','com.unity.modules.ai':'1.0.0',
    'com.unity.modules.screencapture':'1.0.0','com.unity.modules.imageconversion':'1.0.0'}};
const entries=new Map();
function add(name,data){
  const bytes=Buffer.from(data.toString().replace(/\r\n/g,'\n'));
  assert(Buffer.byteLength('package/'+name)<100 && !name.includes('..'),'Invalid package path');
  assert(!/devquest|portalkeepers|xeylox|itays|cloudflare|workers\.dev|github\.com/i.test(bytes.toString()),'Project or service identifier in '+name);
  assert(!entries.has('package/'+name));
  assert(!/https?:\/\/|UnityWebRequest|HttpClient|System\.Net|Application\.OpenURL|systemCopyBuffer|[a-z]:[\\/]|@\w+\.|api[_-]?key|Bearer |password|token\s*=|BEGIN .*PRIVATE KEY/i.test(bytes.toString()),'Unexpected external reference in '+name);
  entries.set('package/'+name,bytes);
}
add('package.json',JSON.stringify(metadata,null,2));
add('package.json.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd1\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('README.md.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd2\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Editor.meta',fs.readFileSync(source+'.meta'));
add('Editor/Actions.meta',fs.readFileSync(path.join(source,'Actions.meta')));
for(const file of ['LessonBuilder.cs','MotionRun.cs','Wiring.cs','DebugLab.cs','RuntimeLab.cs','ProgressStore.cs','RuntimeChecks.cs','VirtualInput.cs','Actions/GameplayTakes.cs','Actions/TutorStudy.Input.Editor.asmdef',
  'Lessons.cs','LocalBridge.cs','Review.cs','StudyWindow.cs','UnityTutorWatch.cs','TutorStudy.Editor.asmdef'])
  for(const ext of ['','.meta']) add('Editor/'+file+ext,fs.readFileSync(path.join(source,file+ext)));
add('README.md',`# Tutor Study 1.5.1

Tutor Study is a standalone editor package for Unity 6000.3. It provides local
guided lessons, lesson authoring, spaced review, debugging exercises, frame
history, portable runtime assertions, bounded virtual input and a local file
bridge for assistants. It needs no account, service, companion app, login or
network connection.

## Install, upgrade and verify the package

1. Keep the original release archive, com.tutorstudy.editor-1.5.1.tgz, at a
   stable location outside the Assets folder.
2. In Unity 6000.3 open Window > Package Manager, choose the add menu and
   Install package from tarball, then select the archive.
3. Open Tools > Unity Tutor. The lesson, review, runtime and bridge tools work
   without project-specific gameplay scripts.
4. To upgrade from 1.5.0 or earlier with package identifier
   com.tutorstudy.editor, select the 1.5.1 archive. Lesson progress, review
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

Mutating bridge actions are only input.sequence, its alias input.start, and
input.cancel. They are rejected while local actions is disabled. Starting also
requires approved true, a target naming one PlayerInput or default Player, and
1-64 phases. Each phase has keys, duration 0.05-5 seconds, optional dx and dy
mouse delta and optional assertions and until arrays. Total duration must not
exceed 25 seconds. keys holds at most 64 Input System Key enum names other than
None; an empty array releases keys. Mouse deltas must be finite and at most
10000 in magnitude; they are sent once at phase start. Optional assertions are
sampled at phase end. Optional until is polled about every 80 ms after the next
frame and ends the phase early when all listed checks pass; failing by phase end
records the failed evidence and finishes FAIL. Movement baselines are captured
for every movement target in assertions and until before phase one starts. Both
lists are validated as 1-100 non-manual runtime checks when provided.

The optional Input System integration requires package 1.7 or newer, dynamic
input updates, an unpaused Play session and one active enabled PlayerInput
paired with exactly one keyboard and one mouse. Without that integration,
input.status reports UNSUPPORTED with supported false, while start and cancel
return ERROR. Other runtime assertions remain available.

A start writes RUNNING for its request id. The final OK, FAIL, CANCELLED or
ERROR result overwrites that same id response and carries aggregate checks and
detail. input.status reports supported, busy, the latest runner status and its
latest evidence without starting input. input.cancel cancels a running
sequence: the running id receives CANCELLED and the cancel id receives OK and
Cancelled. Cancelling while idle returns OK and Idle. If another input operation
is busy and cannot be cancelled, cancel returns ERROR. A busy or unapproved
start returns ERROR. Inspect status before retrying any uncertain command.

The runner clones InputSystem.settings instead of editing the persistent
settings asset. On completion, assertion failure, condition timeout, error,
cancellation, Play mode exit or assembly reload it unregisters callbacks,
restores the original paired devices and control scheme when available,
removes its virtual keyboard and mouse, restores the original Input System
settings and hide flags, destroys the temporary clone, restores the background
run setting and the PlayerInput auto-switch setting. Problems during cleanup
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

    You are helping me use Tutor Study 1.5.1 in my local Unity project at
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
are unavailable over the local read toggle alone.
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
