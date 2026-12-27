#!/usr/bin/env node
// Offline bridge recovery checks using a disposable project manifest and local
// files only. No Unity Editor, real project, trust store or network is touched.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const bridge = path.join(here, 'bridge.mjs');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'tutor-bridge-recovery-'));
const project = path.join(root, 'project');
const folder = path.join(project, 'Library', 'TutorStudy');
const registry = path.join(root, 'registry');
fs.mkdirSync(folder, {recursive: true});
fs.mkdirSync(registry, {recursive: true});
fs.writeFileSync(path.join(folder, 'bridge.json'), JSON.stringify({
  protocolVersion: 'tutor-study-bridge-2', projectPath: project, projectName: 'RecoveryFixture',
  version: '1.37.1', state: 'edit', heartbeatUnix: Math.floor(Date.now() / 1000), editorPid: process.pid,
  requestDirectory: folder, requestFile: 'request.json', responsePattern: '<id>.json',
  pendingRequests: [], readsEnabled: true, actionsEnabled: true, capabilities: ['status']
}));
let passed = 0, failed = 0;
function check(name, fn) {
  try { const v = fn(); if (v === false) throw new Error('false'); passed++; console.log('PASS ' + name + (typeof v === 'string' ? ' :: ' + v : '')); }
  catch (e) { failed++; console.log('FAIL ' + name + ' :: ' + (e && e.stack ? e.stack.split('\n').slice(0, 3).join(' | ') : e)); }
}
function assert(cond, msg) { if (!cond) throw new Error(msg || 'assertion failed'); }
function run(args) {
  const r = spawnSync(process.execPath, [bridge, ...args], {
    encoding: 'utf8', timeout: 15000, windowsHide: true,
    env: {...process.env, UNITYTUTOR_REGISTRY: registry}
  });
  let json = null; try { json = JSON.parse(r.stdout || ''); } catch {}
  return {status: r.status, stdout: r.stdout || '', stderr: r.stderr || '', json};
}
const id = n => n.toString(16).padStart(32, '0');
function clearFolder() {
  for (const name of fs.readdirSync(folder)) if (name !== 'bridge.json') fs.rmSync(path.join(folder, name), {force: true, recursive: true});
}

check('recover returns a durable terminal response by id without contacting an Editor', () => {
  clearFolder();
  const rid = id(1);
  fs.writeFileSync(path.join(folder, rid + '.json'), JSON.stringify({id: rid, status: 'OK', detail: 'Evidence present', tutorVersion: '1.37.1', items: ['evidence=durable']}));
  const r = run(['recover', rid, '--project', project, '--timeout', '0', '--json']);
  assert(r.status === 0 && r.json && r.json.status === 'OK' && r.json.id === rid && r.json.deliveryState === 'terminal', r.stdout + r.stderr);
  assert(r.json.items && r.json.items.includes('evidence=durable'), 'full durable response missing');
  return 'terminal';
});

check('recover reports a queued request as pending (not missing) and never tells the caller to resend', () => {
  clearFolder();
  const rid = id(2);
  fs.writeFileSync(path.join(folder, 'request.json'), JSON.stringify({id: rid, action: 'input.sequence', protocolVersion: 'tutor-study-bridge-2', approved: true}));
  const r = run(['recover', rid, '--project', project, '--timeout', '0', '--json']);
  assert(r.status === 2 && r.json && r.json.state === 'pending' && r.json.phase === 'queued', r.stdout + r.stderr);
  assert(/do not resend/i.test(r.json.message || ''), 'pending guidance did not warn against resending');
  assert((r.json.recover || '').includes(rid) && (r.json.recover || '').includes('recover'), 'pending recovery command missing');
  assert(!r.stdout.includes('input.sequence'), 'recover echoed queued request content');
  return 'queued pending exit=' + r.status;
});

check('recover reports an in-progress claimed request as pending across reconnect', () => {
  clearFolder();
  const rid = id(3);
  fs.writeFileSync(path.join(folder, 'act-' + rid + '.tmp'), JSON.stringify({id: rid, action: 'edit.apply', protocolVersion: 'tutor-study-bridge-2', approved: true}));
  fs.writeFileSync(path.join(folder, 'claim-' + id(99) + '.tmp'), JSON.stringify({id: id(99), action: 'status'}));
  const r = run(['recover', rid, '--project', project, '--timeout', '0', '--json']);
  assert(r.status === 2 && r.json && r.json.state === 'pending' && r.json.phase === 'in-progress', r.stdout + r.stderr);
  assert(/do not resend/i.test(r.json.message || ''));
  return 'in-progress pending';
});

check('recover keeps an unknown id as missing with no fabricated evidence', () => {
  clearFolder();
  const rid = id(4);
  const r = run(['recover', rid, '--project', project, '--timeout', '0', '--json']);
  assert(r.status === 1 && r.json && r.json.state === 'missing', r.stdout + r.stderr);
  assert(/may not have been published|interrupted/i.test(r.json.message || ''), 'missing explanation changed unexpectedly');
  assert(!('phase' in r.json) || r.json.phase === undefined || r.json.phase === 'not-found');
  assert(!/Keep the same id/i.test(r.json.message || ''), 'missing message should not claim a known pending request');
  return 'missing';
});

check('recover returns a RUNNING response as pending with non-zero retryable exit code', () => {
  clearFolder();
  const rid = id(5);
  fs.writeFileSync(path.join(folder, rid + '.json'), JSON.stringify({id: rid, status: 'RUNNING', detail: 'Input sequence running', tutorVersion: '1.37.1'}));
  const r = run(['recover', rid, '--project', project, '--timeout', '0', '--json']);
  assert(r.status === 2 && r.json && r.json.id === rid && r.json.status === 'RUNNING' && r.json.deliveryState === 'pending', r.stdout + r.stderr);
  return 'running pending exit=' + r.status;
});

fs.rmSync(root, {recursive: true, force: true});
console.log('BRIDGE_RECOVERY_TESTS passed=' + passed + ' failed=' + failed);
if (failed) process.exitCode = 1;
