#!/usr/bin/env node
// Reproducible standalone verification for the Tutor Study package.
// Creates disposable Unity projects, installs an explicit package archive, and runs
// Play Mode plus lifecycle checks with and without the Input System package.
// It never modifies a working Unity project or installs editors/tools.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';
import {
  extractCompilationErrors, inferUnityVersionFromPath, inspectInstalledEditors, inspectPackageArchive,
  nodeVersionSupported, parseProjectVersionText, probeNode, projectVersionText, resolveUnityTarget, sha256File
} from './compatibility-harness.mjs';

const root=fileURLToPath(new URL('../',import.meta.url));
const args=process.argv.slice(2);
if(args.includes('--help')||args.includes('-h')){
  console.log(`Usage: node TutorTools/verify-standalone.mjs [options]
  --editor-version <v>  Explicit installed Unity version (e.g. 6000.3.28f1 or 7000.0.0b2)
  --unity <path>        Unity Editor executable (default: UNITY_PATH or installed Hub for version)
  --fresh-package       Build the current private package into Library/UnityTutor (never Releases)
  --archive <path>      Package tarball (default: registered release matching package.mjs version)
  --work <path>         Non-existent or empty disposable project parent directory
  --evidence <path>     Directory for result XML, logs, lifecycle and harness metadata
  --prepare-only        Build/validate archive and disposable fixtures without launching Unity
  --keep                Keep disposable projects after a successful run`);
  process.exit(0);
}
function option(name,fallback){
  const i=args.indexOf(name);
  if(i<0) return fallback;
  assert(i+1<args.length,name+' requires a value');
  return args[i+1];
}
function fail(message){ throw new Error(message); }
function tail(file,lines=30){
  if(!fs.existsSync(file)) return '(missing log)';
  return fs.readFileSync(file,'utf8').split(/\r?\n/).slice(-lines).join('\n');
}

if(!nodeVersionSupported(process.version))
  fail('Node '+process.version+' is unsupported; Node 18+ is required to run this harness.');

const packageSource=fs.readFileSync(path.join(root,'TutorTools/package.mjs'),'utf8');
const packageVersion=(packageSource.match(/version:\s*'([^']+)'/)||[])[1];
assert(packageVersion,'Could not read package version from TutorTools/package.mjs');
const projectVersionFile=fs.readFileSync(path.join(root,'ProjectSettings/ProjectVersion.txt'),'utf8');
const projectVersion=parseProjectVersionText(projectVersionFile);
assert(projectVersion.editorVersion,'Could not read Editor version from ProjectSettings/ProjectVersion.txt');

const requestedEditorVersion=String(option('--editor-version','')).trim();
const explicitUnity=String(option('--unity','')||process.env.UNITY_PATH||'').trim();
let unityInfo;
if(explicitUnity){
  const inferred=inferUnityVersionFromPath(path.resolve(explicitUnity));
  unityInfo=resolveUnityTarget({version:requestedEditorVersion||inferred||'',unityPath:explicitUnity});
}else{
  unityInfo=resolveUnityTarget({version:requestedEditorVersion||projectVersion.editorVersion});
}
const targetEditorVersion=requestedEditorVersion||unityInfo.inferredVersion||inferredUnityVersionFromPath(unity)||projectVersion.editorVersion;
assert(/^\d+\.\d+\.\d+(?:[abfp]\d+)?$/.test(targetEditorVersion),'Could not resolve target Unity version: '+targetEditorVersion);
const unity=unityInfo.path;
const targetProjectVersion=projectVersionText(targetEditorVersion,
  targetEditorVersion===projectVersion.editorVersion?projectVersion.editorRevision:'');

const archiveOption=option('--archive','');
if(args.includes('--fresh-package')&&archiveOption) fail('Use either --fresh-package or --archive, not both.');
let archive;
if(args.includes('--fresh-package')){
  const built=spawnSync(process.execPath,['TutorTools/package.mjs'],{cwd:root,encoding:'utf8',timeout:120000,windowsHide:true});
  if(built.error) fail('Fresh private package build could not run: '+built.error.message);
  if(built.status!==0) fail('Fresh private package build failed (exit '+built.status+'):\n'+(built.stderr||built.stdout||''));
  archive=path.join(root,'Library','UnityTutor',`com.tutorstudy.editor-${packageVersion}.tgz`);
  if(!archive.startsWith(path.join(root,'Library','UnityTutor')+path.sep)) fail('Fresh package path escaped Library/UnityTutor.');
  if(!fs.existsSync(archive)) fail('Fresh private package build did not create '+archive);
}else{
  archive=path.resolve(root,archiveOption||path.join('TutorTools/Releases',`com.tutorstudy.editor-${packageVersion}.tgz`));
}
assert(fs.existsSync(archive),'Missing package archive: '+archive);
let archiveInfo;
try{ archiveInfo=inspectPackageArchive(archive); }
catch(error){ fail('Package archive inspection failed for '+archive+': '+error.message); }
if(archiveInfo.packageVersion!==packageVersion){
  fail(`Archive package version ${archiveInfo.packageVersion} does not match TutorTools/package.mjs version ${packageVersion}: ${archive}`);
}

const stamp=new Date().toISOString().replace(/[-:.TZ]/g,'');
const workRoot=path.resolve(option('--work',path.join(os.tmpdir(),'tutor-verify-'+stamp)));
const evidenceDir=path.resolve(root,option('--evidence',path.join('Library/UnityTutor/Verification',stamp)));
const keep=args.includes('--keep');

function prepareWorkRoot(dir){
  const resolved=path.resolve(dir);
  if(resolved===path.resolve(root)) fail('Refusing to use the repository root as a disposable work directory.');
  for(const name of ['.git','Assets','Packages','ProjectSettings'])
    if(fs.existsSync(path.join(resolved,name))) fail('Refusing non-disposable --work directory (contains '+name+'): '+resolved);
  if(fs.existsSync(resolved)){
    if(!fs.statSync(resolved).isDirectory()) fail('--work must be a directory path: '+resolved);
    if(fs.readdirSync(resolved).length) fail('--work must be non-existent or empty to protect unrelated files: '+resolved);
    return true;
  }
  fs.mkdirSync(resolved,{recursive:true});
  return false;
}
const workRootPreexisted=prepareWorkRoot(workRoot);
fs.mkdirSync(evidenceDir,{recursive:true});

const nodeInfo=probeNode();
const prepareOnly=args.includes('--prepare-only');
const harnessMeta={
  schema:'tutor-portable-harness-1',
  preparedOnly:prepareOnly,
  generatedUtc:new Date().toISOString(),
  harness:{nodePath:process.execPath,nodeVersion:process.version,nodeSupported:nodeVersionSupported(process.version)},
  nodeProbe:nodeInfo,
  unity:{requestedEditorVersion:requestedEditorVersion||null,targetEditorVersion,executable:unity,
    resolution:unityInfo.source,inferredVersion:unityInfo.inferredVersion||'',projectBaselineEditorVersion:projectVersion.editorVersion,
    writeToInstall:false},
  package:{version:archiveInfo.packageVersion,source:args.includes('--fresh-package')?'fresh-private-build':'explicit-or-registered-archive',
    archive:archiveInfo.archive,sha256:archiveInfo.sha256,bytes:archiveInfo.bytes,entries:archiveInfo.entries},
  installedEditors:inspectInstalledEditors().map(e=>({version:e.version,path:e.path})),
  disposable:{workRoot,workRootPreexisted,evidenceDir,keep},
  commands:[],
  compilationErrors:[]
};
fs.writeFileSync(path.join(evidenceDir,'harness-runtime.json'),JSON.stringify(harnessMeta,null,2)+'\n');

console.log(`Tutor Study ${archiveInfo.packageVersion} on Unity ${targetEditorVersion}`);
console.log(`Unity: ${unity}`);
console.log(`Archive (${harnessMeta.package.source}): ${archive}`);
console.log(`SHA-256: ${archiveInfo.sha256}`);
console.log(`Node harness: ${process.version} (${process.execPath}); optional node probe: ${nodeInfo.status} ${nodeInfo.version}`);
console.log(`Evidence: ${evidenceDir}`);
const results=[];
function logCompilationErrors(logFile){
  if(!fs.existsSync(logFile)) return [];
  const errors=extractCompilationErrors(fs.readFileSync(logFile,'utf8'));
  if(errors.length){
    const target=path.join(evidenceDir,path.basename(logFile,'.log')+'-compiler-errors.txt');
    fs.writeFileSync(target,errors.join('\n')+'\n');
    harnessMeta.compilationErrors.push({log:path.basename(logFile),file:target,count:errors.length});
  }
  return errors;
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
  fs.writeFileSync(path.join(dir,'ProjectSettings','ProjectVersion.txt'),targetProjectVersion);
  for(const name of ['TutorPlayTests.asmdef',fixture])
    fs.copyFileSync(path.join(root,'TutorTools/Verification',withInput?'WithInput':'NoInput',name),
      path.join(dir,'Assets','TutorPlayTests',name));
  if(withInput){
    fs.copyFileSync(path.join(root,'TutorTools/Verification/WithInput/TutorScenarioPlayTests.cs'),
      path.join(dir,'Assets','TutorPlayTests','TutorScenarioPlayTests.cs'));
    fs.copyFileSync(path.join(root,'TutorTools/Verification/WithInput/Editor/TutorLifecycleVerify.cs'),
      path.join(dir,'Assets','Editor','TutorLifecycleVerify.cs'));
    fs.copyFileSync(path.join(root,'TutorTools/Verification/WithInput/Editor/TutorAutonomyVerify.cs'),
      path.join(dir,'Assets','Editor','TutorAutonomyVerify.cs'));
  }
  fs.writeFileSync(path.join(dir,'ProjectSettings','HarnessFixture.txt'),
    JSON.stringify({schema:'tutor-disposable-fixture-1',editorVersion:targetEditorVersion,fixturePath:withInput?'with-input':'no-input'})+'\n');
}
function runUnity(project,unityArgs,logFile,timeout=300000,allowFailure=false){
  const full=['-batchmode','-nographics','-projectPath',project,...unityArgs,'-logFile',logFile];
  harnessMeta.commands.push({project,arguments:full,timeout});
  fs.writeFileSync(path.join(evidenceDir,'harness-runtime.json'),JSON.stringify(harnessMeta,null,2)+'\n');
  const started=Date.now();
  const child=spawnSync(unity,full,{encoding:'utf8',timeout,windowsHide:true});
  const seconds=((Date.now()-started)/1000).toFixed(1);
  if(child.error) fail(`Unity did not finish (${child.error.message}) after ${seconds}s. Log: ${logFile}`);
  const compilerErrors=logCompilationErrors(logFile);
  if(compilerErrors.length){
    fail(`Unity compilation failed on ${targetEditorVersion} (${compilerErrors.length} reported errors). `+
      `Details: ${path.join(evidenceDir,path.basename(logFile,'.log')+'-compiler-errors.txt')}\n`+compilerErrors.join('\n'));
  }
  if(child.status!==0&&!allowFailure) fail(`Unity exited ${child.status} after ${seconds}s. Log: ${logFile}\n${tail(logFile,40)}`);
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
function cleanupWorkRoot(){
  const targets=[path.join(workRoot,'no-input'),path.join(workRoot,'with-input')];
  if(!workRootPreexisted) targets.push(workRoot);
  for(const target of targets){
    if(!fs.existsSync(target)) continue;
    fs.rmSync(target,{recursive:true,force:true,maxRetries:3,retryDelay:100});
  }
}

try{
  const noInput=path.join(workRoot,'no-input');
  const withInput=path.join(workRoot,'with-input');
  writeProject(noInput,'TutorNoInputPlayTests.cs',false);
  if(prepareOnly){
    writeProject(withInput,'TutorInputPlayTests.cs',true);
    const noInputManifest=JSON.parse(fs.readFileSync(path.join(noInput,'Packages','manifest.json'),'utf8'));
    const withInputManifest=JSON.parse(fs.readFileSync(path.join(withInput,'Packages','manifest.json'),'utf8'));
    assert(!noInputManifest.dependencies['com.unity.inputsystem'],'NoInput fixture unexpectedly declares Input System');
    assert(withInputManifest.dependencies['com.unity.inputsystem']==='1.20.1','WithInput fixture is missing optional Input System declaration');
    assert(fs.readFileSync(path.join(noInput,'ProjectSettings','ProjectVersion.txt'),'utf8').includes('m_EditorVersion: '+targetEditorVersion),
      'NoInput fixture ProjectVersion does not match target Editor');
    assert(fs.readFileSync(path.join(withInput,'ProjectSettings','ProjectVersion.txt'),'utf8').includes('m_EditorVersion: '+targetEditorVersion),
      'WithInput fixture ProjectVersion does not match target Editor');
    harnessMeta.result='prepared';
    const summary=`PREPARED Tutor Study ${archiveInfo.packageVersion} archive ${archiveInfo.sha256}\nUnity ${targetEditorVersion} (no Editor launched)\n`;
    fs.writeFileSync(path.join(evidenceDir,'summary.txt'),summary);
    fs.writeFileSync(path.join(evidenceDir,'harness-runtime.json'),JSON.stringify(harnessMeta,null,2)+'\n');
    console.log('Prepared disposable fixtures without launching Unity.');
    if(!keep){
      try{ cleanupWorkRoot(); }
      catch(error){ console.error('Cleanup warning: '+error.message+' (disposable path '+workRoot+')'); }
    }else console.log('Kept disposable projects at '+workRoot);
    process.exit(0);
  }
  runPlayMode(noInput,'no-input-playmode');
  writeProject(withInput,'TutorInputPlayTests.cs',true);
  runPlayMode(withInput,'input-playmode');
  runLifecycle(withInput,'PlayExit','BeginPlayExit');
  runLifecycle(withInput,'Reload','BeginReload');
  runAutonomy(withInput);
  const summary=`OK Tutor Study ${archiveInfo.packageVersion} archive ${archiveInfo.sha256}\nUnity ${targetEditorVersion}\n`+results.join('\n')+'\n';
  fs.writeFileSync(path.join(evidenceDir,'summary.txt'),summary);
  harnessMeta.result='passed';
  fs.writeFileSync(path.join(evidenceDir,'harness-runtime.json'),JSON.stringify(harnessMeta,null,2)+'\n');
  console.log('Standalone verification passed.');
  if(!keep){
    try{ cleanupWorkRoot(); }
    catch(error){ console.error('Cleanup warning: '+error.message+' (disposable path '+workRoot+')'); }
  }else console.log('Kept disposable projects at '+workRoot);
}catch(error){
  console.error('Standalone verification failed: '+error.message);
  harnessMeta.result='failed';
  harnessMeta.error=String(error.message).split(/\r?\n/).slice(0,8).join('\n');
  try{fs.writeFileSync(path.join(evidenceDir,'harness-runtime.json'),JSON.stringify(harnessMeta,null,2)+'\n');}catch{}
  try{fs.writeFileSync(path.join(evidenceDir,'summary.txt'),'FAIL '+error.message+'\n');}catch{}
  console.error('Disposable projects kept at '+workRoot);
  process.exitCode=1;
}
