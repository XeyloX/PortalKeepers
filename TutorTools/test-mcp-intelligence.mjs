#!/usr/bin/env node
// Offline MCP intelligence tests: incremental context recovery after bridge
// baseline loss, precise attribute invalidation, and bounded source-index
// detail/recovery projections. Uses an isolated copied server and fake bridge;
// no Unity Editor, real project, trust file or network is touched.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const fixture = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-mcp-intelligence-'));
fs.copyFileSync(path.join(here, 'tutor-mcp.mjs'), path.join(fixture, 'tutor-mcp.mjs'));
const modeFile = path.join(fixture, 'mode.txt');
const calls = path.join(fixture, 'calls.jsonl');
fs.writeFileSync(modeFile, 'context-base');
fs.writeFileSync(calls, '');
const fakeBridge = `#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url));
const argv = process.argv.slice(2);
fs.appendFileSync(path.join(here, 'calls.jsonl'), JSON.stringify(argv) + '\\n');
const cmd = argv[0] || '';
if (cmd === 'status' || cmd === 'discover') { process.stdout.write(JSON.stringify(cmd === 'discover' ? [] : {health: 'ok'})); process.exit(0); }
let payload = {};
const ji = argv.indexOf('--json'); if (ji >= 0) { try { payload = JSON.parse(argv[ji + 1]); } catch {} }
let mode = 'context-base'; try { mode = fs.readFileSync(path.join(here, 'mode.txt'), 'utf8').trim(); } catch {}
const ts = '2026-12-27T00:00:00.0000000Z';
function attr(key, revision) { return {key, revision, changed: true, included: true}; }
function section(name, revision, facts, attributes) { return {name, revision, facts, attributes, changed: true, included: true}; }
function baseSections(changeProject, includeNewSourceFile, removeSelection) {
  return [
    section('environment', 'e'.repeat(64), ['editor.state=edit'], [attr('environment.editor.state', '1111111111111111')]),
    section('project', changeProject ? 'b'.repeat(64) : 'a'.repeat(64), ['name=Demo', 'source.revision=' + (changeProject ? '2' : '1')],
      [
        attr('project.name', '2222222222222222'),
        attr('project.source.revision', changeProject ? '3333333333333333' : '3333333333333332'),
        ...(includeNewSourceFile ? [attr('project.source.files', '4444444444444444')] : []),
        ...(removeSelection ? [] : [attr('project.selection.count', '5555555555555555')])
      ]),
    section('lesson', 'c'.repeat(64), ['current.id=first-object'], [attr('lesson.current.id', '6666666666666666')]),
    section('issues', 'd'.repeat(64), ['open=0'], [attr('issues.open', '7777777777777777')]),
    section('verification', 'f'.repeat(64), ['sequence.lastChecks=0'], [attr('verification.sequence.lastChecks', '8888888888888888')]),
    section('preferences', '9'.repeat(64), ['setting.compact=true'], [attr('preferences.setting.compact', '9999999999999999')])
  ];
}
function contextReport(changeProject, includeNewSourceFile, removeSelection, unchanged = false) {
  const sections = baseSections(changeProject, includeNewSourceFile, removeSelection);
  if (unchanged) for (const s of sections) { s.changed = false; s.included = false; for (const a of s.attributes) { a.changed = false; a.included = false; } }
  const revision = changeProject ? 'b'.repeat(24) : 'a'.repeat(24);
  return {schema: 'tutor-context-1', version: '1.37.1', generatedUtc: '2026-12-27T00:00:00.0000000Z', ttlSeconds: 30, fresh: true, readOnly: true, bounded: true,
    unchanged, cacheMiss: !unchanged, revision, sinceRevision: payload.sinceRevision || '',
    stale: false, requiresFreshVerification: false, resumeMode: 'safe-resume', resumeInstruction: 'Observe facts.',
    staleReasons: [], conflicts: [], changedSections: unchanged ? [] : sections.map(s => s.name),
    changedAttributes: unchanged ? [] : sections.flatMap(s => s.attributes.map(a => a.key)), sections,
    attemptContinuity: {schema: 'tutor-attempt-continuity-1', lesson: 'first-object', revision: 'abcdef0123456789'.repeat(4), hasHistory: false, resumeMode: 'fresh-start'},
    notObserved: ['Learner understanding is not inferred.'], limitations: ['Point-in-time snapshot.'],
    items: ['context.schema=tutor-context-1']};
}
function sourceIndex(big, small) {
  const items = big ? Array.from({length: 30}, (_, i) => 'source.item[' + i + ']=' + 'x'.repeat(750) + i) : ['source.item[0]=A'];
  const changes = big ? Array.from({length: 20}, (_, i) => ({kind: 'added', path: 'Assets/F' + i + '.cs', detail: 'added', revision: i + 1})) : [];
  return {schema: 'tutor-source-index-1', version: '1.37.1', mode: 'semantic-source-index', revision: 2, filesIndexed: 1, typeCount: 1, memberCount: 1,
    referenceCount: 1, resolvedReferenceCount: 0, unresolvedReferenceCount: 1, changeCount: changes.length, truncated: big,
    semanticBackend: 'roslyn-compiler', semanticStatus: 'compiler-validated', fallback: false, fallbackReason: '', compilerAvailable: true,
    compilerVersion: '4.3.0.0', compilerLocation: 'C:/Program Files/Unity/Hub/Editor/6000.3/Editor/Data/DotNetSdkRoslyn',
    provenance: big ? ['source-index: deterministic pass', 'roslyn-compiler: local backend', ...Array.from({length: 12}, (_, i) => 'provenance-' + i)] : ['source-index: deterministic pass'],
    compilerRunCount: 1, compilerUnitsCompiled: 1, compilerUnitsReused: 0, compilerUnitsFailed: 0, compilerSyntaxTreesParsed: 1, compilerSyntaxTreesReused: 0,
    compilerFilesCovered: 1, compilerFilesTotal: 1, compilerDiagnosticCount: 0, compilerErrorCount: 0, compilerWarningCount: 0, compilerMissingReferenceCount: 0,
    compilerValidatedReferenceCount: 0, compilerUpgradedReferenceCount: 1, compilerExternalReferenceCount: 0, compilerConflictCount: 0,
    compilerAmbiguousReferenceCount: 0, compilerUnresolvedReferenceCount: 0, compilerTypeVerifiedCount: 1, compilerTypeConflictCount: 0,
    compilerDiagnostics: big ? Array.from({length: 15}, (_, i) => 'unit: diagnostic ' + i) : [], limitations: Array.from({length: big ? 15 : 1}, (_, i) => 'limitation ' + i),
    items, changes, files: [{path: 'Assets/A.cs', types: []}], types: [{fullName: 'A'}], references: [], readOnly: true, bounded: true};
}
let body;
if (payload.action === 'context.snapshot') {
  let ctx;
  if (mode === 'context-same-full') ctx = contextReport(false, false, false, false);
  else if (mode === 'context-changed-full') ctx = contextReport(true, true, true, false);
  else if (mode === 'context-unchanged') ctx = contextReport(true, true, true, true);
  else ctx = contextReport(false, false, false, false);
  body = {id: payload.id || 'fake', status: 'OK', detail: 'context', tutorVersion: '1.37.1', context: ctx, items: ctx.items};
} else if (payload.action === 'code.index') {
  const c = mode === 'source-small' ? sourceIndex(false, true) : sourceIndex(true, false);
  body = {id: payload.id || 'fake', status: 'OK', detail: 'Bounded source index', tutorVersion: '1.37.1', sourceIndex: c, items: c.items};
} else if (payload.action === 'input.sequence') {
  if (mode === 'input-blocked') {
    body = {id: payload.id || 'fake', status: 'ERROR', detail: 'Runtime checks and input sequences require Play mode.', tutorVersion: '1.37.1',
      errorCode: 'PLAY_MODE_REQUIRED', checks: [], items: [],
      evidence: {schema: 'tutor-evidence-1', action: 'input.sequence', status: 'ERROR', bounded: true, summary: 'blocked', phases: [], checks: [],
        prerequisites: [{name: 'playmode', label: 'Play mode', required: true, satisfied: false, detail: 'Runtime checks and input sequences require Play mode.'}],
        blockedDependents: [{label: 'input diagnostics or sequence', prerequisite: 'playmode', reason: 'Runtime checks and input sequences require Play mode.'}],
        followUpChecks: [{label: 'Satisfy playmode', kind: 'prerequisite', target: 'input diagnostics or sequence', reason: 'Runtime checks and input sequences require Play mode.'}]}};
  } else {
    body = {id: payload.id || 'fake', status: 'FAIL', detail: '0/1 checks passed', tutorVersion: '1.37.1', checks: [
      {label: 'Player grounded', passed: false, kind: 'grounded', target: 'Player', detail: 'Player is 0.42 m above ground'}
    ], items: [], evidence: {schema: 'tutor-evidence-1', action: 'input.sequence', status: 'FAIL', bounded: true, summary: '0 checks passed', phases: [],
      checks: [{label: 'Player grounded', passed: false, kind: 'grounded', category: 'physics', expected: 'grounded', actual: 'airborne', unit: '', status: 'failed',
        explanation: 'Measured grounded state is false.', explanationBasis: 'measured', hypothesis: 'Likely a collider offset or missing ground contact.'}],
      prerequisites: [{name: 'playmode', label: 'Play mode', required: true, satisfied: true, detail: 'Play mode is active.'}],
      blockedDependents: [],
      followUpChecks: [{label: 'Follow up: Player grounded', kind: 'grounded', target: 'Player', reason: 'Hypothesis: Likely a collider offset or missing ground contact.'}]}};
  }
} else {
  body = {id: payload.id || 'fake', status: 'ERROR', detail: 'unsupported fake action ' + payload.action};
}
process.stdout.write(JSON.stringify(body));
`;
fs.writeFileSync(path.join(fixture, 'bridge.mjs'), fakeBridge);

let passed = 0, failed = 0;
async function check(name, fn) {
  try { const v = await fn(); if (v === false) throw new Error('false'); passed++; console.log('PASS ' + name + (typeof v === 'string' ? ' :: ' + v : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(cond, msg) { if (!cond) throw new Error(msg || 'assertion failed'); }
function textOf(r) { return (r.content || []).map(c => c.text || '').join('\n'); }
function resetCalls() { fs.writeFileSync(calls, ''); }
function sentPayloads() {
  return fs.readFileSync(calls, 'utf8').split(/\r?\n/).filter(Boolean).map(line => {
    const argv = JSON.parse(line); const i = argv.indexOf('--json');
    return i >= 0 ? JSON.parse(argv[i + 1]) : {action: argv[0]};
  });
}
class McpClient {
  constructor() {
    this.child = spawn(process.execPath, [path.join(fixture, 'tutor-mcp.mjs')], {cwd: fixture, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true});
    this.id = 1; this.pending = new Map(); this.buf = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', c => {
      this.buf += c; let i;
      while ((i = this.buf.indexOf('\n')) >= 0) {
        const line = this.buf.slice(0, i).trim(); this.buf = this.buf.slice(i + 1);
        if (!line) continue;
        let m; try { m = JSON.parse(line); } catch { continue; }
        if (m.id !== undefined && this.pending.has(m.id)) {
          const p = this.pending.get(m.id); this.pending.delete(m.id);
          m.error ? p.reject(new Error(m.error.message)) : p.resolve(m.result);
        }
      }
    });
  }
  req(method, params = {}) { const id = this.id++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  call(name, args) { return this.req('tools/call', {name, arguments: args}); }
  close() { try { this.child.stdin.end(); } catch {} try { this.child.kill(); } catch {} }
}

async function main() {
  const c = new McpClient();
  try {
    await c.req('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'intelligence-test', version: '1.0.0'}});
    c.notify('notifications/initialized');

    let firstRev = '';
    await check('context initial full snapshot is cached and exposes source facts', async () => {
      fs.writeFileSync(modeFile, 'context-base'); resetCalls();
      const r = await c.call('tutor_context', {});
      assert(!r.isError, textOf(r));
      const o = JSON.parse(textOf(r));
      assert(o.schema === 'tutor-context-1' && /^[0-9a-f]{24}$/.test(o.revision) && o.sections.length === 6 && !o.incremental, JSON.stringify(o).slice(0, 300));
      firstRev = o.revision;
      return 'revision=' + firstRev.slice(0, 8);
    });

    await check('bridge baseline loss still returns precise unchanged incremental context from MCP cache', async () => {
      fs.writeFileSync(modeFile, 'context-same-full');
      const r = await c.call('tutor_context', {sinceRevision: firstRev});
      assert(!r.isError, textOf(r));
      const o = JSON.parse(textOf(r));
      assert(o.incremental === true && o.sections.length === 0, 'expected incremental with no sections: ' + textOf(r).slice(0, 500));
      assert(o.changedSections.length === 0 && o.changedAttributes.length === 0, 'expected no changed sections/attributes: ' + JSON.stringify({s: o.changedSections, a: o.changedAttributes}));
      assert(o.unchangedSections.length === 6, 'expected all sections unchanged: ' + JSON.stringify(o.unchangedSections));
      assert(!o.cacheMiss, 'MCP cache recovery should not surface cacheMiss');
      return 'unchangedSections=' + o.unchangedSections.length;
    });

    await check('bridge baseline loss plus real change reports only the changed section and precise attributes', async () => {
      fs.writeFileSync(modeFile, 'context-changed-full');
      const r = await c.call('tutor_context', {sinceRevision: firstRev});
      assert(!r.isError, textOf(r));
      const o = JSON.parse(textOf(r));
      assert(o.incremental === true && o.changedSections.length === 1 && o.changedSections[0] === 'project', 'changedSections=' + JSON.stringify(o.changedSections));
      assert(o.sections.length === 1 && o.sections[0].name === 'project' && o.sections[0].included === true, 'only project should be included');
      const changed = new Set(o.changedAttributes);
      for (const key of ['project.source.revision', 'project.source.files', 'project.selection.count']) assert(changed.has(key), 'missing changed attribute ' + key + ' in ' + JSON.stringify(o.changedAttributes));
      for (const key of ['project.name', 'lesson.current.id', 'environment.editor.state']) assert(!changed.has(key), 'unrelated attribute reported changed: ' + key);
      assert(changed.size === 3, 'expected exactly 3 changed attributes, got ' + JSON.stringify(o.changedAttributes));
      assert(o.unchangedSections.length === 5 && !o.unchangedSections.includes('project'), JSON.stringify(o.unchangedSections));
      assert(o.revision === 'bbbbbbbbbbbbbbbbbbbbbbbb' && !o.cacheMiss);
      return 'changed=' + o.changedAttributes.join(',');
    });

    await check('explicit unchanged context response remains minimal and idempotent', async () => {
      fs.writeFileSync(modeFile, 'context-unchanged');
      const r = await c.call('tutor_context', {sinceRevision: 'b'.repeat(24)});
      assert(!r.isError, textOf(r));
      const o = JSON.parse(textOf(r));
      assert(o.unchanged === true && o.sections.length === 0 && o.changedSections.length === 0 && o.changedAttributes.length === 0, textOf(r).slice(0, 400));
      return 'unchanged';
    });

    await check('source index compact projection exposes id, omissions and durable recover hint without compiler path', async () => {
      fs.writeFileSync(modeFile, 'source-big'); resetCalls();
      const r = await c.call('tutor_source_index', {});
      assert(!r.isError, textOf(r));
      const text = textOf(r), o = JSON.parse(text);
      assert(/^[0-9a-f]{32}$/.test(o.id || '') && o.compacted === true, 'id/compacted missing: ' + text.slice(0, 200));
      assert(!text.includes('"compilerLocation"') && o.compilerLocationPresent === true, 'compilerLocation path leaked or presence missing');
      assert(!text.includes('C:/Program Files'), 'absolute compiler path leaked');
      assert(o.items.length === 24 && o.omitted.items === 6, JSON.stringify(o.omitted));
      assert(o.changes.length === 12 && o.omitted.changes === 8, JSON.stringify(o.omitted));
      assert(o.compilerDiagnostics.length === 12 && o.omitted.compilerDiagnostics === 3, JSON.stringify(o.omitted));
      assert(o.provenance.length === 12 && o.omitted.provenance === 2, JSON.stringify(o.omitted));
      assert(o.limitations.length === 12 && o.omitted.limitations === 3, JSON.stringify(o.omitted));
      assert(text.length <= 24000, 'compact source index exceeded MCP cap: ' + text.length);
      assert(typeof o.recoverHint === 'string' && o.recoverHint.includes(o.id) && o.recoverHint.includes('recover') && o.recoverHint.includes('Library/TutorStudy'), o.recoverHint || 'missing recoverHint');
      return 'items=' + o.items.length + ' changes=' + o.changes.length + ' omittedItems=' + o.omitted.items + ' chars=' + text.length;
    });

    await check('source index full detail returns complete bounded report without absolute compiler path', async () => {
      fs.writeFileSync(modeFile, 'source-small');
      const r = await c.call('tutor_source_index', {detail: 'full'});
      assert(!r.isError, textOf(r));
      const text = textOf(r), o = JSON.parse(text);
      assert(o.sourceIndex && o.sourceIndex.schema === 'tutor-source-index-1' && o.sourceIndex.items.length === 1, text.slice(0, 300));
      assert(o.sourceIndex.compilerLocationPresent === true && !Object.prototype.hasOwnProperty.call(o.sourceIndex, 'compilerLocation'), 'compilerLocation leaked in full detail');
      assert(!text.includes('C:/Program Files'), 'absolute compiler path leaked in full detail');
      assert(typeof o.id === 'string' && o.id.length === 32 && o.readOnly === true);
      return 'fullItems=' + o.sourceIndex.items.length + ' chars=' + text.length;
    });

    await check('oversized source index full detail falls back to compact projection with omissions and recover hint', async () => {
      fs.writeFileSync(modeFile, 'source-big');
      const r = await c.call('tutor_source_index', {detail: 'full'});
      assert(!r.isError, textOf(r));
      const text = textOf(r), o = JSON.parse(text);
      assert(o.compacted === true && o.recoveredFromFullDetail === true, text.slice(0, 300));
      assert(o.omitted && o.omitted.items > 0, JSON.stringify(o.omitted));
      assert(text.length <= 24000, 'oversized full fallback exceeded MCP cap: ' + text.length);
      assert(typeof o.recoverHint === 'string' && o.recoverHint.includes(o.id), 'recoverHint missing');
      assert(!text.includes('C:/Program Files') && !text.includes('"compilerLocation"'));
      return 'omittedItems=' + o.omitted.items + ' chars=' + text.length;
    });

    await check('invalid source index detail is rejected before bridge send', async () => {
      resetCalls();
      const r = await c.call('tutor_source_index', {detail: 'huge'});
      assert(r.isError === true && /detail must be compact or full/.test(textOf(r)), textOf(r));
      assert(sentPayloads().length === 0, 'invalid detail reached bridge');
      return 'rejected';
    });

    await check('compact input failures expose targeted explanation basis and evidence-based next checks', async () => {
      fs.writeFileSync(modeFile, 'input-fail');
      const r = await c.call('tutor_input', {operation: 'sequence', approved: true, phases: [{duration: 0.1, keys: ['W']}]});
      const o = JSON.parse(textOf(r));
      assert(o.status === 'FAIL' && o.failedChecks.length === 1, textOf(r).slice(0, 400));
      const f = o.failedChecks[0];
      assert(o.failureContext === 'check-failures' && f.label === 'Player grounded' && f.detail === 'Player is 0.42 m above ground', JSON.stringify(o.failedChecks));
      assert(f.category === 'physics' && f.expected === 'grounded' && f.actual === 'airborne' && f.explanationBasis === 'measured', JSON.stringify(f));
      assert(f.explanation === 'Measured grounded state is false.' && /collider offset/.test(f.hypothesis), JSON.stringify(f));
      assert(o.followUpChecks.length === 1 && o.followUpChecks[0].kind === 'grounded' && /Hypothesis/.test(o.followUpChecks[0].reason), JSON.stringify(o.followUpChecks));
      assert(o.prerequisites.length === 1 && o.prerequisites[0].name === 'playmode' && o.prerequisites[0].satisfied === true && o.blockedDependents.length === 0);
      assert(/must be re-tested/.test(o.note) && /rather than gameplay assertion failures/.test(o.note), o.note);
      return 'category=' + f.category + ' basis=' + f.explanationBasis + ' followUps=' + o.followUpChecks.length;
    });

    await check('blocked prerequisites are distinct from gameplay assertion failures', async () => {
      fs.writeFileSync(modeFile, 'input-blocked');
      const r = await c.call('tutor_input', {operation: 'sequence', approved: true, phases: [{duration: 0.1, keys: ['W']}]});
      const o = JSON.parse(textOf(r));
      assert(o.failureContext === 'blocked-prerequisites' && o.failedChecks.length === 0, JSON.stringify({ctx: o.failureContext, failed: o.failedChecks}));
      assert(o.prerequisites.some(p => p.name === 'playmode' && p.required === true && p.satisfied === false), JSON.stringify(o.prerequisites));
      assert(o.blockedDependents.length === 1 && o.blockedDependents[0].prerequisite === 'playmode', JSON.stringify(o.blockedDependents));
      assert(o.followUpChecks.length === 1 && o.followUpChecks[0].kind === 'prerequisite', JSON.stringify(o.followUpChecks));
      return 'blocked by playmode prerequisite, no gameplay failure fabricated';
    });
  } finally { c.close(); }
  console.log('MCP_INTELLIGENCE_TESTS passed=' + passed + ' failed=' + failed);
  if (failed) process.exitCode = 1;
  try { fs.rmSync(fixture, {recursive: true, force: true}); } catch {}
}
await main();
