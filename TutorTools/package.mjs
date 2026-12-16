import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {gzipSync,gunzipSync} from 'node:zlib';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../',import.meta.url));
const output=path.join(root,'Library/UnityTutor');
const source=path.join(root,'Assets/Editor/TutorStudy');
const metadata={name:'com.tutorstudy.editor',displayName:'Tutor Study',version:'1.1.0',
  description:'Local guided lessons, spaced review and live scene inspection.',
  unity:'6000.3',dependencies:{'com.unity.modules.physics':'1.0.0','com.unity.modules.ai':'1.0.0'}};
const entries=new Map();
function add(name,data){
  const bytes=Buffer.from(data);
  assert(!entries.has('package/'+name));
  assert(!/https?:\/\/|UnityWebRequest|HttpClient|System\.Net|Application\.OpenURL|systemCopyBuffer|[a-z]:[\\/]|@\w+\.|api[_-]?key|Bearer |password|token\s*=|BEGIN .*PRIVATE KEY/i.test(bytes.toString()),'Unexpected external reference in '+name);
  entries.set('package/'+name,bytes);
}
add('package.json',JSON.stringify(metadata,null,2));
add('Editor.meta',fs.readFileSync(source+'.meta'));
for(const file of ['Lessons.cs','LocalBridge.cs','Review.cs','StudyWindow.cs','UnityTutorWatch.cs','TutorStudy.Editor.asmdef'])
  for(const ext of ['','.meta']) add('Editor/'+file+ext,fs.readFileSync(path.join(source,file+ext)));
add('README.md',`# Tutor Study 1.1.0

Install the .tgz with Package Manager in Unity 6000.3. Remove any previous
TutorStudy.Editor package or source copy before installing. Keep the file
at a stable location. No account, service, companion app or login required.

Use Tools > Unity Tutor > Guided Lessons in a practice scene. Create a
Checkpoint object, then configure a trigger. Highlight object pings an
existing target. Hints and progress are local to the project. Review has
two starter questions. Live Watch shows selected objects and recent samples.

To author lessons put one JSON file per lesson in TutorialPacks/Lessons at
the project root. Use a unique id and optional requires pointing to another
lesson id. Supported checks are exists, selected, active, component, enabled,
trigger, position and saved. Target a unique name or a full hierarchy path.
Example

    {"id":"practice","title":"Practice","steps":[{"kind":"component","target":"Marker","component":"BoxCollider","alternatives":["SphereCollider"],"text":"Add a collider to Marker.","hint":"Use Add Component."}]}

UserSettings holds lesson and review progress. Share only the original
archive. Local checks this session is optional and disabled by default.
It reads request.json in Library/TutorStudy and writes an ID-named result.
Use a unique 32-character hexadecimal id and action status, catalog,
navigation or check. The check action takes a lesson id and zero-based
index. No remote requests, scene edits or automatic submissions are made.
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