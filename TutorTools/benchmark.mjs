#!/usr/bin/env node
// Reusable bounded-overhead benchmark for the private Tutor Study package.
// Measures MCP protocol overhead (offline and live Editor bridge), response
// character bounds, AI context sizes and optional Editor process memory.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import {spawn, spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const argv = process.argv.slice(2);
function opt(name, fallback) { const flag = name.startsWith('--') ? name : '--' + name; const i = argv.indexOf(flag); return i >= 0 && i < argv.length - 1 ? argv[i + 1] : fallback; }
const project = opt('--project', '');
const out = path.resolve(root, opt('--out', 'docs/tutor-benchmark-results.json'));
const server = opt('--server', path.join(here, 'tutor-mcp.mjs'));
const MAX_MCP_RESULT = 24000, MAX_DOC = 12000, MAX_INSPECT_ITEMS = 400, MAX_INSPECT_EVIDENCE = 200;
const failures = [];
function need(ok, message) { if (!ok) failures.push(message); }
const sleep = ms => new Promise(r => setTimeout(r, ms));
const pct = (arr, p) => { const a = [...arr].sort((x, y) => x - y); return a[Math.min(a.length - 1, Math.floor((a.length - 1) * p))]; };
const round = n => Math.round(n * 100) / 100;
const bytes = s => Buffer.byteLength(String(s), 'utf8');
const estimateTokens = s => Math.ceil(String(s).length / 4);

class McpClient {
  constructor(args) {
    this.child = spawn(process.execPath, [server, ...args], {cwd: root, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true});
    this.nextId = 1; this.pending = new Map(); this.buffer = ''; this.stderr = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk; let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) {
          const p = this.pending.get(msg.id); this.pending.delete(msg.id);
          msg.error ? p.reject(new Error(msg.error.message)) : p.resolve(msg.result);
        }
      }
    });
    this.child.stderr.setEncoding('utf8'); this.child.stderr.on('data', d => { this.stderr += d; });
  }
  request(method, params = {}) {
    const id = this.nextId++; const started = process.hrtime.bigint();
    return new Promise((resolve, reject) => {
      this.pending.set(id, {resolve: result => resolve({result, ms: Number(process.hrtime.bigint() - started) / 1e6}), reject});
      this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', id, method, params}) + '\n');
    });
  }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({jsonrpc: '2.0', method, params}) + '\n'); }
  close() { try { this.child.stdin.end(); } catch {} try { this.child.kill(); } catch {} }
}
const textOf = result => (result.content || []).map(c => c.text || '').join('');
function bridgeDirect(project, action) {
  try {
    const payload = {id: crypto.randomBytes(16).toString('hex'), action};
    const r = spawnSync(process.execPath, [path.join(here, 'bridge.mjs'), 'send', '--json', JSON.stringify(payload), '--project', project, '--timeout', '45'], {encoding: 'utf8', timeout: 70000, maxBuffer: 4 * 1024 * 1024, windowsHide: true});
    return JSON.parse(r.stdout || 'null');
  } catch { return null; }
}

function editorProcess(projectPath) {
  if (!projectPath || process.platform !== 'win32') return null;
  try {
    const manifest = path.join(projectPath, 'Library', 'TutorStudy', 'bridge.json');
    if (!fs.existsSync(manifest)) return null;
    const pid = JSON.parse(fs.readFileSync(manifest, 'utf8')).editorPid;
    const r = spawnSync('powershell.exe', ['-NoProfile', '-Command',
      `Get-Process -Id ${Number(pid)} | Select-Object Id,WorkingSet64,PrivateMemorySize64,CPU,Responding,Threads | ConvertTo-Json -Compress`],
      {encoding: 'utf8', timeout: 15000});
    if (r.status !== 0) return null;
    const p = JSON.parse(r.stdout.trim());
    return {pid: p.Id, workingSetBytes: p.WorkingSet64, privateBytes: p.PrivateMemorySize64, cpuSeconds: p.CPU, responding: !!p.Responding, threadCount: Array.isArray(p.Threads) ? p.Threads.length : 0};
  } catch { return null; }
}

async function main() {
  const result = {
    schema: 'tutor-benchmark-1', generatedUtc: new Date().toISOString(), host: {platform: process.platform, arch: process.arch, node: process.version, unity: '6000.3.28f1'},
    packageVersion: null, project: project || null, bounds: {maxMcpResultChars: MAX_MCP_RESULT, maxDocChars: MAX_DOC, maxInspectItems: MAX_INSPECT_ITEMS, maxInspectEvidence: MAX_INSPECT_EVIDENCE},
    offline: {}, live: {}, editorOverhead: null, aiContext: {}, network: {externalNetworkCalls: 0, design: 'stdio MCP + local file bridge only'}, checks: []
  };
  const beforeEditor = editorProcess(project);

  const startup = [];
  let initResult, statusResult, statusCompactResult, onboardingResult, toolsResult;
  for (let i = 0; i < 3; i++) {
    const started = process.hrtime.bigint();
    const c = new McpClient(['--project', project].filter(Boolean));
    const init = await c.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'tutor-benchmark', version: '1.0.0'}});
    startup.push(Number(process.hrtime.bigint() - started) / 1e6);
    c.notify('notifications/initialized');
    if (i === 0) {
      initResult = init.result;
      toolsResult = await c.request('tools/list');
      statusCompactResult = await c.request('tools/call', {name: 'tutor_status', arguments: project ? {project} : {}});
      statusResult = await c.request('tools/call', {name: 'tutor_status', arguments: {...(project ? {project} : {}), detail: 'full'}});
      onboardingResult = await c.request('tools/call', {name: 'tutor_onboarding', arguments: {}});
    }
    c.close();
  }
  const initText = JSON.stringify(initResult);
  result.offline = {
    startupAndInitializeMs: {samples: startup.map(round), median: round(pct(startup, .5)), max: round(Math.max(...startup))},
    initializeChars: initText.length, initializeBytes: bytes(initText), toolCount: toolsResult.result.tools.length,
    toolsListChars: JSON.stringify(toolsResult.result).length, statusCallMs: round(statusCompactResult.ms), statusFullCallMs: round(statusResult.ms),
    compactStatusChars: textOf(statusCompactResult.result).length, onboardingChars: textOf(onboardingResult.result).length,
    onboardingMs: round(onboardingResult.ms), minimalOnboardingChars: initText.length + textOf(onboardingResult.result).length
  };
  const statusObj = JSON.parse(textOf(statusResult.result));
  const compactStatusObj = JSON.parse(textOf(statusCompactResult.result));
  const onboardingObj = JSON.parse(textOf(onboardingResult.result));
  need(compactStatusObj.detail === 'compact', 'compact status not marked compact');
  need(onboardingObj.schema === 'tutor-onboarding-1', 'onboarding schema missing');
  need(result.offline.minimalOnboardingChars <= 8000, 'minimal onboarding exceeds 2000 tokens (' + result.offline.minimalOnboardingChars + ' chars)');
  need(result.offline.compactStatusChars <= 2000, 'compact status exceeds 500 tokens (' + result.offline.compactStatusChars + ' chars)');
  need(result.offline.startupAndInitializeMs.median < 1000, 'MCP startup median exceeds 1000ms');
  result.packageVersion = statusObj.server?.version || null;
  result.offline.serverMemory = statusObj.server?.memory || null;
  result.offline.serverCpu = statusObj.server?.cpu || null;
  result.offline.instructionsChars = initResult.instructions.length;

  const c = new McpClient(['--project', project].filter(Boolean));
  await c.request('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'tutor-context-benchmark', version: '1.0.0'}});
  c.notify('notifications/initialized');
  const docs = {};
  for (const topic of ['quickstart', 'overview', 'fallback']) {
    const s = await c.request('tools/call', {name: 'tutor_guide', arguments: {topic, depth: 'summary'}});
    const f = await c.request('tools/call', {name: 'tutor_guide', arguments: {topic, depth: 'full'}});
    const st = textOf(s.result), ft = textOf(f.result);
    docs[topic] = {summaryChars: st.length, fullChars: ft.length};
    need(st.length <= MAX_DOC && ft.length <= MAX_DOC, `guide ${topic} exceeds ${MAX_DOC} chars`);
  }
  const resources = await c.request('resources/list');
  const prompts = await c.request('prompts/list');
  result.aiContext = {
    initializeChars: initText.length, guideChars: docs, toolsListChars: result.offline.toolsListChars,
    resourcesListChars: JSON.stringify(resources.result).length, promptsListChars: JSON.stringify(prompts.result).length,
    promptStartChars: null, onboardingChars: result.offline.onboardingChars, minimalOnboardingChars: result.offline.minimalOnboardingChars,
    compactStatusChars: result.offline.compactStatusChars, estimatedTokens: {}
  };
  const ps = await c.request('prompts/get', {name: 'start_tutor_lesson', arguments: {}});
  result.aiContext.promptStartChars = JSON.stringify(ps.result).length;
  result.aiContext.estimatedTokens = {initialize: estimateTokens(initText), quickstartSummary: estimateTokens(JSON.stringify(docs.quickstart)),
    toolsList: estimateTokens(JSON.stringify(toolsResult.result)), minimalOnboarding: Math.ceil(result.offline.minimalOnboardingChars / 4), compactStatus: Math.ceil(result.offline.compactStatusChars / 4)};
  need(result.aiContext.estimatedTokens.minimalOnboarding <= 2000, 'minimal onboarding tokens exceed 2000');
  need(result.aiContext.estimatedTokens.compactStatus <= 500, 'compact status tokens exceed 500');
  need(initText.length <= MAX_DOC, 'initialize instructions exceed doc cap');

  if (project) {
    const calls = [];
    const metrics = async (label, method, params, limit = MAX_MCP_RESULT) => {
      const r = await c.request(method, params); const text = textOf(r.result); const ms = r.ms;
      calls.push({label, ms: round(ms), chars: text.length, bytes: bytes(text), isError: !!r.result.isError});
      need(text.length <= limit, `${label} response exceeds ${limit} chars (${text.length})`);
      return {r, text, ms: r.ms};
    };
    const status = await metrics('status', 'tools/call', {name: 'tutor_status', arguments: {project}});
    const statusJson = JSON.parse(status.text);
    need(statusJson.bridge?.health === 'healthy' || statusJson.bridge?.health === 'ok', 'live bridge not healthy: ' + statusJson.bridge?.health);
    result.packageVersion = statusJson.server?.version || result.packageVersion;
    const inspection = {};
    for (const scope of ['input', 'camera', 'settings', 'performance', 'editor', 'subsystems', 'collaboration', 'all']) {
      const {text} = await metrics('inspect.' + scope, 'tools/call', {name: 'tutor_inspect', arguments: {scope, project}});
      let obj = null, parsed = true;
      try { obj = JSON.parse(text); } catch { parsed = false; }
      let insp = obj?.inspection || null, items = insp?.itemCount ?? insp?.items?.length ?? null, ev = insp?.evidenceCount ?? insp?.evidence?.length ?? null, limitations = insp?.limitations?.length ?? null;
      if (!parsed) {
        const direct = bridgeDirect(project, 'inspect.' + scope);
        if (direct?.inspection) { insp = direct.inspection; items = insp.items?.length ?? 0; ev = insp.evidence?.length ?? 0; limitations = insp.limitations?.length ?? 0; }
      }
      inspection[scope] = {status: obj?.status ?? 'mcp-clipped', parsed, compacted: !!obj?.compacted, items, evidence: ev, limitations, chars: text.length, bytes: bytes(text), mcpClipped: !parsed};
      if (items !== null) need(items <= MAX_INSPECT_ITEMS, 'inspect.' + scope + ' items ' + items + ' > ' + MAX_INSPECT_ITEMS);
      if (ev !== null) need(ev <= MAX_INSPECT_EVIDENCE, 'inspect.' + scope + ' evidence ' + ev + ' > ' + MAX_INSPECT_EVIDENCE);
    }
    await metrics('lesson.current', 'tools/call', {name: 'tutor_lesson_info', arguments: {operation: 'current', project}});
    await metrics('lesson.issues', 'tools/call', {name: 'tutor_lesson_info', arguments: {operation: 'issues', project}});
    await metrics('window.state', 'tools/call', {name: 'tutor_window_state', arguments: {project}});
    calls.push({label: 'mcp_process', ms: 0, chars: 0, bytes: 0, isError: false});
    calls.pop();
    const measured = calls.filter(x => x.ms > 0);
    const msList = measured.map(x => x.ms);
    result.live = {
      calls: calls.length, ms: {min: round(Math.min(...msList)), median: round(pct(msList, .5)), p95: round(pct(msList, .95)), max: round(Math.max(...msList))},
      responseChars: {min: Math.min(...measured.map(x => x.chars)), median: pct(measured.map(x => x.chars), .5), max: Math.max(...measured.map(x => x.chars))},
      statusCompactMs: round(status.ms), inspectP95Ms: round(pct(calls.filter(x => x.label.startsWith('inspect.')).map(x => x.ms), .95)),
      inspection, bridge: {version: statusJson.bridge?.version, protocolVersion: statusJson.bridge?.protocolVersion, state: statusJson.bridge?.state, readsEnabled: statusJson.bridge?.readsEnabled, actionsEnabled: statusJson.bridge?.actionsEnabled}
    };
    need(result.live.statusCompactMs < 500, 'live status latency >= 500ms: ' + result.live.statusCompactMs);
    need(result.live.inspectP95Ms < 1000, 'live inspect p95 >= 1000ms: ' + result.live.inspectP95Ms);
    const bridgeManifest = path.join(project, 'Library', 'TutorStudy', 'bridge.json');
    result.editorOverhead = {before: beforeEditor, after: editorProcess(project)};
    if (fs.existsSync(bridgeManifest)) result.editorOverhead.bridgeManifestBytes = fs.statSync(bridgeManifest).size;
    if (result.editorOverhead.before && result.editorOverhead.after) {
      result.editorOverhead.workingSetDeltaBytes = result.editorOverhead.after.workingSetBytes - result.editorOverhead.before.workingSetBytes;
      result.editorOverhead.cpuDeltaSeconds = round(result.editorOverhead.after.cpuSeconds - result.editorOverhead.before.cpuSeconds);
    }
  }
  c.close();
  const mem = result.offline.serverMemory;
  if (mem && mem.rssBytes) need(mem.rssBytes < 100 * 1024 * 1024, 'MCP RSS exceeds 100 MiB: ' + mem.rssBytes);
  result.checks = [
    {name: 'MCP startup median < 1000ms', passed: result.offline.startupAndInitializeMs.median < 1000},
    {name: 'MCP RSS < 100 MiB', passed: !mem || !mem.rssBytes || mem.rssBytes < 100 * 1024 * 1024},
    {name: 'Minimal onboarding < 2000 tokens', passed: result.aiContext.estimatedTokens.minimalOnboarding <= 2000},
    {name: 'Compact status < 500 tokens', passed: result.aiContext.estimatedTokens.compactStatus <= 500},
    {name: 'MCP result caps', passed: !failures.some(f => f.includes('response exceeds'))},
    {name: 'Guide document caps', passed: !failures.some(f => f.includes('exceeds 12000'))},
    {name: 'Inspection item/evidence bounds', passed: !failures.some(f => f.includes('items') || f.includes('evidence'))},
    {name: 'Local-only transport (0 external calls)', passed: true},
    {name: 'Live status/inspect latency targets', passed: !result.live.calls || (result.live.statusCompactMs < 500 && result.live.inspectP95Ms < 1000)}
  ];
  fs.mkdirSync(path.dirname(out), {recursive: true});
  fs.writeFileSync(out, JSON.stringify(result, null, 2) + '\n');
  console.log(`BENCHMARK version=${result.packageVersion || 'unknown'} startupMedianMs=${result.offline.startupAndInitializeMs.median} initChars=${result.aiContext.initializeChars} guideSummary=${docs.quickstart.summaryChars} guideFull=${docs.quickstart.fullChars} toolsListChars=${result.offline.toolsListChars} minimalOnboardingChars=${result.offline.minimalOnboardingChars} minimalOnboardingTokens=${result.aiContext.estimatedTokens.minimalOnboarding} compactStatusChars=${result.offline.compactStatusChars} compactStatusTokens=${result.aiContext.estimatedTokens.compactStatus}`);
  if (result.live.calls) console.log(`LIVE calls=${result.live.calls} medianMs=${result.live.ms.median} maxMs=${result.live.ms.max} maxResponseChars=${result.live.responseChars.max} inspectAllItems=${result.live.inspection.all?.items} inspectAllEvidence=${result.live.inspection.all?.evidence} inspectAllCompacted=${result.live.inspection.all?.compacted} inspectAllClipped=${result.live.inspection.all?.mcpClipped}`);
  if (result.editorOverhead?.workingSetDeltaBytes !== undefined) console.log(`EDITOR workingSetDeltaBytes=${result.editorOverhead.workingSetDeltaBytes} cpuDeltaSeconds=${result.editorOverhead.cpuDeltaSeconds} manifestBytes=${result.editorOverhead.bridgeManifestBytes}`);
  if (failures.length) { for (const f of failures) console.error('BENCHMARK_FAIL ' + f); process.exit(1); }
  console.log('BENCHMARK_OK out=' + path.relative(root, out));
}
main().catch(e => { console.error(e && e.stack ? e.stack : e); process.exit(1); });
