#!/usr/bin/env node
// Offline per-client trust tests for bridge.mjs and the MCP adapter. No Unity
// Editor, shared sandbox, real project or real user trust file is touched.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';
import crypto from 'node:crypto';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const bridge = path.join(here, 'bridge.mjs');
const mcpSource = path.join(here, 'tutor-mcp.mjs');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-trust-offline-'));
const registry = path.join(root, 'registry');
fs.mkdirSync(registry, {recursive: true});
let passed = 0, failed = 0;

async function check(name, fn) {
  try { const value = await fn(); if (value === false) throw new Error('false'); passed++; console.log('PASS ' + name + (typeof value === 'string' ? ' :: ' + value : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(cond, message) { if (!cond) throw new Error(message || 'assertion failed'); }
function writeJson(file, value) { fs.mkdirSync(path.dirname(file), {recursive: true}); fs.writeFileSync(file, JSON.stringify(value, null, 2) + '\n'); }
function key(ch) { return ch.repeat(64); }
function nowUtc() { return '2026-01-01T00:00:00.0000000Z'; }
function client(id, trustKey) { return {clientId: id, trustKey, createdUtc: nowUtc()}; }
function trustV2(clients) { return {schema: 'tutor-trust-2', revision: 1, clients}; }
function project(name) {
  const dir = path.join(root, name);
  const library = path.join(dir, 'Library', 'TutorStudy');
  fs.mkdirSync(library, {recursive: true});
  writeJson(path.join(library, 'bridge.json'), {
    protocolVersion: 'tutor-study-bridge-2', schema: 'tutor-study-bridge-1', packageName: 'com.tutorstudy.editor',
    version: 'test', projectPath: dir, projectName: name, state: 'ready',
    heartbeatUnix: Math.floor(Date.now() / 1000), editorPid: process.pid, editorId: 'offline-test',
    requestDirectory: library, capabilities: ['bridge.diagnostics'], pendingRequests: [],
    readsEnabled: true, actionsEnabled: true, trustConfigured: 'true', trustedClientId: 'profile-a'
  });
  return {dir, library, trustFile: path.join(dir, 'UserSettings', 'TutorStudy', 'trust.json'), request: path.join(library, 'request.json')};
}
function clearRequest(p) { try { fs.unlinkSync(p.request); } catch {} }
function run(args, extraEnv = {}) {
  const r = spawnSync(process.execPath, [bridge, ...args], {
    encoding: 'utf8', timeout: 15000, cwd: root,
    env: {...process.env, UNITYTUTOR_REGISTRY: registry, ...extraEnv}
  });
  return {status: r.status, stdout: r.stdout || '', stderr: r.stderr || '', json: (() => { try { return JSON.parse(r.stdout); } catch { return null; } })()};
}
function send(p, payload, extra = []) {
  clearRequest(p);
  return run(['send', '--json', JSON.stringify(payload), '--project', p.dir, '--timeout', '1', '--json', ...extra]);
}
function sentRequest(p) { return JSON.parse(fs.readFileSync(p.request, 'utf8')); }

async function bridgeTests() {
  await check('legacy single-client trust requires explicit migration and never yields credentials', () => {
    const p = project('legacy');
    const secret = key('a').slice(0, 32) + key('b').slice(32);
    writeJson(p.trustFile, {enabled: true, clientId: 'legacy', trustKey: secret, createdUtc: nowUtc()});
    const status = run(['status', '--project', p.dir, '--json']);
    assert(status.status === 0, status.stderr);
    assert(status.json.auth.localTrustFile === false && status.json.auth.localTrustState === 'migration-required', JSON.stringify(status.json.auth));
    assert(status.json.auth.localTrustMigrationRequired === true && status.json.auth.localTrustClientRequired === false, JSON.stringify(status.json.auth));
    assert(!status.stdout.includes(secret) && !status.stdout.includes('trustKey'), 'status leaked key material');
    const blocked = send(p, {action: 'status'});
    assert(blocked.status === 1 && /TRUST_MIGRATION_REQUIRED/.test(blocked.stderr + blocked.stdout), blocked.stdout + blocked.stderr);
    assert(!fs.existsSync(p.request), 'legacy trust request was published');
    assert(!(blocked.stderr + blocked.stdout).includes(secret));
    const anonymous = send(p, {action: 'status'}, ['--anonymous']);
    assert(anonymous.status === 2 && fs.existsSync(p.request), 'anonymous request should publish without reading trust');
    const payload = sentRequest(p);
    assert(payload.action === 'status' && payload.clientId === undefined && payload.trustKey === undefined, JSON.stringify(payload));
    return 'legacy refused; anonymous send contains no credentials';
  });

  await check('malformed and unsupported trust stores fail closed', () => {
    const p = project('corrupt');
    fs.mkdirSync(path.dirname(p.trustFile), {recursive: true});
    const bad = '{"schema":"tutor-trust-2","revision":1,"clients":[],"extra":true}';
    fs.writeFileSync(p.trustFile, bad);
    const status = run(['status', '--project', p.dir, '--json']);
    assert(status.status === 0 && status.json.auth.localTrustState === 'invalid' && status.json.auth.localTrustFile === false, status.stdout);
    const blocked = send(p, {action: 'status'});
    assert(blocked.status === 1 && /TRUST_STORE_INVALID/.test(blocked.stderr + blocked.stdout) && !fs.existsSync(p.request), blocked.stdout + blocked.stderr);
    assert(fs.readFileSync(p.trustFile, 'utf8') === bad, 'bridge must never rewrite trust files');
    writeJson(p.trustFile, {schema: 'tutor-trust-99', revision: 1, clients: []});
    const unsupported = send(p, {action: 'status'});
    assert(unsupported.status === 1 && /TRUST_STORE_INVALID/.test(unsupported.stderr + unsupported.stdout) && !fs.existsSync(p.request));
    return 'invalid and unsupported refused without rewrite';
  });

  await check('multi-client store requires explicit selection and injects only the selected credential', () => {
    const p = project('multi');
    const keyA = key('c'), keyB = key('d');
    writeJson(p.trustFile, trustV2([client('profile-a', keyA), client('profile-b', keyB)]));
    const status = run(['status', '--project', p.dir, '--json']);
    assert(status.json.auth.localTrustFile === true && status.json.auth.localTrustClientRequired === true && status.json.auth.localTrustClients === 2, JSON.stringify(status.json.auth));
    assert(!status.stdout.includes(keyA) && !status.stdout.includes(keyB) && !status.stdout.includes('trustKey'), 'status leaked trust keys');
    const ambiguous = send(p, {action: 'status'});
    assert(ambiguous.status === 1 && /TRUST_CLIENT_REQUIRED/.test(ambiguous.stderr + ambiguous.stdout) && !fs.existsSync(p.request), ambiguous.stdout + ambiguous.stderr);
    const selected = send(p, {action: 'status'}, ['--trust-client', 'profile-b']);
    assert(selected.status === 2 && fs.existsSync(p.request), selected.stderr + selected.stdout);
    const payload = sentRequest(p);
    assert(payload.clientId === 'profile-b' && payload.trustKey === keyB && payload.trustKey !== keyA, JSON.stringify(payload));
    const byPayload = send(p, {action: 'status', clientId: 'profile-a'});
    assert(byPayload.status === 2 && sentRequest(p).clientId === 'profile-a' && sentRequest(p).trustKey === keyA, byPayload.stderr + byPayload.stdout);
    const unknown = send(p, {action: 'status', clientId: 'profile-missing'});
    assert(unknown.status === 1 && /TRUST_CLIENT_UNKNOWN/.test(unknown.stderr + unknown.stdout) && !fs.existsSync(p.request), unknown.stdout + unknown.stderr);
    const conflict = send(p, {action: 'status', clientId: 'profile-a'}, ['--trust-client', 'profile-b']);
    assert(conflict.status === 1 && /TRUST_CLIENT_CONFLICT/.test(conflict.stderr + conflict.stdout) && !fs.existsSync(p.request));
    const unknownFlag = send(p, {action: 'status'}, ['--trust-client', 'profile-missing']);
    assert(unknownFlag.status === 1 && /TRUST_CLIENT_UNKNOWN/.test(unknownFlag.stderr + unknownFlag.stdout) && !fs.existsSync(p.request));
    for (const text of [selected.stdout, selected.stderr, byPayload.stdout, byPayload.stderr, unknown.stdout, unknown.stderr]) {
      assert(!text.includes(keyA) && !text.includes(keyB), 'CLI output leaked trust key');
    }
    return 'ambiguous refused; selected/payload client credentials isolated';
  });

  await check('single-client store auto-selects and rotated keys are not accepted from stale input', () => {
    const p = project('single');
    const keyX = key('e'), keyY = key('f');
    writeJson(p.trustFile, trustV2([client('profile-a', keyX)]));
    const status = run(['status', '--project', p.dir, '--json']);
    assert(status.json.auth.localTrustFile === true && status.json.auth.localTrustClientRequired === false && status.json.auth.localTrustClients === 1, JSON.stringify(status.json.auth));
    const ok = send(p, {action: 'status'});
    assert(ok.status === 2 && sentRequest(p).clientId === 'profile-a' && sentRequest(p).trustKey === keyX, ok.stdout + ok.stderr);
    const explicit = send(p, {action: 'status', clientId: 'profile-a', trustKey: keyY});
    assert(explicit.status === 2 && sentRequest(p).trustKey === keyY, 'explicit credentials should pass through unchanged');
    return 'single client auto-selected; explicit credentials untouched';
  });

  await check('invalid client selection flags are rejected before filesystem writes', () => {
    const p = project('invalid-flag');
    writeJson(p.trustFile, trustV2([client('profile-a', key('1'))]));
    const bad = send(p, {action: 'status'}, ['--trust-client', 'bad id']);
    assert(bad.status === 1 && /TRUST_CLIENT_INVALID/.test(bad.stderr + bad.stdout) && !fs.existsSync(p.request));
    return 'invalid flag rejected';
  });

  await check('trusted response recovery requires an active matching per-client trust selection', () => {
    const p = project('recover');
    const id = 'a'.repeat(32);
    const refused = {id, status: 'OK', trusted: true, detail: 'private trusted reply', items: ['secret-trusted-content']};
    writeJson(path.join(p.library, id + '.json'), refused);
    const noTrust = run(['recover', id, '--project', p.dir, '--json']);
    assert(noTrust.status === 1 && /TRUST_REQUIRED/.test(noTrust.stderr + noTrust.stdout), noTrust.stdout + noTrust.stderr);
    assert(!noTrust.stdout.includes('secret-trusted-content') && !noTrust.stderr.includes('secret-trusted-content'), 'trusted reply leaked');
    const anonymous = run(['recover', id, '--project', p.dir, '--anonymous', '--json']);
    assert(anonymous.status === 1 && /TRUST_REQUIRED/.test(anonymous.stderr + anonymous.stdout) && !anonymous.stdout.includes('secret-trusted-content'));
    writeJson(p.trustFile, {enabled: true, clientId: 'legacy', trustKey: key('a'), createdUtc: nowUtc()});
    const legacy = run(['recover', id, '--project', p.dir, '--json']);
    assert(legacy.status === 1 && /TRUST_MIGRATION_REQUIRED/.test(legacy.stderr + legacy.stdout) && !legacy.stdout.includes('secret-trusted-content'));
    const keyA = key('b'), keyB = key('c');
    writeJson(p.trustFile, trustV2([client('profile-a', keyA)]));
    const singleUnbound = run(['recover', id, '--project', p.dir, '--json']);
    assert(singleUnbound.status === 1 && /TRUST_CLIENT_UNBOUND/.test(singleUnbound.stderr + singleUnbound.stdout) && !singleUnbound.stdout.includes('secret-trusted-content'), singleUnbound.stdout + singleUnbound.stderr);
    writeJson(p.trustFile, trustV2([client('profile-a', keyA), client('profile-b', keyB)]));
    const ambiguous = run(['recover', id, '--project', p.dir, '--json']);
    assert(ambiguous.status === 1 && /TRUST_CLIENT_REQUIRED/.test(ambiguous.stderr + ambiguous.stdout) && !ambiguous.stdout.includes('secret-trusted-content'));
    const unboundSelected = run(['recover', id, '--project', p.dir, '--trust-client', 'profile-a', '--json']);
    assert(unboundSelected.status === 1 && /TRUST_CLIENT_UNBOUND/.test(unboundSelected.stderr + unboundSelected.stdout) && !unboundSelected.stdout.includes('secret-trusted-content'), unboundSelected.stdout + unboundSelected.stderr);
    const bound = {...refused, trustedClientHash: crypto.createHash('sha256').update('profile-a', 'utf8').digest('hex')};
    writeJson(path.join(p.library, id + '.json'), bound);
    const mismatch = run(['recover', id, '--project', p.dir, '--trust-client', 'profile-b', '--json']);
    assert(mismatch.status === 1 && /TRUST_CLIENT_MISMATCH/.test(mismatch.stderr + mismatch.stdout) && !mismatch.stdout.includes('secret-trusted-content'), mismatch.stdout + mismatch.stderr);
    const selected = run(['recover', id, '--project', p.dir, '--trust-client', 'profile-a', '--json']);
    assert(selected.status === 0 && selected.json && selected.json.trusted === true && selected.json.items.includes('secret-trusted-content'), selected.stdout + selected.stderr);
    assert(!selected.stdout.includes(keyA) && !selected.stdout.includes(keyB), 'recover leaked trust key');
    return 'trusted recover refused anonymous/legacy/ambiguous/unbound/mismatched; selected bound client succeeds';
  });
}

function mcpTrustTests() {
  return (async () => {
    await check('MCP adapter forwards --trust-client to bridge status and send calls without secrets', async () => {
      const fixture = path.join(root, 'mcp-fixture');
      fs.mkdirSync(fixture, {recursive: true});
      const server = path.join(fixture, 'tutor-mcp.mjs');
      fs.copyFileSync(mcpSource, server);
      const calls = path.join(fixture, 'calls.jsonl');
      fs.writeFileSync(calls, '');
      const fakeBridge = `#!/usr/bin/env node
import fs from 'node:fs';
const argv = process.argv.slice(2);
fs.appendFileSync(process.env.TUTOR_FAKE_BRIDGE_LOG, JSON.stringify(argv) + '\\n');
if (argv[0] === 'status') { process.stdout.write(JSON.stringify({health: 'healthy', protocolVersion: 'tutor-study-bridge-2', auth: {localTrustFile: true}})); process.exit(0); }
if (argv[0] === 'discover') { process.stdout.write('[]'); process.exit(0); }
process.stdout.write(JSON.stringify({id: 'fake', status: 'OK', detail: 'fake', items: ['ok']})); process.exit(0);
`;
      fs.writeFileSync(path.join(fixture, 'bridge.mjs'), fakeBridge);
      const child = spawn(process.execPath, [server, '--project', path.join(fixture, 'project'), '--trust-client', 'tenant-b'], {
        cwd: fixture, env: {...process.env, TUTOR_FAKE_BRIDGE_LOG: calls}, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true
      });
      let buf = '', id = 1;
      const pending = new Map();
      child.stdout.setEncoding('utf8');
      child.stdout.on('data', chunk => {
        buf += chunk; let i;
        while ((i = buf.indexOf('\n')) >= 0) {
          const line = buf.slice(0, i).trim(); buf = buf.slice(i + 1); if (!line) continue;
          let msg; try { msg = JSON.parse(line); } catch { continue; }
          if (msg.id !== undefined && pending.has(msg.id)) { const p = pending.get(msg.id); pending.delete(msg.id); msg.error ? p.reject(new Error(msg.error.message)) : p.resolve(msg.result); }
        }
      });
      const req = (method, params = {}) => new Promise((resolve, reject) => { const n = id++; pending.set(n, {resolve, reject}); child.stdin.write(JSON.stringify({jsonrpc: '2.0', id: n, method, params}) + '\n'); });
      try {
        await req('initialize', {protocolVersion: '2025-06-18', capabilities: {}, clientInfo: {name: 'trust-test', version: '1.0.0'}});
        child.stdin.write(JSON.stringify({jsonrpc: '2.0', method: 'notifications/initialized', params: {}}) + '\n');
        const status = await req('tools/call', {name: 'tutor_status', arguments: {}});
        const inspect = await req('tools/call', {name: 'tutor_inspect', arguments: {scope: 'input'}});
        assert(!status.isError && !inspect.isError, 'MCP calls failed');
        const lines = fs.readFileSync(calls, 'utf8').split(/\r?\n/).filter(Boolean).map(x => JSON.parse(x));
        assert(lines.length === 2, 'expected status and send bridge calls: ' + lines.length);
        assert(lines.every(a => a.includes('--trust-client') && a[a.indexOf('--trust-client') + 1] === 'tenant-b'), JSON.stringify(lines));
        assert(lines[0][0] === 'status' && lines[1][0] === 'send', JSON.stringify(lines));
        assert(!calls.includes('trustKey'));
        return 'status and send forwarded explicit trust client';
      } finally { try { child.stdin.end(); } catch {} try { child.kill(); } catch {} }
    });
    const bad = spawnSync(process.execPath, [mcpSource, '--trust-client', 'bad id'], {encoding: 'utf8', timeout: 10000});
    await check('MCP rejects invalid --trust-client before serving', () => bad.status === 1 && /portable characters/.test(bad.stderr || ''), 'status=' + bad.status + ' stderr=' + bad.stderr);
  })();
}

try {
  await bridgeTests();
  await mcpTrustTests();
} finally {
  try { fs.rmSync(root, {recursive: true, force: true}); } catch {}
}
console.log('TRUST_TESTS ' + (failed ? 'FAILED' : 'PASSED') + ' passed=' + passed + ' failed=' + failed);
if (failed) process.exit(1);
