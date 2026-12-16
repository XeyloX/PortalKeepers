import assert from 'node:assert/strict';
import fs from 'node:fs';
import {execFileSync} from 'node:child_process';

const rules=[
  [/waiting|follow|PlayerMovement/i,'Check which character is controlled before and after the switch. Inspect the old follower before disabling its agent.'],
  [/plate|door/i,'Inspect the plate occupants, then compare the door collider, renderer and NavMeshObstacle.'],
  [/portal|crystal/i,'Compare inventory before contact and after collection, then inspect both destination references.'],
  [/jump|landed|grounded/i,'Inspect the grounded flag and vertical velocity at the moment of the jump.'],
  [/camera|orbit|label/i,'Compare the camera rotation with the label rotation and check the active tracking target.']
];
export function diagnosis(scenario,r){
  assert(['switching','plate','progression'].includes(scenario));
  const checks=r.checks??[];
  const failures=checks.map((c,i)=>({...c,number:i+1})).filter(c=>!c.passed);
  const passed=['OK','PASS'].includes(r.status) && checks.length>0 && failures.length===0;
  const subject=failures[0]?.label??r.detail??'';
  const hint=rules.find(([regex])=>regex.test(subject))?.[1]??'Inspect the initial scene, editor console and last successful check.';
  return {scenario,job:r.id,status:r.status,detail:r.detail,passed,checks:checks.length,failures,
    hint:passed?undefined:hint,reproduce:'node TutorTools/check.mjs suite --disposable '+scenario};
}

export function report(root,scenario,r,repeat){
  const data=diagnosis(scenario,r);
  if(data.passed) return;
  assert(/^job-[a-f0-9-]{36}$/.test(r.id));
  if(repeat){
    data.repeat=diagnosis(scenario,repeat);
    const first=data.failures[0], second=data.repeat.failures[0];
    data.reproduction=data.repeat.passed?'intermittent':
      first && second && first.number===second.number && first.label===second.label?'same check failed twice':'inconclusive';
  }
  const file=root+r.id+'.failure.json';
  const git=(...args)=>execFileSync('git',args,{cwd:root,encoding:'utf8',windowsHide:true}).trim();
  data.utc=new Date().toISOString();
  data.head=git('rev-parse','HEAD');
  data.changed=git('status','--porcelain','--untracked-files=normal').split('\n').filter(Boolean);
  fs.writeFileSync(file,JSON.stringify(data,null,2),{flag:'wx'});
  throw Error([data.failures[0]?.label??data.status,data.hint,data.reproduction,data.reproduce,file].join('\n'));
}

const median=values=>values.sort((a,b)=>a-b)[Math.floor(values.length/2)];
export function compare(rows){
  const sample=rows.at(-1);
  const previous=rows.slice(0,-1).filter(r=>r.scene===sample.scene && r.unity===sample.unity &&
    r.workload===sample.workload && r.seconds===sample.seconds && r.frames>=30).slice(-5);
  if(!sample.workload || sample.frames<30 || previous.length<3)
    return {status:'collecting',prior:previous.length};
  const alerts=[];
  const baseline={};
  for(const [key,floor] of [['p95Ms',2],['meanMainThreadMs',1],['meanGcBytes',4096]]){
    const values=previous.map(r=>r[key]).filter(x=>Number.isFinite(x)&&x>=0);
    if(values.length<3 || !Number.isFinite(sample[key]) || sample[key]<0) continue;
    const m=baseline[key]=median(values);
    if(sample[key]>m*1.25 && sample[key]-m>floor) alerts.push({metric:key,median:m,current:sample[key]});
  }
  return {status:alerts.length?'review':'stable',baseline,alerts};
}
export function selftest(){
  const s={scene:'test',unity:'6',workload:'idle',seconds:2,frames:120,p95Ms:10,meanMainThreadMs:9,meanGcBytes:5000};
  const base=[s,s,s];
  assert.equal(compare(base).status,'collecting');
  assert.equal(compare([...base,s]).status,'stable');
  assert.equal(compare([...base,{...s,workload:'run'}]).status,'collecting');
  assert.equal(compare([...base,{...s,seconds:3}]).status,'collecting');
  assert.equal(compare([...base,{...s,meanGcBytes:-1}]).status,'stable');
  assert.equal(compare([...base,{...s,p95Ms:18,meanGcBytes:18000}]).alerts.length,2);
  assert.equal(compare([...base,{...s,frames:4}]).status,'collecting');
  const result=diagnosis('plate',{status:'FAIL',checks:[{passed:true},{label:'PuzzleDoor',passed:false}]});
  assert.equal(result.failures[0].number,2);
  assert.match(result.hint,/occupants/);
  assert.equal(diagnosis('plate',{status:'OK',checks:[]}).passed,false);
  assert.equal(diagnosis('plate',{status:'OK',checks:[{passed:true}]}).passed,true);
  console.log('11 diagnostic checks passed');
}