import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {execFileSync} from 'node:child_process';
import {createHash, randomUUID} from 'node:crypto';
import {setTimeout as sleep} from 'node:timers/promises';
import assert from 'node:assert/strict';

const cwd=fileURLToPath(new URL('../',import.meta.url));
const cache=path.join(cwd,'Library/UnityTutor');
const [mode='plan',arg]=process.argv.slice(2);
const all=['switching','plate','progression'];
const run=(exe,args,timeout=30000)=>execFileSync(exe,args,{cwd,encoding:'utf8',timeout,windowsHide:true,stdio:['ignore','pipe','pipe']});
const hash=data=>createHash('sha256').update(data).digest('hex');
const stateFile=path.join(cache,'smart-v1.json');
function checkpoint(state){
  const tmp=stateFile+'.'+randomUUID();
  fs.writeFileSync(tmp,JSON.stringify(state),{flag:'wx'});
  fs.renameSync(tmp,stateFile);
}
function scan(){
  const files=run('git',['ls-files','-z','--cached','--others','--exclude-standard','--','Assets','Packages','ProjectSettings','TutorTools','TutorialPacks'])
    .split('\0').filter(Boolean).sort();
  const hashes={}, owners=new Map(), links=new Map(), hints=[];
  for(const name of files){
    const file=path.join(cwd,name);
    if(!fs.existsSync(file)) continue;
    const stat=fs.lstatSync(file);
    if(!stat.isFile()) throw Error('Unsupported project path '+name);
    const bytes=fs.readFileSync(file);
    hashes[name]=hash(bytes);
    if(name.endsWith('.meta')){
      const id=bytes.toString().match(/^guid: ([a-f0-9]{32})/m)?.[1];
      if(id) owners.set(id,name.slice(0,-5));
    }else if(/\.(unity|asset|prefab|mat|controller)$/.test(name)){
      for(const [,id] of bytes.toString().matchAll(/guid: ([a-f0-9]{32})/g)){
        if(!links.has(id)) links.set(id,new Set());
        links.get(id).add(name);
      }
    }else if(name.startsWith('Assets/Scripts/') && name.endsWith('.cs')){
      hints.push(...review(name,bytes.toString()));
    }
  }
  const graph=new Map();
  for(const [id,users] of links) if(owners.has(id)) graph.set(owners.get(id),[...users]);
  return {hashes,graph,hints};
}
function review(name,source){
  const notes=[];
  let loop=false,depth=0;
  for(const [i,line] of source.split(/\r?\n/).entries()){
    const s=line.split('//')[0];
    if(/\bvoid\s+(FixedUpdate|LateUpdate|Update)\s*\(/.test(s)){loop=true;depth=0;}
    if(!loop) continue;
    depth+=(s.match(/{/g)||[]).length-(s.match(/}/g)||[]).length;
    for(const [pattern,tip] of [
      [/\b(FindObjectsByType|FindFirstObjectByType|GameObject\.Find)\s*\(/,'Can this scene lookup move to Awake or a serialized field?'],
      [/\bGetComponent\s*</,'Does this reference change? Consider caching it if the lookup runs every frame.'],
      [/\bDebug\.Log\s*\(/,'Will this flood the console when the condition stays true?'],
      [/\bnew\s+(List|Dictionary|HashSet)</,'Can you reuse this collection across frames?']
    ]) if(depth<=1 && pattern.test(s)) notes.push({name,line:i+1,tip});
    if(depth<=0 && /}/.test(s)) loop=false;
  }
  return notes;
}
function dependencies(graph,files){
  const seen=new Set(files);
  for(const f of seen) for(const user of graph.get(f)??[]) seen.add(user);
  return [...seen].filter(f=>!files.includes(f));
}
// Narrow only known isolated edits. Unknown, shared or structural edits run everything.
function select(changed){
  const chosen=new Set();
  for(const f of changed){
    if(/^Assets\/Scripts\/Interaction\/(PuzzleDoor|PressurePlate)\.cs$/.test(f) || f==='TutorTools/plate.json') chosen.add('plate');
    else if(/^Assets\/Scripts\/(Portal\/PortalTrigger|Collectibles\/EnergyCrystal|UI\/NotificationHUD|Interaction\/InteractionSwitch)\.cs$/.test(f)
      || f==='Assets/Prefabs/Portal.prefab') chosen.add('progression');
    else if(f==='TutorTools/switching.json') chosen.add('switching');
    else return [...all];
  }
  return all.filter(x=>chosen.has(x));
}
function plan(old,current,full=false){
  const files=[...new Set([...Object.keys(old?.hashes??{}),...Object.keys(current.hashes)])];
  const changed=files.filter(f=>old?.hashes?.[f]!==current.hashes[f]);
  const tests=full || !old || changed.some(f=>!current.hashes[f] || !old.hashes[f])?[...all]:select(changed);
  return {changed,tests,affected:dependencies(current.graph,changed)};
}
function bridge(cmd){
  const data=run(process.execPath,['TutorTools/check.mjs',JSON.stringify(cmd)]);
  return JSON.parse(data);
}
function unity(...args){
  return JSON.parse(run('unity',['command',...args,'--result-only']));
}
async function ready(){
  const end=Date.now()+90000;
  while(Date.now()<end){
    let status;
    try {status=JSON.parse(run(process.execPath,['TutorTools/pipeline.mjs','status','--wait'],35000));}
    catch(e){
      if(e.stdout) try {status=JSON.parse(e.stdout);} catch {}
      if(!status) throw e;
    }
    if(status.console?.compilationFailed) throw Error('Compilation failed. Inspect Unity console.');
    if(status.lifecycle?.playMode==='playing') throw Error('Exit Play mode first');
    if(status.ok && status.lifecycle?.playMode==='stopped' && !status.lifecycle.compiling) return;
    if(status.console?.consoleErrors) throw Error('Unity console errors require review');
    await sleep(500);
  }
  throw Error('Editor readiness timed out');
}
async function compile(){
  const request=unity('script','recompile');
  const id=request.operation?.id ?? request.id;
  let r=request;
  const end=Date.now()+90000;
  while(['triggered','compiling','reloading'].includes(r.status) && Date.now()<end){
    await sleep(1200);
    try { r=unity('script','recompile_status',...(id?['--id',id]:[])); }
    catch { continue; }
  }
  assert(['completed','up_to_date'].includes(r.status) && !r.failed && !r.compilationFailed && !r.errors?.length,JSON.stringify(r).slice(0,600));
  await ready();
}
function resume(state,fingerprint,full){
  return !full && state.pending?.fingerprint===fingerprint;
}
function tests(){
  assert.deepEqual(select([]),[]);
  assert.deepEqual(select(['Assets/Scripts/Interaction/PuzzleDoor.cs']),['plate']);
  assert.deepEqual(select(['Assets/Scripts/Portal/PortalTrigger.cs']),['progression']);
  assert.deepEqual(select(['TutorTools/switching.json','TutorTools/plate.json']),all.slice(0,2));
  for(const f of ['new.cs','Assets/Scripts/Player/PlayerMovement.cs','SampleScene.unity','Packages/manifest.json'])
    assert.deepEqual(select([f]),all);
  const graph=new Map([['a',['b']],['b',['c','a']]]);
  assert.deepEqual(dependencies(graph,['a']),['b','c']);
  assert.deepEqual(plan({hashes:{'TutorTools/plate.json':'a'}},{hashes:{},graph}).tests,all);
  assert.deepEqual(plan({hashes:{}},{hashes:{},graph}).tests,[]);
  assert.equal(review('x','void Update(){ GameObject.Find("x"); }').length,1);
  assert.equal(review('x','void Awake(){ GameObject.Find("x"); }').length,0);
  const interrupted={pending:{fingerprint:'abc',tests:all,passed:{plate:'ok'}}};
  assert(resume(interrupted,'abc',false));
  assert(!resume(interrupted,'abc',true));
  assert(!resume(interrupted,'def',false));
  assert.deepEqual(interrupted.pending.tests.filter(t=>!interrupted.pending.passed[t]),['switching','progression']);
  assert.deepEqual(plan({hashes:{'TutorTools/plate.json':'a'}},{hashes:{'TutorTools/plate.json':'b'},graph}).tests,['plate']);
  assert.deepEqual(plan({hashes:{}},{hashes:{'TutorTools/plate.json':'b'},graph}).tests,all);
  console.log('19 planner checks passed');
}
async function main(){
  if(mode==='test') return tests();
  if(mode==='analyze'||mode==='coach'){
    const output=path.join(cache,'review');
    run('dotnet',['build','TutorTools/Review/Review.csproj','--artifacts-path',output,'--nologo','-v:q'],90000);
    const dll=path.join(output,'bin','Review','debug','Review.dll');
    if(arg==='--test') return console.log(run('dotnet',[dll,'--test']).trim());
    const report=run('dotnet',[dll]).trim();
    if(mode==='analyze') return console.log(report);
    const analysis=JSON.parse(report);
    const hints=analysis.notes.map(({file,line,question,hint})=>({file,line,question,...(arg==='--hints'?{hint}:{})}));
    const verified=fs.existsSync(stateFile)?JSON.parse(fs.readFileSync(stateFile,'utf8')).verified:null;
    const current=!!verified && verified.fingerprint===hash(JSON.stringify(scan().hashes));
    const evidence=[];
    if(current) for(const [scenario,summary] of Object.entries(verified.results)){
      const id=summary.split(' ')[1];
      if(!/^job-[a-f0-9-]{36}$/.test(id)) continue;
      const file=path.join(cache,id+'.json');
      if(!fs.existsSync(file)) continue;
      const result=JSON.parse(fs.readFileSync(file,'utf8'));
      if(result.id!==id || !['OK','PASS'].includes(result.status) || !result.checks?.length ||
          result.checks.some(c=>!c.passed)) continue;
      evidence.push({scenario,id,checks:result.checks.length});
    }
    console.log(JSON.stringify({mode:analysis.mode,hints,current,verifiedGameplay:evidence,
      next:!current?'Recheck changed sources.':hints.length?'Review the first question before revealing hints.':
        'Explain one verified behavior and predict a case that could break it.'},null,2));
    return;
  }
  assert(['plan','review','run','full','status'].includes(mode),'Use plan, review, status, test, run or full');
  const state=fs.existsSync(stateFile)?JSON.parse(fs.readFileSync(stateFile,'utf8')):{};
  const current=scan(), fingerprint=hash(JSON.stringify(current.hashes));
  const p=plan(state.verified,current,mode==='full');
  const resumable=resume(state,fingerprint,mode==='full');
  if(mode==='review') return console.log(JSON.stringify(current.hints,null,2));
  if(mode==='status') return console.log({verified:state.verified?.time,current:state.verified?.fingerprint===fingerprint,
    pending:state.pending??null,resumable});
  console.log(JSON.stringify({changed:state.verified?p.changed:'initial',affected:state.verified?p.affected:[],
    tests:resumable?state.pending.tests:p.tests,completed:resumable?Object.keys(state.pending.passed):[],
    hints:current.hints.filter(x=>p.changed.includes(x.name)).slice(0,8)}));
  if(mode==='plan') return;
  assert.equal(arg,'--disposable','Play sessions require --disposable');
  await ready();
  const initial=bridge({action:'status'});
  assert(!initial.dirty && !initial.playing && !initial.paused,'Requires clean Edit mode');
  const job=resumable?state.pending:{fingerprint,tests:p.tests,passed:{}};
  state.pending=job;
  checkpoint(state);
  if(job.tests.length) await compile();
  const audit=bridge({action:'audit.scene'});
  console.log(audit.detail);
  const prefabs=bridge({action:'audit.prefabs'});
  console.log(prefabs.detail);
  for(const name of job.tests){
    if(job.passed[name]) continue;
    assert(all.includes(name));
    assert.equal(hash(JSON.stringify(scan().hashes)),fingerprint,'Project changed during verification');
    const output=run(process.execPath,['TutorTools/check.mjs','suite','--disposable',name],220000).trim();
    assert(output.startsWith(name+' job-'),output);
    job.passed[name]=output;
    checkpoint(state);
    console.log(output);
  }
  assert.equal(hash(JSON.stringify(scan().hashes)),fingerprint,'Source changed; rerun');
  const final=bridge({action:'status'});
  assert(!final.playing && !final.dirty);
  assert.equal(unity('console','status').groundTruth.consoleErrors,0);
  if(job.tests.length){
    state.verified={hashes:current.hashes,fingerprint,time:new Date().toISOString(),results:job.passed};
  }
  delete state.pending;
  checkpoint(state);
  console.log(job.tests.length?'Verified selected scenarios':'Unchanged files. Scene audit only.');
}
// A second runner must never start or stop someone else's Play session.
async function exclusive(){
  if(!['full','run'].includes(mode)) return main();
  const lock=path.join(cache,'smart.lock');
  try { fs.writeFileSync(lock,String(process.pid),{flag:'wx'}); }
  catch(e){
    if(e.code!=='EEXIST') throw e;
    throw Error('Runner lock held by PID '+fs.readFileSync(lock,'utf8')+'. Verify it has exited before clearing a stale lock.');
  }
  try { await main(); } finally { fs.unlinkSync(lock); }
}
exclusive().catch(e=>{console.error(e.stderr?.toString().slice(-1000)||e.stdout?.toString().slice(0,1500)||e.message);process.exitCode=1;});