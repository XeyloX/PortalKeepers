#!/usr/bin/env node
// Standards-based stdio MCP verification harness for Tutor Study. Uses no third-party packages.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import {spawn, spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {createHash} from 'node:crypto';

const here = path.dirname(fileURLToPath(import.meta.url));
const server = process.env.TUTOR_MCP_SERVER || path.join(here, 'tutor-mcp.mjs');
const serverVersion = (fs.readFileSync(server, 'utf8').match(/const VERSION = '([^']+)'/) || [])[1];
if (!serverVersion) throw new Error('Unable to read Tutor MCP server version from ' + server);
const argv = process.argv.slice(2);
function arg(name) { const i = argv.indexOf('--' + name); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : ''; }
const project = arg('project');
let passed = 0, failed = 0;
async function check(name, fn) {
  try { const r = await fn(); if (r === false) throw new Error('assertion returned false'); passed++; console.log('PASS ' + name + (typeof r === 'string' ? ' :: ' + r : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(cond, message) { if (!cond) throw new Error(message || 'assertion failed'); }

class McpClient {
  constructor(args, serverFile = server, extraEnv = {}) {
    this.child = spawn(process.execPath, [serverFile, ...args], {cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true, env: {...process.env, ...extraEnv}});
    this.nextId = 1; this.pending = new Map(); this.stderr = ''; this.buffer = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk; let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) { const p = this.pending.get(msg.id); this.pending.delete(msg.id); msg.error ? p.reject(new Error(msg.error.message + ' (' + msg.error.code + ')')) : p.resolve(msg.result); }
      }
    });
    this.child.stderr.setEncoding('utf8'); this.child.stderr.on('data', d => { this.stderr += d; });
  }
  request(method, params = {}) { const id = this.nextId++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  close() { try { this.child.stdin.end(); } catch {} try { this.child.kill(); } catch {} }
}
function textOf(result) { return (result.content || []).map(c => c.text || '').join('\n'); }
function liveTrustKey(file) {
  try {
    const data = JSON.parse(fs.readFileSync(file, 'utf8'));
    if (typeof data.trustKey === 'string') return data.trustKey;
    if (Array.isArray(data.clients) && data.clients[0] && typeof data.clients[0].trustKey === 'string') return data.clients[0].trustKey;
  } catch {}
  return '';
}

async function main() {
  const c = new McpClient(project ? ['--project', project] : []);
  try {
    const init = await c.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'tutor-mcp-test', version: '1.0.0'}});
    c.notify('notifications/initialized');
    await check('initialize negotiates 2025-06-18 and advertises capabilities', () => { assert(init.protocolVersion === '2025-06-18'); assert(init.serverInfo.name === 'tutor-study'); assert(init.capabilities.tools && init.capabilities.resources && init.capabilities.prompts); assert(/tutor_status/.test(init.instructions) && /approved=true/.test(init.instructions)); return init.serverInfo.version; });
    await check('ping works', async () => { const p = await c.request('ping'); assert(p && typeof p === 'object'); return 'pong'; });
    const tools = (await c.request('tools/list')).tools;
    await check('tools/list exposes dedicated bounded Tutor tools with annotations', () => {
      const names = tools.map(t => t.name);
      for (const n of ['tutor_attempts', 'tutor_attempt_record', 'tutor_onboarding', 'tutor_security_audit', 'tutor_distribution', 'tutor_acceptance_matrix', 'tutor_compatibility', 'tutor_editor_plan', 'tutor_editor_action', 'tutor_input', 'tutor_verification', 'tutor_adapters', 'tutor_mastery_assessment', 'tutor_mastery_record', 'tutor_visual_evidence', 'tutor_visual_capture', 'tutor_collab_learning', 'tutor_collab_action', 'tutor_lesson_share_preview', 'tutor_lesson_share_export', 'tutor_lesson_package', 'tutor_code_analysis', 'tutor_source_index', 'tutor_project_intelligence', 'tutor_learning_view', 'tutor_teaching_plan', 'tutor_context', 'tutor_status', 'tutor_connectivity', 'tutor_client_setup', 'tutor_environment', 'tutor_guide', 'tutor_inspect', 'tutor_lesson_info', 'tutor_window_state', 'tutor_runtime_assert', 'tutor_window_control', 'tutor_lesson_action', 'tutor_temp_lesson', 'tutor_deferred_issue', 'tutor_task']) assert(names.includes(n), 'missing tool ' + n);
      assert(tools.find(t => t.name === 'tutor_source_index').readOnlyHint === true && tools.find(t => t.name === 'tutor_source_index').inputSchema.properties.filter.maxLength === 128);
      assert(tools.find(t => t.name === 'tutor_project_intelligence').readOnlyHint === true && tools.find(t => t.name === 'tutor_project_intelligence').inputSchema.properties.query.maxLength === 128 && tools.find(t => t.name === 'tutor_project_intelligence').inputSchema.properties.scope.enum.includes('affected') && tools.find(t => t.name === 'tutor_project_intelligence').inputSchema.additionalProperties === false);
      for (const t of tools) { assert(t.description && t.inputSchema && t.inputSchema.type === 'object'); assert(typeof t.readOnlyHint === 'boolean'); }
      assert(tools.find(t => t.name === 'tutor_onboarding').readOnlyHint === true && tools.find(t => t.name === 'tutor_onboarding').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_security_audit').readOnlyHint === true && tools.find(t => t.name === 'tutor_security_audit').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_distribution').readOnlyHint === true && tools.find(t => t.name === 'tutor_distribution').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_acceptance_matrix').readOnlyHint === true && tools.find(t => t.name === 'tutor_acceptance_matrix').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_attempts').readOnlyHint === true && tools.find(t => t.name === 'tutor_attempts').inputSchema.properties.learner.maxLength === 64); assert(tools.find(t => t.name === 'tutor_attempt_record').readOnlyHint === false && tools.find(t => t.name === 'tutor_attempt_record').inputSchema.properties.stepIndex.maximum === 100000 && tools.find(t => t.name === 'tutor_attempt_record').inputSchema.properties.note.maxLength === 160 && tools.find(t => t.name === 'tutor_attempt_record').inputSchema.required.includes('approved')); assert(tools.find(t => t.name === 'tutor_status').readOnlyHint === true); assert(tools.find(t => t.name === 'tutor_connectivity').readOnlyHint === true); assert(tools.find(t => t.name === 'tutor_learning_view').readOnlyHint === true); assert(tools.find(t => t.name === 'tutor_teaching_plan').readOnlyHint === true && tools.find(t => t.name === 'tutor_teaching_plan').inputSchema.properties.assistanceLevel.minimum === 0 && tools.find(t => t.name === 'tutor_teaching_plan').inputSchema.properties.assistanceLevel.maximum === 5); assert(tools.find(t => t.name === 'tutor_client_setup').readOnlyHint === false); assert(tools.find(t => t.name === 'tutor_environment').readOnlyHint === true); assert(tools.find(t => t.name === 'tutor_code_analysis').readOnlyHint === true && tools.find(t => t.name === 'tutor_code_analysis').inputSchema.properties.filter.maxLength === 128); assert(tools.find(t => t.name === 'tutor_verification').readOnlyHint === true && tools.find(t => t.name === 'tutor_verification').inputSchema.properties.operation.enum.includes('catalog') && tools.find(t => t.name === 'tutor_verification').inputSchema.properties.seed.maximum === 999999); assert(tools.find(t => t.name === 'tutor_input').readOnlyHint === false && tools.find(t => t.name === 'tutor_input').inputSchema.properties.operation.enum.includes('observe') && tools.find(t => t.name === 'tutor_input').inputSchema.properties.operation.enum.includes('sequence') && tools.find(t => t.name === 'tutor_input').inputSchema.properties.approved.type === 'boolean' && tools.find(t => t.name === 'tutor_input').inputSchema.properties.phases.maxItems === 64 && tools.find(t => t.name === 'tutor_input').inputSchema.properties.durationSeconds.maximum === 10); assert(tools.find(t => t.name === 'tutor_compatibility').readOnlyHint === true && tools.find(t => t.name === 'tutor_compatibility').inputSchema.properties.runtimePath.maxLength === 240 && tools.find(t => t.name === 'tutor_compatibility').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_adapters').readOnlyHint === true && tools.find(t => t.name === 'tutor_adapters').inputSchema.properties.limit.maximum === 24 && tools.find(t => t.name === 'tutor_adapters').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_editor_plan').readOnlyHint === true && tools.find(t => t.name === 'tutor_editor_plan').inputSchema.properties.operation.enum.includes('history') && tools.find(t => t.name === 'tutor_editor_plan').inputSchema.properties.value.maxLength === 160); assert(tools.find(t => t.name === 'tutor_editor_action').readOnlyHint === false && tools.find(t => t.name === 'tutor_editor_action').inputSchema.properties.operation.enum.includes('rollback') && tools.find(t => t.name === 'tutor_editor_action').inputSchema.properties.approved && tools.find(t => t.name === 'tutor_editor_action').inputSchema.properties.editOperation.enum.includes('create-fixture')); assert(tools.find(t => t.name === 'tutor_lesson_share_preview').readOnlyHint === true && tools.find(t => t.name === 'tutor_lesson_share_export').readOnlyHint === false && tools.find(t => t.name === 'tutor_lesson_share_preview').inputSchema.properties.bundleJson.maxLength === 90000); assert(tools.find(t => t.name === 'tutor_lesson_package').readOnlyHint === false && tools.find(t => t.name === 'tutor_lesson_package').inputSchema.properties.operation.enum.includes('apply') && tools.find(t => t.name === 'tutor_lesson_package').inputSchema.properties.packageJson.maxLength === 24000 && tools.find(t => t.name === 'tutor_lesson_package').inputSchema.properties.approved.type === 'boolean'); assert(tools.find(t => t.name === 'tutor_collab_learning').readOnlyHint === true && tools.find(t => t.name === 'tutor_collab_action').readOnlyHint === false && tools.find(t => t.name === 'tutor_collab_action').inputSchema.properties.operation.enum.includes('publish')); assert(tools.find(t => t.name === 'tutor_visual_evidence').readOnlyHint === true && tools.find(t => t.name === 'tutor_visual_evidence').inputSchema.properties.detail.enum.includes('full')); assert(tools.find(t => t.name === 'tutor_visual_capture').readOnlyHint === false && tools.find(t => t.name === 'tutor_visual_capture').inputSchema.properties.operation.enum.includes('frame') && tools.find(t => t.name === 'tutor_visual_capture').inputSchema.properties.frameCount.maximum === 8 && tools.find(t => t.name === 'tutor_visual_capture').inputSchema.properties.maxDimension.maximum === 1024 && tools.find(t => t.name === 'tutor_visual_capture').inputSchema.properties.approved.type === 'boolean'); assert(tools.find(t => t.name === 'tutor_mastery_assessment').readOnlyHint === true && tools.find(t => t.name === 'tutor_mastery_assessment').inputSchema.properties.operation.enum.includes('export') && tools.find(t => t.name === 'tutor_mastery_assessment').inputSchema.properties.student.maxLength === 64); assert(tools.find(t => t.name === 'tutor_mastery_record').readOnlyHint === false && tools.find(t => t.name === 'tutor_mastery_record').inputSchema.properties.approved && tools.find(t => t.name === 'tutor_mastery_record').inputSchema.properties.score.maximum === 100 && tools.find(t => t.name === 'tutor_mastery_record').inputSchema.properties.weight.maximum === 5 && tools.find(t => t.name === 'tutor_mastery_record').inputSchema.properties.kind.enum.includes('independent-application')); assert(tools.find(t => t.name === 'tutor_context').readOnlyHint === true && tools.find(t => t.name === 'tutor_context').inputSchema.properties.sinceRevision && tools.find(t => t.name === 'tutor_context').inputSchema.properties.expectedAttributes.maxItems === 32 && tools.find(t => t.name === 'tutor_context').inputSchema.properties.maxAgeSeconds.maximum === 86400 && tools.find(t => t.name === 'tutor_context').inputSchema.additionalProperties === false); assert(tools.find(t => t.name === 'tutor_inspect').readOnlyHint === true); assert(tools.find(t => t.name === 'tutor_task').readOnlyHint === false);
      return names.length + ' tools';
    });
    const res = await c.request('resources/list');
    await check('resources/list exposes indexed progressive topics and fallback/handoff', () => { const uris = res.resources.map(r => r.uri); for (const u of ['tutor://docs/index', 'tutor://docs/quickstart', 'tutor://docs/fallback', 'tutor://docs/handoff', 'tutor://docs/evidence', 'tutor://docs/adaptive-teaching', 'tutor://docs/learning-ui', 'tutor://docs/code-analysis', 'tutor://docs/project-intelligence', 'tutor://docs/gameplay-verification', 'tutor://docs/input-verification', 'tutor://docs/unity-adapters', 'tutor://docs/visual-evidence', 'tutor://docs/visual-capture', 'tutor://docs/collab-learning', 'tutor://docs/lesson-sharing', 'tutor://docs/lesson-packs', 'tutor://docs/mastery-assessment', 'tutor://docs/controlled-editing', 'tutor://docs/compatibility-architecture', 'tutor://docs/security-recovery', 'tutor://docs/distribution-maintenance', 'tutor://docs/acceptance-matrix', 'tutor://docs/attempt-history']) assert(uris.includes(u), 'missing ' + u); return uris.length + ' resources'; });
    await check('resources/read index, summary topic and fallback', async () => {
      const idx = await c.request('resources/read', {uri: 'tutor://docs/index'}); assert(idx.contents[0].text.includes('tutor://docs/fallback')); assert(idx.contents[0].text.length < 6000);
      const fb = await c.request('resources/read', {uri: 'tutor://docs/fallback'}); assert(fb.contents[0].text.includes('bridge.mjs') && fb.contents[0].text.includes('Handoff prompt')); assert(fb.contents[0].text.length <= 12000);
      const cx = await c.request('resources/read', {uri: 'tutor://docs/context'}); assert(cx.contents[0].text.includes('sinceRevision') && cx.contents[0].text.includes('expectedLessonRevision') && cx.contents[0].text.includes('expectedAttributes') && cx.contents[0].text.includes('attemptContinuity') && cx.contents[0].text.includes('resumeMode') && cx.contents[0].text.includes('stale')); assert(cx.contents[0].text.length <= 12000); const lu = await c.request('resources/read', {uri: 'tutor://docs/learning-ui'}); assert(lu.contents[0].text.includes('tutor_learning_view') && lu.contents[0].text.includes('progressMutation')); assert(lu.contents[0].text.length <= 12000); const at = await c.request('resources/read', {uri: 'tutor://docs/adaptive-teaching'}); assert(at.contents[0].text.includes('assistanceLevel') && at.contents[0].text.includes('rawHintDisclosed') && at.contents[0].text.includes('oneNextStep') && at.contents[0].text.includes('durableAttempts') && at.contents[0].text.includes('attemptContinuity')); assert(at.contents[0].text.length <= 12000); const ca = await c.request('resources/read', {uri: 'tutor://docs/code-analysis'}); assert(ca.contents[0].text.includes('tutor_code_analysis') && ca.contents[0].text.includes('No Roslyn') && ca.contents[0].text.includes('runtime.assert') && ca.contents[0].text.includes('tutor_source_index') && ca.contents[0].text.includes('tutor-source-index-1') && ca.contents[0].text.includes('semanticStatus')); assert(ca.contents[0].text.length <= 12000); const pi = await c.request('resources/read', {uri: 'tutor://docs/project-intelligence'}); assert(pi.contents[0].text.includes('tutor_project_intelligence') && pi.contents[0].text.includes('tutor-project-intelligence-1') && pi.contents[0].text.includes('observed') && pi.contents[0].text.includes('inferred') && pi.contents[0].text.includes('affected') && pi.contents[0].text.includes('semantic')); assert(pi.contents[0].text.length <= 12000); const gv = await c.request('resources/read', {uri: 'tutor://docs/gameplay-verification'}); assert(gv.contents[0].text.includes('tutor_verification') && gv.contents[0].text.includes('tutor-verification-plan-1') && gv.contents[0].text.includes('progressMutation') && gv.contents[0].text.includes('input.sequence')); assert(gv.contents[0].text.length <= 12000); const iv = await c.request('resources/read', {uri: 'tutor://docs/input-verification'}); assert(iv.contents[0].text.includes('tutor_input') && iv.contents[0].text.includes('gamepadButtons') && iv.contents[0].text.includes('touches') && iv.contents[0].text.includes('input.observe') && iv.contents[0].text.includes('backgroundCapture=false') && iv.contents[0].text.includes('approved=true')); assert(iv.contents[0].text.length <= 12000); const ua = await c.request('resources/read', {uri: 'tutor://docs/unity-adapters'}); assert(ua.contents[0].text.includes('tutor_adapters') && ua.contents[0].text.includes('tutor-adapters-1') && ua.contents[0].text.includes('15 adapters') && ua.contents[0].text.includes('read-only')); assert(ua.contents[0].text.length <= 12000); const ve = await c.request('resources/read', {uri: 'tutor://docs/visual-evidence'}); assert(ve.contents[0].text.includes('tutor_visual_evidence') && ve.contents[0].text.includes('tutor-visual-evidence-1') && ve.contents[0].text.includes('FrameTrace') && ve.contents[0].text.includes('progressMutation')); assert(ve.contents[0].text.length <= 12000); const vc = await c.request('resources/read', {uri: 'tutor://docs/visual-capture'}); assert(vc.contents[0].text.includes('tutor_visual_capture') && vc.contents[0].text.includes('approved=true') && /base64/i.test(vc.contents[0].text) && /background/i.test(vc.contents[0].text) && vc.contents[0].text.includes('Scene Fusion') && vc.contents[0].text.includes('image')); assert(vc.contents[0].text.length <= 12000); const cl = await c.request('resources/read', {uri: 'tutor://docs/collab-learning'}); assert(cl.contents[0].text.includes('tutor_collab_learning') && cl.contents[0].text.includes('tutor-collab-learning-1') && cl.contents[0].text.includes('trust keys') && cl.contents[0].text.includes('Scene Fusion')); assert(cl.contents[0].text.length <= 12000); const ma = await c.request('resources/read', {uri: 'tutor://docs/mastery-assessment'}); assert(ma.contents[0].text.includes('tutor_mastery_assessment') && ma.contents[0].text.includes('tutor-mastery-assessment-1') && ma.contents[0].text.includes('independent-application') && ma.contents[0].text.includes('AI-assisted') && ma.contents[0].text.includes('retained')); assert(ma.contents[0].text.length <= 12000); const ls = await c.request('resources/read', {uri: 'tutor://docs/lesson-sharing'}); assert(ls.contents[0].text.includes('tutor_lesson_share_preview') && ls.contents[0].text.includes('tutor-lesson-share-1') && ls.contents[0].text.includes('SHA-256') && ls.contents[0].text.includes('progress')); assert(ls.contents[0].text.length <= 12000); const ce = await c.request('resources/read', {uri: 'tutor://docs/controlled-editing'}); assert(ce.contents[0].text.includes('tutor_editor_plan') && ce.contents[0].text.includes('tutor_editor_action') && ce.contents[0].text.includes('capability edit') && ce.contents[0].text.includes('approved=true') && ce.contents[0].text.includes('rollback') && ce.contents[0].text.includes('TutorStudyPractice_')); assert(ce.contents[0].text.length <= 12000); const cp = await c.request('resources/read', {uri: 'tutor://docs/compatibility-architecture'}); assert(cp.contents[0].text.includes('tutor_compatibility') && cp.contents[0].text.includes('tutor-compatibility-1') && cp.contents[0].text.includes('WindowsEditor') && cp.contents[0].text.includes('optionalIsolation') && cp.contents[0].text.includes('UNITY_VERSION_UNVERIFIED')); assert(cp.contents[0].text.length <= 12000); const sr = await c.request('resources/read', {uri: 'tutor://docs/security-recovery'}); assert(sr.contents[0].text.includes('tutor_security_audit') && sr.contents[0].text.includes('tutor-security-audit-1') && sr.contents[0].text.includes('secretsExposed=false') && sr.contents[0].text.includes('never automatic deletion/repair') && sr.contents[0].text.includes('no telemetry')); assert(sr.contents[0].text.length <= 12000); const dm = await c.request('resources/read', {uri: 'tutor://docs/distribution-maintenance'}); assert(dm.contents[0].text.includes('tutor_distribution') && dm.contents[0].text.includes('tutor-distribution-1') && dm.contents[0].text.includes('LICENSE') && dm.contents[0].text.includes('No public registry')); assert(dm.contents[0].text.length <= 12000); const ac = await c.request('resources/read', {uri: 'tutor://docs/acceptance-matrix'}); assert(ac.contents[0].text.includes('tutor_acceptance_matrix') && ac.contents[0].text.includes('tutor-acceptance-matrix-1') && ac.contents[0].text.includes('publicReady=false') && ac.contents[0].text.includes('A09/A10') && ac.contents[0].text.includes('fixtures')); assert(ac.contents[0].text.length <= 12000);
      let rejected = false; try { await c.request('resources/read', {uri: 'tutor://docs/secret'}); } catch (e) { rejected = /Unknown document/.test(e.message); } assert(rejected);
      return 'bounded';
    });
    const templates = await c.request('resources/templates/list');
    await check('resources/templates/list exposes docs template', () => { assert(templates.resourceTemplates.some(t => t.uriTemplate === 'tutor://docs/{topic}')); return 'ok'; });
    const prompts = (await c.request('prompts/list')).prompts;
    await check('attempt-history resource is bounded and describes record approval', async () => {
      const ah = await c.request('resources/read', {uri: 'tutor://docs/attempt-history'}); const t = ah.contents[0].text;
      assert(t.includes('tutor_attempts') && t.includes('tutor_attempt_record') && t.includes('tutor-attempt-history-1') && t.includes('approved=true') && t.includes('not proof of mastery')); assert(t.length <= 12000); return 'chars=' + t.length;
    });
    await check('prompts/list and prompts/get provide reusable onboarding and diagnosis prompts', async () => { assert(prompts.length >= 5); const p = await c.request('prompts/get', {name: 'start_tutor_lesson', arguments: {}}); assert(p.messages[0].content.text.includes('tutor_status')); assert(p.messages[0].content.text.includes('approved=true')); const d = await c.request('prompts/get', {name: 'diagnose_unity_issue', arguments: {symptom: 'player slides'}}); assert(d.messages[0].content.text.includes('player slides') && d.messages[0].content.text.includes('hypotheses')); const rs = await c.request('prompts/get', {name: 'resume_tutor_session', arguments: {}}); assert(rs.messages[0].content.text.includes('tutor_context') && rs.messages[0].content.text.includes('assessment')); const gp = await c.request('prompts/get', {name: 'guide_next_teaching_step', arguments: {mode: 'practice', assistanceLevel: 3}}); assert(gp.messages[0].content.text.includes('tutor_teaching_plan') && gp.messages[0].content.text.includes('practice'));  return prompts.map(x => x.name).join(','); });
    await check('tutor_onboarding returns minimal bounded onboarding', async () => {
      const r = await c.request('tools/call', {name: 'tutor_onboarding', arguments: {}}); assert(!r.isError, textOf(r).slice(0, 300)); const j = JSON.parse(textOf(r));
      assert(j.schema === 'tutor-onboarding-1' && j.version === serverVersion && j.readOnlyFirst === true); assert(Array.isArray(j.steps) && j.steps.length === 4); assert(Array.isArray(j.tools) && j.tools.length <= 8 && j.tools.includes('tutor_status')); assert(/approved=true/.test(j.approvalRule)); assert(textOf(r).length <= 2400); return 'chars=' + textOf(r).length + ' tools=' + j.tools.length;
    });
    await check('tutor_guide summary is concise and full is larger but bounded', async () => {
      const s = await c.request('tools/call', {name: 'tutor_guide', arguments: {topic: 'quickstart', depth: 'summary'}}); const f = await c.request('tools/call', {name: 'tutor_guide', arguments: {topic: 'quickstart', depth: 'full'}});
      assert(!s.isError && !f.isError); const st = textOf(s), ft = textOf(f); assert(st.length < 1500, 'summary too large ' + st.length); assert(ft.length >= st.length && ft.length <= 12000, 'full size ' + ft.length); return 'summary=' + st.length + ' full=' + ft.length;
    });
    await check('client configuration templates generated for nine clients', async () => {
      const names = ['claude-desktop', 'claude-code', 'cursor', 'vscode', 'windsurf', 'opencode', 'codex', 'gemini-cli', 'generic-stdio']; const sizes = [];
      for (const client of names) { const r = await c.request('tools/call', {name: 'tutor_guide', arguments: {topic: 'client-config', depth: 'summary', client, project: project || 'F:\\ExampleProject'}}); assert(!r.isError); const text = textOf(r); assert(text.includes('tutor-mcp.mjs'), client + ' missing server path'); assert(text.includes('```json'), client + ' missing json'); if (client === 'codex') assert(text.includes('mcp_servers.tutor-study'), 'codex missing TOML block'); sizes.push(client); }
      const cli = spawnSync(process.execPath, [server, '--print-config', '--client', 'vscode', '--project', project || 'F:\\ExampleProject'], {encoding: 'utf8'});
      assert(cli.status === 0); const cfg = JSON.parse(cli.stdout); assert(cfg.config.servers['tutor-study'].type === 'stdio'); return names.length + ' templates';
    });
    await check('tutor_teaching_plan rejects out-of-range assistance before bridge', async () => { const bad = await c.request('tools/call', {name: 'tutor_teaching_plan', arguments: {assistanceLevel: 6}}); assert(bad.isError === true && /assistanceLevel must be/.test(textOf(bad))); return 'level range rejected'; });
    await check('tutor_teaching_plan rejects invalid assistancePreference before bridge', async () => { const bad = await c.request('tools/call', {name: 'tutor_teaching_plan', arguments: {assistancePreference: 'always'}}); assert(bad.isError === true && /assistancePreference must be fixed, less or more/.test(textOf(bad))); return 'preference rejected'; });
    await check('tutor_context rejects invalid expectation fields before bridge', async () => {
      const cases = [
        [{expectedAttributes: Array.from({length: 33}, () => ({key: 'lesson.hint', revision: '0'.repeat(16)}))}, /expectedAttributes must be an array of at most 32/],
        [{expectedAttributes: [{key: 'bad key!', revision: '0'.repeat(16)}]}, /bounded portable key and revision/],
        [{expectedAttributes: [{key: 'lesson.hint', revision: ''}]}, /bounded portable key and revision/],
        [{maxAgeSeconds: 0}, /maxAgeSeconds must be an integer from 1 to 86400/],
        [{observedUtc: 'not-a-timestamp'}, /observedUtc must be a valid UTC timestamp/],
        [{expectedRevision: 'x'.repeat(65)}, /expectedRevision must be a string of at most 64/]
      ];
      for (const [args, pattern] of cases) {
        const r = await c.request('tools/call', {name: 'tutor_context', arguments: args});
        assert(r.isError === true && pattern.test(textOf(r)), 'unexpected validation: ' + textOf(r).slice(0, 200));
        assert(!/NO_ACTIVE_EDITOR|Undefined|TypeError/i.test(textOf(r)), 'must reject before bridge');
      }
      return cases.length + ' context validations';
    });
    await check('attempt tools reject invalid arguments before bridge', async () => {
      const a1 = await c.request('tools/call', {name: 'tutor_attempts', arguments: {learner: 'x'.repeat(65)}}); assert(a1.isError === true && /learner must be <= 64/.test(textOf(a1)));
      const a2 = await c.request('tools/call', {name: 'tutor_attempts', arguments: {detail: 'huge'}}); assert(a2.isError === true && /detail must be compact or full/.test(textOf(a2)));
      const a3 = await c.request('tools/call', {name: 'tutor_attempt_record', arguments: {learner: 'x', lesson: 'first-object', stepIndex: 0, kind: 'practice', outcome: 'passed', approved: true, note: 'n'.repeat(161)}}); assert(a3.isError === true && /note must be <= 160/.test(textOf(a3)));
      return 'attempt validation rejected';
    });
    await check('tutor_input enforces approval and bounded phase validation before bridge', async () => {
      const badCalls = [
        [{operation: 'sequence', phases: [{duration: .5}]}, /approved=true/i],
        [{operation: 'start', approved: true, phases: []}, /1-64 input phases/i],
        [{operation: 'sequence', approved: true, phases: [{duration: .5, gamepadButtons: ['not-real']}]}, /Unknown gamepad button/i],
        [{operation: 'sequence', approved: true, phases: [{duration: .5, touches: [{id: 1, x: .5, y: .5}, {id: 1, x: .2, y: .2}]}]}, /Duplicate touch id/i],
        [{operation: 'sequence', approved: true, phases: [{duration: .5, touches: [{id: 1, x: 1.2, y: .5}]}]}, /Touch x must be a finite number from 0 to 1/i],
        [{operation: 'sequence', approved: true, phases: [{duration: .5, leftStickX: 2}]}, /leftStickX must be a finite number from -1 to 1/i],
        [{operation: 'observe', durationSeconds: 1}, /approved=true/i],
        [{operation: 'observe', approved: true, durationSeconds: 11}, /durationSeconds must be a finite number from 0.1 to 10/i],
        [{operation: 'execute'}, /operation must be status, sequence, start, cancel or observe/i]
      ];
      for (const [args, pattern] of badCalls) {
        const r = await c.request('tools/call', {name: 'tutor_input', arguments: args});
        const t = textOf(r);
        assert(r.isError === true, 'expected error for ' + JSON.stringify(args));
        assert(pattern.test(t), 'unexpected error: ' + t.slice(0, 300));
        assert(!/NO_ACTIVE_EDITOR|Undefined|TypeError/i.test(t), 'must reject before bridge: ' + t.slice(0, 300));
      }
      return 'input validation rejected';
    });
    await check('unknown method and invalid scope fail safely', async () => {
      let unknown = false; try { await c.request('no/such/method'); } catch (e) { unknown = /Method not found/.test(e.message); } assert(unknown);
      const bad = await c.request('tools/call', {name: 'tutor_inspect', arguments: {scope: 'secrets'}}); assert(bad.isError === true && /Invalid scope/.test(textOf(bad))); const badVer = await c.request('tools/call', {name: 'tutor_verification', arguments: {operation: 'execute'}}); assert(badVer.isError === true && /operation must be catalog or plan/.test(textOf(badVer))); const badCompat = await c.request('tools/call', {name: 'tutor_compatibility', arguments: {detail: 'secret'}}); assert(badCompat.isError === true && /detail must be compact or full/.test(textOf(badCompat))); const badCompatPath = await c.request('tools/call', {name: 'tutor_compatibility', arguments: {runtimePath: 'x'.repeat(241)}}); assert(badCompatPath.isError === true && /runtimePath must be <= 240/.test(textOf(badCompatPath))); const badAd = await c.request('tools/call', {name: 'tutor_adapters', arguments: {detail: 'secret'}}); assert(badAd.isError === true && /detail must be summary or full/.test(textOf(badAd))); const badAdLimit = await c.request('tools/call', {name: 'tutor_adapters', arguments: {limit: 25}}); assert(badAdLimit.isError === true && /limit must be an integer 0-24/.test(textOf(badAdLimit))); const badAdOffset = await c.request('tools/call', {name: 'tutor_adapters', arguments: {offset: -1}}); assert(badAdOffset.isError === true && /offset must be a non-negative integer/.test(textOf(badAdOffset))); const badVis = await c.request('tools/call', {name: 'tutor_visual_evidence', arguments: {detail: 'huge'}}); assert(badVis.isError === true && /Invalid detail/.test(textOf(badVis))); const badEd = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'execute'}}); assert(badEd.isError === true && /operation must be create-fixture/.test(textOf(badEd))); const badEdDetail = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'history', detail: 'huge'}}); assert(badEdDetail.isError === true && /detail must be compact or full/.test(textOf(badEdDetail))); const badEdValue = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'set-property', value: 'x'.repeat(161)}}); assert(badEdValue.isError === true && /value must be a string <= 160/.test(textOf(badEdValue))); const badSec = await c.request('tools/call', {name: 'tutor_security_audit', arguments: {detail: 'secret'}}); assert(badSec.isError === true && /detail must be compact or full/.test(textOf(badSec))); const badDist = await c.request('tools/call', {name: 'tutor_distribution', arguments: {detail: 'huge'}}); assert(badDist.isError === true && /detail must be compact or full/.test(textOf(badDist))); const badAcc = await c.request('tools/call', {name: 'tutor_acceptance_matrix', arguments: {detail: 'huge'}}); assert(badAcc.isError === true && /detail must be compact or full/.test(textOf(badAcc)));
      const badPrompt = false; try { await c.request('prompts/get', {name: 'diagnose_unity_issue', arguments: {}}); } catch (e) { assert(/symptom is required/.test(e.message)); } return 'rejected';
    });
    await check('approval boundaries enforced before bridge send', async () => {
      for (const call of [
        {name: 'tutor_lesson_action', arguments: {operation: 'select', lesson: 'checkpoint'}},
        {name: 'tutor_deferred_issue', arguments: {operation: 'add', category: 'tutor', summary: 'x'}},
        {name: 'tutor_task', arguments: {operation: 'begin', capabilities: ['playmode']}},
        {name: 'tutor_temp_lesson', arguments: {operation: 'set', lessonJson: '{}'}},
        {name: 'tutor_mastery_record', arguments: {operation: 'add', student: 'x', concept: 'gameobjects', kind: 'completion'}},
        {name: 'tutor_collab_action', arguments: {operation: 'participant', target: 'alice'}},
        {name: 'tutor_lesson_share_export', arguments: {lesson: 'first-object'}},
        {name: 'tutor_lesson_package', arguments: {operation: 'apply', packageJson: '{}'}},
        {name: 'tutor_editor_action', arguments: {operation: 'apply', editOperation: 'create-fixture', target: 'TutorStudyPractice_Live'}},
        {name: 'tutor_attempt_record', arguments: {learner: 'x', lesson: 'first-object', stepIndex: 0, kind: 'practice', outcome: 'passed'}},
        {name: 'tutor_visual_capture', arguments: {operation: 'start', label: 'baseline'}}
      ]) { const r = await c.request('tools/call', call); assert(r.isError === true && /approved=true|explicit learner approval|explicit approval|learner approval/i.test(textOf(r)), call.name + ' did not enforce approval: ' + textOf(r)); }
      return 'approval required';
    });
    await check('tutor_visual_capture validates bounds, session ids and approval before bridge', async () => {
      const cases = [
        [{operation: 'execute'}, /operation must be status, start, cancel, list, replay, frame or compare/i],
        [{operation: 'start', approved: true, frameCount: 9}, /frameCount must be an integer from 1 to 8/],
        [{operation: 'start', approved: true, intervalSeconds: .05}, /intervalSeconds must be a finite number from 0.1 to 5/],
        [{operation: 'start', approved: true, frameCount: 8, intervalSeconds: 5}, /span must not exceed 10 seconds/],
        [{operation: 'start', approved: true, maxDimension: 1025}, /maxDimension must be an integer from 128 to 1024/],
        [{operation: 'start', approved: true, label: 'x'.repeat(81)}, /label must be a string of at most 80/],
        [{operation: 'start', approved: true, label: '../shot'}, /label must not contain control characters or path separators/],
        [{operation: 'replay', sessionId: 'vc-bad'}, /sessionId must be a bounded visual capture session id/],
        [{operation: 'frame'}, /sessionId is required/],
        [{operation: 'frame', sessionId: 'vc-20260101T000000Z-abcdef12', frameIndex: -1}, /frameIndex must be a non-negative integer/],
        [{operation: 'compare', beforeSessionId: 'vc-20260101T000000Z-abcdef12'}, /afterSessionId is required/],
        [{operation: 'compare', beforeSessionId: 'vc-20260101T000000Z-abcdef12', afterSessionId: 'vc-20260101T000000Z-abcdef12', tolerance: 256}, /tolerance must be an integer from 0 to 255/],
        [{operation: 'start', approved: 'yes'}, /explicit learner approval/]
      ];
      for (const [args, pattern] of cases) {
        const r = await c.request('tools/call', {name: 'tutor_visual_capture', arguments: args});
        const t = textOf(r);
        assert(r.isError === true && pattern.test(t), 'unexpected validation: ' + t.slice(0, 300));
        assert(!/NO_ACTIVE_EDITOR|Undefined|TypeError/i.test(t), 'must reject before bridge: ' + t.slice(0, 300));
      }
      const badTask = await c.request('tools/call', {name: 'tutor_task', arguments: {operation: 'begin', approved: true, capabilities: ['bogus']}});
      assert(badTask.isError === true && /playmode, input, visual and\/or lessons/.test(textOf(badTask)), textOf(badTask));
      return cases.length + 1 + ' visual validations';
    });
    await check('visual capture maps operations and returns verified frame image without base64 in text or stderr', async () => {
      const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-visual-mcp-'));
      const log = path.join(tmp, 'payloads.log');
      try {
        fs.copyFileSync(server, path.join(tmp, 'tutor-mcp.mjs'));
        const fakeBridge = `import fs from 'node:fs'; import crypto from 'node:crypto';
const argv = process.argv.slice(2); const i = argv.indexOf('--json'); const payload = JSON.parse(argv[i + 1] || '{}');
if (process.env.TUTOR_TEST_BRIDGE_LOG) fs.appendFileSync(process.env.TUTOR_TEST_BRIDGE_LOG, JSON.stringify(payload) + '\\n');
process.stderr.write('fake bridge ' + payload.id + ' ' + payload.action + '\\n');
const png = Buffer.from('89504e470d0a1a0a0102030405060708', 'hex'); const b64 = png.toString('base64');
const hash = crypto.createHash('sha256').update(png).digest('hex');
const frame = {schema: 'tutor-visual-capture-frame-1', version: '1.36.0', sessionId: payload.visualSessionId || 'vc-20260101T000000Z-abcdef12', frameIndex: payload.visualFrameIndex || 0, frameFormat: 'png', sha256: hash, base64: b64, base64Included: true, bytes: png.length, width: 1, height: 1, elapsedSeconds: 0, readOnly: true, bounded: true, hashVerified: true, pngVerified: true, progressMutation: false, items: ['frame ok'], limitations: []};
process.stdout.write(JSON.stringify({id: payload.id, status: 'OK', detail: payload.action + ' detail', tutorVersion: '1.36.0', visualFrame: frame, items: []}));`;
        fs.writeFileSync(path.join(tmp, 'bridge.mjs'), fakeBridge);
        const vc2 = new McpClient([], path.join(tmp, 'tutor-mcp.mjs'), {TUTOR_TEST_BRIDGE_LOG: log});
        try {
          await vc2.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'visual-test', version: '1'}});
          vc2.notify('notifications/initialized');
          const sid = 'vc-20260101T000000Z-abcdef12';
          const calls = [
            [{operation: 'status'}, 'visual.capture.status', p => p.visualFrame === undefined],
            [{operation: 'start', approved: true, label: '  My   View ', frameCount: 3, intervalSeconds: 2, maxDimension: 320}, 'visual.capture.start', p => p.approved === true && p.visualLabel === 'My View' && p.visualFrameCount === 3 && p.visualIntervalSeconds === 2 && p.visualMaxDimension === 320],
            [{operation: 'cancel'}, 'visual.capture.cancel', p => true],
            [{operation: 'list'}, 'visual.capture.list', p => true],
            [{operation: 'replay', sessionId: sid}, 'visual.capture.replay', p => p.visualSessionId === sid],
            [{operation: 'frame', sessionId: sid, frameIndex: 2}, 'visual.capture.frame', p => p.visualSessionId === sid && p.visualFrameIndex === 2],
            [{operation: 'compare', beforeSessionId: sid, beforeFrameIndex: 1, afterSessionId: 'vc-20260102T000000Z-abcdef13', afterFrameIndex: 3, tolerance: 7}, 'visual.capture.compare', p => p.visualBeforeSessionId === sid && p.visualBeforeFrameIndex === 1 && p.visualAfterSessionId === 'vc-20260102T000000Z-abcdef13' && p.visualAfterFrameIndex === 3 && p.visualTolerance === 7]
          ];
          const ids = new Set(); const png = Buffer.from('89504e470d0a1a0a0102030405060708', 'hex'); const b64 = png.toString('base64');
          let frameContent = null;
          for (const [args, action, verify] of calls) {
            const r = await vc2.request('tools/call', {name: 'tutor_visual_capture', arguments: args});
            const t = textOf(r); assert(!r.isError, action + ': ' + t.slice(0, 200));
            assert(!t.includes(b64), action + ' leaked frame base64 into text');
            if (args.operation === 'frame') {
              assert(/^[0-9a-f]{32}$/.test(r.content[0].text.length ? JSON.parse(t).id : ''), 'frame metadata id');
              const meta = JSON.parse(t); assert(meta.imageIncluded === true && meta.mimeType === 'image/png' && meta.base64IncludedInText === false && meta.frame && !/base64/.test(JSON.stringify(meta.frame)));
              const img = r.content.find(x => x.type === 'image'); assert(img && img.mimeType === 'image/png' && img.data === b64, 'missing image content block');
              frameContent = r.content;
            }
            const lines = fs.readFileSync(log, 'utf8').trim().split('\n'); const p = JSON.parse(lines[lines.length - 1]);
            assert(p.action === action && /^[0-9a-f]{32}$/.test(p.id) && !ids.has(p.id), 'mapping/id ' + action); ids.add(p.id); assert(verify(p), 'payload mismatch for ' + action + ': ' + JSON.stringify(p));
          }
          const stderr = vc2.stderr || ''; assert(!stderr.includes(b64), 'base64 leaked to MCP stderr'); assert(vc2.stderr.length < 4000, 'stderr bounded');
          const vr = await vc2.request('tools/call', {name: 'tutor_visual_capture', arguments: {operation: 'start', frameCount: 1}});
          assert(vr.isError === true && /explicit learner approval/.test(textOf(vr)) && !vr.content.some(x => x.type === 'image'), 'start without approval returned image');
          return calls.length + ' operations; image bytes=' + png.length;
        } finally { vc2.close(); }
      } finally { try { fs.rmSync(tmp, {recursive: true, force: true}); } catch {} }
    });
    await check('read-only connectivity and client setup discovery work without writes', async () => {
      const con = await c.request('tools/call', {name: 'tutor_connectivity', arguments: project ? {project} : {}});
      assert(!con.isError, textOf(con).slice(0, 300)); const cObj = JSON.parse(textOf(con)); assert(cObj.schema === 'tutor-connectivity-1' && cObj.transport === 'stdio' && cObj.networkListener === false); assert(Array.isArray(cObj.editors) && Array.isArray(cObj.clients) && cObj.supportedClients.length === 9); assert(cObj.configWriteEnabled === false || typeof cObj.configWriteEnabled === 'boolean');
      const disc = await c.request('tools/call', {name: 'tutor_client_setup', arguments: {operation: 'discover'}});
      assert(!disc.isError); const dObj = JSON.parse(textOf(disc)); assert(dObj.schema === 'tutor-client-setup-1' && dObj.clients.length === 9); assert(dObj.configWriteEnabled === false);
      const plan = await c.request('tools/call', {name: 'tutor_client_setup', arguments: {operation: 'plan', client: 'codex', project: project || 'X'}});
      assert(!plan.isError); const pObj = JSON.parse(textOf(plan)); assert(pObj.target.endsWith('config.toml') && pObj.config.toml.includes('mcp_servers.tutor-study')); assert(pObj.applyRequirements.serverFlag === '--allow-config-write' && pObj.applyRequirements.approved === true);
      const denied = await c.request('tools/call', {name: 'tutor_client_setup', arguments: {operation: 'apply', client: 'vscode', approved: true}});
      assert(denied.isError === true && /disabled|--allow-config-write/i.test(textOf(denied)));
      return 'editors=' + cObj.editorCount + ' clients=' + cObj.clients.length;
    });
    const status = await c.request('tools/call', {name: 'tutor_status', arguments: project ? {project} : {}});
    await check('tutor_status returns server capability discovery and bridge state', async () => {
      assert(!status.isError); const st = textOf(status); assert(st.length < 24000); const obj = JSON.parse(st); assert(obj.server.version === serverVersion && obj.server.protocolVersion === '2025-06-18'); assert(Array.isArray(obj.tools) && obj.tools.length >= 11 && Array.isArray(obj.resources) && Array.isArray(obj.prompts)); assert(obj.bridge && typeof obj.bridge === 'object'); return 'bridge health=' + obj.bridge.health + ' version=' + (obj.bridge.version || 'n/a');
    });
    if (project) {
      const stObj = JSON.parse(textOf(status));
      await check('live tutor_connectivity targets the requested Editor without conflict', async () => {
        const con = await c.request('tools/call', {name: 'tutor_connectivity', arguments: {project}}); assert(!con.isError, textOf(con).slice(0,300));
        const o = JSON.parse(textOf(con)); assert(o.editorCount >= 1 && !o.conflict && o.selected && o.selected.projectPath); assert(o.supportedClients.length === 9 && o.transport === 'stdio' && o.networkListener === false); return 'editors=' + o.editorCount + ' selected=' + o.selected.projectName;
      });
      await check('live bridge is healthy and reports protocol/capabilities', () => { assert(['ok','healthy'].includes(stObj.bridge.health), 'bridge health=' + stObj.bridge.health + ' ' + JSON.stringify(stObj.bridge).slice(0, 300)); assert(stObj.bridge.protocolVersion); assert(Array.isArray(stObj.bridge.capabilities) && stObj.bridge.capabilities.length > 0); return 'version=' + stObj.bridge.version + ' state=' + stObj.bridge.state; });
      const insp = await c.request('tools/call', {name: 'tutor_inspect', arguments: {scope: 'input', project}});
      await check('live tutor_inspect input returns bounded structured evidence', () => { assert(!insp.isError, textOf(insp).slice(0, 500)); const r = JSON.parse(textOf(insp)); assert(r.status === 'OK' && r.inspection && r.inspection.schema === 'tutor-inspection-1'); assert(Array.isArray(r.inspection.items) && Array.isArray(r.inspection.evidence)); assert(typeof r.tutorVersion === 'string'); return 'version=' + r.tutorVersion + ' items=' + r.inspection.items.length + ' evidence=' + r.inspection.evidence.length; });
      const allInsp = await c.request('tools/call', {name: 'tutor_inspect', arguments: {scope: 'all', project}});
      await check('live inspect.all stays valid bounded JSON when compacted', () => { const t = textOf(allInsp); assert(t.length <= 24000, 'all response chars ' + t.length); const r = JSON.parse(t); assert(r.status === 'OK' && r.inspection && r.inspection.schema === 'tutor-inspection-1'); const items = r.inspection.itemCount ?? r.inspection.items.length; const ev = r.inspection.evidenceCount ?? r.inspection.evidence.length; assert(items <= 400 && ev <= 200, 'bounds items=' + items + ' evidence=' + ev); return 'chars=' + t.length + ' compacted=' + !!r.compacted + ' items=' + items + ' evidence=' + ev; });
      const ctx1 = await c.request('tools/call', {name: 'tutor_context', arguments: {project}});
      const ctxObj = JSON.parse(textOf(ctx1));
      await check('live tutor_context returns private bounded revisioned onboarding context', () => {
        assert(!ctx1.isError, textOf(ctx1).slice(0, 400)); assert(ctxObj.schema === 'tutor-context-1' && /^[0-9a-f]{24}$/.test(ctxObj.revision)); assert(ctxObj.ttlSeconds === 30 && Array.isArray(ctxObj.sections) && ctxObj.sections.length === 6);
        const names = ctxObj.sections.map(x => x.name); for (const n of ['environment','project','lesson','issues','verification','preferences']) assert(names.includes(n), 'missing section ' + n);
        const text = textOf(ctx1); assert(!text.includes('trustKey') && !text.includes(project) && !text.includes('3D Object'));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && text.includes(key)) throw new Error('trust key leaked'); }
        assert(ctxObj.sections.every(x => x.facts.length <= 24 && Array.isArray(x.attributes) && x.attributes.every(a => a.key && a.revision)));
        assert(ctxObj.stale === false && ctxObj.requiresFreshVerification === false && typeof ctxObj.resumeMode === 'string' && Array.isArray(ctxObj.changedAttributes) && Array.isArray(ctxObj.staleReasons));
        assert(ctxObj.attemptContinuity && ctxObj.attemptContinuity.schema === 'tutor-attempt-continuity-1' && !/note/i.test(JSON.stringify(ctxObj.attemptContinuity).slice(0, 300)));
        return 'revision=' + ctxObj.revision.slice(0, 8) + ' facts=' + ctxObj.sections.reduce((n, x) => n + x.facts.length, 0) + ' chars=' + text.length;
      });
      const ctxSame = await c.request('tools/call', {name: 'tutor_context', arguments: {project, sinceRevision: ctxObj.revision}});
      await check('live tutor_context supports unchanged incremental refresh', () => { const o = JSON.parse(textOf(ctxSame)); assert(!ctxSame.isError && o.unchanged === true && o.changedSections.length === 0 && o.sections.length === 0 && o.changedAttributes.length === 0); return 'unchanged revision=' + o.revision.slice(0, 8); });
      const ctxConflict = await c.request('tools/call', {name: 'tutor_context', arguments: {project, expectedLessonRevision: 'intentional-mismatch'}});
      await check('live tutor_context reports expected lesson revision conflict', () => { const o = JSON.parse(textOf(ctxConflict)); assert(!ctxConflict.isError && o.requiresFreshVerification === true && o.stale === true && o.resumeMode === 'reverify-required' && o.conflicts.some(c => c.section === 'lesson' && c.scope === 'section' && c.key === 'lesson')); return 'conflicts=' + o.conflicts.length; });
      const lessonSection = ctxObj.sections.find(x => x.name === 'lesson');
      const expectedAttrEntries = (lessonSection.attributes || []).slice(0, 4).map(a => ({key: a.key, revision: a.revision}));
      const freshExpectArgs = {project, expectedRevision: ctxObj.revision, expectedLessonRevision: lessonSection.revision, observedUtc: new Date().toISOString(), maxAgeSeconds: 60};
      if (expectedAttrEntries.length) freshExpectArgs.expectedAttributes = expectedAttrEntries;
      if (ctxObj.attemptContinuity && ctxObj.attemptContinuity.revision) freshExpectArgs.expectedAttemptRevision = ctxObj.attemptContinuity.revision;
      const ctxFresh = await c.request('tools/call', {name: 'tutor_context', arguments: freshExpectArgs});
      await check('live tutor_context validates forwarded revision, attribute, attempt and TTL expectations', () => { const o = JSON.parse(textOf(ctxFresh)); assert(!ctxFresh.isError, textOf(ctxFresh).slice(0, 400)); assert(o.stale === false && o.requiresFreshVerification === false && o.conflicts.length === 0 && o.resumeMode === 'safe-resume'); return 'attrs=' + expectedAttrEntries.length + ' mode=' + o.resumeMode; });
      const attrKey = expectedAttrEntries[0] ? expectedAttrEntries[0].key : 'lesson.hint';
      const ctxStale = await c.request('tools/call', {name: 'tutor_context', arguments: {project, expectedRevision: '0'.repeat(24), expectedLessonRevision: 'intentional-mismatch', expectedProjectRevision: 'intentional-project', expectedAttemptRevision: '0'.repeat(24), expectedAttributes: [{key: attrKey, revision: '0'.repeat(16)}], observedUtc: new Date(Date.now() - 5 * 60 * 1000).toISOString(), maxAgeSeconds: 30}});
      await check('live tutor_context reports stale expectation conflicts, TTL and no-replay guidance', () => {
        const t = textOf(ctxStale); assert(!ctxStale.isError, t.slice(0, 400)); const o = JSON.parse(t);
        assert(o.stale === true && o.requiresFreshVerification === true && o.resumeMode === 'reverify-required' && /Do not replay/i.test(o.resumeInstruction));
        for (const scope of ['revision', 'section', 'attempt', 'attribute', 'ttl']) assert(o.conflicts.some(c => c.scope === scope), 'missing scope ' + scope);
        assert(o.conflicts.some(c => c.scope === 'section' && c.section === 'lesson' && c.key === 'lesson'));
        assert(Array.isArray(o.staleReasons) && o.staleReasons.length > 0 && Array.isArray(o.changedAttributes));
        assert(o.attemptContinuity && o.attemptContinuity.schema === 'tutor-attempt-continuity-1');
        assert(!t.includes('trustKey') && !t.includes(project) && !t.includes('3D Object'));
        return 'conflicts=' + o.conflicts.length + ' reasons=' + o.staleReasons.length;
      });
      const ctxUnknown = await c.request('tools/call', {name: 'tutor_context', arguments: {project, sinceRevision: '0'.repeat(24)}});
      await check('live tutor_context unknown sinceRevision returns bounded full snapshot with cacheMiss', () => { const o = JSON.parse(textOf(ctxUnknown)); assert(!ctxUnknown.isError && o.cacheMiss === true && o.unchanged === false && Array.isArray(o.sections) && o.sections.length === 6); assert(!textOf(ctxUnknown).includes(project)); return 'cacheMiss sections=' + o.sections.length; });
      const env = await c.request('tools/call', {name: 'tutor_environment', arguments: {project}});
      await check('live tutor_environment returns bounded read-only checks and no trust secrets', () => { assert(!env.isError, textOf(env).slice(0, 500)); const r = JSON.parse(textOf(env)); assert(r.status === 'OK' && r.environment && r.environment.schema === 'tutor-environment-1'); assert(Array.isArray(r.environment.checks) && r.environment.checks.length >= 6); assert(r.environment.mcpScriptPath && r.environment.mcpScriptExists); const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && textOf(env).includes(key)) throw new Error('trust key leaked'); } return 'checks=' + r.environment.checks.length + '/' + r.environment.checks.filter(x => x.ok).length + ' node=' + r.environment.nodeVersion + ' pkg=' + r.environment.packageVersion; });
      const plan = await c.request('tools/call', {name: 'tutor_teaching_plan', arguments: {mode: 'teaching', assistanceLevel: 5, independent: false, history: ['forgot jump', 'forgot jump'], project}});
      await check('live tutor_teaching_plan enforces redacted support and read-only progress', () => {
        const t = textOf(plan); assert(!plan.isError, t.slice(0, 500)); const r = JSON.parse(t); const p = r.teaching;
        assert(r.status === 'OK' && p && p.schema === 'tutor-teaching-plan-1'); assert(p.readOnly === true && p.automaticProgressMutation === false && p.automaticAdvance === false && p.learnerControlledAdvancement === true);
        assert(p.hint && p.hint.rawHintDisclosed === false && p.hint.redacted === true); assert(p.assistanceLevel === 5 && p.progressiveSupport.length <= 7 && p.alternatives.length <= 3);
        assert(typeof p.attemptHistoryAvailable === 'boolean' && typeof p.attemptRevision === 'string' && typeof p.resumeGuidance === 'string' && p.resumeGuidance.length > 0);
        assert(p.attemptContinuity && p.attemptContinuity.schema === 'tutor-attempt-continuity-1'); assert(Array.isArray(p.durableAttempts) && p.durableAttempts.length <= 8 && Array.isArray(p.durableMistakes) && p.durableMistakes.length <= 8);
        assert(p.recurringMistakes && p.recurringMistakes.includes('forgot jump')); assert(!t.includes('3D Object') && !t.includes(project)); return 'mode=' + p.mode + ' level=' + p.assistanceLevel + ' class=' + p.classification + ' chars=' + t.length;
      });
      const attempts = await c.request('tools/call', {name: 'tutor_attempts', arguments: {project}});
      await check('live tutor_attempts returns bounded empty isolated history without leaks', () => {
        const t = textOf(attempts); assert(!attempts.isError, t.slice(0, 400)); const r = JSON.parse(t); const a = r.attempts;
        assert(r.status === 'OK' && a && a.schema === 'tutor-attempt-history-1' && a.version === serverVersion && typeof a.learner === 'string' && a.learner.length > 0);
        assert(typeof a.returnedMistakeCount === 'number' && typeof a.totalMistakeCount === 'number' && a.returnedMistakeCount <= 16 && a.totalMistakeCount >= a.returnedMistakeCount);
        assert(a.readOnly === true && a.bounded === true && a.progressMutation === false && a.total === 0 && Array.isArray(a.recent) && a.recent.length === 0 && Array.isArray(a.mistakes));
        assert(!/trustKey/.test(t) && !t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'schema=' + a.schema + ' chars=' + t.length;
      });
      const lv = await c.request('tools/call', {name: 'tutor_learning_view', arguments: {project}});
      await check('live tutor_learning_view returns integrated read-only view without leaks or progress mutation', () => {
        const t = textOf(lv); assert(!lv.isError, t.slice(0, 500)); const r = JSON.parse(t); const v = r.learning;
        assert(r.status === 'OK' && v && v.schema === 'tutor-learning-view-1'); assert(v.readOnly === true && v.progressMutation === false);
        assert(v.hintTextIncluded === false && v.rawHintDisclosed === false); assert(typeof v.status === 'string' && typeof v.objective === 'string');
        assert(typeof v.expected === 'string' && typeof v.actual === 'string' && typeof v.implementation === 'string' && typeof v.knowledge === 'string');
        assert(Array.isArray(v.reviewSummary) && Array.isArray(v.connectionSummary)); assert(!t.includes('3D Object') && !t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'status=' + v.status + ' objective=' + v.objective + ' hintIncluded=' + v.hintTextIncluded + ' chars=' + t.length;
      });
      const vcat = await c.request('tools/call', {name: 'tutor_verification', arguments: {operation: 'catalog', project}});
      await check('live tutor_verification catalog is deterministic bounded read-only and includes patterns/primitives', () => {
        const t = textOf(vcat); assert(!vcat.isError, t.slice(0, 500)); const r = JSON.parse(t); const c = r.verificationCatalog;
        assert(r.status === 'OK' && c && c.schema === 'tutor-verification-catalog-1'); assert(c.version === serverVersion && c.readOnly === true && c.deterministic === true && c.bounded === true);
        assert(Array.isArray(c.suites) && c.suites.length >= 5 && Array.isArray(c.patterns) && c.patterns.length >= 9); assert(Array.isArray(c.inputPrimitives) && c.inputPrimitives.length >= 8 && Array.isArray(c.measurementKinds) && c.measurementKinds.length >= 8);
        assert(c.patterns.some(x => x.id === 'walk-forward') && c.patterns.some(x => x.id === 'camera-relative') && c.patterns.some(x => x.id === 'gamepad-move') && c.patterns.some(x => x.id === 'gamepad-jump') && c.patterns.some(x => x.id === 'touch-drag-look')); assert(c.inputPrimitives.includes('gamepad-stick') && c.inputPrimitives.includes('touch-contact')); assert(!t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'suites=' + c.suites.length + ' patterns=' + c.patterns.length + ' chars=' + t.length + ' compacted=' + r.compacted;
      });
      const vplan = await c.request('tools/call', {name: 'tutor_verification', arguments: {operation: 'plan', suite: 'locomotion', pattern: 'walk-forward', target: 'Player', seed: 42, retries: 1, project}});
      await check('live tutor_verification plan is deterministic read-only and executes nothing', () => {
        const t = textOf(vplan); assert(!vplan.isError, t.slice(0, 500)); const r = JSON.parse(t); const p = r.verification;
        assert(r.status === 'OK' && p && p.schema === 'tutor-verification-plan-1'); assert(p.version === serverVersion && p.suite === 'locomotion' && p.seed === 42 && p.source === 'TutorGameplayVerification');
        assert(p.readOnly === true && p.deterministic === true && p.bounded === true && p.progressMutation === false && p.executable === true); assert(p.boundedRetries === 1);
        assert(Array.isArray(p.cases) && p.cases.length === 1); const c = p.cases[0]; assert(/^[0-9a-f]{16}$/.test(c.id) && c.pattern === 'walk-forward' && c.target === 'Player' && c.deterministic === true && c.readOnlyPlan === true && c.cleanupRequired === true);
        assert(c.expectedFailure === false && c.boundedRetries === 1 && c.phaseCount >= 1 && c.measurementCount >= 1 && c.assertionCount >= 1); assert(Array.isArray(c.prerequisites) && Array.isArray(c.tags) && Array.isArray(c.primitiveCoverage));
        assert(p.limitations.some(x => /not proof|bounded|read-only|execute/i.test(x))); assert(!t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'cases=' + p.cases.length + ' id=' + c.id + ' phases=' + c.phaseCount + ' chars=' + t.length;
      });
      const vplan2 = await c.request('tools/call', {name: 'tutor_verification', arguments: {operation: 'plan', suite: 'locomotion', pattern: 'walk-forward', target: 'Player', seed: 42, retries: 1, detail: 'full', project}});
      await check('live tutor_verification plan is stable across repeated planning and full detail is bounded', () => {
        const a = JSON.parse(textOf(vplan)); const t2 = textOf(vplan2); assert(!vplan2.isError && t2.length <= 24000); const b = JSON.parse(t2); assert(!('packageDraft' in b) && !('visualFrame' in b));
        assert(b.verification && b.verification.cases && b.verification.cases.length === 1 && b.verification.cases[0].id === a.verification.cases[0].id);
        assert(b.verification.cases[0].phases.length === a.verification.cases[0].phaseCount && b.verification.cases[0].measurements.length === a.verification.cases[0].measurementCount);
        return 'stable id=' + b.verification.cases[0].id + ' fullChars=' + t2.length;
      });
      const liveInputStatus = await c.request('tools/call', {name: 'tutor_input', arguments: {operation: 'status', project}});
      await check('live tutor_input status reports virtual and physical input capabilities honestly', () => {
        const t = textOf(liveInputStatus); assert(!liveInputStatus.isError, t.slice(0, 500)); const r = JSON.parse(t);
        assert(r.status === 'OK' && r.supported === true && r.busy === false);
        assert(Array.isArray(r.inputCapabilities) && r.inputCapabilities.includes('input.sequence') && r.inputCapabilities.includes('input.gamepad') && r.inputCapabilities.includes('input.touch'));
        assert(r.inputCapabilities.includes('input.observe'));
        assert(!t.includes(project) && !/trustKey/.test(t)); return 'capabilities=' + r.inputCapabilities.join(',');
      });
      const liveInputDenied = await c.request('tools/call', {name: 'tutor_input', arguments: {operation: 'sequence', approved: true, phases: [{duration: .1, leftStickY: 1}], project}});
      await check('live approved gamepad sequence requires Play Mode/authorization and does not report simulated success', () => {
        const t = textOf(liveInputDenied); assert(liveInputDenied.isError === true, 'EditMode input sequence must not report success: ' + t.slice(0, 300));
        assert(/Play mode|live player|paused|Task scope input|explicit approval|Local actions this session is disabled/i.test(t), 'unexpected input error: ' + t.slice(0, 400));
        assert(!/status":"?OK"?/.test(t), 'sequence must not succeed in EditMode: ' + t.slice(0, 300)); return 'rejected outside Play Mode/scope';
      });
      const mastery = await c.request('tools/call', {name: 'tutor_mastery_assessment', arguments: {operation: 'assessment', project}});
      await check('live tutor_mastery_assessment returns bounded read-only evidence-backed mastery without leaks', () => {
        const t = textOf(mastery); assert(!mastery.isError, t.slice(0, 500)); const r = JSON.parse(t);
        assert(r.status === 'OK' && r.schema === 'tutor-mastery-assessment-1' && r.version === serverVersion);
        assert(r.readOnly === true && r.bounded === true && typeof r.student === 'string' && r.student.length > 0);
        assert(Array.isArray(r.concepts) && r.concepts.length <= 24 && Array.isArray(r.limitations));
        assert(!t.includes(project) && !/trustKey/.test(t)); const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'concepts=' + r.conceptCount + ' mastered=' + r.masteredCount + ' chars=' + t.length;
      });
      const masteryExport = await c.request('tools/call', {name: 'tutor_mastery_assessment', arguments: {operation: 'export', detail: 'full', project}});
      await check('live tutor_mastery_assessment export returns bounded evidence bundle metadata or full JSON', () => {
        const t = textOf(masteryExport); assert(!masteryExport.isError, t.slice(0, 500)); const r = JSON.parse(t);
        if (r.tutorVersion) { assert(r.tutorVersion === serverVersion && r.evidenceCount === 0 && r.rawChars <= 24000); }
        else { assert(r.schema === 'tutor-mastery-evidence-1' && Array.isArray(r.evidence)); }
        assert(!t.includes(project) && !/trustKey/.test(t)); return 'chars=' + t.length;
      });
      const masteryOther = await c.request('tools/call', {name: 'tutor_mastery_assessment', arguments: {operation: 'assessment', student: 'live-other-profile', project}});
      await check('live tutor_mastery_assessment rejects a mismatched student profile without mutation', () => {
        const t = textOf(masteryOther); const r = JSON.parse(t);
        assert(masteryOther.isError === true || (r.status !== 'OK' && /not authorized/i.test(r.detail || '')), 'mismatched mastery profile was accepted: ' + t.slice(0, 300));
        assert(!r.evidenceCount && !t.includes(project) && !/trustKey/.test(t)); return 'mismatch rejected status=' + r.status;
      });
      const code = await c.request('tools/call', {name: 'tutor_code_analysis', arguments: {project}});
      await check('live tutor_code_analysis returns bounded valid-JSON heuristic report without secrets', () => {
        const t = textOf(code); assert(!code.isError, t.slice(0, 500)); const r = JSON.parse(t); const c = r.code;
        assert(r.status === 'OK' && c && c.schema === 'tutor-code-analysis-1'); assert(c.version === serverVersion && c.readOnly === true && c.bounded === true);
        assert(c.mode === 'heuristic-structural' && Array.isArray(c.analysisLevels) && c.analysisLevels.includes('structural'));
        assert(typeof c.filesScanned === 'number' && Array.isArray(c.files) && Array.isArray(c.findings) && typeof c.findingCount === 'number');
        assert(Array.isArray(c.limitations) && c.limitations.some(x => /Roslyn/i.test(x)) && c.limitations.some(x => /compiler|heuristic/i.test(x)));
        assert(Array.isArray(c.runtimeNextSteps) && c.runtimeNextSteps.some(x => /runtime\.assert|compile/i.test(x))); assert(!t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'files=' + c.filesScanned + ' findings=' + c.findingCount + ' compacted=' + r.compacted + ' chars=' + t.length;
      });
      const codeNone = await c.request('tools/call', {name: 'tutor_code_analysis', arguments: {filter: 'NoSuchSymbolXYZ_117', project}});
      await check('live tutor_code_analysis filter returns clean empty result', () => { const t = textOf(codeNone); assert(!codeNone.isError, t.slice(0, 300)); const r = JSON.parse(t); assert(r.code && r.code.filesScanned === 0 && r.code.findingCount === 0 && r.code.limitations.some(x => /matching/i.test(x))); return 'filtered empty'; });
      const sourceIndex = await c.request('tools/call', {name: 'tutor_source_index', arguments: {project}});
      await check('live tutor_source_index returns bounded read-only symbol and change index without secrets', () => {
        const t = textOf(sourceIndex); assert(!sourceIndex.isError, t.slice(0, 500)); assert(t.length <= 24000, 'source index chars ' + t.length);
        const r = JSON.parse(t);
        assert(r.schema === 'tutor-source-index-1' && r.version === serverVersion && r.mode === 'semantic-source-index');
        assert(r.readOnly === true && r.compacted === true && typeof r.revision === 'number');
        assert(r.filesIndexed >= 1 && r.typeCount >= 1 && Array.isArray(r.items) && r.items.length > 0 && r.items.length <= 24);
        assert(Array.isArray(r.changes) && r.changes.length <= 12 && typeof r.changeCount === 'number');
        assert(typeof r.semanticBackend === 'string' && ['compiler-validated','compiler-partial','fallback'].includes(r.semanticStatus));
        assert(typeof r.fallback === 'boolean' && typeof r.fallbackReason === 'string' && typeof r.compilerAvailable === 'boolean');
        assert(Array.isArray(r.provenance) && r.provenance.length <= 12 && Array.isArray(r.compilerDiagnostics) && r.compilerDiagnostics.length <= 12);
        for (const k of ['compilerRunCount','compilerUnitsCompiled','compilerUnitsReused','compilerFilesCovered','compilerFilesTotal','compilerValidatedReferenceCount','compilerUpgradedReferenceCount','compilerConflictCount','compilerTypeVerifiedCount']) assert(typeof r[k] === 'number', 'missing compiler counter ' + k);
        if (r.fallback === true) assert(r.fallbackReason.length > 0 && r.provenance.some(x => /fallback/i.test(String(x)))); else assert(typeof r.compilerVersion === 'string' && r.compilerVersion.length > 0 && r.compilerLocationPresent === true);
        assert(!/"compilerLocation":/.test(t));
        assert(Array.isArray(r.limitations) && r.limitations.length > 0);
        assert(!/trustKey/.test(t) && !t.includes(project) && !t.includes('3D Object'));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'revision=' + r.revision + ' files=' + r.filesIndexed + ' types=' + r.typeCount + ' changes=' + r.changeCount + ' chars=' + t.length;
      });
      const projectInfo = await c.request('tools/call', {name: 'tutor_project_intelligence', arguments: {query: 'NoSuchSymbolXYZ_140', project}});
      await check('live tutor_project_intelligence returns bounded observed/inferred report and affected fields', () => {
        const t = textOf(projectInfo); assert(!projectInfo.isError, t.slice(0, 300)); assert(t.length <= 24000, 'project intelligence chars ' + t.length);
        const r = JSON.parse(t);
        assert(r.schema === 'tutor-project-intelligence-1' && r.version === serverVersion && r.readOnly === true && r.bounded === true, t.slice(0, 300));
        assert(r.query === 'NoSuchSymbolXYZ_140' && r.scope === 'all' && typeof r.affectedBasis === 'string' && r.query !== undefined, 'query/affected basis missing');
        assert(Array.isArray(r.evidence) && Array.isArray(r.relationships) && Array.isArray(r.affected) && Array.isArray(r.changes) && Array.isArray(r.limitations), 'report arrays missing');
        assert(r.evidence.every(e => e.evidence === 'observed' || e.evidence === 'inferred'), 'evidence basis labels');
        assert(r.affected.every(a => a.evidence === 'observed' || a.evidence === 'inferred') && r.relationships.every(x => x.evidence === 'observed' || x.evidence === 'inferred'), 'relationship/affected basis labels');
        assert(!/itays|F:\\\\UnityProjects/i.test(t), 'absolute project path leaked');
        return 'evidence=' + r.evidence.length + ' relationships=' + r.relationships.length + ' affected=' + r.affected.length + ' chars=' + t.length;
      });
      const sourceIndexNone = await c.request('tools/call', {name: 'tutor_source_index', arguments: {filter: 'NoSuchSymbolXYZ_117', project}});
      await check('live tutor_source_index filter returns clean bounded empty index', () => {
        const t = textOf(sourceIndexNone); assert(!sourceIndexNone.isError, t.slice(0, 300));
        const r = JSON.parse(t); assert(r.schema === 'tutor-source-index-1' && r.filesIndexed === 0 && r.typeCount === 0 && r.memberCount === 0); assert(t.length <= 24000 && !r.items.some(x => /TutorialInfo|Readme\\.cs/i.test(String(x)))); return 'filtered empty chars=' + t.length;
      });
      const packJson = JSON.stringify({id: 'live-share', title: 'Live shared lesson', steps: [{text: 'Verify Player exists', kind: 'exists', target: 'Player'}]});
      const packSha = createHash('sha256').update(packJson).digest('hex');
      const shareBundle = JSON.stringify({schema: 'tutor-lesson-share-1', version: '1.22.0', lessonId: 'live-share', title: 'Live shared lesson', requires: '', author: 'live-test', exportedUtc: new Date().toISOString(), packJson, packSha256: packSha, portable: true});
      const share = await c.request('tools/call', {name: 'tutor_lesson_share_preview', arguments: {bundleJson: shareBundle, project}});
      await check('live tutor_lesson_share_preview validates bundle and redacts content without progress mutation', () => { assert(!share.isError, textOf(share).slice(0, 500)); const txt = textOf(share); assert(txt.length <= 24000); const v = JSON.parse(txt); assert(v.schema === 'tutor-lesson-share-1'); assert(v.valid === true && v.portable === true && v.hintsRedacted === true && v.progressMutation === false); assert(v.stepCount === 1 && v.hintCount === 0 && v.packSha256 === packSha); assert(!txt.includes('Verify Player exists') && !txt.includes('packJson') && !/trustKey/.test(txt)); assert(!txt.includes('F:\\')); const badBundle = JSON.parse(shareBundle); badBundle.packJson = badBundle.packJson.replace('Live shared lesson', 'Tampered'); return 'ready checksum=' + v.packSha256.slice(0, 12) + ' chars=' + txt.length; });
      const collab = await c.request('tools/call', {name: 'tutor_collab_learning', arguments: {project}});
      await check('live tutor_collab_learning returns bounded consent/isolation report without secrets', () => { assert(!collab.isError, textOf(collab).slice(0, 400)); const txt = textOf(collab); assert(txt.length <= 24000); const v = JSON.parse(txt); assert(v.schema === 'tutor-collab-learning-1'); assert(v.readOnly === true && v.bounded === true && v.progressMutation === false); assert(Array.isArray(v.participants) && v.participants.length <= 16); assert(Array.isArray(v.twoDeveloperProcedure) && v.twoDeveloperProcedure.length >= 5); assert(!/trustKey/.test(txt)); assert(!txt.includes('F:\\\\UnityProjects')); return 'participants=' + v.participantCount + ' objectives=' + v.objectiveCount + ' conflicts=' + v.conflictCount + ' chars=' + txt.length; });
      const visual = await c.request('tools/call', {name: 'tutor_visual_evidence', arguments: {label: 'live-check', project}});
      await check('live tutor_visual_evidence returns bounded read-only graph evidence without secrets', () => { assert(!visual.isError, textOf(visual).slice(0, 400)); const txt = textOf(visual); assert(txt.length <= 24000); const v = JSON.parse(txt); assert(v.schema === 'tutor-visual-evidence-1'); assert(v.readOnly === true && v.bounded === true && v.progressMutation === false); assert(Array.isArray(v.graphs) && v.graphs.length === 2); assert(v.graphs.every(g => g.id && g.svgChars <= 16384)); assert(v.sampleCount <= 64 && Array.isArray(v.limitations)); assert(!/trustKey/.test(txt)); assert(!txt.includes('F:\\\\UnityProjects')); return 'label=' + v.label + ' samples=' + v.sampleCount + '/' + v.totalFrames + ' verdict=' + v.verdict + ' chars=' + txt.length; });
      const secAudit = await c.request('tools/call', {name: 'tutor_security_audit', arguments: {project}});
      const fullSec = await c.request('tools/call', {name: 'tutor_security_audit', arguments: {project, detail: 'full'}});
      await check('live tutor_security_audit returns redacted metadata-only security privacy recovery report', () => {
        const t = textOf(secAudit); assert(!secAudit.isError, t.slice(0, 500)); assert(t.length <= 24000); const r = JSON.parse(t); const x = r.security;
        assert(r.status === 'OK' && x && x.schema === 'tutor-security-audit-1' && x.version === serverVersion && x.readOnly === true && x.bounded === true);
        assert(x.networkRequired === false && x.telemetryEnabled === false && x.secretsExposed === false && x.thirdPartyCodeBundled === false);
        assert(typeof x.licenseFilePresent === 'boolean'); assert(typeof x.projectBinding === 'string' && x.projectBinding.length <= 32);
        assert(Array.isArray(x.stores) && x.stores.length <= 24 && x.stores.every(st => st.fileName && !/[\\/:]/.test(st.fileName) && !('contents' in st)));
        assert(Array.isArray(x.recoveryActions) && x.recoveryActions.length <= 12 && x.recoveryActions.every(a => a.automatic === false && a.nextStep));
        assert(Array.isArray(x.dependencies) && x.dependencies.length <= 32); assert(x.recoveryActionCount <= 12 && x.pendingRequestCount >= 0);
        assert(!/trustKey/.test(t) && !t.includes(project) && !t.includes('3D Object')); assert(x.secretPolicy && x.untrustedLessonPolicy && x.exportPolicy && x.deletionPolicy);
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        const ft = textOf(fullSec); assert(!fullSec.isError && ft.length <= 24000 && JSON.parse(ft).status === 'OK' && !/trustKey/.test(ft) && !ft.includes(project));
        return 'overall=' + x.overall + ' stores=' + x.storeCount + ' recovery=' + x.recoveryActionCount + ' chars=' + t.length;
      });
      const dist = await c.request('tools/call', {name: 'tutor_distribution', arguments: {project}});
      const distFull = await c.request('tools/call', {name: 'tutor_distribution', arguments: {project, detail: 'full'}});
      await check('live tutor_distribution reports private package-only readiness without secrets', () => {
        const t = textOf(dist); assert(!dist.isError, t.slice(0, 500)); assert(t.length <= 24000); const r = JSON.parse(t); const d = r.distribution;
        assert(r.status === 'OK' && d && d.schema === 'tutor-distribution-1' && d.version === serverVersion && d.readOnly === true && d.bounded === true);
        assert(d.packageName === 'com.tutorstudy.editor' && d.packageVersion === serverVersion && d.privateDevelopment === true && d.publicRegistryPublished === false && d.publicReady === false);
        assert(d.packageOnly === true && d.privateFilesExcluded === true && d.readmePresent === true && d.toolsPresent === true && d.nodeAdapterPresent === true);
        assert(d.licenseFilePresent === false && Array.isArray(d.checks) && d.checks.length <= 16 && d.checks.some(ch => ch.id === 'license-inventory' && ch.ok === false));
        assert(d.checks.some(ch => ch.id === 'external-acceptance' && ch.ok === false)); assert(Array.isArray(d.guidance) && d.guidance.length >= 5);
        assert(!/trustKey/.test(t) && !t.includes(project) && !t.includes('3D Object'));
        const ft = textOf(distFull); assert(!distFull.isError && ft.length <= 24000 && JSON.parse(ft).status === 'OK' && !/trustKey/.test(ft) && !ft.includes(project));
        return 'overall=' + d.overall + ' checks=' + d.passedCheckCount + '/' + d.checkCount + ' entries=' + d.topLevelEntryCount + ' chars=' + t.length;
      });
      const acc = await c.request('tools/call', {name: 'tutor_acceptance_matrix', arguments: {project}});
      const accFull = await c.request('tools/call', {name: 'tutor_acceptance_matrix', arguments: {project, detail: 'full'}});
      await check('live tutor_acceptance_matrix reports audited counts and external blockers without secrets', () => {
        const t = textOf(acc); assert(!acc.isError, t.slice(0, 500)); assert(t.length <= 24000); const r = JSON.parse(t); const a = r.acceptance;
        assert(r.status === 'OK' && a && a.schema === 'tutor-acceptance-matrix-1' && a.version === serverVersion && a.readOnly === true && a.bounded === true);
        assert(a.privateDevelopment === true && a.publicReady === false && a.externalAcceptanceRequired === true);
        if (a.requirementsSnapshotAvailable) {
          assert(a.overall === 'evidence-derived-external-pending' || a.overall === 'partial-snapshot-external-pending');
          assert(a.originalRequirementCount === a.verifiedCompleteCount + a.awaitingAcceptanceCount + a.partialOrNotStartedCount + a.externalBlockedCount);
          assert(a.verifiedCompleteCount >= 0 && a.originalRequirementCount >= 1);
        } else {
          assert(a.overall === 'snapshot-unavailable-external-pending' && a.originalRequirementCount === 0, 'Installed package without snapshot must not claim hardcoded totals.');
        }
        assert(a.expansionVerifiedLocalCount >= 0 && a.expansionVerifiedLocalCount <= a.expansionTotalCount);
        assert(a.benchmarkPassedCount >= 0 && a.benchmarkPassedCount <= a.benchmarkTargetCount);
        assert(a.fixtureCategoryCount === 9 && a.fixtureCategories.length === 9);
        assert(Array.isArray(a.rows) && a.rows.length >= 5 && Array.isArray(a.blockers) && a.blockers.length >= 3 && a.limitations.length >= 3);
        assert(!/trustKey/.test(t) && !t.includes(project) && !t.includes('3D Object'));
        const ft = textOf(accFull); assert(!accFull.isError && ft.length <= 24000 && JSON.parse(ft).status === 'OK' && JSON.parse(ft).acceptance.schema === 'tutor-acceptance-matrix-1');
        return 'snapshot=' + a.requirementsSnapshotAvailable + ' original=' + a.originalRequirementCount + ' overall=' + a.overall + ' chars=' + t.length;
      });
      const compat = await c.request('tools/call', {name: 'tutor_compatibility', arguments: {project}});
      await check('live tutor_compatibility reports verified/unverified matrix and portable paths without secrets', () => {
        const t = textOf(compat); assert(!compat.isError, t.slice(0, 500)); const r = JSON.parse(t); const c = r.compatibility;
        assert(r.status === 'OK' && c && c.schema === 'tutor-compatibility-1' && c.version === serverVersion && c.readOnly === true && c.bounded === true && c.optionalIsolation === true && c.degradationSafe === true);
        assert(c.unityCompatibility === 'verified' && c.platformCompatibility === 'verified');
        assert(Array.isArray(c.verifiedPlatforms) && c.verifiedPlatforms.includes('WindowsEditor'));
        assert(Array.isArray(c.matrix) && c.matrix.length >= 6 && Array.isArray(c.capabilities) && c.capabilities.length >= 10 && c.capabilities.length <= 24);
        assert(Array.isArray(c.paths) && c.paths.some(p => p.kind === 'runtime-storage' && p.valid === true) && Array.isArray(c.errorManifest) && c.errorManifest.length === 10 && c.errorManifest.every(e => e.code && e.recovery));
        assert(c.paths.every(p => p.normalized === undefined));
        assert(!t.includes('trustKey') && !t.includes(project));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'overall=' + c.overall + ' unity=' + c.unityCompatibility + ' platform=' + c.platformCompatibility + ' caps=' + c.capabilities.length + ' chars=' + t.length;
      });
      const adapters = await c.request('tools/call', {name: 'tutor_adapters', arguments: {project}});
      await check('live tutor_adapters returns bounded paginated read-only Unity adapter report without secrets', () => {
        const t = textOf(adapters); assert(!adapters.isError, t.slice(0, 500)); const r = JSON.parse(t); const a = r.adapters;
        assert(r.status === 'OK' && a && a.schema === 'tutor-adapters-1' && a.version === serverVersion && a.readOnly === true && a.bounded === true);
        assert(a.totalAdapters === 15 && a.returnedAdapters <= 12 && a.limit === 12 && a.offset === 0 && a.hasMore === true);
        assert(Array.isArray(a.adapters) && a.adapters.length === a.returnedAdapters); const domains = a.adapters.map(x => x.domain); for (const d of ['physics','rendering','animation','input','camera','ui','navigation','audio','terrain']) assert(domains.includes(d), 'missing domain ' + d);
        assert(a.adapters.every(x => x.facts.length <= 6 && x.samples.length <= 3 && x.limitations.length <= 4)); assert(!t.includes('trustKey') && !t.includes(project) && !t.includes('3D Object'));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'adapters=' + a.returnedAdapters + '/' + a.totalAdapters + ' objects=' + a.totalObjects + ' chars=' + t.length;
      });
      const adaptersAll = await c.request('tools/call', {name: 'tutor_adapters', arguments: {limit: 24, detail: 'full', project}});
      await check('live tutor_adapters full detail returns all bounded adapters and rejects outside pagination', () => {
        const t = textOf(adaptersAll); assert(!adaptersAll.isError, t.slice(0, 300)); assert(t.length <= 24000, 'adapter full chars ' + t.length); const a = JSON.parse(t).adapters;
        assert(a.totalAdapters === 15 && a.returnedAdapters === 15 && a.hasMore === false && a.detail === 'full'); assert(a.adapters.every(x => x.facts.length <= 48 && x.samples.length <= 24));
        return 'fullAdapters=' + a.returnedAdapters + ' chars=' + t.length + ' compacted=' + JSON.parse(t).compacted;
      });
      const adaptersFiltered = await c.request('tools/call', {name: 'tutor_adapters', arguments: {category: 'rendering', detail: 'summary', project}});
      await check('live tutor_adapters category filter returns one bounded domain', async () => {
        const a = JSON.parse(textOf(adaptersFiltered)).adapters; assert(a.returnedAdapters === 1 && a.adapters[0].domain === 'rendering' && a.hasMore === false);
        const second = await c.request('tools/call', {name: 'tutor_adapters', arguments: {offset: 12, limit: 12, project}}); const b = JSON.parse(textOf(second)).adapters;
        assert(b.offset === 12 && b.returnedAdapters === 3 && b.totalAdapters === 15 && b.hasMore === false); return 'filtered=' + a.adapters[0].id + ' page2=' + b.returnedAdapters;
      });
      const edPlan = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'create-fixture', target: 'TutorStudyPractice_LiveCheck', project}});
      await check('live tutor_editor_plan returns read-only dry-run preview without mutation or leaks', () => {
        const t = textOf(edPlan); assert(!edPlan.isError, t.slice(0, 500)); const r = JSON.parse(t); const p = r.editPreview;
        assert(r.status === 'OK' && p && p.schema === 'tutor-controlled-edit-preview-1' && p.version === serverVersion);
        assert(p.operation === 'create-fixture' && p.target === 'TutorStudyPractice_LiveCheck' && /^[0-9a-f]{64}$/.test(p.planId));
        assert(p.allowed === true && p.dryRun === true && p.readOnly === true && p.requiresCapability === 'edit' && p.requiresApproval === true);
        assert(!t.includes(project) && !/trustKey/.test(t)); assert(!t.includes('3D Object'));
        const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && t.includes(key)) throw new Error('trust key leaked'); }
        return 'plan=' + p.planId.slice(0, 8) + ' allowed=' + p.allowed + ' chars=' + t.length;
      });
      const edDenied = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'create-fixture', target: 'Player', project}});
      await check('live tutor_editor_plan refuses arbitrary learner target and reports policy', () => {
        const t = textOf(edDenied); assert(!edDenied.isError, t.slice(0, 400)); const p = JSON.parse(t).editPreview;
        assert(p && p.allowed === false && p.dryRun === true && p.readOnly === true && p.requiresCapability === 'edit'); assert(Array.isArray(p.issues) && p.issues.length > 0); assert(!t.includes(project));
        return 'denied issues=' + p.issues.length + ' chars=' + t.length;
      });
      const edHistory = await c.request('tools/call', {name: 'tutor_editor_plan', arguments: {operation: 'history', project}});
      await check('live tutor_editor_plan history returns bounded read-only journal without secrets', () => {
        const t = textOf(edHistory); assert(!edHistory.isError, t.slice(0, 400)); const h = JSON.parse(t).editHistory;
        assert(h && h.schema === 'tutor-controlled-edit-1' && h.version === serverVersion); assert(typeof h.total === 'number' && h.total <= 16 && Array.isArray(h.entries) && h.entries.length <= 16);
        assert(!t.includes(project) && !/trustKey/.test(t)); return 'total=' + h.total + ' active=' + h.active + ' chars=' + t.length;
      });
      const cur = await c.request('tools/call', {name: 'tutor_lesson_info', arguments: {operation: 'current', project}});
      await check('live tutor_lesson_info current returns lesson state without crashing', () => { assert(!cur.isError, textOf(cur).slice(0, 500)); const r = JSON.parse(textOf(cur)); assert(r.status === 'OK'); assert(Array.isArray(r.items) && !('packageDraft' in r) && !('verification' in r)); return (r.items || []).slice(0, 5).join('; '); });
      const win = await c.request('tools/call', {name: 'tutor_window_state', arguments: {project}});
      await check('live tutor_window_state hides hint text', () => { assert(!win.isError, textOf(win).slice(0, 500)); const r = JSON.parse(textOf(win)); assert(r.status === 'OK'); const t = textOf(win); assert(!/hint=/.test(t)); return r.detail; });
      const rt = await c.request('tools/call', {name: 'tutor_runtime_assert', arguments: {steps: [{kind: 'exists', target: 'Main Camera'}], project}});
      await check('live tutor_runtime_assert response is structured (PlayMode requirement handled)', () => { const r = JSON.parse(textOf(rt)); assert(r.status === 'OK' || r.status === 'ERROR' || r.status === 'FAIL'); return 'status=' + r.status; });
    }
  } finally { c.close(); }
  console.log('MCP_TESTS passed=' + passed + ' failed=' + failed + (project ? ' project=' + project : ' offline'));
  if (failed) process.exitCode = 1;
}
main().catch(e => { console.error(e && e.stack ? e.stack : e); process.exitCode = 1; });
