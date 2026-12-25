import fs from 'node:fs';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root=fileURLToPath(new URL('../',import.meta.url));
const projects=['TutorStudy.Editor.csproj','TutorStudy.Input.Editor.csproj','UnityTutor.EditModeTests.csproj'];
const baselineFile=path.join(root,'TutorTools','analyzers-baseline.json');
const update=process.argv.includes('--update-baseline');
const analyzerDll=path.join(process.env.USERPROFILE || process.env.HOME || '', '.nuget','packages','microsoft.unity.analyzers','1.28.0','analyzers','dotnet','cs','Microsoft.Unity.Analyzers.dll');
if(!fs.existsSync(analyzerDll)){
  console.error('Missing Microsoft.Unity.Analyzers 1.28.0. Run: dotnet restore TutorTools/DevAnalyzers/DevAnalyzers.csproj');
  process.exit(2);
}

const current=new Map();
let total=0;
for(const project of projects){
  const result=spawnSync('dotnet',['build',path.join(root,project),'-c','Debug','--no-restore','--no-incremental','-nologo','-v:minimal','-p:EnableUnityTutorDevAnalyzers=true','-p:TreatWarningsAsErrors=false'],{
    cwd:root,encoding:'utf8',timeout:180000,windowsHide:true
  });
  const output=(result.stdout||'')+(result.stderr||'');
  if(result.error || result.status!==0){
    console.error(`Build failed for ${project}: ${result.error ? result.error.message : 'exit '+result.status}`);
    console.error(output.split(/\r?\n/).slice(-30).join('\n'));
    process.exit(1);
  }
  const pattern=/(.+\.cs)\((\d+),(\d+)\):\s*(warning|error)\s+(UNT\d{4}):\s*(.*?)(?:\s+\[[^\]]*\])?\s*$/gm;
  let match;
  while((match=pattern.exec(output))!==null){
    let file=match[1].trim();
    if(path.isAbsolute(file)) file=path.relative(root,file);
    file=file.split(path.sep).join('/');
    const id=match[5];
    const message=match[6].trim();
    const key=file+'|'+id+'|'+message;
    const entry=current.get(key)||{file,id,message,severity:match[4],count:0};
    entry.count++;
    current.set(key,entry);
    total++;
  }
}

const currentItems=[...current.values()].sort((a,b)=>a.file.localeCompare(b.file)||a.id.localeCompare(b.id)||a.message.localeCompare(b.message));
if(update){
  fs.writeFileSync(baselineFile,JSON.stringify({
    schema:'tutor-analyzers-baseline-1',analyzer:'Microsoft.Unity.Analyzers@1.28.0',
    note:'Dev-only baseline. Counts allow existing diagnostics and flag only newly introduced UNT warnings.',
    total:currentItems.reduce((sum,item)=>sum+item.count,0),items:currentItems
  },null,2)+'\n');
  console.log(`Updated ${path.relative(root,baselineFile)} with ${currentItems.length} entries / ${total} diagnostics.`);
  process.exit(0);
}
if(!fs.existsSync(baselineFile)){
  console.error('Missing baseline '+baselineFile+'. Run node TutorTools/check-analyzers.mjs --update-baseline after reviewing diagnostics.');
  process.exit(2);
}
const baseline=JSON.parse(fs.readFileSync(baselineFile,'utf8'));
const expected=new Map((baseline.items||[]).map(item=>[item.file+'|'+item.id+'|'+item.message,item]));
const failures=[];
for(const [key,item] of current){
  const old=expected.get(key);
  if(!old || item.count>old.count) failures.push({...item,previous:old?old.count:0});
}
const resolved=[];
for(const [key,item] of expected){
  if(!current.has(key)) resolved.push(item);
}
console.log(`Analyzer check: ${total} UNT diagnostics across ${projects.length} dev projects; ${failures.length} new entries, ${resolved.length} resolved entries.`);
for(const failure of failures) console.log(`NEW ${failure.file} ${failure.id} x${failure.count} (baseline ${failure.previous}): ${failure.message}`);
if(failures.length){
  console.error('New Microsoft.Unity.Analyzers diagnostics were found. Fix new warnings or review and update the baseline intentionally.');
  process.exit(1);
}
console.log('OK analyzers: no new Microsoft.Unity.Analyzers diagnostics beyond the recorded baseline.');
