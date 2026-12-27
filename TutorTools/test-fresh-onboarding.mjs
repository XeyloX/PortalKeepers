#!/usr/bin/env node
// Simulates a fresh AI conversation: no prior project knowledge, only MCP
// initialize instructions and progressive guide calls. Internal harness only;
// not a substitute for independent human/new-user acceptance (UX10/D09/A10).
import path from 'node:path';
import fs from 'node:fs';
import crypto from 'node:crypto';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const argv = process.argv.slice(2);
function opt(name, fallback) { const flag = name.startsWith('--') ? name : '--' + name; const i = argv.indexOf(flag); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : fallback; }
const project = opt('--project', '');
const server = opt('--server', path.join(here, 'tutor-mcp.mjs'));
const session = crypto.randomUUID();
let passed = 0, failed = 0;
function check(name, fn) { try { const v = fn(); if (v === false) throw new Error('false'); passed++; console.log('PASS ' + name + (typeof v === 'string' ? ' :: ' + v : '')); } catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.message ? e.message : e)); } }

class C {
  constructor() {
    this.p = spawn(process.execPath, [server, ...(project ? ['--project', project] : [])], {cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true});
    this.id = 1; this.pending = new Map(); this.buf = '';
    this.p.stdout.setEncoding('utf8');
    this.p.stdout.on('data', d => { this.buf += d; let i; while ((i = this.buf.indexOf('\n')) >= 0) { const l = this.buf.slice(0, i).trim(); this.buf = this.buf.slice(i + 1); if (!l) continue; let m; try { m = JSON.parse(l); } catch { continue; } const q = this.pending.get(m.id); if (q) { this.pending.delete(m.id); m.error ? q.reject(new Error(m.error.message)) : q.resolve(m.result); } } });
  }
  req(method, params = {}) { const id = this.id++; return new Promise((resolve, reject) => { this.pending.set(id, {resolve, reject}); this.p.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n'); }); }
  notify(method, params = {}) { this.p.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  close() { try { this.p.stdin.end(); } catch {} try { this.p.kill(); } catch {} }
}
const text = r => (r.content || []).map(c => c.text || '').join('\n');
function liveTrustKey(file) {
  try {
    const data = JSON.parse(fs.readFileSync(file, 'utf8'));
    if (typeof data.trustKey === 'string') return data.trustKey;
    if (Array.isArray(data.clients) && data.clients[0] && typeof data.clients[0].trustKey === 'string') return data.clients[0].trustKey;
  } catch {}
  return '';
}

const c = new C();
let transcriptChars = 0;
try {
  const init = await c.req('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'fresh-conversation-' + session.slice(0, 8), version: '1.0.0'}});
  c.notify('notifications/initialized');
  const initChars = JSON.stringify(init).length;
  transcriptChars += initChars;
  check('initialize supplies first-run onboarding without prior context', () => {
    if (!init.instructions.includes('tutor_status') || !init.instructions.includes('tutor_guide') || !init.instructions.includes('approved=true') || !init.instructions.includes('tutor_client_setup')) throw new Error('instructions missing onboarding, client setup or permission boundaries');
    if (!init.instructions.includes('teaching-guide') || !/style/i.test(init.instructions) || !/advisory/i.test(init.instructions)) throw new Error('instructions missing deeper teaching guide or advisory style discovery');
    return 'instructionsChars=' + init.instructions.length;
  });
  const onboarding = await c.req('tools/call', {name: 'tutor_onboarding', arguments: project ? {project} : {}});
  const onboardingText = text(onboarding);
  const minimumOnboardingChars = initChars + onboardingText.length;
  const minimumOnboardingTokens = Math.ceil(minimumOnboardingChars / 4);
  transcriptChars += onboardingText.length;
  check('minimal onboarding fits compact token budget', () => {
    if (onboarding.isError) throw new Error(onboardingText.slice(0, 200));
    const j = JSON.parse(onboardingText);
    if (j.schema !== 'tutor-onboarding-1' || j.readOnlyFirst !== true || !Array.isArray(j.steps) || j.steps.length !== 4 || !Array.isArray(j.tools) || j.tools.length > 8) throw new Error('onboarding schema/steps/tools invalid');
    if (!/approved=true/.test(j.approvalRule || '') || !j.privacy) throw new Error('approval/privacy guidance missing');
    if (!j.resources.includes('tutor://docs/teaching-guide') || !j.resources.includes('tutor://docs/index')) throw new Error('deeper teaching guide resource missing from onboarding');
    if (!j.prompts.includes('resume_tutor_session') || !j.prompts.includes('author_tutor_guidance')) throw new Error('resume/authoring prompts missing from onboarding');
    if (minimumOnboardingTokens > 2000) throw new Error('minimum onboarding exceeds 2000 tokens: ' + minimumOnboardingTokens);
    if (project && onboardingText.includes(project)) throw new Error('onboarding leaks absolute project path');
    return 'minimalChars=' + minimumOnboardingChars + ' minimalTokens=' + minimumOnboardingTokens + ' onboardingChars=' + onboardingText.length;
  });
  check('onboarding exposes supported client setup with read-only-first boundaries', () => {
    const j = JSON.parse(onboardingText);
    const expectedClients = ['claude-desktop', 'claude-code', 'cursor', 'vscode', 'windsurf', 'opencode', 'codex', 'gemini-cli', 'generic-stdio'];
    const setup = j.clientSetup || {};
    if (JSON.stringify(setup.supportedClients) !== JSON.stringify(expectedClients)) throw new Error('client setup supportedClients mismatch: ' + JSON.stringify(setup.supportedClients));
    if (setup.tool !== 'tutor_client_setup' || !j.tools.includes('tutor_client_setup')) throw new Error('client setup tool not discoverable');
    if (JSON.stringify(setup.readOnly) !== JSON.stringify(['discover', 'plan', 'validate'])) throw new Error('read-only setup operations missing');
    if (JSON.stringify(setup.writeRequires) !== JSON.stringify(['--allow-config-write', 'approved=true'])) throw new Error('write approval boundaries missing');
    if (setup.commandConfigured !== 'claude-code' || setup.portableTemplate !== 'generic-stdio') throw new Error('client-specific setup notes missing');
    if (!init.instructions.includes(expectedClients[0]) || !expectedClients.slice(1).every(x => init.instructions.includes(x))) throw new Error('initialize instructions omit supported client names');
    return 'clients=' + setup.supportedClients.length + ' readOnly=' + setup.readOnly.join('/');
  });
  const status = await c.req('tools/call', {name: 'tutor_status', arguments: project ? {project} : {}});
  transcriptChars += text(status).length;
  check('fresh model can discover live status and dynamic capabilities', () => {
    if (status.isError) throw new Error(text(status).slice(0, 300));
    const s = JSON.parse(text(status));
    if (!s.tools?.includes('tutor_inspect') || !s.tools?.includes('tutor_guide')) throw new Error('tool discovery incomplete');
    if (!s.resources?.includes('tutor://docs/teaching-guide') || !s.prompts?.includes('author_tutor_guidance')) throw new Error('deeper guide/advisory prompt not discoverable from compact status');
    if (!s.bridge || !['healthy', 'ok', 'unavailable'].includes(s.bridge.health)) throw new Error('bridge health missing');
    return 'bridgeHealth=' + s.bridge.health + ' version=' + s.server.version;
  });
  const guide = await c.req('tools/call', {name: 'tutor_guide', arguments: {topic: 'quickstart', depth: 'summary'}});
  transcriptChars += text(guide).length;
  check('progressive quickstart stays concise and actionable', () => {
    const t = text(guide); if (guide.isError) throw new Error(t.slice(0, 200));
    if (t.length > 1600 || !t.includes('tutor_status') || !t.includes('approved=true')) throw new Error('guide missing onboarding or too large: ' + t.length);
    return 'chars=' + t.length;
  });
  const teachingGuide = await c.req('tools/call', {name: 'tutor_guide', arguments: {topic: 'teaching-guide', depth: 'summary', style: {format: 'short checklist', tone: 'plain and encouraging'}}});
  transcriptChars += text(teachingGuide).length;
  check('fresh tools-only session can discover concise deeper guide and advisory style', () => {
    const t = text(teachingGuide); if (teachingGuide.isError) throw new Error(t.slice(0, 200));
    if (t.length > 2400 || !t.includes('evidence') || !t.includes('teaching-guide')) throw new Error('deeper guide summary missing hooks or too large: ' + t.length);
    if (!t.includes('Advisory presentation preferences (user-customizable; not enforced):') || !t.includes('tone=plain and encouraging') || !/does not enforce pedagogy/i.test(t)) throw new Error('advisory style block missing from fresh guide output');
    return 'styledGuideChars=' + t.length;
  });
  const fallback = await c.req('tools/call', {name: 'tutor_guide', arguments: {topic: 'fallback', depth: 'summary'}});
  transcriptChars += text(fallback).length;
  check('fallback instructions exist for partial/no-MCP clients', () => {
    const t = text(fallback); if (fallback.isError || !t.includes('bridge.mjs') || !/fallback/i.test(t)) throw new Error('fallback guide incomplete');
    return 'chars=' + t.length;
  });
  let environment=null, context=null, plan=null;
  if (project) {
    context = await c.req('tools/call', {name: 'tutor_context', arguments: {project}});
    transcriptChars += text(context).length;
    check('fresh session can start or resume from bounded revisioned context', () => {
      const t = text(context); if (context.isError) throw new Error(t.slice(0, 300));
      const j = JSON.parse(t); if (j.schema !== 'tutor-context-1' || !/^[0-9a-f]{24}$/.test(j.revision || '')) throw new Error('context schema/revision missing');
      if (!Array.isArray(j.sections) || j.sections.length !== 6) throw new Error('context sections missing');
      if (j.sections.some(x => x.facts.length > 24)) throw new Error('context facts exceed bound');
      if (t.includes('3D Object') || t.includes(project)) throw new Error('context leaks hint or absolute path');
      return 'revision=' + j.revision.slice(0, 8) + ' sections=' + j.sections.length + ' chars=' + t.length;
    });
    environment = await c.req('tools/call', {name: 'tutor_environment', arguments: {project}});
    transcriptChars += text(environment).length;
    check('fresh session can read environment diagnostics without secrets', () => {
      const t = text(environment); if (environment.isError) throw new Error(t.slice(0, 300));
      const j = JSON.parse(t); if (!j.environment || j.environment.schema !== 'tutor-environment-1') throw new Error('environment schema missing');
      if (!Array.isArray(j.environment.checks) || !j.environment.checks.length) throw new Error('checks missing');
      return 'checks=' + j.environment.checks.length + ' bridgeFresh=' + j.environment.bridgeFresh;
    });
  }
  if (project) {
    plan = await c.req('tools/call', {name: 'tutor_teaching_plan', arguments: {mode: 'diagnostic', assistanceLevel: 2, project}});
    transcriptChars += text(plan).length;
    check('fresh session can request bounded read-only adaptive teaching guidance', () => {
      const t = text(plan); if (plan.isError) throw new Error(t.slice(0, 300));
      const j = JSON.parse(t); const p = j.teaching; if (!p || p.schema !== 'tutor-teaching-plan-1') throw new Error('teaching plan schema missing');
      if (!p.readOnly || p.automaticProgressMutation !== false || p.hint.rawHintDisclosed !== false || !p.hint.redacted) throw new Error('teaching safety boundary missing');
      if (t.includes('3D Object') || t.includes(project)) throw new Error('teaching plan leaks hint or absolute path');
      return 'level=' + p.assistanceLevel + ' classification=' + p.classification + ' chars=' + t.length;
    });
  }
  const lesson = await c.req('tools/call', {name: 'tutor_lesson_info', arguments: {operation: 'current', project}});
  transcriptChars += text(lesson).length;
  check('fresh session can read current lesson state or structured error', () => {
    const t = text(lesson); if (!t) throw new Error('empty lesson result');
    if (!lesson.isError) { const j = JSON.parse(t); if (j.status !== 'OK') throw new Error('unexpected status ' + j.status); return (j.items || []).slice(0, 4).join('; '); }
    return 'structuredError';
  });
  const secrets = JSON.stringify([init, onboarding, status, guide, fallback, lesson, environment, context, plan]);
  check('onboarding transcript never exposes a trust key', () => {
    if (/"trustKey"\s*:\s*"[A-Za-z0-9+/=_-]{8,}"/.test(secrets)) throw new Error('trustKey field with value in onboarding output');
    if (/\btrustKey\s*[:=]\s*[0-9a-f]{32,}/i.test(secrets)) throw new Error('trustKey assignment in onboarding output');
    if (project) { const tp = path.join(project, 'UserSettings', 'TutorStudy', 'trust.json'); if (fs.existsSync(tp)) { const key = liveTrustKey(tp); if (key && secrets.includes(key)) throw new Error('live trust key leaked into onboarding transcript'); } }
    return 'clean';
  });
  check('full acceptance transcript remains bounded and minimal onboarding stays small', () => {
    // Live bridge replies include bounded live context, lesson and teaching
    // plan payloads; offline fixtures use compact synthetic replies.
    const transcriptLimit = project ? 64000 : 40000;
    if (transcriptChars > transcriptLimit) throw new Error('full acceptance transcript too large: ' + transcriptChars + ' (limit ' + transcriptLimit + ')');
    if (minimumOnboardingTokens > 2000) throw new Error('minimal onboarding too large: ' + minimumOnboardingTokens);
    return 'acceptanceTranscriptChars=' + transcriptChars + ' estimatedTokens=' + Math.ceil(transcriptChars / 4) + ' minimalOnboardingChars=' + minimumOnboardingChars + ' minimalOnboardingTokens=' + minimumOnboardingTokens;
  });
} catch (e) { failed++; console.log('FAIL harness :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 2).join(' | ') : e)); }
finally { c.close(); }
console.log('FRESH_ONBOARDING ' + (failed ? 'FAILED' : 'PASSED') + ' passed=' + passed + ' failed=' + failed + ' session=' + session + (project ? ' liveProject=yes' : ' offline'));
if (failed) process.exit(1);
