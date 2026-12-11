// Optional, read-only official Unity Pipeline adapter for Unity Tutor.
// Node 18+; no third-party dependencies. Existing Tutor bridge remains the teaching backend.
import { spawnSync } from "node:child_process";
import { existsSync, readFileSync, realpathSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

function decode(run) {
  const exitCode=run.status;
  if(run.error) return {ok:false,code:run.error.code==="ENOENT"?"CLI_NOT_INSTALLED":run.error.code==="ETIMEDOUT"?"CLI_TIMEOUT":"CLI_PROCESS_ERROR",exitCode};
  if(typeof run.stdout!=="string"||!run.stdout.trim())return {ok:false,code:"NO_JSON",exitCode};
  let value;
  try{value=JSON.parse(run.stdout)}catch{return {ok:false,code:"INVALID_JSON",exitCode}}
  if(!value||typeof value!=="object"||Array.isArray(value))return {ok:false,code:"UNKNOWN_SCHEMA",exitCode};
  if(exitCode!==0||value.success===false){
    const code=value.errors?.[0]?.code;
    // Only report stable machine-readable codes, never raw logs, tokens or connection descriptors.
    return {ok:false,code:typeof code==="string"&&/^[A-Z0-9_]{1,100}$/.test(code)?code:"CLI_COMMAND_FAILED",exitCode,value};
  }
  return {ok:true,exitCode,value};
}

function selectEditor(result,project,normalize) {
  if(!result.ok)return {state:"unavailable",code:result.code};
  const rows=result.value.data?.items;
  if(!Array.isArray(rows))return {state:"unknown",code:"UNKNOWN_STATUS_SCHEMA"};
  const matches=rows.filter(row=>typeof row?.projectPath==="string"&&normalize(row.projectPath)===normalize(project));
  if(matches.length!==1)return {state:"unknown",code:matches.length?"AMBIGUOUS_PROJECT":"PROJECT_NOT_FOUND"};
  const row=matches[0];
  if(row.safeMode?.detected===true)return {state:"unavailable",code:"STATUS_SAFE_MODE"};
  if(row.blockedBy)return {state:"unavailable",code:"STATUS_BLOCKED_BY_DIALOG"};
  if(row.state!=="ready")return {state:"unavailable",code:"EDITOR_NOT_READY"};
  return {state:"ready",editorVersion:typeof row.editorVersion==="string"?row.editorVersion:null,
    playerLoopTicking:typeof row.playerLoopTicking==="boolean"?row.playerLoopTicking:null,
    frameCount:Number.isSafeInteger(row.frameCount)?row.frameCount:null};
}

function consoleEvidence(result){
  if(!result.ok)return {state:"unavailable",code:result.code};
  const data=result.value;
  const ground=data.groundTruth;
  const errors=ground?.consoleErrors;
  const failed=ground?.compilationFailed??data.compilationFailed;
  if(!Number.isSafeInteger(errors)||errors<0||typeof failed!=="boolean")return {state:"unknown",code:"UNKNOWN_CONSOLE_SCHEMA"};
  return {state:errors===0&&!failed?"clean":"errors",consoleErrors:errors,compilationFailed:failed};
}

function readState(result,fields){
  if(!result.ok)return {state:"unavailable",code:result.code};
  const data=result.value;
  const selected={};
  for(const key of fields){
    const v=data[key];
    if(typeof v==="boolean"||typeof v==="number"&&Number.isFinite(v)||typeof v==="string"&&/^[a-zA-Z0-9_. -]{1,80}$/.test(v))selected[key]=v;
  }
  return Object.keys(selected).length?{state:"observed",...selected}:{state:"unknown",code:"UNKNOWN_COMMAND_SCHEMA"};
}

function probe({project,mode="status",wait=false,run,normalize}) {
  const call=args=>decode(run([...args,"--project-path",project]));
  const status=call(["status","--format","json",...(wait?["--until-ready","--timeout","20"]:[])]);
  const editor=selectEditor(status,project,normalize);
  const result={backend:"Unity Pipeline",project,mode,editor,verification:"observations only; not proof of current source compilation or runtime correctness"};
  if(editor.state!=="ready")return {...result,ok:false, fallback:"Use the existing Tutor bridge when appropriate; do not retry mutations or switch Editors."};
  result.lifecycle=readState(call(["command","editor","status","--result-only"]),["playMode","compiling","updating","status"]);
  result.console=consoleEvidence(call(["command","console","status","--result-only"]));
  if(mode==="evidence"){
    // Historical observations only: no recompile, no test run and no Play transition.
    result.lastCompilation=readState(call(["command","script","recompile_status","--result-only"]),["status","state","failed","completed","compiling"]);
    result.lastTests=readState(call(["command","test","status","--result-only"]),["status","state","running","passed","failed","total"]);
  }
  result.ok=result.lifecycle.state==="observed"&&result.console.state==="clean"&&result.lifecycle.compiling===false&&result.lifecycle.updating!==true&&result.lifecycle.status!=="blocked_by_dialog";
  return result;
}

function runChecks(){
  const eq=(a,b,msg)=>{if(JSON.stringify(a)!==JSON.stringify(b))throw Error(msg+": "+JSON.stringify(a)+" != "+JSON.stringify(b));};
  const assert=(x,msg)=>{if(!x)throw Error(msg);};
  const tests=[];
  function t(name,fn){fn();tests.push(name)}
  const good=value=>({status:0,stdout:JSON.stringify(value)});
  const normalized=x=>x.toLowerCase();
  const project="C:/Games/PortalKeepers";
  const ready=()=>good({success:true,data:{items:[{projectPath:project,state:"ready",editorVersion:"6000.3.28f1"}]}});
  const mock=(responses,options={})=>{const calls=[];const output=probe({project,normalize:normalized,run:a=>{calls.push(a);if(!responses.length)throw Error("Unexpected CLI call");return responses.shift()},...options});assert(responses.length===0,"all responses consumed");return {output,calls};};
  t("missing CLI stops before editor calls",()=>{const r=mock([{status:null,error:{code:"ENOENT"}}]);eq(r.output.editor.code,"CLI_NOT_INSTALLED","missing");eq(r.calls.length,1,"calls")});
  t("timeout stops before editor calls",()=>{eq(mock([{status:null,error:{code:"ETIMEDOUT"}}]).output.editor.code,"CLI_TIMEOUT","timeout")});
  t("malformed JSON is not success",()=>{eq(mock([{status:0,stdout:"garbage"}]).output.editor.code,"INVALID_JSON","malformed")});
  t("Safe Mode does not start checks",()=>{const r=mock([{status:6,stdout:JSON.stringify({success:false,errors:[{code:"STATUS_SAFE_MODE"}]})}]);eq(r.output.editor.code,"STATUS_SAFE_MODE","safe mode");eq(r.calls.length,1,"calls")});
  t("wrong project is rejected",()=>{eq(mock([good({data:{items:[{projectPath:"C:/Other",state:"ready"}]}})]).output.editor.code,"PROJECT_NOT_FOUND","wrong project")});
  t("ambiguous project is rejected",()=>{eq(mock([good({data:{items:[{projectPath:project,state:"ready"},{projectPath:project,state:"ready"}]}})]).output.editor.code,"AMBIGUOUS_PROJECT","ambiguous")});
  t("starting editor is not ready",()=>{eq(mock([good({data:{items:[{projectPath:project,state:"starting"}]}})]).output.editor.code,"EDITOR_NOT_READY","starting")});
  t("dialog is not treated as ready",()=>{eq(mock([good({data:{items:[{projectPath:project,state:"ready",blockedBy:{reason:"dialog"}}]}})]).output.editor.code,"STATUS_BLOCKED_BY_DIALOG","dialog")});
  t("clean console and idle compilation are observable",()=>{const r=mock([ready(),good({playMode:"Edit",compiling:false,updating:false}),good({groundTruth:{consoleErrors:0,compilationFailed:false}})]);assert(r.output.ok,"clean");eq(r.calls.length,3,"calls");assert(r.calls.every(c=>c.slice(-2).join("|")==="--project-path|"+project),"all commands pinned")});
  t("console errors prevent clean result",()=>{assert(!mock([ready(),good({compiling:false}),good({groundTruth:{consoleErrors:1,compilationFailed:false}})]).output.ok,"errors")});
  t("compile failure prevents clean result",()=>{assert(!mock([ready(),good({compiling:false}),good({groundTruth:{consoleErrors:0},compilationFailed:true})]).output.ok,"compile fail")});
  t("unknown console schema fails closed",()=>{const r=mock([ready(),good({compiling:false}),good({})]);eq(r.output.console.state,"unknown","unknown schema");assert(!r.output.ok,"not clean")});
  t("compiling Editor is not ready for review",()=>{assert(!mock([ready(),good({compiling:true}),good({groundTruth:{consoleErrors:0,compilationFailed:false}})]).output.ok,"compiling")});
  t("explicit wait is bounded and scoped",()=>{const r=mock([{status:6,stdout:'{"success":false,"errors":[{"code":"STATUS_NOT_READY"}]}'}],{wait:true});assert(r.calls[0].includes("--until-ready")&&r.calls[0].includes("20"),"bounded wait")});
  t("evidence mode uses only read-only status commands and labels history",()=>{const r=mock([ready(),good({compiling:false}),good({groundTruth:{consoleErrors:0,compilationFailed:false}}),good({status:"completed",failed:false}),good({status:"completed",passed:10,failed:0})],{mode:"evidence"});eq(r.output.lastCompilation.status,"completed","compile");eq(r.output.lastTests.passed,10,"tests");assert(r.output.verification.includes("not proof"),"historical limitation");assert(r.calls.slice(1).every(c=>c[0]==="command"&&["status","recompile_status"].includes(c[2])),"read-only")});
  t("raw response secrets are not emitted",()=>{const r=mock([ready(),good({compiling:false,token:"SECRET"}),good({groundTruth:{consoleErrors:0,compilationFailed:false},token:"SECRET"})]);assert(!JSON.stringify(r.output).includes("SECRET"),"no raw secret")});
  return tests;
}

export { probe, runChecks };

function main(args) {
  if(args.length===1&&args[0]==="--self-test"){
    const checks=runChecks();console.log(JSON.stringify({passed:checks.length,checks},null,2));return 0;
  }
  const mode=args[0]??"status";
  if(!["status","evidence"].includes(mode)||args.slice(1).some(a=>a!=="--wait")||args.length>2){
    console.error("Usage: node TutorTools/pipeline.mjs [status|evidence] [--wait] OR --self-test");return 2;
  }
  // Pin to the actual checkout that owns this script. No arbitrary user path or Editor selection.
  const project=realpathSync(path.resolve(path.dirname(fileURLToPath(import.meta.url)),".."));
  const output={backend:"Unity Pipeline",project};
  try{
    if(!existsSync(path.join(project,"Assets","Editor","UnityTutorTools.cs")))throw Error("NOT_A_TUTOR_PROJECT");
    const manifest=JSON.parse(readFileSync(path.join(project,"Packages","manifest.json"),"utf8"));
    if(!manifest.dependencies?.["com.unity.pipeline"])throw Error("PIPELINE_NOT_DECLARED");
    output.pipelineVersion=manifest.dependencies["com.unity.pipeline"];
    const normalize=p=>{const full=path.resolve(p);return process.platform==="win32"?full.toLowerCase():full};
    const run=argv=>spawnSync("unity",argv,{cwd:project,encoding:"utf8",shell:false,windowsHide:true,timeout:35000,maxBuffer:2*1024*1024});
    Object.assign(output,probe({project,mode,wait:args.includes("--wait"),normalize,run}));
  }catch(e){output.ok=false;output.code=/^[A-Z_]+$/.test(e.message) ? e.message : "PROJECT_OR_PROCESS_ERROR";}
  console.log(JSON.stringify(output,null,2));return output.ok?0:1;
}
if(process.argv[1]&&path.resolve(process.argv[1])===fileURLToPath(import.meta.url))process.exitCode=main(process.argv.slice(2));
