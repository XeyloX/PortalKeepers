#!/usr/bin/env node
// Reproducible standalone verification for the Tutor Study package.
// Creates disposable Unity projects, installs the release tarball, and runs
// Play Mode plus lifecycle checks with and without the Input System package.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import crypto from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../',import.meta.url));
const args=process.argv.slice(2);
if(args.includes('--help')||args.includes('-h')){
  console.log(`Usage: node TutorTools/verify-standalone.mjs [options]
  --unity <path>      Unity Editor executable (default: UNITY_PATH or Hub for ProjectVersion)
  --archive <path>    Package tarball (default: release matching package.mjs version)
  --work <path>       Disposable project parent directory
  --evidence <path>   Directory for result XML, logs and lifecycle text
  --keep              Keep disposable projects after a successful run`);
  process.exit(0);
}
function option(name,fallback){
  const i=args.indexOf(name);
  if(i<0) return fallback;
  assert(i+1<args.length,name+' requires a value');
  return args[i+1];
}
function sha256(file){
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}
const packageSource=fs.readFileSync(path.join(root,'TutorTools/package.mjs'),'utf8');
function archivePackageVersion(file){
  try{
    const payload=gunzipSync(fs.readFileSync(file));
    const size=parseInt(payload.toString('ascii',124,136).replace(/\0.*$/s,'').trim(),8);
    const pkg=JSON.parse(payload.toString('utf8',512,512+size));
    return pkg&&pkg.name==='com.tutorstudy.editor'?pkg.version:null;
  }catch{return null;}
}
const packageVersion=(packageSource.match(/version:\s*'([^']+)'/)||[])[1];
assert(packageVersion,'Could not read package version from TutorTools/package.mjs');
const projectVersionFile=fs.readFileSync(path.join(root,'ProjectSettings/ProjectVersion.txt'),'utf8');
const editorVersion=(projectVersionFile.match(/^m_EditorVersion:\s*(\S+)/m)||[])[1];
assert(editorVersion,'Could not read Editor version from ProjectSettings/ProjectVersion.txt');
const archive=path.resolve(root,option('--archive',path.join('TutorTools/Releases',`com.tutorstudy.editor-${packageVersion}.tgz`)));
assert(fs.existsSync(archive),'Missing package archive: '+archive);
const effectiveVersion=archivePackageVersion(archive)||packageVersion;
function defaultUnity(){
  const home=os.homedir();
  const candidates=process.platform==='win32'?[
    path.join('C:/Program Files/Unity/Hub/Editor',editorVersion,'Editor/Unity.exe'),
    path.join(process.env.LOCALAPPDATA||home,'Programs/Unity/Hub/Editor',editorVersion,'Editor/Unity.exe')
  ]:process.platform==='darwin'?[
    path.join('/Applications/Unity/Hub/Editor',editorVersion,'Unity.app/Contents/MacOS/Unity')
  ]:[
    path.join(home,'Unity/Hub/Editor',editorVersion,'Editor/Unity')
  ];
  return candidates.find(p=>fs.existsSync(p));
}
const unity=path.resolve(option('--unity',process.env.UNITY_PATH||defaultUnity()||''));
assert(option('--unity',process.env.UNITY_PATH||defaultUnity())&&fs.existsSync(unity),
  'Unity Editor executable not found. Pass --unity <path> or set UNITY_PATH.');
const stamp=new Date().toISOString().replace(/[-:.TZ]/g,'').slice(0,14);
const workRoot=path.resolve(option('--work',path.join(os.tmpdir(),'tutor-verify-'+stamp)));
const evidenceDir=path.resolve(root,option('--evidence',path.join('Library/UnityTutor/Verification',stamp)));
const keep=args.includes('--keep');
const archiveHash=sha256(archive);
fs.mkdirSync(evidenceDir,{recursive:true});
console.log(`Tutor Study ${effectiveVersion} on Unity ${editorVersion}`);
console.log(`Archive: ${archive}`);
console.log(`SHA-256: ${archiveHash}`);
console.log(`Evidence: ${evidenceDir}`);
const results=[];
function fail(message){
  throw new Error(message);
}
function tail(file,lines=30){
  if(!fs.existsSync(file)) return '(missing log)';
  return fs.readFileSync(file,'utf8').split(/\r?\n/).slice(-lines).join('\n');
}
function writeProject(dir,fixture,withInput){
  fs.rmSync(dir,{recursive:true,force:true});
  fs.mkdirSync(path.join(dir,'Assets','TutorPlayTests'),{recursive:true});
  fs.mkdirSync(path.join(dir,'Packages'),{recursive:true});
  fs.mkdirSync(path.join(dir,'ProjectSettings'),{recursive:true});
  if(withInput) fs.mkdirSync(path.join(dir,'Assets','Editor'),{recursive:true});
  const deps={
    'com.tutorstudy.editor':'file:'+archive.replace(/\\/g,'/'),
    'com.unity.test-framework':'1.6.0',
    'com.unity.modules.physics':'1.0.0',
    'com.unity.modules.ai':'1.0.0',
    'com.unity.modules.screencapture':'1.0.0',
    'com.unity.modules.imageconversion':'1.0.0',
    'com.unity.modules.imgui':'1.0.0',
    'com.unity.modules.jsonserialize':'1.0.0',
    'com.unity.modules.uielements':'1.0.0'
  };
  if(withInput) deps['com.unity.inputsystem']='1.20.1';
  fs.writeFileSync(path.join(dir,'Packages','manifest.json'),JSON.stringify({dependencies:deps},null,2)+'\n');
  fs.writeFileSync(path.join(dir,'ProjectSettings','ProjectVersion.txt'),projectVersionFile);
  for(const name of ['TutorPlayTests.asmdef',fixture])
    fs.copyFileSync(path.join(root,'TutorTools/Verification',withInput?'WithInput':'NoInput',name),
      path.join(dir,'Assets','TutorPlayTests',name));
  if(withInput){
    fs.copyFileSync(path.join(root,'TutorTools/Verification/WithInput/Editor/TutorLifecycleVerify.cs'),
      path.join(dir,'Assets','Editor','TutorLifecycleVerify.cs'));
    fs.copyFileSync(path.join(root,'TutorTools/Verification/WithInput/Editor/TutorAutonomyVerify.cs'),
      path.join(dir,'Assets','Editor','TutorAutonomyVerify.cs'));
  }
}
function runUnity(project,unityArgs,logFile,timeout=300000,allowFailure=false){
  const full=['-batchmode','-nographics','-projectPath',project,...unityArgs,'-logFile',logFile];
  const started=Date.now();
  const child=spawnSync(unity,full,{encoding:'utf8',timeout,windowsHide:true});
  const seconds=((Date.now()-started)/1000).toFixed(1);
  if(child.error) fail(`Unity did not finish (${child.error.message}) after ${seconds}s. Log: ${logFile}`);
  if(child.status!==0 && !allowFailure) fail(`Unity exited ${child.status} after ${seconds}s. Log: ${logFile}\n${tail(logFile,40)}`);
  return {seconds,status:child.status};
}
function runPlayMode(project,label){
  const resultFile=path.join(evidenceDir,label+'-results.xml');
  const logFile=path.join(evidenceDir,label+'.log');
  fs.rmSync(resultFile,{force:true});
  const {seconds,status}=runUnity(project,['-runTests','-testPlatform','PlayMode','-testResults',resultFile],logFile,300000,true);
  assert(fs.existsSync(resultFile),`Missing test results ${resultFile}\n${tail(logFile,40)}`);
  const xml=fs.readFileSync(resultFile,'utf8');
  const run=xml.match(/<test-run\b[^>]*>/);
  assert(run,`Missing test-run element in ${resultFile}`);
  const attr=name=>(run[0].match(new RegExp('\\b'+name+'="([^"]*)"'))||[])[1];
  const result=attr('result')||'',total=Number(attr('total')||0),passed=Number(attr('passed')||0),
    failed=Number(attr('failed')||0),skipped=Number(attr('skipped')||0);
  const summary=`${label}: ${passed}/${total} passed, ${failed} failed, ${skipped} skipped (${seconds}s)`;
  console.log(summary);
  results.push(summary);
  if(status!==0||result!=='Passed'||failed!==0||total<1||passed!==total){
    const failures=[...xml.matchAll(/<test-case\b[^>]*\bresult="Failed"[^>]*name="([^"]*)"/g)].map(m=>m[1]);
    fail(`${label} tests failed${failures.length?': '+failures.join(', '):''}. Results: ${resultFile}\n${tail(logFile,40)}`);
  }
}
function runLifecycle(project,label,method){
  const resultFile=path.join(project,'Library','TutorLifecycle-'+label+'.txt');
  fs.rmSync(resultFile,{force:true});
  const logFile=path.join(evidenceDir,'lifecycle-'+label+'.log');
  const {seconds}=runUnity(project,['-executeMethod','TutorLifecycleVerify.'+method],logFile,180000);
  assert(fs.existsSync(resultFile),`Missing lifecycle result ${resultFile}\n${tail(logFile,40)}`);
  const detail=fs.readFileSync(resultFile,'utf8').trim();
  fs.copyFileSync(resultFile,path.join(evidenceDir,'lifecycle-'+label+'.txt'));
  const summary=`lifecycle ${label}: ${detail} (${seconds}s)`;
  console.log(summary);
  results.push(summary);
  if(!detail.startsWith('OK')) fail(`lifecycle ${label} failed.\n${tail(logFile,40)}`);
}
function runAutonomy(project){
  const resultFile=path.join(project,'Library','TutorAutonomy.txt');
  fs.rmSync(resultFile,{force:true});
  const logFile=path.join(evidenceDir,'autonomy.log');
  const {seconds}=runUnity(project,['-executeMethod','TutorAutonomyVerify.Begin'],logFile,240000);
  assert(fs.existsSync(resultFile),`Missing autonomy result ${resultFile}\n${tail(logFile,40)}`);
  const detail=fs.readFileSync(resultFile,'utf8').trim();
  fs.copyFileSync(resultFile,path.join(evidenceDir,'autonomy.txt'));
  const summary=`autonomy: ${detail} (${seconds}s)`;
  console.log(summary);
  results.push(summary);
  if(!detail.startsWith('OK')) fail(`autonomy verification failed.\n${tail(logFile,40)}`);
}

try{
  const noInput=path.join(workRoot,'no-input');
  const withInput=path.join(workRoot,'with-input');
  writeProject(noInput,'TutorNoInputPlayTests.cs',false);
  runPlayMode(noInput,'no-input-playmode');
  writeProject(withInput,'TutorInputPlayTests.cs',true);
  runPlayMode(withInput,'input-playmode');
  runLifecycle(withInput,'PlayExit','BeginPlayExit');
  runLifecycle(withInput,'Reload','BeginReload');
  runAutonomy(withInput);
  const summary=`OK Tutor Study ${effectiveVersion} archive ${archiveHash}\n`+results.join('\n')+'\n';
  fs.writeFileSync(path.join(evidenceDir,'summary.txt'),summary);
  console.log('Standalone verification passed.');
  if(!keep) fs.rmSync(workRoot,{recursive:true,force:true});
  else console.log('Kept disposable projects at '+workRoot);
}catch(error){
  console.error('Standalone verification failed: '+error.message);
  try{fs.writeFileSync(path.join(evidenceDir,'summary.txt'),'FAIL '+error.message+'\n');}catch{}
  console.error('Disposable projects kept at '+workRoot);
  process.exitCode=1;
}
