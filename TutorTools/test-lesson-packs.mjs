#!/usr/bin/env node
// Offline MCP/lesson-package integration checks. No Unity Editor, network or
// project writes are used; a fake bridge records exact request payloads.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const server = path.join(here, 'tutor-mcp.mjs');
let passed = 0, failed = 0;
async function check(name, fn) {
  try {
    const value = await fn();
    if (value === false) throw new Error('assertion returned false');
    passed++;
    console.log('PASS ' + name + (typeof value === 'string' ? ' :: ' + value : ''));
  } catch (error) {
    failed++;
    console.log('FAIL ' + name + ' :: ' + (error && error.stack ? error.stack.split('\n').slice(0, 3).join(' | ') : error));
  }
}
function assert(cond, message) { if (!cond) throw new Error(message || 'assertion failed'); }
function textOf(result) { return (result.content || []).map(c => c.text || '').join('\n'); }

class McpClient {
  constructor(args, serverFile = server, extraEnv = {}) {
    this.child = spawn(process.execPath, [serverFile, ...args], {cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true, env: {...process.env, ...extraEnv}});
    this.nextId = 1; this.pending = new Map(); this.buffer = ''; this.stderr = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk; let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) {
          const p = this.pending.get(msg.id); this.pending.delete(msg.id);
          msg.error ? p.reject(new Error(msg.error.message + ' (' + msg.error.code + ')')) : p.resolve(msg.result);
        }
      }
    });
    this.child.stderr.setEncoding('utf8');
    this.child.stderr.on('data', d => { this.stderr = (this.stderr + d).slice(-8000); });
  }
  request(method, params = {}) { const id = this.nextId++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  close() { try { this.child.stdin.end(); } catch { } try { this.child.kill(); } catch { } }
}

async function invalidChecks() {
  const c = new McpClient([]);
  try {
    await c.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'lesson-packs-offline', version: '1.0.0'}});
    c.notify('notifications/initialized');
    await check('lesson-packs resource and tool metadata are present and bounded', async () => {
      const tools = (await c.request('tools/list')).tools;
      const tool = tools.find(t => t.name === 'tutor_lesson_package');
      assert(tool && tool.readOnlyHint === false && tool.inputSchema.properties.packageJson.maxLength === 24000 && tool.inputSchema.required.includes('operation'));
      assert(tool.inputSchema.properties.operation.enum.join(',') === 'templates,preview,draft,apply');
      assert(tool.inputSchema.properties.template.maxLength === 48 && tool.inputSchema.properties.approved.type === 'boolean');
      assert(tool.inputSchema.properties.expectedStateFingerprint.type === 'string' && tool.inputSchema.properties.expectedStateFingerprint.pattern === '^[0-9a-f]{64}$');
      const doc = await c.request('resources/read', {uri: 'tutor://docs/lesson-packs'});
      const text = doc.contents[0].text;
      assert(text.includes('tutor_lesson_package') && text.includes('tutor-lesson-pack-1') && text.includes('approved=true') && text.includes('lessons') && text.includes('progress'));
      assert(text.includes('stateFingerprint') && text.includes('expectedStateFingerprint') && text.includes('preview-stale') && text.includes('replaceExisting'));
      assert(text.length <= 12000);
      return 'tools=' + tools.length + ' docChars=' + text.length;
    });
    await check('lesson package arguments and approval are validated before any bridge send', async () => {
      const cases = [
        [{}, /operation must be templates, preview, draft or apply/],
        [{operation: 'preview'}, /packageJson is required/],
        [{operation: 'preview', packageJson: 'x'.repeat(24001)}, /packageJson is required and must be 1-24000/],
        [{operation: 'preview', packageJson: 7}, /packageJson is required/],
        [{operation: 'preview', packageJson: '{}', replaceExisting: 'yes'}, /replaceExisting must be a boolean/],
        [{operation: 'draft'}, /template must be/],
        [{operation: 'draft', template: 'create-checkpoint', lessonId: 'BadId'}, /lessonId must be a portable/],
        [{operation: 'draft', template: 'create-checkpoint', prerequisiteLessonId: '../bad'}, /prerequisiteLessonId must be a portable/],
        [{operation: 'draft', template: 'create-checkpoint', author: 'password=leak'}, /author must be a bounded safe/],
        [{operation: 'apply', packageJson: '{}'}, /requires explicit learner approval/],
        [{operation: 'apply', approved: true}, /packageJson is required/],
        [{operation: 'apply', approved: true, packageJson: 'x'.repeat(24001)}, /packageJson is required and must be 1-24000/],
        [{operation: 'apply', approved: true, packageJson: '{}'}, /expectedStateFingerprint/],
        [{operation: 'apply', approved: true, packageJson: '{}', expectedStateFingerprint: ''}, /expectedStateFingerprint/],
        [{operation: 'apply', approved: true, packageJson: '{}', expectedStateFingerprint: 'A'.repeat(64)}, /expectedStateFingerprint/],
        [{operation: 'apply', approved: true, packageJson: '{}', expectedStateFingerprint: 'a'.repeat(63)}, /expectedStateFingerprint/],
        [{operation: 'apply', approved: true, packageJson: '{}', expectedStateFingerprint: 'g'.repeat(64)}, /expectedStateFingerprint/]
      ];
      for (const [args, pattern] of cases) {
        const r = await c.request('tools/call', {name: 'tutor_lesson_package', arguments: args});
        const t = textOf(r);
        assert(r.isError === true && pattern.test(t), 'unexpected validation output: ' + t.slice(0, 300));
        assert(!/NO_ACTIVE_EDITOR|Undefined|TypeError/i.test(t), 'must reject before bridge: ' + t.slice(0, 300));
      }
      const badTask = await c.request('tools/call', {name: 'tutor_task', arguments: {operation: 'begin', approved: true, capabilities: ['bogus']}});
      assert(badTask.isError === true && /lessons/.test(textOf(badTask)));
      const badReload = await c.request('tools/call', {name: 'tutor_lesson_action', arguments: {operation: 'reload'}});
      assert(badReload.isError === true && /explicit learner approval/i.test(textOf(badReload)));
      return cases.length + 2 + ' rejections';
    });
  } finally { c.close(); }
}

async function mappingChecks() {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-lesson-package-mcp-'));
  const log = path.join(tmp, 'payloads.log');
  try {
    fs.copyFileSync(server, path.join(tmp, 'tutor-mcp.mjs'));
    const hash = 'a'.repeat(64);
    const fingerprint = 'b'.repeat(64);
    const preview = {
      schema: 'tutor-lesson-pack-preview-1', packageSchema: 'tutor-lesson-pack-1', packageId: 'fake-pkg',
      title: 'password=leak', author: 'Author', exportedUtc: '', packageSha256: hash,
      stateFingerprint: fingerprint, replaceExisting: false, status: 'ready',
      formatVersion: 1, packVersion: 1, lessonCount: 1, stepCount: 1, objectiveCount: 1, valid: true,
      portable: true, readOnly: true, hintsRedacted: true, progressMutation: false, explicitApprovalRequired: true,
      requiresReplace: false, missingDependencies: [], issues: [], conflicts: [],
      lessons: [{id: 'fake-lesson', title: 'Fake lesson', requires: '', version: 1, stepCount: 1, objectiveCount: 1, action: 'create', sha256: hash, existingOwner: '', requiresReplace: false, objectiveIds: ['fake-lesson-obj-1']}],
      limitations: [], items: ['Package ready.']
    };
    const fake = `import fs from 'node:fs';
const argv = process.argv.slice(2); const i = argv.indexOf('--json'); const p = JSON.parse(argv[i + 1] || '{}');
if (process.env.TUTOR_TEST_BRIDGE_LOG) fs.appendFileSync(process.env.TUTOR_TEST_BRIDGE_LOG, JSON.stringify(p) + '\\n');
const hash = 'a'.repeat(64);
const preview = ${JSON.stringify(preview)};
let out;
if (p.action === 'lesson.package.templates') out = {id:p.id,status:'OK',detail:'4 templates',tutorVersion:'1.37.0',templates:[{id:'create-checkpoint',title:'Create a Checkpoint',description:'Generic.',mode:'generic',projectAware:false,readOnly:true,generatesOnly:true,parameters:['lessonId','author','prerequisiteLessonId']}],items:['template=create-checkpoint']};
else if (p.action === 'lesson.package.preview') out = {id:p.id,status:'OK',detail:'preview',tutorVersion:'1.37.1',packagePreview:Object.assign({}, preview, {replaceExisting: p.replaceExisting === true}),rawSentinel:'RAW_SENTINEL_SHOULD_NOT_APPEAR'};
else if (p.action === 'lesson.package.draft') out = {id:p.id,status:'OK',detail:'draft',tutorVersion:'1.37.0',packageDraft:{schema:'tutor-lesson-draft-1',template:'create-checkpoint',package:{schema:'tutor-lesson-pack-1',formatVersion:1,id:'draft-my-draft',packVersion:1,title:'Create a Checkpoint',author:'Teacher One',exportedUtc:'',lessons:[]},preview:preview,project:{schema:'tutor-project-facts-1',filesScanned:2,scenesFound:1,scriptsFound:1,prefabsFound:0,packagesFound:1,readOnly:true,bounded:true,truncated:false,scenes:['Assets/Scenes/Demo.unity'],scripts:['Assets/Scripts/Foo.cs'],prefabs:[],packages:['com.unity.inputsystem'],items:[],limitations:[]},generated:true,written:false,autoImported:false,progressMutation:false,explicitApprovalRequired:true,items:['Draft generated.'],limitations:['In memory only.']},rawSentinel:'RAW_SENTINEL_SHOULD_NOT_APPEAR'};
else if (p.action === 'lesson.package.apply') out = (p.expectedStateFingerprint === 'c'.repeat(64) || p.packageJson.includes('STALE_MARKER')) ? {id:p.id,status:'ERROR',detail:'preview-stale: The preview is stale. Re-run preview before applying.',tutorVersion:'1.37.1',retryable:false,rawSentinel:'RAW_SENTINEL_SHOULD_NOT_APPEAR'} : {id:p.id,status:'OK',detail:'Applied',tutorVersion:'1.37.1',packageApply:{schema:'tutor-lesson-pack-apply-1',packageId:'fake-pkg',packVersion:1,packageSha256:hash,applied:true,upToDate:false,approved:true,progressMutation:false,reloadRequired:true,writtenFiles:['TutorialPacks/Lessons/lesson-fake.json'],backups:['TutorialPacks/LessonPackBackups/fake/backup.json'],unchangedLessons:[],items:['Applied.'],limitations:[]},rawSentinel:'RAW_SENTINEL_SHOULD_NOT_APPEAR'};
else if (p.action === 'lesson.reload') out = {id:p.id,status:'OK',detail:'Reloaded 4 lessons',tutorVersion:'1.37.0',items:['fake-lesson 0/1']};
else if (p.action === 'task.begin') out = {id:p.id,status:'OK',detail:'Task scopes updated',tutorVersion:'1.37.0',taskScopes:[{clientId:'x',capability:'lessons',requestId:'r',expiresInSeconds:30}]};
else out = {id:p.id,status:'ERROR',detail:'unsupported fake action ' + p.action};
process.stdout.write(JSON.stringify(out));`;
    fs.writeFileSync(path.join(tmp, 'bridge.mjs'), fake);
    const c = new McpClient([], path.join(tmp, 'tutor-mcp.mjs'), {TUTOR_TEST_BRIDGE_LOG: log});
    try {
      await c.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'lesson-package-map', version: '1.0.0'}});
      c.notify('notifications/initialized');
      const call = async (name, args) => {
        const r = await c.request('tools/call', {name, arguments: args});
        const t = textOf(r);
        return {r, t, log: fs.readFileSync(log, 'utf8').trim().split('\n').filter(Boolean).map(x => JSON.parse(x))};
      };
      const sentinel = 'PRIVATE_FAKE_HINT_INPUT';
      const packageJson = JSON.stringify({schema: 'tutor-lesson-pack-1', marker: sentinel});
      await check('templates/preview/draft map to read-only bridge actions with bounded redacted output', async () => {
        const t = await call('tutor_lesson_package', {operation: 'templates'});
        assert(!t.r.isError); const tj = JSON.parse(t.t); assert(tj.readOnly === true && tj.templates[0].id === 'create-checkpoint');
        assert(t.log.at(-1).action === 'lesson.package.templates');
        const p = await call('tutor_lesson_package', {operation: 'preview', packageJson, replaceExisting: true});
        assert(!p.r.isError); const pj = JSON.parse(p.t);
        assert(pj.preview.status === 'ready' && pj.preview.readOnly === true && pj.preview.hintsRedacted === true && pj.preview.progressMutation === false);
        assert(pj.preview.stateFingerprint === fingerprint && pj.preview.replaceExisting === true, 'preview must expose stateFingerprint and effective replaceExisting');
        assert(pj.preview.title === '[redacted]', 'credential-like title should be redacted');
        assert(!p.t.includes(sentinel) && !p.t.includes('RAW_SENTINEL_SHOULD_NOT_APPEAR'), 'preview leaked raw input or response sentinel');
        const plog = p.log.at(-1); assert(plog.action === 'lesson.package.preview' && plog.packageJson === packageJson && plog.replaceExisting === true);
        const d = await call('tutor_lesson_package', {operation: 'draft', template: 'create-checkpoint', lessonId: 'my-draft', author: 'Teacher One', prerequisiteLessonId: ''});
        assert(!d.r.isError); const dj = JSON.parse(d.t);
        assert(dj.generated === true && dj.written === false && dj.autoImported === false && dj.progressMutation === false && dj.explicitApprovalRequired === true);
        assert(dj.preview.readOnly === true && dj.project.readOnly === true && dj.project.bounded === true);
        assert(typeof dj.packageJson === 'string' && dj.packageJson.includes('draft-my-draft'));
        assert(!d.t.includes('RAW_SENTINEL_SHOULD_NOT_APPEAR'));
        const dlog = d.log.at(-1); assert(dlog.action === 'lesson.package.draft' && dlog.templateId === 'create-checkpoint' && dlog.lesson === 'my-draft' && dlog.author === 'Teacher One' && dlog.packageJson === undefined);
        return 'preview/draft bounded without hints or raw input';
      });
      await check('approved apply and separate reload/task-lessons mapping never auto-reloads or leaks trust data', async () => {
        const before = fs.readFileSync(log, 'utf8');
        const unapproved = await call('tutor_lesson_package', {operation: 'apply', packageJson, replaceExisting: true});
        assert(unapproved.r.isError === true && /requires explicit learner approval/.test(unapproved.t));
        assert(fs.readFileSync(log, 'utf8') === before, 'unapproved apply must not contact bridge');
        for (const fp of [undefined, '', 'A'.repeat(64), 'a'.repeat(63), 'g'.repeat(64)]) {
          const badArgs = {operation: 'apply', approved: true, packageJson, replaceExisting: true};
          if (fp !== undefined) badArgs.expectedStateFingerprint = fp;
          const bad = await call('tutor_lesson_package', badArgs);
          assert(bad.r.isError === true && /expectedStateFingerprint/.test(bad.t) && /fresh explicit learner confirmation/.test(bad.t), 'invalid/missing fingerprint must be rejected before bridge');
          assert(fs.readFileSync(log, 'utf8') === before, 'invalid/missing fingerprint must not contact bridge or write');
        }
        const a = await call('tutor_lesson_package', {operation: 'apply', approved: true, packageJson, replaceExisting: true, expectedStateFingerprint: fingerprint});
        assert(!a.r.isError); const aj = JSON.parse(a.t);
        assert(aj.applied === true && aj.reloadRequired === true && aj.reloadPerformed === false && aj.progressMutation === false && aj.operation === 'apply');
        assert(aj.writtenFiles && aj.writtenFiles[0] === 'TutorialPacks/Lessons/lesson-fake.json');
        assert(a.t.includes('tutor_lesson_action') && a.t.includes('reload') && !a.t.includes(sentinel) && !a.t.includes('RAW_SENTINEL_SHOULD_NOT_APPEAR'));
        const alog = a.log.at(-1); assert(alog.action === 'lesson.package.apply' && alog.approved === true && alog.replaceExisting === true && alog.packageJson === packageJson && alog.expectedStateFingerprint === fingerprint);
        const stale = await call('tutor_lesson_package', {operation: 'apply', approved: true, packageJson: JSON.stringify({schema: 'tutor-lesson-pack-1', marker: 'STALE_MARKER'}), replaceExisting: true, expectedStateFingerprint: 'c'.repeat(64)});
        assert(stale.r.isError === true && /preview-stale/.test(stale.t) && /fresh explicit learner confirmation/.test(stale.t) && /never auto-retry/i.test(stale.t) && /same replaceExisting/.test(stale.t));
        assert(stale.log.length === a.log.length + 1, 'stale apply must not auto-retry');
        assert(stale.log.at(-1).expectedStateFingerprint === 'c'.repeat(64) && stale.log.at(-1).replaceExisting === true);
        assert(!stale.t.includes(sentinel) && !stale.t.includes('RAW_SENTINEL_SHOULD_NOT_APPEAR'));
        const badReload = await call('tutor_lesson_action', {operation: 'reload'});
        assert(badReload.r.isError === true);
        const beforeReload = fs.readFileSync(log, 'utf8');
        const reload = await call('tutor_lesson_action', {operation: 'reload', approved: true});
        assert(!reload.r.isError && /Reloaded 4 lessons/.test(reload.t));
        assert(fs.readFileSync(log, 'utf8') !== beforeReload);
        const rlog = reload.log.at(-1); assert(rlog.action === 'lesson.reload' && rlog.approved === true);
        const task = await call('tutor_task', {operation: 'begin', approved: true, capabilities: ['lessons'], ttlSeconds: 30});
        assert(!task.r.isError);
        const tlog = task.log.at(-1); assert(tlog.action === 'task.begin' && tlog.approved === true && tlog.capabilities.length === 1 && tlog.capabilities[0] === 'lessons');
        assert(!c.stderr.includes(sentinel));
        return 'apply/reload/task mapping verified';
      });
    } finally { c.close(); }
  } finally { try { fs.rmSync(tmp, {recursive: true, force: true}); } catch { } }
}

await invalidChecks();
await mappingChecks();
console.log((failed ? 'FAIL ' : 'PASS ') + 'lesson-pack MCP offline: passed=' + passed + ' failed=' + failed);
if (failed) process.exit(1);
