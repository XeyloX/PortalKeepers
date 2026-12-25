import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {gzipSync,gunzipSync} from 'node:zlib';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../',import.meta.url));
const output=path.join(root,'Library/UnityTutor');
const source=path.join(root,'Assets/Editor/TutorStudy');
const metadata={name:'com.tutorstudy.editor',displayName:'Tutor Study',version:'1.4.0',
  description:'Local lessons, review, debugging exercises, frame history and gameplay checks.',
  unity:'6000.3',dependencies:{'com.unity.modules.physics':'1.0.0','com.unity.modules.ai':'1.0.0',
    'com.unity.modules.screencapture':'1.0.0','com.unity.modules.imageconversion':'1.0.0'}};
const entries=new Map();
function add(name,data){
  const bytes=Buffer.from(data.toString().replace(/\r\n/g,'\n'));
  assert(Buffer.byteLength('package/'+name)<100 && !name.includes('..'),'Invalid package path');
  assert(!/devquest|chatgpt|portalkeepers|xeylox|itays|cloudflare|workers\.dev|github\.com/i.test(bytes.toString()),'Project or service identifier in '+name);
  assert(!entries.has('package/'+name));
  assert(!/https?:\/\/|UnityWebRequest|HttpClient|System\.Net|Application\.OpenURL|systemCopyBuffer|[a-z]:[\\/]|@\w+\.|api[_-]?key|Bearer |password|token\s*=|BEGIN .*PRIVATE KEY/i.test(bytes.toString()),'Unexpected external reference in '+name);
  entries.set('package/'+name,bytes);
}
add('package.json',JSON.stringify(metadata,null,2));
add('package.json.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd1\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('README.md.meta','fileFormatVersion: 2\nguid: 91c49e562d1e4bb9ad3095d6ac620bd2\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
add('Editor.meta',fs.readFileSync(source+'.meta'));
add('Editor/Actions.meta',fs.readFileSync(path.join(source,'Actions.meta')));
for(const file of ['LessonBuilder.cs','MotionRun.cs','Wiring.cs','DebugLab.cs','RuntimeLab.cs','ProgressStore.cs','Actions/GameplayTakes.cs','Actions/TutorStudy.Input.Editor.asmdef',
  'Lessons.cs','LocalBridge.cs','Review.cs','StudyWindow.cs','UnityTutorWatch.cs','TutorStudy.Editor.asmdef'])
  for(const ext of ['','.meta']) add('Editor/'+file+ext,fs.readFileSync(path.join(source,file+ext)));
add('README.md',`# Tutor Study 1.4.0

Install the .tgz with Package Manager in Unity 6000.3. Keep the file at
a stable location. To upgrade from earlier versions, choose the new tarball and keep
UserSettings. Remove any differently named older package or source copy
before installing. No account, service, companion app or login required.

Use Tools > Unity Tutor > Guided Lessons in a practice scene. Create a
Checkpoint object, then configure a trigger. Highlight object pings an
existing target. Hints and progress are local to the project. Review has
two starter questions. Live Watch shows selected objects and recent samples.

To author lessons put one JSON file per lesson in TutorialPacks/Lessons at
the project root. Use a unique id and optional requires pointing to another
lesson id. Supported checks are exists, selected, active, component, enabled,
trigger, position, saved, tag, layer, parent, componentAbsent, scale, rotation, prefabInstance, script, mesh, property, asset, folder, package, inputSystem, sceneOpen, scriptAsset, inputAction, inputBinding, inputComposite and reviewCheckpoint. Review checkpoints require external tutor review and explicit learner confirmation; they are not automated verification. Target a unique name or a full hierarchy path. Asset checks use project-relative paths. Input checks require the optional Input System integration.
Example

    {"id":"practice","title":"Practice","steps":[{"kind":"component","target":"Marker","component":"BoxCollider","alternatives":["SphereCollider"],"text":"Add a collider to Marker.","hint":"Use Add Component."}]}

UserSettings holds lesson and review progress. Share only the original
archive. Local checks this session is optional and disabled by default.
It reads request.json in Library/TutorStudy and writes an ID-named result.
Use a unique 32-character hexadecimal id and action status, catalog,
project, selected, frames, timing, navigation or check. The check action takes a lesson id and zero-based
index. No remote requests, scene edits or automatic submissions are made.

## Script Connections and Lesson Builder

Inspect a selection or the active scene for serialized behaviour links,
unassigned references and simple GetComponent lookups. Locate the object
and reveal an exercise. Review optional fields, aliases, runtime setup and
same-named types yourself. The checks are suggestions, not compiler results.

Build a lesson in Edit mode. Choose a short lowercase ID and a title.
Select each example object, choose a check and enter an instruction.
For component checks drag the component from the Inspector. Capture its
current state, arrange the steps and save a new lesson. Existing files are
never overwritten. Custom packs stay in TutorialPacks/Lessons.

## Runtime Lab

Refresh the project overview for packages, scenes and missing scripts.
In Play mode select an object, choose Trace selection, then pause or step.
Optionally assign a second scene object and enable overlap sampling before
starting. Draw paths in the Scene view and analyze a snapshot at a 60 FPS
budget. Overlap changes sample geometry every 100 ms and can miss brief
contacts. GC readings are the latest available profiler values and may lag
a frame. Timing and allocation figures include editor and tracing work.
Turn off Follow latest frame to inspect the last 600 samples. The slider
browses history without rewinding the game. Grounding uses CharacterController.
Use Capture Game view with UI while the game is running and visible. Check
the decoded dimensions and path under Library/TutorStudy/Captures.

## Gameplay Takes

This optional menu needs Input System 1.7 or newer, dynamic updates and one
active PlayerInput with a paired keyboard and mouse. Select it in Play mode
in a practice scene. Gameplay can trigger normal save logic. Test forward
movement uses a virtual W bound to Move for 0.4 seconds. Replay virtual
movement test compares elapsed time, peak travel and relative positions
against the original run. The first deviation over the chosen tolerance
links the failure to a suggested exercise. Personal takes use the same
checks. Start from the same position, facing and scene state. No rewind
or automatic scene reset occurs. A matching path alone cannot prove the
gameplay is correct.

Record arms for five seconds. Focus Game to begin. Leave Game to finish.
Only keys bound to Move, Look, Jump, Sprint, Crouch and Interact and bound
mouse delta are sampled, up to 10 seconds or 1200 samples. Replay last
take uses the same action map and control scheme. Stay in the same Play
session. Takes live in memory. Replays preserve key transitions but timing,
physics and starting state can change the outcome. Pause cancels playback.

## Debug Lab

Run three in-memory experiments for movement, pressure plates and jump
buffering. Try a different strategy and compare the first failing event.
Script questions examines up to 12 selected scripts under Assets or scripts
on selected objects. Click a line reference to open the source, then reveal
an explanation and a test. These pattern checks are suggestions. They do
not compile, edit or submit code.

## Progress and local inspection

A previous generation is kept beside each progress file. If the primary
is damaged the tutor tries a staged checkpoint and then the previous save.
If none can be validated the files are retained for manual recovery.
An interrupted read from the last ten minutes can resume when local checks
are enabled. Input, captures and changes to play state are unavailable over
the local read interface.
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
