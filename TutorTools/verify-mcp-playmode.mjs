#!/usr/bin/env node
// Dedicated-MCP-driven Play Mode acceptance harness for Tutor Study (v1.37).
// Creates a disposable fixture-only Unity project from the release archive,
// launches a fixture Editor that enters Play Mode, and drives real virtual
// keyboard/mouse, gamepad and touch sequences plus runtime assertions and
// cancellation through the dedicated tutor-mcp.mjs stdio server (JSON-RPC).
// Never uses the shared project, shared Editor, OS input capture or physical
// hardware observation. Live mode requires explicit --approved.
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import crypto from 'node:crypto';
import zlib from 'node:zlib';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';
import {
  BRIDGE_PROTOCOL, EVIDENCE_SCHEMA, sha256Hex, redactSecret, containsSecret, sanitizeForEvidence,
  withTimeout, classifyTimeout, classifyMcpResult, parseMcpResult,
  validateInputRequestControls, validateTaskControls,
  verifyInputSequenceResult, verifyCancellationResult, verifyRuntimeAssertResult,
  verifyStatusResult, verifyTaskResult, verifyFixtureResultText, summarizeAcceptanceRun
} from './mcp-playmode-core.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf(name);
  if (i < 0) return fallback;
  if (i + 1 >= args.length) { console.error(name + ' requires a value'); process.exit(2); }
  return args[i + 1];
};
const has = name => args.includes(name);

if (has('--help') || has('-h')) {
  console.log(`Usage: node TutorTools/verify-mcp-playmode.mjs --approved [options]

Dedicated-MCP-driven Play Mode acceptance in a disposable fixture-only Unity project.
Never targets the primary checkout, shared sandbox, another project or OS/physical input.

Required for live execution:
  --approved               Explicit scope/approval to create a disposable project, enter its
                           fixture Play Mode and send approved virtual input through MCP.

Options:
  --unity <path>           Unity Editor executable (default: UNITY_PATH or Hub for ProjectVersion)
  --archive <path>         Package tarball (default: release matching package.mjs version)
  --work <dir>             Parent directory for the disposable fixture project (default: temp)
  --evidence <dir>         Directory for sanitized acceptance summary and transcript
  --startup-timeout-ms <n> Max wait for fixture ready marker (default: 300000)
  --fixture-timeout-seconds<n> Fixture watchdog seconds passed to Editor (default: 300)
  --keep                   Keep the disposable fixture project after a successful run
  --help                   Show this help (no Unity launch)

Offline tests for classification, timeouts, controls and negative cases:
  node TutorTools/test-mcp-playmode.mjs`);
  process.exit(0);
}

if (!has('--approved')) {
  console.error('Refusing live MCP Play Mode acceptance: pass --approved only after explicit scope/approval. No Unity project was created and no Editor was launched.');
  process.exit(2);
}

const packageSource = fs.readFileSync(path.join(root, 'TutorTools/package.mjs'), 'utf8');
const packageVersion = (packageSource.match(/version:\s*'([^']+)'/) || [])[1];
assert(packageVersion, 'Could not read package version from TutorTools/package.mjs');
const projectVersionFile = fs.readFileSync(path.join(root, 'ProjectSettings/ProjectVersion.txt'), 'utf8');
const editorVersion = (projectVersionFile.match(/^m_EditorVersion:\s*(\S+)/m) || [])[1];
assert(editorVersion, 'Could not read Editor version from ProjectSettings/ProjectVersion.txt');

function archivePackage(file) {
  try {
    const tar = zlib.gunzipSync(fs.readFileSync(file));
    let offset = 0;
    while (offset + 512 <= tar.length) {
      const header = tar.subarray(offset, offset + 512);
      if (header.every(b => b === 0)) break;
      const name = header.subarray(0, 100).toString('utf8').replace(/\0.*$/s, '').trim();
      const size = parseInt(header.subarray(124, 136).toString('ascii').replace(/\0.*$/s, '').trim() || '0', 8);
      if (!Number.isFinite(size) || size < 0) break;
      const bodyStart = offset + 512;
      if (name === 'package/package.json' || name === 'package.json') {
        const pkg = JSON.parse(tar.subarray(bodyStart, bodyStart + size).toString('utf8'));
        return { name: pkg.name, version: pkg.version };
      }
      offset = bodyStart + Math.ceil(size / 512) * 512;
    }
  } catch { }
  return null;
}

const archive = path.resolve(option('--archive', path.join('TutorTools/Releases', `com.tutorstudy.editor-${packageVersion}.tgz`)));
if (!fs.existsSync(archive)) { console.error('Missing package archive: ' + archive); process.exit(1); }
const archivePkg = archivePackage(archive);
if (archivePkg && archivePkg.name !== 'com.tutorstudy.editor') { console.error('Archive is not com.tutorstudy.editor'); process.exit(1); }
const effectiveVersion = archivePkg?.version || packageVersion;
const archiveHash = sha256Hex(fs.readFileSync(archive));

function defaultUnity() {
  const home = os.homedir();
  const candidates = process.platform === 'win32' ? [
    path.join('C:/Program Files/Unity/Hub/Editor', editorVersion, 'Editor/Unity.exe'),
    path.join(process.env.LOCALAPPDATA || home, 'Programs/Unity/Hub/Editor', editorVersion, 'Editor/Unity.exe')
  ] : process.platform === 'darwin' ? [
    path.join('/Applications/Unity/Hub/Editor', editorVersion, 'Unity.app/Contents/MacOS/Unity')
  ] : [
    path.join(home, 'Unity/Hub/Editor', editorVersion, 'Editor/Unity'),
    path.join('/opt/unity/editors', editorVersion, 'Editor/Unity')
  ];
  return candidates.find(p => fs.existsSync(p));
}
const unityArg = option('--unity', process.env.UNITY_PATH || defaultUnity() || '');
const unity = unityArg ? path.resolve(unityArg) : '';
if (!unity || !fs.existsSync(unity)) {
  console.error('Unity Editor executable not found. Pass --unity <path> or set UNITY_PATH.');
  process.exit(1);
}

const stamp = new Date().toISOString().replace(/[-:.TZ]/g, '').slice(0, 14);
const workParent = path.resolve(option('--work', os.tmpdir()));
fs.mkdirSync(workParent, { recursive: true });
const runRoot = fs.mkdtempSync(path.join(workParent, 'tutor-mcp-playmode-'));
const projectDir = path.join(runRoot, 'fixture-project');
const evidenceDir = path.resolve(root, option('--evidence', path.join('Library/UnityTutor/Verification', 'mcp-playmode-' + stamp)));
fs.mkdirSync(evidenceDir, { recursive: true });
const keep = has('--keep');
const startupTimeoutMs = Math.max(10000, Number(option('--startup-timeout-ms', '300000')) || 300000);
const fixtureTimeoutSeconds = Math.max(15, Math.min(1800, Number(option('--fixture-timeout-seconds', '300')) || 300));
const clientId = 'tutor-v137-acceptance';
const clientHash = sha256Hex(clientId);
const logFile = path.join(evidenceDir, 'fixture-unity.log');
const stopFile = path.join(projectDir, 'Library', 'TutorAcceptance', 'stop.flag');
const readyFile = path.join(projectDir, 'Library', 'TutorAcceptance', 'ready.json');
const resultFile = path.join(projectDir, 'Library', 'TutorAcceptance', 'result.txt');
const transcript = [];
const cases = [];
let fixtureSecret = '';
let unityChild = null;
let mcp = null;
let mcpCancel = null;
let fixtureStarted = false;

function writeJson(file, value) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, JSON.stringify(value, null, 2) + '\n');
}
function sleep(ms) { return new Promise(resolve => setTimeout(resolve, ms)); }
function tail(file, lines = 30) {
  try { return fs.readFileSync(file, 'utf8').split(/\r?\n/).slice(-lines).join('\n'); }
  catch { return '(missing log)'; }
}

function writeFixtureProject(dir) {
  fs.rmSync(dir, { recursive: true, force: true });
  fs.mkdirSync(path.join(dir, 'Assets', 'Editor'), { recursive: true });
  fs.mkdirSync(path.join(dir, 'Assets', 'TutorMcpFixture'), { recursive: true });
  fs.mkdirSync(path.join(dir, 'Packages'), { recursive: true });
  fs.mkdirSync(path.join(dir, 'ProjectSettings'), { recursive: true });
  const deps = {
    'com.tutorstudy.editor': 'file:' + archive.replace(/\\/g, '/'),
    'com.unity.inputsystem': '1.20.1',
    'com.unity.modules.physics': '1.0.0',
    'com.unity.modules.ai': '1.0.0',
    'com.unity.modules.screencapture': '1.0.0',
    'com.unity.modules.imageconversion': '1.0.0',
    'com.unity.modules.imgui': '1.0.0',
    'com.unity.modules.jsonserialize': '1.0.0',
    'com.unity.modules.uielements': '1.0.0'
  };
  writeJson(path.join(dir, 'Packages', 'manifest.json'), { dependencies: deps });
  fs.writeFileSync(path.join(dir, 'ProjectSettings', 'ProjectVersion.txt'), projectVersionFile);
  fs.copyFileSync(path.join(here, 'Verification/McpPlay/Editor/TutorMcpPlayFixture.cs'), path.join(dir, 'Assets', 'Editor', 'TutorMcpPlayFixture.cs'));
  fs.copyFileSync(path.join(here, 'Verification/McpPlay/Runtime/TutorMcpPlayDriver.cs'), path.join(dir, 'Assets', 'TutorMcpFixture', 'TutorMcpPlayDriver.cs'));
  fs.copyFileSync(path.join(here, 'Verification/McpPlay/Runtime/TutorMcpPlayFixtureRuntime.asmdef'), path.join(dir, 'Assets', 'TutorMcpFixture', 'TutorMcpPlayFixtureRuntime.asmdef'));
}

class McpClient {
  constructor(serverArgs) {
    this.child = spawn(process.execPath, [path.join(here, 'tutor-mcp.mjs'), ...serverArgs], { cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
    this.nextId = 1; this.pending = new Map(); this.buffer = ''; this.stderr = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk;
      let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1);
        if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) {
          const p = this.pending.get(msg.id); this.pending.delete(msg.id);
          if (msg.error) p.reject(new Error(msg.error.message + ' (' + msg.error.code + ')')); else p.resolve(msg.result);
        }
      }
    });
    this.child.stderr.setEncoding('utf8');
    this.child.stderr.on('data', d => { this.stderr = (this.stderr + d).slice(-8000); });
    this.child.on('exit', () => {
      for (const p of this.pending.values()) p.reject(new Error('MCP server exited'));
      this.pending.clear();
    });
  }
  request(method, params = {}) {
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n');
    });
  }
  notify(method, params = {}) { this.child.stdin.write(JSON.stringify({ jsonrpc: '2.0', method, params }) + '\n'); }
  close() { try { this.child.stdin.end(); } catch { } try { this.child.kill(); } catch { } }
}

async function initMcp(client, label) {
  const init = await withTimeout(client.request('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'tutor-mcp-playmode-acceptance', version: '1.0.0' } }), 15000, label + ' initialize');
  client.notify('notifications/initialized');
  return init;
}

async function callTool(client, name, toolArgs, timeoutMs = 20000) {
  const started = Date.now();
  let response;
  try {
    response = await withTimeout(client.request('tools/call', { name, arguments: toolArgs }), timeoutMs, name);
  } catch (error) {
    const classification = classifyTimeout(error);
    const entry = { label: name, tool: name, timeout: true, classification, ms: Date.now() - started };
    transcript.push(entry);
    return { timedOut: true, response: null, text: '', parsed: null, classification, error };
  }
  const text = Array.isArray(response.content) ? response.content.map(c => c.text || '').join('\n') : '';
  const parsedResult = parseMcpResult(response);
  const classification = classifyMcpResult(response);
  transcript.push({
    label: name, tool: name, isError: response.isError === true, classification: classification.outcome,
    text: redactSecret(text, fixtureSecret).slice(0, 8000), ms: Date.now() - started
  });
  return { timedOut: false, rawResult: response, text, parsed: parsedResult.parsed, isError: response.isError === true, classification, parseError: parsedResult.parseError };
}

function record(name, kind, verdict, extra = {}) {
  const item = { name, kind, required: true, pass: verdict?.pass === true, outcome: verdict?.outcome || (verdict?.pass ? 'passed' : 'unclassified'), issues: verdict?.issues || [], ...extra };
  cases.push(item);
  console.log((item.pass ? 'PASS ' : 'FAIL ') + name + ' :: ' + item.outcome + (item.issues?.length ? ' | ' + item.issues.join('; ') : ''));
  return item;
}

function resolveFullInputResponse(result) {
  if (!result || !result.parsed || typeof result.parsed !== 'object') return { response: null, recovered: false };
  const parsed = result.parsed;
  if (parsed.evidence && Array.isArray(parsed.evidence.phases)) return { response: parsed, recovered: false };
  if (/^[0-9a-f]{32}$/.test(String(parsed.id || ''))) {
    const file = path.join(projectDir, 'Library', 'TutorStudy', parsed.id + '.json');
    try {
      const raw = JSON.parse(fs.readFileSync(file, 'utf8'));
      if (raw && raw.id === parsed.id) return { response: raw, recovered: true };
    } catch { }
  }
  return { response: parsed, recovered: false };
}

function preflightControls() {
  const issues = [];
  const seq = validateInputRequestControls({ operation: 'sequence', approved: true, phases: [{ duration: 0.7, keys: ['W'] }] });
  if (!seq.ok) issues.push(...seq.issues);
  const noApproval = validateInputRequestControls({ operation: 'sequence', approved: false, phases: [{ duration: 0.1 }] });
  if (noApproval.ok) issues.push('control validation failed to reject unapproved sequence');
  const task = validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode', 'input'], ttlSeconds: 300 });
  if (!task.ok) issues.push(...task.issues);
  const badTtl = validateTaskControls({ operation: 'begin', approved: true, capabilities: ['playmode'], ttlSeconds: 7200 });
  if (badTtl.ok) issues.push('control validation failed to reject out-of-range TTL');
  if (issues.length) throw new Error('Harness control preflight failed: ' + issues.join('; '));
}

async function stopFixture() {
  if (!fixtureStarted) return { exited: true, result: '', scannedSecret: false };
  try {
    fs.mkdirSync(path.dirname(stopFile), { recursive: true });
    fs.writeFileSync(stopFile, 'stop\n');
  } catch { }
  if (unityChild) {
    try {
      await withTimeout(new Promise(resolve => {
        if (unityChild.exitCode !== null || unityChild.signalCode !== null) resolve();
        else unityChild.once('exit', resolve);
      }), 90000, 'fixture Unity exit');
    } catch {
      try { unityChild.kill(); } catch { }
    }
  }
  let result = '';
  try { result = fs.readFileSync(resultFile, 'utf8').trim(); } catch { }
  let scannedSecret = false;
  if (fixtureSecret) {
    try {
      const resultText = fs.existsSync(resultFile) ? fs.readFileSync(resultFile, 'utf8') : '';
      const logText = fs.existsSync(logFile) ? fs.readFileSync(logFile, 'utf8') : '';
      const summaryText = fs.existsSync(path.join(evidenceDir, 'mcp-transcript.json')) ? fs.readFileSync(path.join(evidenceDir, 'mcp-transcript.json'), 'utf8') : '';
      if (containsSecret(resultText, fixtureSecret) || containsSecret(logText, fixtureSecret) || containsSecret(summaryText, fixtureSecret) ||
          containsSecret(JSON.stringify(cases), fixtureSecret) || containsSecret(JSON.stringify(transcript), fixtureSecret)) {
        cases.push({ name: 'no-trust-key-leakage', kind: 'security', required: true, pass: false, outcome: 'secret-leaked', issues: ['trust key material was found in logs, result, transcript or evidence'] });
        scannedSecret = true;
        result += '\nFAIL secret leak detected';
      } else {
        cases.push({ name: 'no-trust-key-leakage', kind: 'security', required: true, pass: true, outcome: 'passed', issues: [] });
        scannedSecret = true;
      }
    } catch { }
  }
  return { exited: true, result, scannedSecret };
}

let failed = false;
let failureMessage = '';
try {
  preflightControls();
  fs.mkdirSync(path.join(projectDir, 'Library', 'TutorAcceptance'), { recursive: true });
  writeFixtureProject(projectDir);
  console.log(`Tutor MCP Play Mode acceptance ${effectiveVersion} on Unity ${editorVersion}`);
  console.log(`Archive SHA-256: ${archiveHash}`);
  console.log(`Disposable fixture project: ${projectDir}`);
  console.log(`Evidence: ${evidenceDir}`);

  const unityArgs = [
    '-batchmode', '-nographics', '-projectPath', projectDir,
    '-executeMethod', 'TutorMcpPlayFixture.Begin',
    '-tutorAcceptanceClient', clientId,
    '-tutorAcceptanceTimeoutSeconds', String(fixtureTimeoutSeconds),
    '-logFile', logFile
  ];
  unityChild = spawn(unity, unityArgs, { stdio: 'ignore', windowsHide: true });
  fixtureStarted = true;
  let unityExited = false;
  unityChild.once('exit', () => { unityExited = true; });

  const readyDeadline = Date.now() + startupTimeoutMs;
  while (!fs.existsSync(readyFile)) {
    if (unityExited) throw new Error('Fixture Unity exited before ready marker. Result: ' + (fs.existsSync(resultFile) ? fs.readFileSync(resultFile, 'utf8').trim() : '(missing)') + '\n' + tail(logFile, 25));
    if (Date.now() > readyDeadline) throw new Error('Timed out waiting for fixture ready marker. Log:\n' + tail(logFile, 25));
    await sleep(250);
  }
  let readyMarker = null;
  try { readyMarker = JSON.parse(fs.readFileSync(readyFile, 'utf8')); } catch { }
  const readyVerdict = {
    pass: !!readyMarker && readyMarker.schema === 'tutor-mcp-playmode-fixture-1' && readyMarker.ready === true &&
      readyMarker.playing === true && readyMarker.inputSupported === true && readyMarker.virtualInputAvailable === true &&
      readyMarker.scheme === 'Keyboard&Mouse',
    outcome: 'ready', issues: []
  };
  if (!readyVerdict.pass) readyVerdict.issues.push('fixture ready marker is missing, malformed or does not prove Play Mode + Input System ready');
  record('fixture-ready', 'fixture', readyVerdict, { details: sanitizeForEvidence({ scheme: readyMarker?.scheme, playing: readyMarker?.playing, inputSupported: readyMarker?.inputSupported, physicalInputAvailable: readyMarker?.physicalInputAvailable }, fixtureSecret) });

  // Load the disposable fixture's generated per-client key into memory only
  // so leakage checks can verify it never appears in MCP output or evidence.
  try {
    const trust = JSON.parse(fs.readFileSync(path.join(projectDir, 'UserSettings', 'TutorStudy', 'trust.json'), 'utf8'));
    const client = (trust.clients || []).find(c => c && c.clientId === clientId);
    if (client && /^[0-9a-f]{64}$/.test(client.trustKey)) fixtureSecret = client.trustKey;
  } catch { }

  mcp = new McpClient(['--project', projectDir, '--trust-client', clientId]);
  const init = await initMcp(mcp, 'main MCP');
  const tools = (await withTimeout(mcp.request('tools/list'), 15000, 'tools/list')).tools || [];
  const toolNames = tools.map(t => t.name);
  const handshakeIssues = [];
  if (init?.protocolVersion !== '2025-06-18' || init?.serverInfo?.name !== 'tutor-study') handshakeIssues.push('unexpected initialize result');
  for (const name of ['tutor_status', 'tutor_task', 'tutor_input', 'tutor_runtime_assert']) if (!toolNames.includes(name)) handshakeIssues.push('missing tool ' + name);
  record('mcp-handshake', 'handshake', { pass: handshakeIssues.length === 0, outcome: handshakeIssues.length ? 'regression' : 'passed', issues: handshakeIssues }, { details: { server: init?.serverInfo || null, protocolVersion: init?.protocolVersion || '' } });

  // Wait briefly for bridge heartbeat to report healthy playing Editor.
  let statusTool = null;
  let statusInfo = null;
  const statusDeadline = Date.now() + 30000;
  while (Date.now() < statusDeadline) {
    statusTool = await callTool(mcp, 'tutor_status', {}, 15000);
    try { statusInfo = JSON.parse(statusTool.text); } catch { statusInfo = null; }
    if (statusInfo?.bridge?.health === 'healthy' && statusInfo?.bridge?.state === 'playing') break;
    await sleep(500);
  }
  const statusIssues = [];
  if (!statusInfo || statusInfo.bridge?.health !== 'healthy') statusIssues.push('bridge health is not healthy');
  if (statusInfo?.bridge?.state !== 'playing') statusIssues.push('bridge state is not playing');
  if (statusInfo?.bridge?.protocolVersion !== BRIDGE_PROTOCOL) statusIssues.push('bridge protocol mismatch');
  if (!Array.isArray(statusInfo?.bridge?.capabilities) || !statusInfo.bridge.capabilities.includes('input.sequence')) statusIssues.push('bridge capabilities missing input.sequence');
  record('bridge-status-live-play', 'status', { pass: statusIssues.length === 0, outcome: statusIssues.length ? 'regression' : 'passed', issues: statusIssues }, { details: { health: statusInfo?.bridge?.health, state: statusInfo?.bridge?.state, version: statusInfo?.bridge?.version, capabilities: (statusInfo?.bridge?.capabilities || []).filter(c => String(c).startsWith('input.')) } });

  const inputStatusTool = await callTool(mcp, 'tutor_input', { operation: 'status', detail: 'full' }, 15000);
  let inputStatus = inputStatusTool.parsed;
  if (!inputStatus || !Array.isArray(inputStatus.capabilities)) {
    const expanded = resolveFullInputResponse(inputStatusTool);
    inputStatus = expanded.response;
  }
  const statusVerdict = verifyStatusResult(inputStatus, { expectPlaying: true, requireTrusted: true, trustedClientHash: clientHash, requiredCapabilities: ['input.sequence', 'input.status', 'input.cancel', 'input.observe'] });
  record('input-status-full', 'status', statusVerdict, { details: { playing: inputStatus?.playing, supported: inputStatus?.supported, busy: inputStatus?.busy } });

  // Control negative: a valid approved sequence without task scope must be denied.
  const deniedTool = await callTool(mcp, 'tutor_input', { operation: 'sequence', approved: true, phases: [{ duration: 0.2, keys: ['W'] }] }, 20000);
  const deniedParsed = deniedTool.parsed;
  const deniedResult = deniedParsed && deniedParsed.status === 'ERROR' && deniedParsed.errorCode === 'SCOPE_REQUIRED';
  record('control-scope-required-before-task', 'control', { pass: deniedResult && deniedParsed?.playing === true, outcome: deniedResult ? 'blocked-as-expected' : 'regression', issues: deniedResult ? [] : ['sequence without task scope was not rejected with SCOPE_REQUIRED while in Play Mode'] }, { details: { status: deniedParsed?.status, errorCode: deniedParsed?.errorCode, playing: deniedParsed?.playing } });
  const unapprovedTool = await callTool(mcp, 'tutor_input', { operation: 'sequence', phases: [{ duration: 0.1, keys: ['W'] }] }, 10000);
  const unapprovedRejected = unapprovedTool.isError === true && unapprovedTool.classification.outcome === 'control-rejected';
  record('control-client-rejects-unapproved', 'control', { pass: unapprovedRejected, outcome: unapprovedRejected ? 'held-as-expected' : 'regression', issues: unapprovedRejected ? [] : ['MCP accepted or misclassified unapproved input request'] });

  const taskTool = await callTool(mcp, 'tutor_task', { operation: 'begin', approved: true, capabilities: ['playmode', 'input'], ttlSeconds: 300 }, 20000);
  const taskVerdict = verifyTaskResult(taskTool.parsed, { operation: 'begin', capabilities: ['playmode', 'input'], clientId, requireTrusted: true, trustedClientHash: clientHash });
  if (taskTool.isError) taskVerdict.issues.push('MCP marked task.begin as error');
  taskVerdict.pass = taskVerdict.issues.length === 0;
  taskVerdict.outcome = taskVerdict.pass ? 'authorized' : 'regression';
  record('task-begin-scope', 'task', taskVerdict, { details: { scopes: (taskTool.parsed?.taskScopes || []).map(s => ({ capability: s.capability, clientId: s.clientId, expiresInSeconds: s.expiresInSeconds })) } });

  async function runSequence(label, kind, phases, opts) {
    const controls = validateInputRequestControls({ operation: 'sequence', approved: true, phases });
    if (!controls.ok) throw new Error(label + ' controls invalid: ' + controls.issues.join('; '));
    const tool = await callTool(mcp, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases }, 45000);
    const expanded = resolveFullInputResponse(tool);
    const verdict = verifyInputSequenceResult(expanded.response, { expectedAction: 'input.sequence', requireTrusted: true, trustedClientHash: clientHash, ...opts });
    if (tool.isError && verdict.pass) { verdict.pass = false; verdict.outcome = 'regression'; verdict.issues.push('MCP marked result as error'); }
    if (tool.timedOut) verdict.issues.push('MCP call timed out');
    record(label, kind, verdict, {
      details: {
        phases: phases.length, expectedPhaseCount: opts.expectedPhaseCount,
        recoveredFromLocalBridgeFile: expanded.recovered,
        summary: verdict.summary || null
      }
    });
    return { tool, response: expanded.response, verdict };
  }

  const keyboardPhases = [
    { duration: 0.7, label: 'keyboard-w', keys: ['W'], assertions: [{ label: 'Player moved by keyboard', kind: 'movement', target: 'Player', distance: 0.2, maxDistance: 5, tolerance: 0.02 }] },
    { duration: 0.25, label: 'mouse-move-click', dx: 40, dy: -10, scroll: 1, buttons: ['left'] }
  ];
  await runSequence('virtual-keyboard-mouse-sequence', 'input-sequence', keyboardPhases, { expectedPhaseCount: 2, expectedInputs: ['keys=W', 'mouse='], requiredCleanupItems: ['virtualDevices', 'independentRestoration'] });

  const gamepadPhases = [
    { duration: 0.7, label: 'gamepad-stick-south', gamepadButtons: ['south'], leftStickY: 1, leftTrigger: 0.5, assertions: [{ label: 'Player moved by gamepad', kind: 'movement', target: 'Player', distance: 0.15, maxDistance: 5, tolerance: 0.02 }] }
  ];
  await runSequence('virtual-gamepad-sequence', 'input-sequence', gamepadPhases, { expectedPhaseCount: 1, expectedInputs: ['gamepad='], requiredCleanupItems: ['virtualDevices', 'independentRestoration'] });

  const touchPhases = [
    { duration: 0.35, label: 'touch-began', touches: [{ id: 1, x: 0.25, y: 0.5 }] },
    { duration: 0.35, label: 'touch-moved', touches: [{ id: 1, x: 0.6, y: 0.5 }], assertions: [{ label: 'Player moved by touch', kind: 'movement', target: 'Player', distance: 0.05, maxDistance: 5, tolerance: 0.02 }] },
    { duration: 0.2, label: 'touch-release', touches: [] }
  ];
  await runSequence('virtual-touch-sequence', 'input-sequence', touchPhases, { expectedPhaseCount: 3, expectedInputs: ['touches=1@0.25,0.50', '', 'touches=release'], requiredCleanupItems: ['virtualDevices', 'independentRestoration'] });

  const runtimeTool = await callTool(mcp, 'tutor_runtime_assert', {
    steps: [
      { label: 'Player exists', kind: 'exists', target: 'Player' },
      { label: 'Player active', kind: 'active', target: 'Player', expected: 'true' }
    ]
  }, 20000);
  const runtimeVerdict = verifyRuntimeAssertResult(runtimeTool.parsed, { requireTrusted: true, trustedClientHash: clientHash, expectedCheckCount: 2 });
  if (runtimeTool.isError) runtimeVerdict.issues.push('MCP marked runtime.assert as error');
  runtimeVerdict.pass = runtimeVerdict.issues.length === 0;
  runtimeVerdict.outcome = runtimeVerdict.pass ? 'passed' : 'regression';
  record('runtime-assert-live-play', 'runtime-assert', runtimeVerdict, { details: { checkCount: runtimeVerdict.checkCount || 0 } });

  // Cancellation: MCP bridge calls are synchronous, so a second dedicated MCP
  // client/server process publishes input.cancel while the first call awaits.
  mcpCancel = new McpClient(['--project', projectDir, '--trust-client', clientId]);
  await initMcp(mcpCancel, 'cancel MCP');
  const longToolPromise = callTool(mcp, 'tutor_input', { operation: 'sequence', approved: true, detail: 'full', phases: [{ duration: 3, label: 'cancel-long-keyboard', keys: ['W'] }] }, 20000);
  await sleep(1400);
  const cancelTool = await callTool(mcpCancel, 'tutor_input', { operation: 'cancel' }, 15000);
  const longTool = await longToolPromise;
  const expandedLong = resolveFullInputResponse(longTool);
  const cancelVerdict = verifyCancellationResult(expandedLong.response, cancelTool.parsed, { expectedAction: 'input.sequence', requireTrusted: true, trustedClientHash: clientHash });
  if (longTool.timedOut) cancelVerdict.issues.push('long sequence MCP call timed out');
  if (!cancelTool.parsed || cancelTool.parsed.status !== 'OK') cancelVerdict.issues.push('cancel MCP response was not OK');
  cancelVerdict.pass = cancelVerdict.issues.length === 0;
  cancelVerdict.outcome = cancelVerdict.pass ? 'cancelled-cleanup-verified' : 'regression';
  record('cancel-restores-and-cleans-up', 'cancellation', cancelVerdict, { details: { finalStatus: expandedLong.response?.status, cancelStatus: cancelTool.parsed?.status, cancelDetail: cancelTool.parsed?.detail, recoveredFromLocalBridgeFile: expandedLong.recovered } });
  mcpCancel.close(); mcpCancel = null;

  // After cancellation, verify idle status and full cleanup through MCP status.
  const idleTool = await callTool(mcp, 'tutor_input', { operation: 'status', detail: 'full' }, 15000);
  let idleStatus = idleTool.parsed;
  if (!idleStatus || !Array.isArray(idleStatus.capabilities)) idleStatus = resolveFullInputResponse(idleTool).response;
  const idleVerdict = verifyStatusResult(idleStatus, { expectPlaying: true, requireTrusted: true, trustedClientHash: clientHash, requiredCapabilities: ['input.sequence', 'input.status', 'input.cancel'] });
  if (idleStatus && idleStatus.cleanup && idleStatus.cleanup.overall !== 'full') { idleVerdict.pass = false; idleVerdict.issues.push('cleanup after cancellation is not full'); }
  record('post-cancel-idle-status', 'status', idleVerdict, { details: { busy: idleStatus?.busy, cleanup: idleStatus?.cleanup?.overall || '' } });

  const endTool = await callTool(mcp, 'tutor_task', { operation: 'end', approved: true }, 20000);
  const endVerdict = verifyTaskResult(endTool.parsed, { operation: 'end', clientId, requireTrusted: true, trustedClientHash: clientHash });
  if (endTool.isError) endVerdict.issues.push('MCP marked task.end as error');
  endVerdict.pass = endVerdict.issues.length === 0;
  endVerdict.outcome = endVerdict.pass ? 'scopes-cleared' : 'regression';
  record('task-end-scopes-cleared', 'task', endVerdict, { details: { status: endTool.parsed?.status, remainingScopes: Array.isArray(endTool.parsed?.taskScopes) ? endTool.parsed.taskScopes.filter(s => s?.clientId === clientId).length : null } });

  mcp.close(); mcp = null;

  const stopped = await stopFixture();
  const fixtureVerdict = verifyFixtureResultText(stopped.result, fixtureSecret);
  if (stopped.result.includes('cleanup') && !/cleanup=full/.test(stopped.result)) { fixtureVerdict.pass = false; fixtureVerdict.issues.push('fixture did not report cleanup=full'); }
  record('fixture-stop-cleanup', 'fixture-cleanup', fixtureVerdict, { details: { result: redactSecret(stopped.result, fixtureSecret).slice(0, 500), secretScanned: stopped.scannedSecret } });

  const summaryVerdict = summarizeAcceptanceRun(cases, { secret: fixtureSecret, leakedTexts: [] });
  if (!summaryVerdict.pass) throw new Error('Acceptance summary failed: ' + summaryVerdict.issues.join('; '));

  const summary = {
    schema: 'tutor-mcp-playmode-acceptance-1',
    version: effectiveVersion,
    unityVersion: editorVersion,
    archiveSha256: archiveHash,
    generatedUtc: new Date().toISOString(),
    approved: true,
    fixtureOnly: true,
    disposableProject: true,
    scope: { capabilities: ['playmode', 'input'], explicitApproval: true, physicalCapture: false, osInputCapture: false, actualHardwareAcceptance: false, sharedEditorTouched: false },
    clientId,
    clientHash,
    pass: true,
    outcome: 'passed',
    caseCount: cases.length,
    cases: sanitizeForEvidence(cases, fixtureSecret),
    fixtureResult: redactSecret(stopped.result, fixtureSecret),
    trustKeyLeakScan: { scanned: !!fixtureSecret, leaked: false },
    limitations: [
      'Executed in a disposable fixture-only batchmode Editor project; not the primary project or shared sandbox.',
      'Virtual keyboard/mouse, gamepad and touch input is Input System simulation, not physical hardware acceptance.',
      'No OS input capture, screenshots, real user data, credentials or physical observation were used.',
      'MCP exposes no play.enter/play.exit tool; the fixture Editor bootstrap enters and exits fixture Play Mode on the harness stop marker.'
    ]
  };
  writeJson(path.join(evidenceDir, 'mcp-transcript.json'), { generatedUtc: summary.generatedUtc, transcript: sanitizeForEvidence(transcript, fixtureSecret) });
  writeJson(path.join(evidenceDir, 'summary.json'), summary);
  fs.writeFileSync(path.join(evidenceDir, 'summary.txt'), `OK Tutor MCP Play Mode acceptance ${effectiveVersion} archive ${archiveHash}\n` +
    cases.map(c => `${c.pass ? 'PASS' : 'FAIL'} ${c.name}: ${c.outcome}`).join('\n') + '\n');
  console.log('MCP Play Mode acceptance passed. ' + cases.length + ' cases; evidence: ' + evidenceDir);
  if (!keep) fs.rmSync(runRoot, { recursive: true, force: true });
  else console.log('Kept disposable fixture project at ' + runRoot);
} catch (error) {
  failed = true;
  failureMessage = redactSecret(String(error?.stack || error), fixtureSecret);
  console.error('MCP Play Mode acceptance failed: ' + redactSecret(String(error?.message || error), fixtureSecret));
  try { if (mcpCancel) mcpCancel.close(); } catch { }
  try { if (mcp) mcp.close(); } catch { }
  let stopped = { result: '', scannedSecret: false };
  try { stopped = await stopFixture(); } catch { }
  if (!stopped.result && unityChild && unityChild.exitCode === null) { try { unityChild.kill(); } catch { } }
  try {
    const failureCases = cases.concat([{ name: 'run-aborted', kind: 'harness', required: true, pass: false, outcome: 'regression', issues: [failureMessage.split('\n')[0]] }]);
    writeJson(path.join(evidenceDir, 'mcp-transcript.json'), { generatedUtc: new Date().toISOString(), transcript: sanitizeForEvidence(transcript, fixtureSecret) });
    writeJson(path.join(evidenceDir, 'summary.json'), {
      schema: 'tutor-mcp-playmode-acceptance-1', version: effectiveVersion, unityVersion: editorVersion, archiveSha256: archiveHash,
      generatedUtc: new Date().toISOString(), approved: true, fixtureOnly: true, disposableProject: true, pass: false, outcome: 'regression',
      failure: failureMessage, cases: sanitizeForEvidence(failureCases, fixtureSecret), fixtureResult: redactSecret(stopped.result, fixtureSecret),
      trustKeyLeakScan: { scanned: !!fixtureSecret, leaked: /secret leak/i.test(stopped.result) },
      limitations: ['Failed run; inspect sanitized summary and fixture log; disposable fixture project kept for debugging where available.']
    });
    fs.writeFileSync(path.join(evidenceDir, 'summary.txt'), 'FAIL Tutor MCP Play Mode acceptance: ' + failureMessage.split('\n')[0] + '\n');
  } catch { }
  console.error('Disposable fixture project kept at ' + runRoot + ' (log: ' + logFile + ')');
  process.exitCode = 1;
} finally {
  try { if (mcpCancel) mcpCancel.close(); } catch { }
  try { if (mcp) mcp.close(); } catch { }
}
