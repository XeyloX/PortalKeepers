import fs from 'node:fs';
import {report,compare,selftest} from './diagnostics.mjs';
import {randomUUID} from 'node:crypto';
import {setTimeout as sleep} from 'node:timers/promises';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';
const root=fileURLToPath(new URL('../Library/UnityTutor/',import.meta.url));
const targets=['Player','Companion','Main Camera'];
const [mode,arg]=process.argv.slice(2);
const valid=id=>/^job-[a-f0-9-]{36}$/.test(id);
async function read(id,timeout=10000){
  assert(valid(id));
  const end=Date.now()+timeout;
  do {
    if(fs.existsSync(root+id+'.json')){
      const r=JSON.parse(fs.readFileSync(root+id+'.json','utf8'));
      assert.equal(r.id,id);
      if(r.status!=='RUNNING') return r;
    }
    await sleep(30);
  }while(Date.now()<end);
  throw Error('Unknown outcome, inspect with node TutorTools/check.mjs recover '+id);
}
async function send(command,onSent){
  const id='job-'+randomUUID(), temp=root+id+'.request';
  fs.writeFileSync(temp,JSON.stringify({...command,id}),{flag:'wx'});
  try { fs.linkSync(temp,root+'tools.request.json'); }
  catch(error){ fs.unlinkSync(temp); throw error; }
  console.error(id); onSent?.(id);
  return read(id,command.action==='input.sequence'?40000:command.action==='progression.test'?65000:10000);
}
async function snapshots(batch){
  const start=performance.now();
  const results=[];
  if(batch){
    const r=await send({action:'snapshot.multi',targets});
    assert.equal(r.status,'OK',r.detail);
    results.push(...r.samples);
  }else for(const target of targets){
    const r=await send({action:'snapshot',target});
    assert.equal(r.status,'OK',r.detail);
    results.push(r.sample);
  }
  assert.equal(results.length,targets.length);
  return {ms:Math.round(performance.now()-start),results};
}
async function waitMode(playing){
  const end=Date.now()+20000;
  while(Date.now()<end){
    const r=await send({action:'status'});
    if(r.status==='OK' && r.playing===playing && !r.paused) return r;
    await sleep(250);
  }
  throw Error('Play transition not confirmed');
}
if(mode==='diagnostic-test'){ selftest(); }else if(mode==='history'){
  const rows=fs.readFileSync(root+'profiles.jsonl','utf8').trim().split(/\r?\n/).map(line=>JSON.parse(line));
  const last=rows.at(-1);
  const comparable=rows.filter(r=>r.scene===last.scene && r.unity===last.unity).slice(-10);
  console.table(comparable.map(r=>({utc:r.utc,frames:r.frames,median:r.medianMs.toFixed(2),
    p95:r.p95Ms.toFixed(2),main:r.meanMainThreadMs.toFixed(2),heap:r.heapMiB.toFixed(1),
    gcBytes:Math.round(r.meanGcBytes),collections:r.collections})));
  if(comparable.length>1) console.log('p95 change (ms)',(last.p95Ms-comparable.at(-2).p95Ms).toFixed(2));
}else if(mode==='profile'){
  const workload=process.argv[4]??'';
  assert(/^[a-zA-Z0-9_-]{0,40}$/.test(workload));
  const result=await send({action:'profile.sample',seconds:Number(arg??3),label:workload});
  assert.equal(result.status,'OK',result.detail);
  console.log(result.detail);
  if(workload){
    const rows=fs.readFileSync(root+'profiles.jsonl','utf8').trim().split(/\r?\n/).map(line=>JSON.parse(line));
    console.log(compare(rows));
  }
}else if(mode==='lab'){
  for(const action of ['lab.selftest','audit.prefabs']){
    const r=await send({action});
    assert.equal(r.status,'OK',r.detail);
    console.log(r.detail,...r.findings);
  }
}else if(mode==='take'){
  assert(/^take-[a-f0-9]{32}$/.test(arg));
  const recorded=JSON.parse(fs.readFileSync(root+arg+'.json','utf8'));
  assert(recorded.action==='input.sequence' && recorded.target==='Player');
  const phases=recorded.phases.map(({keys,duration,dx=0,dy=0})=>({keys,duration,dx,dy}));
  const r=await send({action:'input.sequence',approved:true,target:'Player',phases});
  assert.equal(r.status,'OK',r.detail);
  console.log('Finished replay',r.id);
}else if(mode==='reproduce'){
  assert.equal(arg,'--disposable','Requires clean disposable SampleScene sessions');
  const minimum=Number(process.argv[4]??.5);
  assert(Number.isFinite(minimum) && minimum>=0 && minimum<=100,'Invalid minimum travel');
  const lock=root+'smart.lock';
  fs.writeFileSync(lock,String(process.pid),{flag:'wx'});
  const evidence={minimum,attempts:[],status:'INTERRUPTED'};
  const filename='movement-'+randomUUID()+'.json';
  async function ok(action,options={}){
    const r=await send({action,...options});
    assert.equal(r.status,'OK',r.detail);
    return r;
  }
  async function attempt(){
    const target='Player';
    const state=await ok('snapshot',{target});
    assert(state.sample.scene==='SampleScene' && !state.playing && !state.dirty && !state.paused);
    const start=await send({action:'play',kind:'start'});
    assert.equal(start.status,'REQUESTED',start.detail);
    const result={start:start.id,runs:[]};
    evidence.attempts.push(result);
    try {
      await waitMode(true);
      await sleep(1300);
      const initial=await ok('take.status',{target});
      await ok('trace.start',{target,label:'Companion',kind:'contacts'});
      for(const action of ['take.probe','take.repeat']){
        const before=(await ok('snapshot',{target})).sample.position;
        const request=await send({action,target,approved:true});
        assert.equal(request.status,'REQUESTED',request.detail);
        let cmp;
        const deadline=Date.now()+15000;
        do {
          await sleep(200);
          cmp=await ok('take.compare');
          if(cmp.detail.startsWith('Finished')) break;
          if(/Cancelled|failed|Stopped|Idle/.test(cmp.detail)) throw Error(cmp.detail);
        }while(Date.now()<deadline);
        assert(cmp.detail.startsWith('Finished') && cmp.findings?.length,'Incomplete motion report');
        assert.deepEqual((await ok('take.status',{target})).findings,initial.findings,'Device state changed');
        const after=(await ok('snapshot',{target})).sample.position;
        const metres=Math.hypot(after.x-before.x,after.z-before.z);
        result.runs.push({action,id:request.id,metres,detail:cmp.detail,checks:cmp.findings});
      }
      await ok('trace.stop');
      result.frames=(await ok('trace.report')).findings;
      result.failures=result.runs.filter(r=>r.metres<minimum).map(r=>r.action+' travel below minimum');
      const checks=result.runs[1].checks;
      assert(!checks[0].startsWith('INCOMPLETE'),checks[0]);
      if(!checks[0].startsWith('PASS')) result.failures.push(...checks.filter(row=>row.startsWith('Fail')).map(row=>row.trim().split(/\s+/)[1]));
      if(result.runs[0].checks[0].startsWith('FAIL')) result.failures.push('probe movement');
      console.log(result.runs.map(r=>r.metres.toFixed(3)+' m').join(' / '),checks[0],result.failures);
      return result.failures;
    }finally{
      const stop=await send({action:'play',kind:'stop'});
      assert(['REQUESTED','OK'].includes(stop.status),stop.detail);
      assert(!(await waitMode(false)).dirty);
    }
  }
  try{
    const first=await attempt();
    if(!first.length) evidence.status='PASS';
    else{
      const second=await attempt();
      evidence.status=first.some(f=>second.includes(f))?'REPRODUCED':second.length?'DIFFERENT_FAILURE':'INTERMITTENT';
      process.exitCode=1;
    }
  }catch(e){evidence.error=e.message;throw e;}
  finally{
    try{
      fs.writeFileSync(root+filename,JSON.stringify(evidence,null,2),{flag:'wx'});
      console.log(evidence.status,filename);
    }finally{fs.unlinkSync(lock);}
  }
}else if(mode==='suite'){
  assert.equal(arg,'--disposable','Use --disposable for fresh Play sessions in SampleScene');
  const scenarios=['switching','plate','progression'];
  const selected=process.argv[4];
  if(selected) assert(scenarios.includes(selected),'Unknown scenario');
  for(const file of selected?[selected]:scenarios){
    const cmd=file==='progression'?{action:'progression.test',approved:true}:
      JSON.parse(fs.readFileSync(new URL(file+'.json',import.meta.url),'utf8'));
    async function attempt(){
      const state=await send({action:'snapshot',target:'Player'});
      assert(state.status==='OK' && state.sample.scene==='SampleScene' && !state.playing && !state.dirty);
      const start=await send({action:'play',kind:'start'});
      assert.equal(start.status,'REQUESTED',start.detail);
      try {
        await waitMode(true);
        await sleep(1300);
        return await send(cmd);
      } finally {
        await send({action:'play',kind:'stop'});
        assert(!(await waitMode(false)).dirty);
      }
    }
    const result=await attempt();
    console.log(file,result.id,result.status,result.detail,result.checks.length);
    let repeat;
    if(result.status==='FAIL' && result.checks.some(c=>!c.passed)){
      try {repeat=await attempt();}
      catch(e){repeat={status:'INTERRUPTED',detail:e.message};}
    }
    report(root,file,result,repeat);
  }}else if(mode==='selftest'){
  const initial=await send({action:'status'});
  assert.equal(initial.status,'OK');
  assert(!initial.playing && !initial.dirty,'Requires clean Edit mode');
  for(const [command,status] of [
    [{action:'snapshot.multi',targets:[]},'ERROR'],
    [{action:'snapshot.multi',targets:['__MissingTutorTarget__']},'ERROR'],
    [{action:'runtime.assert',steps:[]},'ERROR'],
    [{action:'input.sequence',approved:true},'ERROR'],
    [{action:'api.inspect',component:'CharacterController',property:'Move'},'OK'],
    [{action:'audit.scene'},'OK'],
    [{action:'pack.selftest'},'OK']
  ]){
    const r=await send(command);
    assert.equal(r.status,status,r.detail);
    if(command.action==='pack.selftest') assert.equal(r.queueState.status,'OK');
    if(command.action==='api.inspect') assert.match(r.findings.join(),/matches=[1-9]/);
    console.log(command.action,r.status);
  }
  // Reuse an ID with a different read-only command. The first result must survive.
  const tmp=root+initial.id+'.duplicate';
  fs.writeFileSync(tmp,JSON.stringify({id:initial.id,action:'diagnostics'}),{flag:'wx'});
  try { fs.linkSync(tmp,root+'tools.request.json'); } finally { fs.unlinkSync(tmp); }
  await sleep(800);
  assert(!fs.existsSync(root+'tools.request.json'));
  assert.deepEqual(await read(initial.id),initial);
  console.log('Duplicate suppressed');
}else if(mode==='cancel-test'){
  const state=await send({action:'diagnostics'});
  assert(state.playing && !state.paused && state.detail.endsWith('phase=idle'));
  let started;
  const pending=send({action:'input.sequence',target:'Player',approved:true,phases:[{keys:['A','W'],duration:4}]},id=>{started=id});
  await sleep(700);
  const running=await send({action:'diagnostics'});
  assert(started && running.detail.endsWith('phase='+started));
  await send({action:'input.cancel'});
  assert.equal((await pending).status,'CANCELLED');
  assert((await send({action:'diagnostics'})).detail.endsWith('phase=idle'));
  console.log('Cancelled and idle');
}else if(mode==='replay'){
  assert(valid(arg));
  const cmd=JSON.parse(fs.readFileSync(root+arg+'.request','utf8'));
  assert(cmd.action==='input.sequence' && cmd.id===arg && cmd.approved===true);
  const r=await send(cmd);
  console.log(r.status,r.detail,r.checks);
  assert.equal(r.status,'OK');
}else if(mode==='baseline'||mode==='bench'){
  for(let i=0;i<3;i++){
    const a=await snapshots(false);
    if(mode==='baseline') console.log(a.ms);
    else {
      const b=await snapshots(true);
      for(const [i,s] of b.results.entries()) assert.deepEqual({...s,values:s.values.slice(0,a.results[i].values.length)},a.results[i]);
      console.log({single:a.ms,batch:b.ms});
    }
  }
}else if(mode==='diff'){
  const [a,b]=await Promise.all([arg,process.argv[4]].map(id=>read(id,0)));
  assert(a.samples?.length && b.samples?.length);
  for(const x of a.samples){
    const y=b.samples.find(s=>s.target===x.target && s.scene===x.scene);
    assert(y,'Target missing: '+x.target);
    for(const k of Object.keys(x)) if(JSON.stringify(x[k])!==JSON.stringify(y[k]))
      console.log(x.target,k,x[k],'=>',y[k]);
  }
}else{
  const r=mode==='recover'?await read(arg,0):await send(JSON.parse(mode==='run'?fs.readFileSync(arg,'utf8'):mode));
  if(!r.queueState?.status) delete r.queueState;
  console.log(JSON.stringify(r));
  if(!['OK','REQUESTED','PASS'].includes(r.status)) process.exitCode=1;
}