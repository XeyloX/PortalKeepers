#!/usr/bin/env node
// Reusable milestone acceptance runner for private Tutor Study development releases.
import fs from 'node:fs';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const args = process.argv.slice(2);
function has(flag) { return args.includes(flag); }
function option(name, fallback) {
  const i = args.indexOf(name);
  return i >= 0 && i + 1 < args.length ? args[i + 1] : fallback;
}
if (has('--help') || has('-h')) {
  console.log(`Usage: node TutorTools/verify-acceptance.mjs [options]
  --project <path>   Live Unity project for MCP interoperability checks
  --evidence <path>  Directory for standalone verifier evidence
  --work <path>      Disposable project parent for standalone verification
  --unity <path>     Unity Editor executable for standalone verification
  --run-editmode     Also run the full Unity EditMode suite in batch mode for this project
  --run-mcp-playmode Run the live dedicated-MCP Play Mode harness in a disposable fixture project
                     (requires --approve-mcp-playmode; never auto-approved)
  --approve-mcp-playmode Explicit acknowledgement for --run-mcp-playmode
  --mcp-playmode-archive <path> Release tarball (default: versioned archive under TutorTools/Releases)
  --mcp-playmode-evidence <path> Evidence directory for sanitized summary.json/transcript
  --run-uninstall-independence Run the live disposable uninstall-independence gate
                     (local Windows player; missing build support reports blocked, never passed)
  --uninstall-archive <path> Release tarball for uninstall-independence (default: current version archive)
  --uninstall-evidence <path> Evidence directory for uninstall-independence evidence
  --keep             Keep standalone/verifier projects
  --run-benchmarks   Run the bounded overhead benchmark against --project
  --benchmark-out <path>  Benchmark JSON output path
  --skip-audit --skip-requirements --skip-mcp --skip-analyzer --skip-standalone --skip-live --skip-editmode
  --skip-uninstall-independence  Skip the offline uninstall-independence regression suite
  --report <path>    Write a JSON summary report`);
  process.exit(0);
}
const project = option('--project', '');
const evidence = option('--evidence', '');
const work = option('--work', '');
const unity = option('--unity', '');
const reportPath = option('--report', '');
const results = [];
function run(name, command, commandArgs, timeout = 600000) {
  const started = Date.now();
  process.stdout.write('\n=== ' + name + ' ===\n');
  const r = spawnSync(command, commandArgs, {cwd: root, stdio: 'inherit', timeout});
  const ok = r.status === 0 && !r.error;
  const row = {name, ok, exit: r.status, elapsedSec: Math.round((Date.now() - started) / 100) / 10,
    command: [command, ...commandArgs].join(' ')};
  if (r.error) row.error = String(r.error.message || r.error);
  results.push(row);
  console.log((ok ? 'PASS ' : 'FAIL ') + name + ' (' + row.elapsedSec + 's)');
  return ok;
}
if (!has('--skip-audit')) run('release audit', process.execPath, ['TutorTools/release-audit.mjs']);
if (!has('--skip-requirements')) run('requirements audit', process.execPath, ['TutorTools/requirements-audit.mjs']);
if (!has('--skip-mcp')) {
  run('MCP offline protocol suite', process.execPath, ['TutorTools/test-mcp.mjs']);
  run('lesson pack MCP offline suite', process.execPath, ['TutorTools/test-lesson-packs.mjs']);
  run('dedicated MCP Play Mode offline harness suite', process.execPath, ['TutorTools/test-mcp-playmode.mjs']);
  run('fresh-context onboarding offline', process.execPath, ['TutorTools/test-fresh-onboarding.mjs']);
  run('client setup isolated config suite', process.execPath, ['TutorTools/test-client-setup.mjs']);
run('distribution package/maintenance suite', process.execPath, ['TutorTools/test-distribution.mjs']);
run('deterministic benchmark fixture corpus', process.execPath, ['TutorTools/test-fixtures.mjs']);
  run('compatibility path harness offline', process.execPath, ['TutorTools/test-compatibility.mjs']);
  run('project intelligence offline core suite', process.execPath, ['TutorTools/test-project-intelligence-offline.mjs']);
  run('MCP intelligence offline suite', process.execPath, ['TutorTools/test-mcp-intelligence.mjs']);
  run('adaptive teaching offline policy suite', process.execPath, ['TutorTools/test-adaptive-teaching-offline.mjs']);
  run('v1.40 gameplay scenario verification offline contract suite', process.execPath, ['TutorTools/test-gameplay-scenarios.mjs']);
  run('v1.41 teaching guidance offline', process.execPath, ['TutorTools/test-teaching-guidance-offline.mjs']);
  run('v1.41 lesson evidence integrity offline', process.execPath, ['TutorTools/test-evidence-integrity-offline.mjs']);
}
if (!has('--skip-uninstall-independence')) {
  run('uninstall independence offline regression suite', process.execPath, ['TutorTools/test-uninstall-independence.mjs']);
}
if (project && !has('--skip-mcp')) {
  run('MCP live bridge suite', process.execPath, ['TutorTools/test-mcp.mjs', '--project', project]);
  run('fresh-context onboarding live', process.execPath, ['TutorTools/test-fresh-onboarding.mjs', '--project', project]);
  run('compatibility live harness', process.execPath, ['TutorTools/test-compatibility.mjs', '--project', project]);
}
if (has('--run-benchmarks')) {
  if (!project) { results.push({name: 'bounded overhead benchmark', ok: false, skippedReason: 'no --project supplied'}); console.log('SKIP bounded overhead benchmark: no --project supplied'); }
  else {
    const out = option('--benchmark-out', evidence ? path.join(evidence, 'tutor-benchmark-results.json') : path.join(root, 'docs', 'tutor-benchmark-results.json'));
    run('bounded overhead benchmark', process.execPath, ['TutorTools/benchmark.mjs', '--project', project, '--out', out]);
  }
}
if (!has('--skip-analyzer')) run('Microsoft.Unity.Analyzers gate', process.execPath, ['TutorTools/check-analyzers.mjs']);
if (!has('--skip-standalone')) {
  const sa = ['TutorTools/verify-standalone.mjs'];
  if (evidence) sa.push('--evidence', evidence);
  if (work) sa.push('--work', work);
  if (unity) sa.push('--unity', unity);
  if (has('--keep')) sa.push('--keep');
  run('standalone package verification', process.execPath, sa, 900000);
}
if (has('--run-mcp-playmode') || has('--approve-mcp-playmode')) {
  if (!has('--run-mcp-playmode') || !has('--approve-mcp-playmode')) {
    results.push({name: 'dedicated MCP PlayMode acceptance', ok: false, skippedReason: has('--run-mcp-playmode') ? 'explicit --approve-mcp-playmode required' : '--run-mcp-playmode required'});
    console.log('FAIL dedicated MCP PlayMode acceptance: requires both --run-mcp-playmode and --approve-mcp-playmode; no project was created and no Editor was launched.');
  } else {
    const versionSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
    const pkgVersion = (versionSource.match(/version:\s*'([^']+)'/) || [])[1] || 'unknown';
    const archivePath = path.resolve(option('--mcp-playmode-archive', path.join(root, 'TutorTools', 'Releases', 'com.tutorstudy.editor-' + pkgVersion + '.tgz')));
    const stamp = new Date().toISOString().replace(/[-:.TZ]/g, '').slice(0, 14);
    const mcpEvidence = path.resolve(option('--mcp-playmode-evidence', evidence ? path.join(path.resolve(evidence), 'mcp-playmode') : path.join(root, 'Library', 'UnityTutor', 'Verification', 'verify-acceptance-mcp-playmode-' + stamp)));
    const mcpArgs = ['TutorTools/verify-mcp-playmode.mjs', '--approved', '--archive', archivePath, '--evidence', mcpEvidence];
    if (unity) mcpArgs.push('--unity', path.resolve(unity));
    if (work) mcpArgs.push('--work', path.resolve(work));
    if (has('--keep')) mcpArgs.push('--keep');
    const mcpOk = run('dedicated MCP PlayMode acceptance', process.execPath, mcpArgs, 1800000);
    let summaryOk = false; let summaryDetail = '';
    try {
      const summary = JSON.parse(fs.readFileSync(path.join(mcpEvidence, 'summary.json'), 'utf8'));
      summaryOk = mcpOk && summary.schema === 'tutor-mcp-playmode-acceptance-1' && summary.pass === true && summary.approved === true && summary.fixtureOnly === true && summary.disposableProject === true;
      summaryDetail = 'schema=' + (summary.schema || 'missing') + ' pass=' + (summary.pass === true) + ' cases=' + (summary.caseCount || (summary.cases || []).length);
    } catch (e) { summaryDetail = 'summary unreadable: ' + (e && e.message ? e.message : String(e)); }
    results.push({name: 'dedicated MCP PlayMode evidence summary', ok: summaryOk, detail: summaryDetail, evidence: mcpEvidence});
    console.log((summaryOk ? 'PASS ' : 'FAIL ') + 'dedicated MCP PlayMode evidence summary (' + summaryDetail + '; evidence=' + mcpEvidence + ')');
  }
}
if (has('--run-uninstall-independence')) {
  const uninstallVersionSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
  const uninstallVersion = (uninstallVersionSource.match(/version:\s*'([^']+)'/) || [])[1] || 'unknown';
  const uninstallStamp = new Date().toISOString().replace(/[-:.TZ]/g, '').slice(0, 14);
  const uninstallArchive = path.resolve(option('--uninstall-archive',
    path.join(root, 'TutorTools', 'Releases', 'com.tutorstudy.editor-' + uninstallVersion + '.tgz')));
  const uninstallEvidence = path.resolve(option('--uninstall-evidence',
    evidence ? path.join(path.resolve(evidence), 'uninstall-independence')
      : path.join(root, 'Library', 'UnityTutor', 'Verification', 'verify-acceptance-uninstall-independence-' + uninstallStamp)));
  const uninstallArgs = ['TutorTools/verify-uninstall-independence.mjs', '--archive', uninstallArchive, '--evidence', uninstallEvidence];
  if (unity) uninstallArgs.push('--unity', path.resolve(unity));
  if (work) uninstallArgs.push('--work', path.resolve(work));
  if (has('--keep')) uninstallArgs.push('--keep');
  const started = Date.now();
  process.stdout.write('\n=== uninstall independence gate ===\n');
  const r = spawnSync(process.execPath, uninstallArgs, {cwd: root, stdio: 'inherit', timeout: 1200000});
  const elapsedSec = Math.round((Date.now() - started) / 100) / 10;
  let summaryOk = false;
  let summaryStatus = 'missing';
  let summaryDetail = 'evidence unreadable';
  try {
    const evidenceDoc = JSON.parse(fs.readFileSync(path.join(uninstallEvidence, 'uninstall-independence-evidence.json'), 'utf8'));
    summaryStatus = evidenceDoc.status || 'unknown';
    summaryOk = r.status === 0 && evidenceDoc.schema === 'tutor-uninstall-independence-evidence-1' &&
      evidenceDoc.status === 'passed' && evidenceDoc.checkSummary && evidenceDoc.checkSummary.failed === 0 &&
      Array.isArray(evidenceDoc.checks) && evidenceDoc.checks.length > 0 && evidenceDoc.checks.every(c => c.passed === true);
    summaryDetail = 'status=' + summaryStatus + ' checks=' + (evidenceDoc.checkSummary ? evidenceDoc.checkSummary.passed + '/' + evidenceDoc.checkSummary.total : 'n/a');
  } catch (e) {
    summaryDetail = 'evidence unreadable: ' + (e && e.message ? e.message : String(e));
  }
  const blocked = r.status === 2 || summaryStatus === 'blocked';
  const ok = summaryOk && !blocked;
  results.push({name: 'uninstall independence gate', ok, blocked, exit: r.status, status: summaryStatus,
    detail: summaryDetail, elapsedSec, evidence: uninstallEvidence});
  console.log((ok ? 'PASS ' : blocked ? 'BLOCKED ' : 'FAIL ') + 'uninstall independence gate (' +
    summaryDetail + '; exit=' + r.status + '; evidence=' + uninstallEvidence + ')');
}
if (has('--run-editmode') && !has('--skip-editmode')) {
  const ed = option('--project', '');
  const unityPath = unity || process.env.UNITY_PATH || 'C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe';
  if (!ed) {
    results.push({name: 'EditMode suite', ok: false, skippedReason: 'no --project supplied'});
    console.log('SKIP EditMode suite: no --project supplied');
  } else {
    const outDir = evidence ? path.resolve(evidence) : path.resolve(root, 'Temp');
    fs.mkdirSync(outDir, {recursive: true});
    run('EditMode suite', unityPath, ['-batchmode', '-nographics', '-projectPath', path.resolve(ed),
      '-runTests', '-testPlatform', 'EditMode', '-testResults', path.join(outDir, 'acceptance-editmode.xml'),
      '-logFile', path.join(outDir, 'acceptance-editmode.log')], 900000);
  }
}
if (project && !has('--skip-live')) {
  run('live distribution layout suite', process.execPath, ['TutorTools/test-distribution.mjs', '--project', project]);
  run('acceptance matrix generation/check', process.execPath, ['TutorTools/acceptance-matrix.mjs']);
  const server = path.join(root, 'TutorTools', 'bridge.mjs');
  const liveScript = `const {spawnSync}=require('node:child_process'); const r=spawnSync(process.execPath,[${JSON.stringify(path.join(root,'TutorTools','bridge.mjs'))},'status','--project',process.argv[1]],{encoding:'utf8'}); process.stdout.write((r.stdout||'')+(r.stderr||'')); process.exit(r.status===0?0:1);`;
  run('live bridge health', process.execPath, ['-e', liveScript, project]);
}
const failed = results.filter(r => !r.ok);
const versionSource = fs.readFileSync(path.join(root, 'TutorTools', 'package.mjs'), 'utf8');
const version = (versionSource.match(/version:\s*'([^']+)'/) || [])[1] || 'unknown';
console.log('\nACCEPTANCE ' + (failed.length ? 'FAILED' : 'PASSED') + ' version=' + version +
  ' steps=' + results.length + ' failed=' + failed.length);
if (reportPath) {
  fs.mkdirSync(path.dirname(path.resolve(reportPath)), {recursive: true});
  fs.writeFileSync(reportPath, JSON.stringify({schema: 'tutor-acceptance-1', version, generatedUtc: new Date().toISOString(),
    project: project || null, passed: failed.length === 0, results}, null, 2) + '\n');
}
if (failed.length) process.exit(1);
