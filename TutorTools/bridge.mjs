#!/usr/bin/env node
// Tutor Study local bridge client (v1.5.3). Works only with local project files.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';

const PACKAGE_VERSION='1.5.3';
const EXPECTED_PROTOCOL='tutor-study-bridge-2';
const STALE_HEARTBEAT_SECONDS=120;

function arg(name,fallback=undefined){
  const prefix='--'+name+'=';
  for(let i=2;i<process.argv.length;i++){
    const value=process.argv[i];
    if(value=== '--'+name) return process.argv[i+1] ?? fallback;
    if(value.startsWith(prefix)) return value.slice(prefix.length);
  }
  return fallback;
}
function has(name){return process.argv.includes('--'+name);}
function flag(name){return has(name) || arg(name)==='true';}
function sleep(ms){Atomics.wait(new Int32Array(new SharedArrayBuffer(4)),0,0,ms);}
function nowSeconds(){return Math.floor(Date.now()/1000);}
function canonical(value){return path.resolve(value).replace(/\\/g,'/').replace(/\/+$/,'').toLowerCase();}
function registryDir(){
  if(process.env.UNITYTUTOR_REGISTRY) return process.env.UNITYTUTOR_REGISTRY;
  if(process.platform==='win32') return path.join(process.env.LOCALAPPDATA || os.homedir(),'UnityTutor','editors');
  if(process.platform==='darwin') return path.join(os.homedir(),'Library','Application Support','UnityTutor','editors');
  return path.join(process.env.XDG_DATA_HOME || path.join(os.homedir(),'.local','share'),'UnityTutor','editors');
}
function readJson(file){try{return JSON.parse(fs.readFileSync(file,'utf8'));}catch{return null;}}
function projectManifest(project){return readJson(path.join(path.resolve(project),'Library','TutorStudy','bridge.json'));}
function pidAlive(pid){
  const p=Number(pid); if(!Number.isInteger(p) || p<=0) return false;
  try{process.kill(p,0);return true;}catch(error){return error && error.code==='EPERM';}
}
function classify(editor,now=nowSeconds()){
  const heartbeat=Number(editor.heartbeatUnix || 0);
  const age=heartbeat>0?Math.max(0,now-heartbeat):Number.MAX_SAFE_INTEGER;
  const pending=(editor.pendingRequests || []).filter(Boolean);
  const state=String(editor.state || 'unknown');
  let health='healthy';
  if(editor.protocolVersion!==EXPECTED_PROTOCOL) health='incompatible';
  else if(age>STALE_HEARTBEAT_SECONDS) health=pidAlive(editor.editorPid)?'stale':'closed';
  else if(state==='compiling' || state==='importing' || state==='transitioning') health='reloading';
  else if(state==='compilationFailed') health='blocked';
  else if(pending.length>0 || Number(editor.busy)===1) health='busy';
  return {...editor,health,heartbeatAgeSeconds:age===Number.MAX_SAFE_INTEGER?null:age,
    pendingRequests:pending,protocolCompatible:editor.protocolVersion===EXPECTED_PROTOCOL,
    auth:{trustConfigured:editor.trustConfigured==='true',trustedClientId:editor.trustedClientId || 'none',
      localTrustFile:false,anonymous:flag('anonymous')}};
}
function discoverEditors(project){
  const found=new Map();
  const add=(entry,source)=>{
    if(!entry || !entry.projectPath) return;
    const key=canonical(entry.projectPath);
    const prior=found.get(key);
    if(!prior || Number(entry.heartbeatUnix || 0)>=Number(prior.heartbeatUnix || 0))
      found.set(key,{...entry,_source:source});
  };
  if(project){
    const local=projectManifest(project);
    if(local) add(local,'project');
  }
  try{
    if(fs.existsSync(registryDir())){
      for(const name of fs.readdirSync(registryDir())){
        if(!name.endsWith('.json')) continue;
        const entry=readJson(path.join(registryDir(),name));
        if(!entry) continue;
        add(entry,'registry');
      }
    }
  }catch(error){if(project) throw error;}
  const wanted=project?canonical(project):null;
  const results=[];
  for(const entry of found.values()){
    if(wanted && canonical(entry.projectPath)!==wanted) continue;
    if(project && entry._source==='registry'){
      const local=projectManifest(project);
      if(!local || canonical(local.projectPath)!==canonical(project)) continue;
      const merged=Number(local.heartbeatUnix || 0)>=Number(entry.heartbeatUnix || 0)?local:entry;
      results.push(classify({...entry,...merged,_source:local===merged?'project':'registry'}));
    } else results.push(classify(entry));
  }
  return results.sort((a,b)=>Number(b.heartbeatUnix||0)-Number(a.heartbeatUnix||0));
}
function withRetry(operation,attempts=3,baseDelay=120){
  let lastError=null;
  for(let attempt=1;attempt<=attempts;attempt++){
    try{const result=operation(attempt);if(result!==undefined && result!==null) return result;}
    catch(error){lastError=error;}
    if(attempt<attempts) sleep(Math.min(1000,baseDelay*Math.pow(2,attempt-1)));
  }
  if(lastError) throw lastError;
  return null;
}
function chooseEditor(project){
  const retries=Number(arg('retries',flag('no-retry')?1:3));
  const editors=withRetry(()=>{const list=discoverEditors(project);return list.length?list:null;},Math.max(1,retries));
  const list=editors || discoverEditors(project);
  if(!list.length){
    const manifest=project?projectManifest(project):null;
    if(manifest && manifest.protocolVersion!==EXPECTED_PROTOCOL)
      throw new Error('PROTOCOL_INCOMPATIBLE: bridge protocol '+(manifest.protocolVersion||'missing')+' is not '+EXPECTED_PROTOCOL+'.');
    throw new Error('NO_ACTIVE_EDITOR: no recent Tutor bridge heartbeat'+(project?' for '+project:'')+'. Open the Unity project and wait for heartbeat or pass --project.');
  }
  const active=list.filter(e=>e.health!=='closed' && e.health!=='stale');
  if(project){
    const matches=list.filter(e=>canonical(e.projectPath)===canonical(project));
    if(!matches.length) throw new Error('NO_ACTIVE_EDITOR: no matching Editor for '+project+'.');
    if(matches.length>1) throw new Error('AMBIGUOUS_EDITOR: multiple Editors match '+project+'. Pin one project path.');
    return matches[0];
  }
  if(list.length>1){
    const healthy=active.filter(e=>e.health!=='incompatible');
    if(healthy.length!==1)
      throw new Error('AMBIGUOUS_EDITOR: multiple projects are active ('+list.map(e=>e.projectPath).join(', ')+'). Pass --project <path>.');
    return healthy[0];
  }
  return list[0];
}
function requestId(){return crypto.randomBytes(16).toString('hex');}
function trustFor(projectPath){
  const file=path.join(projectPath,'UserSettings','TutorStudy','trust.json');
  const data=readJson(file);
  if(data && data.enabled && data.clientId && data.trustKey) return {present:true,file,clientId:data.clientId,trustKey:data.trustKey};
  return {present:false,file,clientId:null,trustKey:null};
}
function existingResponse(projectPath,id){
  const folder=path.join(projectPath,'Library','TutorStudy');
  const conflict=readJson(path.join(folder,id+'.conflict.json'));
  if(conflict) return conflict;
  return readJson(path.join(folder,id+'.json'));
}
function waitResponse(editor,id,timeoutMs){
  const deadline=Date.now()+timeoutMs;
  const output=path.join(editor.requestDirectory || path.join(editor.projectPath,'Library','TutorStudy'),id+'.json');
  const conflict=output.replace(/\.json$/,'.conflict.json');
  let last=null;
  while(Date.now()<deadline){
    const conflictData=readJson(conflict);
    if(conflictData) return {state:'conflict',response:conflictData};
    const response=readJson(output);
    if(response){
      last=response;
      if(response.status!=='RUNNING') return {state:'terminal',response};
    }
    const current=projectManifest(editor.projectPath);
    if(current) editor={...editor,...current};
    sleep(100);
  }
  return {state:last?'pending':'timeout',response:last,id};
}
function publishExclusive(file,folder,payload){
  fs.mkdirSync(folder,{recursive:true});
  const id=payload.id;
  const staging=path.join(folder,id+'.request.tmp');
  const requestFile=path.join(folder,'request.json');
  fs.writeFileSync(staging,JSON.stringify(payload));
  const deadline=Date.now()+Number(arg('timeout','45'))*1000;
  while(Date.now()<deadline){
    try{
      fs.linkSync(staging,requestFile);
      fs.unlinkSync(staging);
      return;
    }catch(error){
      if(error.code==='EEXIST'){sleep(100);continue;}
      try{fs.unlinkSync(staging);}catch{}
      throw error;
    }
  }
  try{fs.unlinkSync(staging);}catch{}
  throw new Error('REQUEST_PENDING: Library/TutorStudy/request.json is already pending after timeout. Inspect status or recover its id; request was not overwritten.');
}
function sendRequest(editor,request,timeoutMs=45000){
  if(editor.protocolVersion!==EXPECTED_PROTOCOL)
    throw new Error('PROTOCOL_INCOMPATIBLE: Editor protocol '+(editor.protocolVersion||'missing')+' is not '+EXPECTED_PROTOCOL+'.');
  const payload={...request,id:request.id || requestId(),protocolVersion:EXPECTED_PROTOCOL};
  if(!flag('anonymous')){
    const trust=trustFor(editor.projectPath);
    if(trust.present){payload.clientId=payload.clientId || trust.clientId;payload.trustKey=payload.trustKey || trust.trustKey;}
  }
  if(!payload.action) throw new Error('Missing action');
  const folder=editor.requestDirectory || path.join(editor.projectPath,'Library','TutorStudy');
    const existing=path.join(folder,payload.id+'.json');
    if(fs.existsSync(existing)) throw new Error('ID_ALREADY_USED: terminal response already exists for '+payload.id+'; use recover '+payload.id+' or a new request id.');
    publishExclusive(path.join(folder,'request.json'),folder,payload);
  console.error('request '+payload.id+' action '+payload.action+' project '+editor.projectPath);
  return {id:payload.id,...waitResponse(editor,payload.id,timeoutMs)};
}
function formatEditor(editor){
  const auth=trustFor(editor.projectPath).present;
  editor.auth.localTrustFile=auth;
  return {
    projectPath:editor.projectPath,projectName:editor.projectName,version:editor.version,protocolVersion:editor.protocolVersion,
    health:editor.health,state:editor.state,heartbeatUnix:editor.heartbeatUnix,heartbeatAgeSeconds:editor.heartbeatAgeSeconds,
    editorPid:editor.editorPid,editorId:editor.editorId,capabilities:editor.capabilities || [],pendingRequests:editor.pendingRequests || [],
    auth:editor.auth,readsEnabled:!!editor.readsEnabled,actionsEnabled:!!editor.actionsEnabled,optionalDependencies:editor.optionalDependencies || []
  };
}
function print(value,json){
  if(json) console.log(JSON.stringify(value,null,2));
  else if(Array.isArray(value)){
    if(!value.length) console.log('No active Tutor Editors.');
    for(const item of value){
      const line=`${item.projectPath}  version=${item.version||'?'}  protocol=${item.protocolVersion||'?'}  health=${item.health}  state=${item.state}  heartbeatAge=${item.heartbeatAgeSeconds}s  trusted=${item.auth.localTrustFile && item.auth.trustConfigured}`;
      console.log(line);
    }
  } else console.log(typeof value==='string'?value:JSON.stringify(value,null,2));
}
function usage(){
  console.log(`Tutor Study local bridge helper ${PACKAGE_VERSION}
Usage:
  node TutorTools/bridge.mjs discover [--json] [--project <path>]
  node TutorTools/bridge.mjs status [--project <path>] [--json]
  node TutorTools/bridge.mjs send <request.json> | --json '<json>' [--project <path>] [--anonymous] [--timeout seconds]
  node TutorTools/bridge.mjs recover <32hex-id> [--project <path>] [--timeout seconds] [--json]
Options: --project selects one project; --anonymous never reads local trust; --json prints JSON; --no-retry disables discovery retry.`);
}
async function main(){
  const command=process.argv[2];
  const project=arg('project');
  if(!command || has('help') || command==='help'){usage();return;}
  if(command==='discover'){
    const editors=withRetry(()=>{const list=discoverEditors(project);return list.length?list:null;},Number(arg('retries',3))).map(formatEditor);
    const list=editors || discoverEditors(project).map(formatEditor);
    print(list,flag('json'));return;
  }
  if(command==='status'){
    try{
      const editor=formatEditor(chooseEditor(project));
      print(editor,flag('json'));
    }catch(error){
      const payload={health:'unavailable',error:error.message};
      if(flag('json')) print(payload,true); else {console.error(error.message);process.exitCode=1;}
    }
    return;
  }
  if(command==='send'){
    const editor=chooseEditor(project);
    if(editor.health==='incompatible') throw new Error('PROTOCOL_INCOMPATIBLE: '+editor.projectPath+' uses '+(editor.protocolVersion||'missing')+' but '+EXPECTED_PROTOCOL+' is required.');
    let request;
    const inline=arg('json');
    if(inline){
      try{request=JSON.parse(inline);}catch(error){throw new Error('Invalid --json payload: '+error.message);}
    } else {
      const file=process.argv[3];
      if(!file || file.startsWith('--')) throw new Error('Missing request JSON file or --json payload.');
      try{request=JSON.parse(fs.readFileSync(file,'utf8'));}catch(error){throw new Error('Cannot read request file: '+error.message);}
    }
    if(request.id===undefined && arg('id')) request.id=arg('id');
    const timeoutMs=Math.max(1,Number(arg('timeout','45')))*1000;
    const result=sendRequest(editor,request,timeoutMs);
    const response=result.response;
    if(!response){
      const value={id:result.id,state:'no-response',recover:'node TutorTools/bridge.mjs recover '+result.id+(project?' --project '+JSON.stringify(project):''),message:'Request was sent but no terminal response arrived. Do not resend with a new id; recover by id.'};
      print(value,flag('json'));
      process.exitCode=2;return;
    }
    if(response.protocolVersion && response.protocolVersion!==EXPECTED_PROTOCOL)
      throw new Error('PROTOCOL_INCOMPATIBLE: response protocol '+response.protocolVersion+' is not '+EXPECTED_PROTOCOL+'.');
    const out={...response,id:result.id,deliveryState:result.state};
    if(result.state==='pending') out.recover='node TutorTools/bridge.mjs recover '+result.id+(project?' --project '+JSON.stringify(project):'');
    if(response.errorCode==='AUTH_FAILED' || response.errorCode==='SCOPE_REQUIRED' || response.status==='ERROR' && /disabled|credentials|scope/i.test(response.detail||''))
      out.recoveryHint='Check local trust, task.begin capability scope and task expiry before retrying; do not repeat mutating actions without approval.';
    print(out,flag('json') || response.status!=='OK');
    if(result.state!=='terminal' || response.status==='ERROR' || response.status==='FAIL' || response.status==='CANCELLED' || response.status==='UNSUPPORTED') process.exitCode=1;
    return;
  }
  if(command==='recover'){
    const id=process.argv[3];
    if(!id || !/^[0-9a-f]{32}$/.test(id)) throw new Error('recover requires a 32-character lowercase hexadecimal id.');
    const editor=chooseEditor(project);
    const timeoutMs=Math.max(0,Number(arg('timeout','10')))*1000;
    const result=waitResponse(editor,id,timeoutMs);
    const response=result.response;
    if(!response){
      print({id,state:'missing',message:'No response found for this id. The request may not have been published, or it was interrupted before durable evidence. Inspect diagnostics; do not resend a mutating request without fresh approval.',recovery:'node TutorTools/bridge.mjs status --json'},flag('json'));
      process.exitCode=1;return;
    }
    print({...response,id,deliveryState:result.state},flag('json') || response.status!=='OK');
    if(response.status==='ERROR' || response.status==='FAIL' || response.status==='CANCELLED' || response.status==='UNSUPPORTED' || result.state==='conflict') process.exitCode=1;
    return;
  }
  usage();process.exitCode=1;
}
try{await main();}catch(error){
  if(flag('json')) console.log(JSON.stringify({ok:false,error:error.message}));
  else console.error(error.message);
  process.exitCode=1;
}
