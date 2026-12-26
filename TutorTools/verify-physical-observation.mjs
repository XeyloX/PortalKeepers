#!/usr/bin/env node
// Separate bounded, opt-in physical observation harness (v1.37).
// This is a USER-RUN manual procedure for real user presence in an open,
// focused, unpaused Unity Play Mode project. It refuses automation/non-TTY
// runs, never captures the OS desktop or background input, and never claims
// actual hardware acceptance or hardware identity verification.
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import {
  MIN_OBSERVE_SECONDS, MAX_OBSERVE_SECONDS, EVIDENCE_SCHEMA, PHYSICAL_SCHEMA,
  redactSecret, containsSecret, sanitizeForEvidence,
  withTimeout, classifyTimeout, classifyResponse, verifyPhysicalObservationResult
} from './mcp-playmode-core.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const SCRIPT = fileURLToPath(import.meta.url);
const CONFIRM_PHRASE = 'I AM PRESENT AND CONSENT';

export function validateOptInOptions(options = {}) {
  const issues = [];
  const duration = options.duration === undefined ? 2 : Number(options.duration);
  if (!Number.isFinite(duration) || duration < MIN_OBSERVE_SECONDS || duration > MAX_OBSERVE_SECONDS)
    issues.push(`duration must be a finite number from ${MIN_OBSERVE_SECONDS} to ${MAX_OBSERVE_SECONDS} seconds`);
  if (options.optInHuman !== true)
    issues.push('explicit --opt-in-human user flag is required');
  if (options.nonInteractive === true || options.batchmode === true || options.auto === true)
    issues.push('non-interactive, batchmode and automated execution are refused');
  if (String(options.ci || '').length > 0)
    issues.push('CI/automation environment is refused');
  if (options.tty !== true)
    issues.push('an interactive terminal (TTY stdin/stdout) is required for human presence confirmation');
  if (typeof options.project !== 'string' || !options.project.trim())
    issues.push('--project <open Unity project> is required');
  else if (!fs.existsSync(path.join(options.project, 'Library', 'TutorStudy', 'bridge.json')))
    issues.push('--project must reference an open Unity project with a local Tutor bridge manifest');
  if (typeof options.clientId !== 'string' || !/^[\p{L}\p{N}._@-]{1,64}$/u.test(options.clientId || ''))
    issues.push('--trust-client must be a portable per-client id (1-64 characters)');
  if (typeof options.confirmation !== 'string' || options.confirmation.trim() !== CONFIRM_PHRASE)
    issues.push(`typed confirmation "${CONFIRM_PHRASE}" is required`);
  return { ok: issues.length === 0, issues, duration };
}

export function evaluateObservationOutcome(response, opts = {}) {
  const verdict = verifyPhysicalObservationResult(response, opts);
  return {
    ...verdict,
    actualHardwareAcceptance: false,
    hardwareAcceptance: false,
    hardwareIdentityVerified: false,
    claim: verdict.pass
      ? 'Bounded focused physical observation completed by an opted-in user; this is not proof of physical hardware identity, gameplay consumption or hardware acceptance.'
      : 'Observation did not verify; no hardware or gameplay acceptance is claimed.'
  };
}

export function buildEvidenceRecord({ response, verdict, options = {}, secret = '' }) {
  return sanitizeForEvidence({
    schema: 'tutor-physical-observation-record-1',
    generatedUtc: new Date().toISOString(),
    procedure: 'manual-user-run-opt-in',
    userOptIn: true,
    humanPresenceConfirmedBy: 'interactive typed confirmation',
    fixtureOrProject: 'user-selected-open-project',
    actualHardwareAcceptance: false,
    hardwareAcceptance: false,
    hardwareIdentityVerified: false,
    backgroundCapture: false,
    osCapture: false,
    durationSeconds: Number(options.duration === undefined ? 2 : options.duration),
    passed: verdict?.pass === true,
    outcome: verdict?.outcome || 'unclassified',
    issues: verdict?.issues || [],
    limitations: verdict?.limitations || [],
    verdict: verdict ? { pass: verdict.pass, outcome: verdict.outcome, issues: verdict.issues, hardwareAcceptance: false, hardwareIdentityVerified: false } : null,
    physical: response?.physical || null,
    cleanup: response?.cleanup || null,
    note: 'Physical observation only reads live Input System devices while the Game view stays focused; synthetic devices can appear and hardware identity is never verified.'
  }, secret);
}

class McpClient {
  constructor(serverArgs) {
    this.child = spawn(process.execPath, [path.join(here, 'tutor-mcp.mjs'), ...serverArgs], { cwd: here, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
    this.nextId = 1; this.pending = new Map(); this.buffer = '';
    this.child.stdout.setEncoding('utf8');
    this.child.stdout.on('data', chunk => {
      this.buffer += chunk; let i;
      while ((i = this.buffer.indexOf('\n')) >= 0) {
        const line = this.buffer.slice(0, i).trim(); this.buffer = this.buffer.slice(i + 1); if (!line) continue;
        let msg; try { msg = JSON.parse(line); } catch { continue; }
        if (msg.id !== undefined && this.pending.has(msg.id)) {
          const p = this.pending.get(msg.id); this.pending.delete(msg.id);
          if (msg.error) p.reject(new Error(msg.error.message)); else p.resolve(msg.result);
        }
      }
    });
    this.child.on('exit', () => { for (const p of this.pending.values()) p.reject(new Error('MCP server exited')); this.pending.clear(); });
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

function parseArgs(argv) {
  const out = { optInHuman: false, nonInteractive: false, batchmode: false, auto: false, ci: '' };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--opt-in-human') out.optInHuman = true;
    else if (a === '--non-interactive' || a === '--ho') out.nonInteractive = true;
    else if (a === '--batchmode' || a === '-batchmode' || a === '--nographics' || a === '-nographics' || a === '--headless') out.batchmode = true;
    else if (a === '--auto') out.auto = true;
    else if (a === '--project') out.project = argv[++i];
    else if (a === '--trust-client') out.clientId = argv[++i];
    else if (a === '--duration') out.duration = Number(argv[++i]);
    else if (a === '--evidence') out.evidence = argv[++i];
    else if (a === '--help' || a === '-h') out.help = true;
    else out.unknown = (out.unknown || []).concat(a);
  }
  return out;
}

async function prompt(question) {
  process.stdout.write(question);
  return new Promise(resolve => {
    let data = '';
    const finish = value => {
      process.stdin.removeListener('data', onData);
      process.stdin.removeListener('end', onEnd);
      process.stdin.pause();
      resolve(value);
    };
    const onEnd = () => finish(data.trim());
    const onData = chunk => {
      data += chunk.toString('utf8');
      const i = data.indexOf('\n');
      if (i >= 0) finish(data.slice(0, i).trim());
    };
    process.stdin.resume(); process.stdin.setEncoding('utf8');
    process.stdin.on('data', onData);
    process.stdin.on('end', onEnd);
  });
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  if (args.help) {
    console.log(`Usage: node TutorTools/verify-physical-observation.mjs --opt-in-human --project <open project> --trust-client <id> [--duration 0.1-10] [--evidence <file>]

Manual, bounded, opt-in physical observation procedure for real user presence.
- Refuses CI, non-interactive stdin/stdout, batchmode and automated runs.
- Requires an open Unity project already in unpaused Play Mode with the Game view focused
  by the consenting human, plus an interactive typed confirmation.
- Reads live Input System devices only while focused; no OS capture, screenshots or
  background capture are enabled by this harness.
- Never claims actual hardware acceptance; this procedure is NOT hardware acceptance.

This harness cannot be run by an automated agent/worker: it needs a consenting human at a
TTY with the focused Game view.`);
    return;
  }
  const tty = process.stdin.isTTY === true && process.stdout.isTTY === true;
  const pre = validateOptInOptions({ ...args, ci: process.env.CI || '', tty, confirmation: args.confirmation });
  // Report only non-confirmation issues first before prompting.
  const preIssues = pre.issues.filter(i => !/confirmation/.test(i));
  if (preIssues.length) {
    console.error('Refusing physical observation:\n- ' + preIssues.join('\n- '));
    process.exit(2);
  }
  if (args.unknown?.length) { console.error('Unknown arguments: ' + args.unknown.join(' ')); process.exit(2); }
  console.log('Manual physical observation procedure (NOT hardware acceptance).');
  console.log('Keep the Unity project open and in unpaused Play Mode with the Game view focused.');
  console.log(`Observation duration: ${args.duration === undefined ? 2 : args.duration} seconds. No background capture is enabled.`);
  const confirmation = await prompt(`Type exactly "${CONFIRM_PHRASE}" to continue: `);
  const validation = validateOptInOptions({ ...args, ci: process.env.CI || '', tty, confirmation });
  if (!validation.ok) { console.error('Refusing physical observation:\n- ' + validation.issues.join('\n- ')); process.exit(2); }

  const project = path.resolve(args.project);
  const evidencePath = path.resolve(args.evidence || path.join('Library', 'UnityTutor', 'Verification', 'physical-observation-' + new Date().toISOString().replace(/[-:.TZ]/g, '').slice(0, 14) + '.json'));
  let client = null;
  try {
    client = new McpClient(['--project', project, '--trust-client', args.clientId]);
    const init = await withTimeout(client.request('initialize', { protocolVersion: '2025-06-18', capabilities: {}, clientInfo: { name: 'tutor-physical-observation-manual', version: '1.0.0' } }), 15000, 'initialize');
    client.notify('notifications/initialized');
    const statusResult = await withTimeout(client.request('tools/call', { name: 'tutor_status', arguments: {} }), 15000, 'tutor_status');
    const statusText = (statusResult.content || []).map(c => c.text || '').join('\n');
    let status = null; try { status = JSON.parse(statusText); } catch { }
    if (!status || status.bridge?.health !== 'healthy' || status.bridge?.state !== 'playing') {
      throw new Error('open Editor bridge is not healthy in unpaused Play Mode (health=' + (status?.bridge?.health || 'unknown') + ', state=' + (status?.bridge?.state || 'unknown') + '). Focus the Game view and keep Play Mode running, then retry.');
    }
    const duration = validation.duration;
    console.log(`Observing live Input System devices for ${duration}s only while the Game view stays focused...`);
    const observeResult = await withTimeout(client.request('tools/call', { name: 'tutor_input', arguments: { operation: 'observe', approved: true, durationSeconds: duration, detail: 'full' } }), Math.min(60000, Math.max(15000, (duration + 15) * 1000)), 'tutor_input observe');
    const text = (observeResult.content || []).map(c => c.text || '').join('\n');
    let response = null; try { response = JSON.parse(text); } catch { }
    if (!response && observeResult.isError) throw new Error('MCP observation rejected: ' + text.slice(0, 300));
    if (response && !(response.evidence && response.physical)) {
      // The full response may have been compacted; recover the bounded bridge
      // response by id from this user-selected disposable/fixture project only.
      if (/^[0-9a-f]{32}$/.test(String(response.id || ''))) {
        try {
          const raw = JSON.parse(fs.readFileSync(path.join(project, 'Library', 'TutorStudy', response.id + '.json'), 'utf8'));
          if (raw && raw.id === response.id) response = raw;
        } catch { }
      }
    }
    const verdict = evaluateObservationOutcome(response, { requireTrusted: true });
    if (observeResult.isError && verdict.pass) { verdict.pass = false; verdict.outcome = 'regression'; verdict.issues.push('MCP marked observation as error'); }
    const record = buildEvidenceRecord({ response, verdict, options: { duration }, secret: '' });
    fs.mkdirSync(path.dirname(evidencePath), { recursive: true });
    fs.writeFileSync(evidencePath, JSON.stringify(record, null, 2) + '\n');
    console.log(`Physical observation ${verdict.pass ? 'verified (observation only; NOT hardware acceptance)' : 'failed'}. Evidence: ${evidencePath}`);
    if (verdict.issues?.length) console.log('Issues: ' + verdict.issues.join('; '));
    process.exitCode = verdict.pass ? 0 : 1;
  } catch (error) {
    console.error('Physical observation failed: ' + redactSecret(String(error?.message || error)));
    try {
      fs.mkdirSync(path.dirname(evidencePath), { recursive: true });
      fs.writeFileSync(evidencePath, JSON.stringify({ schema: 'tutor-physical-observation-record-1', generatedUtc: new Date().toISOString(), procedure: 'manual-user-run-opt-in', actualHardwareAcceptance: false, hardwareAcceptance: false, hardwareIdentityVerified: false, passed: false, outcome: 'unclassified', failure: redactSecret(String(error?.message || error)), limitations: ['Physical observation is not hardware acceptance and cannot verify hardware identity.'] }, null, 2) + '\n');
    } catch { }
    process.exitCode = 1;
  } finally {
    try { if (client) client.close(); } catch { }
  }
}

const isMain = process.argv[1] && path.resolve(process.argv[1]) === path.resolve(SCRIPT);
if (isMain) main().catch(error => { console.error(error?.message || error); process.exitCode = 1; });
